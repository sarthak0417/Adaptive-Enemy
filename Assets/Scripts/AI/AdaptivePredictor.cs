using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

/// <summary>One next-action prediction (fields match the backend's /action response).</summary>
[Serializable]
public class PredictionResult
{
    public string predicted_action;
    public string source;            // sklearn | tally | onnx_global | mode | baseline | local_tally | tier0
    public int tier;
    public string engine;
    public float confidence;
    public bool trusted;             // true = the boss may counter it (3-repetition rule / confident tree)
    public int support;
    public int actions_logged;
    public float server_ms;

    // Filled in by Unity
    [NonSerialized] public float latencyMs;
    [NonSerialized] public int forAction;      // which action number (this run) it was made after
    [NonSerialized] public float receivedAt;
    [NonSerialized] public bool offline;
}

/// <summary>
/// Telemetry dispatch + prediction layer (SRS Appendix B layers 4-5).
///
/// Every player action (8-token vocabulary) is sent asynchronously to the FastAPI
/// backend (POST /action) with UnityWebRequest coroutines, so the game loop never
/// waits on the network. The reply is the predicted NEXT action and which tier made it.
///
/// If the backend is unreachable the game keeps working: the same Tier 1 tally runs
/// locally (LocalTally) with the Tier 0 matrix as the last resort (SRS 4.3 Availability).
///
/// Run lifecycle (SRS 2.9): winning a match = level complete (/level-complete, the boss keeps
/// its in-run memory, Tier 2 retrains); losing = new run (/new-run, in-run memory wiped).
/// Added at runtime by GameManager.
/// </summary>
public class AdaptivePredictor : MonoBehaviour
{
    public static AdaptivePredictor Instance { get; private set; }

    public enum OfflineMode { LocalTally, Tier0Only }

    [Header("Backend")]
    public bool useBackend = true;
    public string serverUrl = "http://127.0.0.1:8000";
    public float requestTimeout = 2f;
    public float reconnectInterval = 8f;
    [Tooltip("What predicts when the backend is offline. Tier0Only = strict SRS fallback; LocalTally = same Tier 1 rules run inside Unity.")]
    public OfflineMode offlineMode = OfflineMode.LocalTally;

    [Header("Use by the boss")]
    [Tooltip("A prediction older than this is ignored by the boss.")]
    public float maxPredictionAge = 2.5f;

    // ---- public state (diagnostic overlay, logger)
    public bool Online { get; private set; }
    public bool LoggedIn => !string.IsNullOrEmpty(SessionId);
    public string Username { get; private set; } = "Player";
    public int PlayerId { get; private set; }
    public string SessionId { get; private set; }
    public bool ModelReady { get; private set; }
    public int Run { get; private set; } = 1;
    public int LevelsCleared { get; private set; }
    public int ActionsThisRun { get; private set; }
    public string LastAction { get; private set; }
    public float LastLatencyMs { get; private set; } = -1f;
    public string Status { get; private set; } = "Connecting...";
    public PredictionResult Current { get; private set; }
    public LocalTally Local { get; } = new LocalTally();

    // Online accuracy of the predictions the boss actually saw (scored on the next action).
    public int Scored { get; private set; }
    public int Correct { get; private set; }
    public int TrustedScored { get; private set; }
    public int TrustedCorrect { get; private set; }
    public readonly Dictionary<string, int> SourceCounts = new Dictionary<string, int>();

    public event Action<PredictionResult> OnPrediction;
    public event Action<string> OnActionRecorded;

    const string NamePref = "AE_Username";
    readonly Queue<(string action, float distance, int seq)> outbox = new Queue<(string, float, int)>();
    bool pumping;
    bool runNeedsReset;
    bool loggedOffline;
    float nextReconnect;

    // ------------------------------------------------------------------ lifecycle

    void Awake()
    {
        Instance = this;
        Username = PlayerPrefs.GetString(NamePref, "Player");
    }

    void Start()
    {
        if (useBackend) StartCoroutine(ConnectAndLogin());
        else Status = "Backend disabled (local AI)";
    }

    void Update()
    {
        if (useBackend && !Online && Time.unscaledTime >= nextReconnect)
            StartCoroutine(ConnectAndLogin());
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------------ public API

    /// <summary>Change the player name (login screen). Logs in again if online.</summary>
    public void SetUsername(string name)
    {
        name = string.IsNullOrWhiteSpace(name) ? "Player" : name.Trim();
        if (name.Length > 24) name = name.Substring(0, 24);          // same limit as the menu field / backend
        if (name == Username && LoggedIn) return;
        Username = name;
        PlayerPrefs.SetString(NamePref, name);
        SessionId = null;
        ResetRunLocal();
        Run = 1;
        if (useBackend && Online) StartCoroutine(Login());
    }

    /// <summary>Record one player action (8-token vocabulary). Called by PlayerTelemetry.</summary>
    public void Record(string action, float distance)
    {
        if (!ActionVocab.IsValid(action)) return;

        // Score the prediction that was current BEFORE this action happened.
        if (Current != null && Current.forAction == ActionsThisRun)
        {
            Scored++;
            bool hit = Current.predicted_action == action;
            if (hit) Correct++;
            if (Current.trusted) { TrustedScored++; if (hit) TrustedCorrect++; }
        }

        ActionsThisRun++;
        LastAction = action;
        Local.Observe(action);
        OnActionRecorded?.Invoke(action);

        if (useBackend && Online && LoggedIn)
        {
            outbox.Enqueue((action, distance, ActionsThisRun));
            if (outbox.Count > 30) outbox.Dequeue();          // never build an unbounded backlog
            if (!pumping) StartCoroutine(Pump());
        }
        else
        {
            Publish(LocalPredict());
        }
    }

    /// <summary>The prediction the boss should act on, or null if there is none / it is stale / untrusted.</summary>
    public PredictionResult TrustedPrediction()
    {
        PredictionResult p = Current;
        if (p == null || !p.trusted) return null;
        if (p.forAction != ActionsThisRun) return null;               // a newer action is still in flight
        if (Time.time - p.receivedAt > maxPredictionAge) return null;
        return p;
    }

    /// <summary>Called by GameManager when a match starts.</summary>
    public void BeginMatch()
    {
        // A previous match that was abandoned (restart / main menu) counts as a failed run.
        if (runNeedsReset && ActionsThisRun > 0) NewRun();
        runNeedsReset = true;
    }

    /// <summary>Called by GameManager at match end. level = arena number (1-4).</summary>
    public void EndMatch(bool playerWon, int level)
    {
        runNeedsReset = false;
        if (playerWon)
        {
            LevelsCleared++;
            if (useBackend && Online && LoggedIn) StartCoroutine(LevelComplete(level));
        }
        else
        {
            NewRun();                                                  // defeat: wipe in-run memory
        }
    }

    public void NewRun()
    {
        Run++;
        ResetRunLocal();
        if (useBackend && Online && LoggedIn) StartCoroutine(PostNewRun());
    }

    void ResetRunLocal()
    {
        Local.Reset();
        outbox.Clear();
        ActionsThisRun = 0;
        LevelsCleared = 0;
        LastAction = null;
        Current = null;
        Scored = Correct = TrustedScored = TrustedCorrect = 0;
    }

    // ------------------------------------------------------------------ local prediction

    PredictionResult LocalPredict()
    {
        var p = new PredictionResult { actions_logged = ActionsThisRun, offline = true };
        if (offlineMode == OfflineMode.LocalTally &&
            Local.TryPredict(out string a, out string ctx, out int support, out float conf))
        {
            p.predicted_action = a; p.source = "local_tally"; p.tier = 1; p.engine = ctx;
            p.confidence = conf; p.support = support; p.trusted = true;
        }
        else
        {
            p.predicted_action = Tier0Baseline.Predict(Local.Last, out float prob);
            p.source = "tier0"; p.tier = 0; p.engine = "matrix"; p.confidence = prob; p.trusted = false;
        }
        p.forAction = ActionsThisRun;
        return p;
    }

    void Publish(PredictionResult p)
    {
        p.receivedAt = Time.time;
        Current = p;
        SourceCounts.TryGetValue(p.source ?? "?", out int c);
        SourceCounts[p.source ?? "?"] = c + 1;
        OnPrediction?.Invoke(p);
    }

    // ------------------------------------------------------------------ networking

    IEnumerator ConnectAndLogin()
    {
        nextReconnect = Time.unscaledTime + reconnectInterval;
        Status = "Connecting to " + serverUrl + " ...";
        using (UnityWebRequest req = UnityWebRequest.Get(serverUrl + "/health"))
        {
            req.timeout = Mathf.CeilToInt(requestTimeout);
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                GoOffline(req.error);
                yield break;
            }
        }
        Online = true;
        yield return Login();
    }

    IEnumerator Login()
    {
        string body = JsonUtility.ToJson(new LoginRequest { username = Username });
        yield return Post("/login", body, (ok, json, ms) =>
        {
            if (!ok) return;
            var r = JsonUtility.FromJson<LoginResponse>(json);
            SessionId = r.session_id;
            PlayerId = r.player_id;
            ModelReady = r.model_ready;
            Status = $"Online - {Username} (history: {r.history_actions} actions{(r.model_ready ? ", Tier 2 model ready" : "")})";
            Debug.Log("[AI] " + Status);
        });
    }

    IEnumerator Pump()
    {
        pumping = true;
        while (outbox.Count > 0 && Online && LoggedIn)
        {
            var (action, distance, seq) = outbox.Dequeue();
            string body = JsonUtility.ToJson(new ActionRequest { session_id = SessionId, action = action, distance = distance });
            int runAtSend = Run;
            yield return Post("/action", body, (ok, json, ms) =>
            {
                if (!ok || runAtSend != Run) return;
                var p = JsonUtility.FromJson<PredictionResult>(json);
                p.latencyMs = ms;
                p.forAction = seq;
                LastLatencyMs = ms;
                Publish(p);
            });
        }
        pumping = false;
        // Went offline mid-game: give the boss a local prediction for the latest action.
        if (!Online && ActionsThisRun > 0) Publish(LocalPredict());
    }

    IEnumerator LevelComplete(int level)
    {
        string body = JsonUtility.ToJson(new LevelRequest { session_id = SessionId, level = level });
        yield return Post("/level-complete", body, (ok, json, ms) =>
        {
            if (!ok) return;
            var r = JsonUtility.FromJson<LevelResponse>(json);
            ModelReady = r.model_ready;
            Debug.Log($"[AI] Level {r.level_completed} complete - Tier 2 model ready: {r.model_ready}");
        });
    }

    IEnumerator PostNewRun()
    {
        string body = JsonUtility.ToJson(new RunRequest { session_id = SessionId });
        yield return Post("/new-run", body, (ok, json, ms) =>
        {
            if (!ok) return;
            var r = JsonUtility.FromJson<NewRunResponse>(json);
            ModelReady = r.model_ready;
            Debug.Log($"[AI] New run (server run {r.run}): in-run memory cleared");
        });
    }

    IEnumerator Post(string path, string json, Action<bool, string, float> done)
    {
        var sw = Stopwatch.StartNew();
        using (var req = new UnityWebRequest(serverUrl + path, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = Mathf.CeilToInt(requestTimeout);
            yield return req.SendWebRequest();
            float ms = (float)sw.Elapsed.TotalMilliseconds;

            if (req.result == UnityWebRequest.Result.Success)
            {
                done(true, req.downloadHandler.text, ms);
            }
            else if (req.responseCode == 404 && path != "/login")
            {
                // Server restarted and forgot the session: log in again, keep playing.
                SessionId = null;
                done(false, null, ms);
                StartCoroutine(Login());
            }
            else if (req.responseCode >= 400 && req.responseCode < 500)
            {
                Debug.LogWarning($"[AI] {path} rejected ({req.responseCode}): {req.downloadHandler.text}");
                done(false, null, ms);
            }
            else
            {
                GoOffline(req.error);
                done(false, null, ms);
            }
        }
    }

    void GoOffline(string error)
    {
        bool wasOnline = Online;
        Online = false;
        SessionId = null;
        outbox.Clear();
        nextReconnect = Time.unscaledTime + reconnectInterval;
        Status = "Offline - local AI (" + (offlineMode == OfflineMode.LocalTally ? "Tier 1 tally" : "Tier 0") + ")";
        if (wasOnline || !loggedOffline)
            Debug.Log($"[AI] Backend unavailable ({error}). Using local AI; retrying every {reconnectInterval:0}s. " +
                      "Start it with Backend/start_backend.bat");
        loggedOffline = true;
        if (error != null && error.ToLowerInvariant().Contains("insecure"))
            Debug.LogWarning("[AI] HTTP is blocked: Project Settings > Player > Other > Allow downloads over HTTP = Always allowed.");
    }

    // ------------------------------------------------------------------ JSON DTOs

    [Serializable] class LoginRequest { public string username; }
    [Serializable] class LoginResponse { public int player_id; public string session_id; public bool model_ready; public int history_actions; }
    [Serializable] class ActionRequest { public string session_id; public string action; public float distance; }
    [Serializable] class LevelRequest { public string session_id; public int level; }
    [Serializable] class LevelResponse { public int level_completed; public bool model_ready; }
    [Serializable] class RunRequest { public string session_id; }
    [Serializable] class NewRunResponse { public int run; public bool tally_reset; public bool model_ready; }
}

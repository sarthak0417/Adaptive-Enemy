using System.Collections;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Music, ambience and character voices. Added at runtime by GameManager
/// (combat hits/swings/blocks stay in Sfx.cs).
///
/// Music follows the game state:
///   Main menu / setup  -> menu theme
///   Countdown / fight  -> battle theme (ducked while paused and between rounds)
///   Match over         -> victory or defeat sting, then the menu theme
///
/// All audio is generated in code. To use your own files instead, put them in
/// Assets/Resources/Audio/ with these names (any format Unity imports):
///   Music_Menu, Music_Combat, Music_Victory, Music_Defeat, Ambience
///
/// Keys: M = music on/off.
/// </summary>
public class GameAudio : MonoBehaviour
{
    public static GameAudio Instance { get; private set; }

    [Header("Volumes")]
    [Range(0f, 1f)] public float musicVolume = 0.32f;
    [Range(0f, 1f)] public float ambienceVolume = 0.30f;
    [Range(0f, 1f)] public float stingVolume = 0.55f;
    [Range(0f, 1f)] public float voiceVolume = 0.55f;
    [Tooltip("Music level while paused / between rounds (fraction of normal).")]
    [Range(0f, 1f)] public float duckedLevel = 0.35f;
    public float fadeSpeed = 0.6f;
    public KeyCode muteMusicKey = KeyCode.M;

    enum Track { None, Menu, Combat, Ending }

    GameManager gm;
    AudioSource musicA, musicB, sting, ambience, voice;
    bool aIsActive = true;
    Track track = Track.None;
    bool musicMuted;
    float menuResumeTime = -1f;

    AudioClip menuClip, combatClip, victoryClip, defeatClip, ambienceClip;
    AudioClip playerGrunt, playerGruntHeavy, enemyGrunt, enemyGruntHeavy, playerDeath, enemyDeath, bodyFall;
    float lastPlayerVoice, lastEnemyVoice;

    const string MutePref = "AE_MusicMuted";

    // ------------------------------------------------------------------ setup

    public void Init(GameManager manager)
    {
        Instance = this;
        gm = manager;
        musicMuted = PlayerPrefs.GetInt(MutePref, 0) == 1;

        musicA = NewSource("Music A", true);
        musicB = NewSource("Music B", true);
        sting = NewSource("Music Sting", false);
        ambience = NewSource("Ambience", true);
        voice = NewSource("Voices", false);

        // Small voice clips are cheap: build them now so they work immediately.
        playerGrunt      = Clip("player_grunt", MusicSynth.Grunt(210, 150, 0.28, 1, 0.0));
        playerGruntHeavy = Clip("player_grunt_heavy", MusicSynth.Grunt(240, 140, 0.42, 2, 0.15));
        playerDeath      = Clip("player_death", MusicSynth.Grunt(230, 95, 1.0, 3, 0.2));
        enemyGrunt       = Clip("enemy_grunt", MusicSynth.Grunt(120, 85, 0.32, 4, 0.6, 0.85));
        enemyGruntHeavy  = Clip("enemy_grunt_heavy", MusicSynth.Grunt(135, 80, 0.5, 5, 0.8, 0.85));
        enemyDeath       = Clip("enemy_death", MusicSynth.Grunt(140, 55, 1.3, 6, 0.9, 0.8));
        bodyFall         = Clip("body_fall", MusicSynth.BodyFall());

        HookCharacters();
        StartCoroutine(LoadMusic());
    }

    AudioSource NewSource(string name, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = loop;
        s.spatialBlend = 0f;
        s.volume = 0f;
        s.ignoreListenerPause = true;
        return s;
    }

    static AudioClip Clip(string name, float[] data)
    {
        var c = AudioClip.Create(name, data.Length, 1, MusicSynth.Rate, false);
        c.SetData(data, 0);
        return c;
    }

    IEnumerator LoadMusic()
    {
        // 1) Files the user dropped into Resources/Audio win.
        menuClip     = Resources.Load<AudioClip>("Audio/Music_Menu");
        combatClip   = Resources.Load<AudioClip>("Audio/Music_Combat");
        victoryClip  = Resources.Load<AudioClip>("Audio/Music_Victory");
        defeatClip   = Resources.Load<AudioClip>("Audio/Music_Defeat");
        ambienceClip = Resources.Load<AudioClip>("Audio/Ambience");

        // 2) Generate the rest on a background thread (no frame hitch).
        float[] menu = null, amb = null, combat = null, win = null, lose = null;

        yield return RunOffThread(() =>
        {
            if (menuClip == null) menu = MusicSynth.Menu();
            if (ambienceClip == null) amb = MusicSynth.Ambience();
        });
        if (menu != null) menuClip = Clip("music_menu", menu);
        if (amb != null) ambienceClip = Clip("ambience", amb);

        if (ambienceClip != null)
        {
            ambience.clip = ambienceClip;
            ambience.Play();
        }

        yield return RunOffThread(() =>
        {
            if (combatClip == null) combat = MusicSynth.Combat();
            if (victoryClip == null) win = MusicSynth.Victory();
            if (defeatClip == null) lose = MusicSynth.Defeat();
        });
        if (combat != null) combatClip = Clip("music_combat", combat);
        if (win != null) victoryClip = Clip("music_victory", win);
        if (lose != null) defeatClip = Clip("music_defeat", lose);
    }

    static IEnumerator RunOffThread(System.Action work)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        work();
        yield break;
#else
        Task task = Task.Run(work);
        while (!task.IsCompleted) yield return null;
        if (task.IsFaulted) Debug.LogWarning("[GameAudio] Music generation failed: " + task.Exception);
#endif
    }

    // ------------------------------------------------------------------ music state

    void Update()
    {
        if (gm == null) return;

        if (Input.GetKeyDown(muteMusicKey) && !GameUI.TypingInField)
        {
            musicMuted = !musicMuted;
            PlayerPrefs.SetInt(MutePref, musicMuted ? 1 : 0);
        }

        GameManager.State s = gm.CurrentState;
        Track wanted = s == GameManager.State.MainMenu ? Track.Menu
                     : s == GameManager.State.MatchOver ? Track.Ending
                     : Track.Combat;

        if (wanted != track)
        {
            if (wanted == Track.Ending) PlayEnding(gm.PlayerScore > gm.EnemyScore);
            else SwitchTo(wanted == Track.Menu ? menuClip : combatClip, wanted);
        }

        // Clips may finish generating after the state was entered.
        AudioSource active = aIsActive ? musicA : musicB;
        if (track == Track.Menu && active.clip == null && menuClip != null) SwitchTo(menuClip, Track.Menu, true);
        if (track == Track.Combat && active.clip == null && combatClip != null) SwitchTo(combatClip, Track.Combat, true);

        // After the match-end sting, drift back into the menu theme (quietly, under the results screen).
        if (track == Track.Ending && menuResumeTime > 0f && Time.unscaledTime >= menuResumeTime)
        {
            menuResumeTime = -1f;
            // The "active" source was emptied in PlayEnding; start the menu theme on it.
            if (menuClip != null) StartOn(aIsActive ? musicA : musicB, menuClip);
        }

        float level = musicMuted ? 0f : musicVolume;
        if (gm.IsPaused || s == GameManager.State.RoundOver) level *= duckedLevel;
        if (track == Track.Ending) level *= 0.6f;

        float step = fadeSpeed * Time.unscaledDeltaTime;
        AudioSource on = aIsActive ? musicA : musicB, off = aIsActive ? musicB : musicA;
        on.volume = Mathf.MoveTowards(on.volume, level, step);
        off.volume = Mathf.MoveTowards(off.volume, 0f, step * 1.5f);
        if (off.volume <= 0f && off.isPlaying) off.Stop();

        sting.volume = musicMuted ? 0f : stingVolume;
        float ambTarget = ambienceVolume * (s == GameManager.State.MainMenu ? 0.6f : 1f);
        ambience.volume = Mathf.MoveTowards(ambience.volume, ambTarget, step * 0.5f);
    }

    void SwitchTo(AudioClip clip, Track newTrack, bool force = false)
    {
        track = newTrack;
        menuResumeTime = -1f;
        if (clip == null) return;                 // still generating; Update retries

        AudioSource active = aIsActive ? musicA : musicB;
        if (!force && active.clip == clip && active.isPlaying) return;

        AudioSource next = aIsActive ? musicB : musicA;
        StartOn(next, clip);
        aIsActive = !aIsActive;
    }

    static void StartOn(AudioSource src, AudioClip clip)
    {
        src.clip = clip;
        src.volume = 0f;
        src.Play();
    }

    void PlayEnding(bool playerWon)
    {
        track = Track.Ending;
        // Fade the battle music out by "switching" to an empty source.
        aIsActive = !aIsActive;
        AudioSource silent = aIsActive ? musicA : musicB;
        silent.Stop();
        silent.clip = null;

        AudioClip clip = playerWon ? victoryClip : defeatClip;
        if (clip != null) sting.PlayOneShot(clip);
        menuResumeTime = Time.unscaledTime + (clip != null ? clip.length : 0f) + 1.5f;
    }

    // ------------------------------------------------------------------ voices

    void HookCharacters()
    {
        if (gm.playerHealth != null)
            gm.playerHealth.OnDamaged += (dmg, blocked, heavy) => OnHurt(gm.playerHealth, true, blocked, heavy);
        if (gm.enemyHealth != null)
            gm.enemyHealth.OnDamaged += (dmg, blocked, heavy) => OnHurt(gm.enemyHealth, false, blocked, heavy);
    }

    void OnHurt(Health h, bool isPlayer, bool blocked, bool heavy)
    {
        if (h.IsDead)
        {
            voice.PlayOneShot(isPlayer ? playerDeath : enemyDeath, voiceVolume);
            StartCoroutine(Delayed(0.55f, () => voice.PlayOneShot(bodyFall, 0.9f)));
            return;
        }
        if (blocked) return;                                   // the clang says enough

        float last = isPlayer ? lastPlayerVoice : lastEnemyVoice;
        if (Time.time - last < 0.3f) return;
        if (isPlayer) lastPlayerVoice = Time.time; else lastEnemyVoice = Time.time;

        AudioClip c = isPlayer ? (heavy ? playerGruntHeavy : playerGrunt)
                               : (heavy ? enemyGruntHeavy : enemyGrunt);
        voice.pitch = Random.Range(0.94f, 1.06f);
        voice.PlayOneShot(c, voiceVolume * (heavy ? 1f : 0.8f));
    }

    static IEnumerator Delayed(float seconds, System.Action action)
    {
        yield return new WaitForSeconds(seconds);
        action();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}

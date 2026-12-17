#if UNITY_EDITOR
using UnityEditor;

/// <summary>
/// The game talks to the local AI backend over plain HTTP (http://127.0.0.1:8000, SRS 3.4).
/// Unity blocks non-HTTPS requests by default, so allow them once for this project.
/// </summary>
[InitializeOnLoad]
static class AllowLocalHttp
{
    static AllowLocalHttp()
    {
        if (PlayerSettings.insecureHttpOption != InsecureHttpOption.AlwaysAllowed)
        {
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            UnityEngine.Debug.Log("[AI] Allowed HTTP requests (local backend on 127.0.0.1).");
        }
    }
}
#endif

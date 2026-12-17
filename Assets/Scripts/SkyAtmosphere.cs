using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Gives the arena a proper sky: a dusk skybox (NexusArena/Sky shader: gradient, sun,
/// stars, clouds), matching gradient ambient light and distance fog that hides the map edge.
/// Added at runtime by GameManager - the scene file and its lighting settings are not changed,
/// so turning it off (GameManager > Apply Sky Atmosphere) restores the old look.
/// </summary>
public class SkyAtmosphere : MonoBehaviour
{
    [Header("Sky colours")]
    public Color zenith = new Color(0.035f, 0.05f, 0.14f);
    public Color upperSky = new Color(0.20f, 0.17f, 0.40f);
    public Color horizon = new Color(1.0f, 0.50f, 0.26f);
    public Color belowHorizon = new Color(0.07f, 0.05f, 0.07f);
    public Color sunColor = new Color(1.0f, 0.72f, 0.42f);
    [Range(0f, 1f)] public float cloudCover = 0.45f;
    [Range(0f, 4f)] public float exposure = 1f;

    [Header("Ambient light (keeps the fighters readable)")]
    public Color ambientSky = new Color(0.40f, 0.42f, 0.58f);
    public Color ambientEquator = new Color(0.44f, 0.34f, 0.32f);
    public Color ambientGround = new Color(0.15f, 0.12f, 0.11f);

    [Header("Fog")]
    public bool fog = true;
    [Tooltip("Exponential squared density. 0.012 = clear inside the arena, map edge fades out.")]
    public float fogDensity = 0.012f;

    [Header("Sun light")]
    [Tooltip("Warm the directional light slightly so it matches the dusk sky.")]
    public bool warmSunLight = true;
    public Color sunLightTint = new Color(1f, 0.90f, 0.80f);

    Material skyMaterial;
    Light sun;

    void Start()
    {
        Apply();
    }

    void OnDestroy()
    {
        if (skyMaterial != null) Destroy(skyMaterial);
    }

    public void Apply()
    {
        sun = FindSun();

        Shader shader = Shader.Find("NexusArena/Sky");
        if (shader != null)
        {
            skyMaterial = new Material(shader) { name = "Nexus Sky (runtime)" };
            skyMaterial.SetColor("_ZenithColor", zenith);
            skyMaterial.SetColor("_SkyColor", upperSky);
            skyMaterial.SetColor("_HorizonColor", horizon);
            skyMaterial.SetColor("_GroundColor", belowHorizon);
            skyMaterial.SetColor("_SunColor", sunColor);
            skyMaterial.SetFloat("_CloudCover", cloudCover);
            skyMaterial.SetFloat("_Exposure", exposure);
            if (sun != null) skyMaterial.SetVector("_SunDir", -sun.transform.forward);
        }
        else
        {
            // Fallback: Unity's procedural sky tuned to the same mood.
            Shader proc = Shader.Find("Skybox/Procedural");
            if (proc == null) { Debug.LogWarning("[SkyAtmosphere] No sky shader found."); return; }
            skyMaterial = new Material(proc) { name = "Nexus Procedural Sky (runtime)" };
            skyMaterial.SetFloat("_SunSize", 0.03f);
            skyMaterial.SetFloat("_AtmosphereThickness", 1.6f);
            skyMaterial.SetColor("_SkyTint", new Color(0.45f, 0.40f, 0.62f));
            skyMaterial.SetColor("_GroundColor", belowHorizon);
            skyMaterial.SetFloat("_Exposure", 0.9f);
            Debug.LogWarning("[SkyAtmosphere] NexusArena/Sky shader not found, using Skybox/Procedural.");
        }

        RenderSettings.skybox = skyMaterial;
        if (sun != null) RenderSettings.sun = sun;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ambientSky;
        RenderSettings.ambientEquatorColor = ambientEquator;
        RenderSettings.ambientGroundColor = ambientGround;

        RenderSettings.fog = fog;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = fogDensity;
        // Fog colour = the sky just above the horizon, darkened, so distant geometry melts into the sky.
        RenderSettings.fogColor = Color.Lerp(horizon, upperSky, 0.55f) * 0.5f;

        if (warmSunLight && sun != null) sun.color = sun.color * sunLightTint;

        foreach (Camera cam in Camera.allCameras)
            if (cam.cameraType == CameraType.Game) cam.clearFlags = CameraClearFlags.Skybox;

        DynamicGI.UpdateEnvironment();
    }

    void Update()
    {
        // Keep the sun disk where the light is, if something rotates the light.
        if (sun != null && skyMaterial != null && skyMaterial.HasProperty("_SunDir"))
            skyMaterial.SetVector("_SunDir", -sun.transform.forward);
    }

    static Light FindSun()
    {
        if (RenderSettings.sun != null) return RenderSettings.sun;

        GameObject named = GameObject.Find("Directional Light");
        if (named != null && named.TryGetComponent(out Light l) && l.type == LightType.Directional) return l;

        Light any = Object.FindAnyObjectByType<Light>();
        return any != null && any.type == LightType.Directional ? any : null;
    }
}

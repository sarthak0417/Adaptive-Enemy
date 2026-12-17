using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click arena import. Put the exported arena (Nexus_Arena.fbx) in Assets/Arena,
/// then use the menu: Adaptive Enemy > Set Up Arena.
///  1. Model import: generates colliders, extracts embedded textures, marks normal maps.
///  2. Places the arena in SampleScene, centred on its CenterPlatform, floor at y = 0.
///  3. Removes cameras/lights that came from Blender, hides the old grey floor.
///  4. Finds free spawn spots for the enemy (centre) and player (outside the enemy's area)
///     and writes them to the GameManager.
/// </summary>
[InitializeOnLoad]
public static class ArenaSetup
{
    // Runs the setup automatically the first time the project opens with an
    // arena model in Assets/Arena that isn't in the scene yet.
    static ArenaSetup()
    {
        EditorApplication.delayCall += AutoRun;
    }

    static void AutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += AutoRun;
            return;
        }
        // Every step below is idempotent (only acts when something is missing),
        // so it is safe to check after each script reload.

        string model = FindModel();
        if (model == null || AssetDatabase.LoadAssetAtPath<GameObject>(model) == null) return;
        if (!File.Exists(ScenePath)) return;
        if (File.ReadAllText(ScenePath).Contains("m_Name: " + InstanceName))
        {
            // Arena already placed: only add the material fixes if they haven't been made yet.
            if (!AssetDatabase.IsValidFolder(Folder + "/Materials"))
            {
                Debug.Log("[Adaptive Enemy] Adding stand-in / glowing materials to the arena.");
                FixMaterials(model);
                AssetDatabase.SaveAssets();
            }
            if (EditorSceneManager.GetActiveScene().path == ScenePath)
            {
                GameObject placed = GameObject.Find(InstanceName);
                if (placed != null && ApplyScale(placed))
                {
                    EditorSceneManager.MarkSceneDirty(placed.scene);
                    EditorSceneManager.SaveScene(placed.scene);
                    Debug.Log("[Adaptive Enemy] Arena map scaled to x" + MapScale + " so each arena is bigger.");
                }
            }
            return;
        }

        Debug.Log("[Adaptive Enemy] New arena found - setting it up automatically.");
        Run();
    }

    const string Folder = "Assets/Arena";
    const string ScenePath = "Assets/Scenes/SampleScene.unity";
    const string InstanceName = "Arena (Imported)";
    /// <summary>The Blender map is scaled up so each of the 4 arenas is big enough to fight in.
    /// Keep GameManager.mapScale equal to this.</summary>
    public const float MapScale = 2.6f;

    [MenuItem("Adaptive Enemy/Set Up Arena")]
    public static void Run()
    {
        string modelPath = FindModel();
        if (modelPath == null)
        {
            EditorUtility.DisplayDialog("Adaptive Enemy",
                "No arena model found.\n\nExport the arena from Blender as FBX and put it in the Assets/Arena folder, then run this again.", "OK");
            return;
        }

        try
        {
            EditorUtility.DisplayProgressBar("Arena", "Configuring model import...", 0.2f);
            ConfigureModel(modelPath);
            EditorUtility.DisplayProgressBar("Arena", "Fixing materials...", 0.4f);
            FixMaterials(modelPath);
            AssetDatabase.SaveAssets();

            EditorUtility.DisplayProgressBar("Arena", "Placing arena in the scene...", 0.6f);
            if (!OpenScene()) return;
            PlaceArena(modelPath);
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
    }

    static string FindModel()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) return null;
        string[] paths = AssetDatabase.FindAssets("t:Model", new[] { Folder })
            .Select(AssetDatabase.GUIDToAssetPath).ToArray();
        return paths.FirstOrDefault(p => p.ToLowerInvariant().Contains("arena")) ?? paths.FirstOrDefault();
    }

    // ---------------------------------------------------------------- import

    static void ConfigureModel(string path)
    {
        var imp = AssetImporter.GetAtPath(path) as ModelImporter;
        if (imp == null) return;

        bool changed = false;
        if (!imp.addCollider) { imp.addCollider = true; changed = true; }          // MeshColliders on every mesh
        if (imp.importCameras) { imp.importCameras = false; changed = true; }
        if (imp.importLights) { imp.importLights = false; changed = true; }
        if (imp.animationType != ModelImporterAnimationType.None) { imp.animationType = ModelImporterAnimationType.None; changed = true; }
        if (changed) imp.SaveAndReimport();

        // Extract embedded textures (otherwise the arena renders white/grey).
        string texFolder = Folder + "/Textures";
        bool hasTextures = AssetDatabase.IsValidFolder(texFolder) &&
                           AssetDatabase.FindAssets("t:Texture2D", new[] { texFolder }).Length > 0;
        if (!hasTextures)
        {
            if (!AssetDatabase.IsValidFolder(texFolder)) AssetDatabase.CreateFolder(Folder, "Textures");
            if (imp.ExtractTextures(texFolder))
            {
                AssetDatabase.Refresh();
                MarkNormalMaps(texFolder);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
        }
        else
        {
            // Textures were supplied next to the model: make sure materials pick them up.
            MarkNormalMaps(texFolder);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }

    // ------------------------------------------------------------ materials

    // Stand-in texture sets (from Assets/Arena/Textures) for surfaces whose own textures
    // were not available, matched by material name.
    static readonly (string[] keys, string baseMap, string normalMap, Color tint)[] Fallbacks =
    {
        (new[] { "crag", "rough rock", "altar", "arches", "entrance", "platform", "statue floor", "mudy", "black sand", "sidepath", "lambert" },
            "Rock033_4K-JPG_Color", "Rock033_4K-JPG_NormalGL", Color.white),
        (new[] { "barrel", "crate", "weaponrack", "wood", "tree" }, "WOOD_BaseColor", "WOOD_Normal", Color.white),
        (new[] { "shield", "sword", "spear", "crossbow", "metal", "sci-fi" }, "METAL_BaseColor", "METAL_Normal", Color.white),
        (new[] { "grass" }, "AutumnGrass_diff", "AutumnGrass_norm", Color.white),
        (new[] { "floor tile" }, "floor tile cracked_BaseColor", "floor tile cracked_Normal", Color.white),
        (new[] { "ceramic" }, "oldtiles_basecolor", "oldtiles_normal", Color.white),
        (new[] { "asphalt" }, "Wet Cracked Asphalt_BaseColor", "Wet Cracked Asphalt_Normal", Color.white),
    };

    /// <summary>
    /// Blender node-only materials (lava, crystal, glow) and surfaces whose textures were
    /// missing get Unity URP materials instead, remapped on the model importer.
    /// </summary>
    static void FixMaterials(string modelPath)
    {
        var imp = AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if (imp == null) return;

        string matFolder = Folder + "/Materials";
        if (!AssetDatabase.IsValidFolder(matFolder)) AssetDatabase.CreateFolder(Folder, "Materials");

        bool changed = false;
        foreach (Material src in AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>())
        {
            string n = src.name.ToLowerInvariant();
            Material replacement = null;

            if (n.Contains("lava"))
                replacement = Emissive(matFolder, src.name, new Color(0.25f, 0.05f, 0.02f), new Color(4f, 1.1f, 0.2f));
            else if (n.Contains("crystal"))
                replacement = Emissive(matFolder, src.name, new Color(0.1f, 0.4f, 0.5f), new Color(0.4f, 2.4f, 3f));
            else if (n.Contains("emmision") || n.Contains("emission"))
                replacement = Emissive(matFolder, src.name, new Color(0.3f, 0.2f, 0.05f), new Color(3f, 1.8f, 0.5f));
            else if (!HasTexture(src))
            {
                foreach (var fb in Fallbacks)
                {
                    if (!fb.keys.Any(k => n.Contains(k))) continue;
                    replacement = Textured(matFolder, src.name, fb.baseMap, fb.normalMap, fb.tint);
                    break;
                }
            }

            if (replacement == null) continue;
            imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), src.name), replacement);
            changed = true;
        }

        if (changed) imp.SaveAndReimport();
    }

    static bool HasTexture(Material m)
    {
        if (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null) return true;
        if (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null) return true;
        return false;
    }

    static Material NewLit(string folder, string name)
    {
        string safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        string path = folder + "/" + safe + ".mat";
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(lit);
            AssetDatabase.CreateAsset(m, path);
        }
        else m.shader = lit;
        return m;
    }

    static Texture2D Tex(string fileNameNoExt)
    {
        foreach (string guid in AssetDatabase.FindAssets(fileNameNoExt + " t:Texture2D", new[] { Folder + "/Textures" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(p) == fileNameNoExt) return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }
        return null;
    }

    static Material Textured(string folder, string name, string baseMap, string normalMap, Color tint)
    {
        Material m = NewLit(folder, name);
        Texture2D b = Tex(baseMap), nrm = Tex(normalMap);
        if (b != null) { m.SetTexture("_BaseMap", b); m.SetTexture("_MainTex", b); }
        m.SetColor("_BaseColor", tint);
        if (nrm != null)
        {
            m.SetTexture("_BumpMap", nrm);
            m.EnableKeyword("_NORMALMAP");
        }
        m.SetFloat("_Smoothness", 0.2f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Emissive(string folder, string name, Color baseColor, Color emission)
    {
        Material m = NewLit(folder, name);
        m.SetColor("_BaseColor", baseColor);
        m.SetColor("_EmissionColor", emission);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetFloat("_Smoothness", 0.6f);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void MarkNormalMaps(string folder)
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            string n = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
            if (!(n.Contains("normal") || n.Contains("_nor") || n.EndsWith("_n") || n.Contains("norm"))) continue;
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti != null && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
        }
    }

    // ----------------------------------------------------------------- scene

    static bool OpenScene()
    {
        if (EditorSceneManager.GetActiveScene().path == ScenePath) return true;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
        EditorSceneManager.OpenScene(ScenePath);
        return true;
    }

    static void PlaceArena(string modelPath)
    {
        GameObject old = GameObject.Find(InstanceName);
        if (old != null) Object.DestroyImmediate(old);

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        GameObject arena = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        arena.name = InstanceName;
        Undo.RegisterCreatedObjectUndo(arena, "Set Up Arena");

        // Unpack so Blender cameras/lights can be removed.
        PrefabUtility.UnpackPrefabInstance(arena, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (Camera c in arena.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);
        foreach (Light l in arena.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);
        foreach (Transform t in arena.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.layer = 0;
            t.gameObject.isStatic = true;
        }

        // Hide the old grey floor first so it doesn't affect the measurements below.
        GameObject oldFloor = GameObject.Find("Arena Floor");
        if (oldFloor != null) { Undo.RecordObject(oldFloor, "Hide floor"); oldFloor.SetActive(false); }

        // Centre on the CenterPlatform (falls back to the middle of the arena's meshes).
        Vector3 centre = FindCentre(arena.transform);
        arena.transform.position -= new Vector3(centre.x, 0f, centre.z);
        Physics.SyncTransforms();
        ApplyScale(arena);

        // Put the fighting floor at y = 0 (measured where the player will stand).
        if (Physics.Raycast(new Vector3(0f, 500f, -9f), Vector3.down, out RaycastHit hit, 1000f, ~0, QueryTriggerInteraction.Ignore))
        {
            arena.transform.position -= new Vector3(0f, hit.point.y, 0f);
            Physics.SyncTransforms();
        }

        // Spawn points: enemy guards the centre, player starts outside its area.
        GameManager gm = Object.FindAnyObjectByType<GameManager>();
        if (gm != null)
        {
            Vector3 enemySpot = FindFreeSpot(new Vector3(0f, 0f, 2f), Vector3.forward);
            Vector3 playerSpot = FindFreeSpot(new Vector3(0f, 0f, -9f), Vector3.back);
            Undo.RecordObject(gm, "Arena spawns");
            gm.useSpawnPoints = true;
            gm.tintFloor = false;                        // the arena has its own materials
            gm.enemySpawn = enemySpot + Vector3.up;      // character pivots sit 1 m above the feet
            gm.playerSpawn = playerSpot + Vector3.up;
            EditorUtility.SetDirty(gm);
        }

        EditorSceneManager.MarkSceneDirty(arena.scene);
        EditorSceneManager.SaveScene(arena.scene);
        Selection.activeGameObject = arena;

        Debug.Log("[Adaptive Enemy] Arena placed. Player spawn " + (gm != null ? gm.playerSpawn.ToString() : "-") +
                  ", enemy spawn " + (gm != null ? gm.enemySpawn.ToString() : "-") + ". Press Play to test.");
    }

    [MenuItem("Adaptive Enemy/Apply Arena Scale")]
    static void ApplyScaleMenu()
    {
        if (!OpenScene()) return;
        GameObject placed = GameObject.Find(InstanceName);
        if (placed == null) { EditorUtility.DisplayDialog("Adaptive Enemy", "Set up the arena first.", "OK"); return; }
        if (ApplyScale(placed))
        {
            EditorSceneManager.MarkSceneDirty(placed.scene);
            EditorSceneManager.SaveScene(placed.scene);
        }
    }

    /// <summary>Scales the map about the world origin (its centre), so the floor stays at y = 0.</summary>
    static bool ApplyScale(GameObject arena)
    {
        float current = arena.transform.localScale.x;
        if (current <= 0f) return false;
        float f = MapScale / current;
        if (Mathf.Abs(f - 1f) < 0.01f) return false;

        Undo.RecordObject(arena.transform, "Scale arena");
        arena.transform.localScale *= f;
        arena.transform.position *= f;
        Physics.SyncTransforms();
        return true;
    }

    static Vector3 FindCentre(Transform root)
    {
        Transform anchor = root.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(t => t.name.StartsWith("CenterPlatform"));
        if (anchor != null)
        {
            Renderer r = anchor.GetComponent<Renderer>();
            return r != null ? r.bounds.center : anchor.position;
        }

        // Ignore huge ground planes when averaging.
        Renderer[] rs = root.GetComponentsInChildren<Renderer>(true).Where(r => r.bounds.size.magnitude < 40f).ToArray();
        if (rs.Length == 0) return root.position;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b.center;
    }

    /// <summary>Walks from start along dir until a 0.7 m wide, 1.8 m tall space is free on solid ground.</summary>
    static Vector3 FindFreeSpot(Vector3 start, Vector3 dir)
    {
        for (int i = 0; i < 16; i++)
        {
            Vector3 p = start + dir * (i * 0.75f);
            if (!Physics.Raycast(p + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 100f, ~0, QueryTriggerInteraction.Ignore))
                continue;
            Vector3 feet = hit.point;
            bool blocked = Physics.CheckCapsule(feet + Vector3.up * 0.9f, feet + Vector3.up * 1.7f, 0.35f, ~0, QueryTriggerInteraction.Ignore);
            if (!blocked) return feet;
        }
        return start;
    }
}

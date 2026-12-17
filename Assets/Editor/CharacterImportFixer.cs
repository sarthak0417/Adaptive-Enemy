using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Fixes the Mixamo character imports (runs once automatically, or via the menu
/// Adaptive Enemy > Fix Character Import):
///  1. Extracts the textures embedded in the character FBX files (the player
///     looked white because its textures were never extracted) and marks the
///     *_normal maps as Normal Maps.
///  2. Bakes root motion into the pose for every clip (Rotation, Y and XZ), so
///     characters no longer drift during attacks/dodges and snap back afterwards.
///     Movement is driven by script, so the animation must stay in place.
///  3. Sets looping: Idle and Walk loop; attacks, block and dodge play once.
/// </summary>
[InitializeOnLoad]
public static class CharacterImportFixer
{
    const string Marker = "AdaptiveEnemyImportFix_v1";
    static readonly string[] Folders = { "Assets/Animations/Player", "Assets/Animations/Enemy" };

    static CharacterImportFixer()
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
        if (NeedsFix()) Run();
    }

    static bool NeedsFix()
    {
        foreach (string folder in Folders)
        {
            if (!AssetDatabase.IsValidFolder(folder)) continue;
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                var imp = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as ModelImporter;
                if (imp != null && imp.userData != Marker) return true;
            }
        }
        return false;
    }

    [MenuItem("Adaptive Enemy/Fix Character Import (textures + animations)")]
    public static void Run()
    {
        try
        {
            AssetDatabase.StartAssetEditing();
            foreach (string folder in Folders)
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
                    FixClips(AssetDatabase.GUIDToAssetPath(guid));
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }

        // Textures: extract from the model actually shown in the scene (Idle.fbx).
        bool extracted = false;
        foreach (string folder in Folders)
        {
            string model = folder + "/Idle.fbx";
            if (File.Exists(model)) extracted |= ExtractTextures(model, folder + "/Textures");
        }

        if (extracted)
        {
            AssetDatabase.Refresh();
            MarkNormalMaps();
            foreach (string folder in Folders)
            {
                string model = folder + "/Idle.fbx";
                if (File.Exists(model)) AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceUpdate);
            }
        }

        AssetDatabase.Refresh();
        Debug.Log("[Adaptive Enemy] Character import fixed: textures extracted, root motion baked, loop flags set.");
    }

    static void FixClips(string path)
    {
        var imp = AssetImporter.GetAtPath(path) as ModelImporter;
        if (imp == null) return;

        string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        bool loop = file.Contains("idle") || file.Contains("walk") || file.Contains("run");
        // The dodge travels ~2.2 m. Baked into the pose, the body drifts away from the
        // character and snaps back afterwards. Not baked (and Apply Root Motion off), it
        // plays in place and PlayerController moves the character along the clip's curve.
        bool travelsInScript = file.Contains("dodge");

        ModelImporterClipAnimation[] clips =
            imp.clipAnimations != null && imp.clipAnimations.Length > 0 ? imp.clipAnimations : imp.defaultClipAnimations;

        foreach (ModelImporterClipAnimation c in clips)
        {
            c.loopTime = loop;
            c.loopPose = loop;
            c.lockRootRotation = true;         // Root Transform Rotation: Bake Into Pose
            c.lockRootHeightY = true;          // Root Transform Position (Y): Bake Into Pose
            c.lockRootPositionXZ = !travelsInScript; // Root Transform Position (XZ): Bake Into Pose
            c.keepOriginalOrientation = true;  // Based Upon: Original
            c.keepOriginalPositionY = true;
            c.keepOriginalPositionXZ = true;
        }

        imp.clipAnimations = clips;
        imp.userData = Marker;
        imp.SaveAndReimport();
    }

    static bool ExtractTextures(string modelPath, string destination)
    {
        var imp = AssetImporter.GetAtPath(modelPath) as ModelImporter;
        if (imp == null) return false;
        if (AssetDatabase.IsValidFolder(destination) &&
            AssetDatabase.FindAssets("t:Texture2D", new[] { destination }).Length > 0)
            return false; // already extracted

        if (!AssetDatabase.IsValidFolder(destination))
        {
            string parent = Path.GetDirectoryName(destination).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(destination));
        }
        bool ok = imp.ExtractTextures(destination);
        if (!ok) Debug.Log("[Adaptive Enemy] No embedded textures found in " + modelPath);
        return ok;
    }

    static void MarkNormalMaps()
    {
        foreach (string folder in Folders)
        {
            string tex = folder + "/Textures";
            if (!AssetDatabase.IsValidFolder(tex)) continue;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { tex }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!Path.GetFileNameWithoutExtension(p).ToLowerInvariant().Contains("normal")) continue;
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti != null && ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    ti.SaveAndReimport();
                }
            }
        }
    }
}

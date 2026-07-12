using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Light-touch phases 3-5 for FullOpt. Menu: Kim Dong/FullOpt/Phases345 LightTouch
/// </summary>
public static class FullOptPhases345
{
    [MenuItem("Kim Dong/FullOpt/Phases345 LightTouch")]
    public static void Run()
    {
        var sb = new StringBuilder();
        sb.AppendLine("FullOpt Phases 3-5 " + DateTime.Now.ToString("o"));

        // Phase 3 — textures: mipmaps + streaming for non-hero env textures
        int texTouched = 0, texSkip = 0;
        var texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Models", "Assets/Textures", "Assets/Materials" });
        foreach (var g in texGuids)
        {
            var path = AssetDatabase.GUIDToAssetPath(g);
            if (string.IsNullOrEmpty(path)) continue;
            // Never touch character / UI / hero houses
            if (path.IndexOf("/Characters/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("/UI/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Nung_Stilt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("KimDong", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                texSkip++;
                continue;
            }
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;
            bool dirty = false;
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
            if (!importer.streamingMipmaps) { importer.streamingMipmaps = true; dirty = true; }
            // Crunch only for large env albedo-like textures already marked readable=false
            if (importer.textureType == TextureImporterType.Default &&
                path.IndexOf("MapComplete", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var settings = importer.GetDefaultPlatformTextureSettings();
                if (!settings.crunchedCompression && settings.maxTextureSize >= 1024)
                {
                    settings.crunchedCompression = true;
                    settings.compressionQuality = 50;
                    importer.SetPlatformTextureSettings(settings);
                    dirty = true;
                }
            }
            if (dirty)
            {
                importer.SaveAndReimport();
                texTouched++;
                if (texTouched >= 40) break; // light touch cap
            }
        }
        sb.AppendLine($"Phase3 textures touched={texTouched} skippedHero={texSkip}");

        // Phase 4 — materials: enable GPU instancing on env mats used by Top meshes
        int matInst = 0;
        var matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/Models", "Assets/Materials" });
        foreach (var g in matGuids)
        {
            var path = AssetDatabase.GUIDToAssetPath(g);
            if (path.IndexOf("/Characters/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) continue;
            if (!mat.enableInstancing)
            {
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
                matInst++;
            }
        }
        sb.AppendLine($"Phase4 enableInstancing set on {matInst} materials");

        // Phase 5 — disable shadows on tiny decorative LOD children / small props
        int shadowOff = 0;
        var renderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude);
        foreach (var r in renderers)
        {
            if (r == null) continue;
            if (!r.gameObject.name.StartsWith("__FullOpt_LOD", StringComparison.Ordinal)) continue;
            // LOD2 children: turn off shadows
            if (r.gameObject.name.EndsWith("2", StringComparison.Ordinal))
            {
                if (r.shadowCastingMode != ShadowCastingMode.Off)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    shadowOff++;
                }
            }
        }
        sb.AppendLine($"Phase5 LOD2 shadow off count={shadowOff}");

        Directory.CreateDirectory("Assets/Editor/DeepAudit");
        File.WriteAllText("Assets/Editor/DeepAudit/FullOpt_Phase345.txt", sb.ToString());
        AssetDatabase.SaveAssets();
        Debug.Log("[FullOptPhases345] " + sb.ToString().Replace("\n", " | "));
    }
}

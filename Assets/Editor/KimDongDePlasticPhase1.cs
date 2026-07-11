using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Phase 1 — de-plastic environment materials only (no gameplay, no water, no shader swaps).
/// Batch: -executeMethod KimDongDePlasticPhase1.Run
/// Menu: Kim Đồng / De-plastic Phase 1 (materials)
/// </summary>
public static class KimDongDePlasticPhase1
{
    private const string LogPath = "Build/deplastic_phase1_log.txt";

    [MenuItem("Kim Đồng/De-plastic Phase 1 (materials)", priority = 6)]
    public static void RunFromMenu()
    {
        Run();
    }

    public static void Run()
    {
        var log = new StringBuilder();
        log.AppendLine("=== DE-PLASTIC PHASE 1 ===");
        log.AppendLine($"Time: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        log.AppendLine();

        int changed = 0;

        changed += ApplyGroup(Find("Assets/Materials", "Cay_Lit"), MatKind.Tree, log);
        changed += ApplyGroup(Find("Assets/Materials", "Cay_Silhouette"), MatKind.Tree, log);
        changed += ApplyGroup(Find("Assets/Materials", "Cay_Var"), MatKind.Tree, log);

        changed += ApplyGroup(Find("Assets/Materials", "Foliage_Grass"), MatKind.Grass, log);
        changed += ApplyGroup(Find("Assets/Materials", "Foliage_"), MatKind.Foliage, log);

        changed += ApplyGroup(Find("Assets/Materials", "RoadBush_Grass"), MatKind.Grass, log);
        changed += ApplyGroup(Find("Assets/Materials", "RoadBush_"), MatKind.Bush, log);

        changed += ApplyGroup(Find("Assets/Materials", "Understory_Grass"), MatKind.Grass, log);
        changed += ApplyGroup(Find("Assets/Materials", "Understory_Fern"), MatKind.Bush, log);
        changed += ApplyGroup(Find("Assets/Materials", "Understory_Flower"), MatKind.Bush, log);
        if (File.Exists("Assets/Materials/Understory_Grass.mat"))
        {
            changed += ApplyGroup(new[] { "Assets/Materials/Understory_Grass.mat" }, MatKind.Grass, log);
        }

        changed += ApplyGroup(Find("Assets/Materials", "Rock_Granite_"), MatKind.Rock, log);
        changed += ApplyTerrain("Assets/Materials/Terrain_Lit.mat", log);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        log.AppendLine();
        log.AppendLine($"TOTAL materials changed: {changed}");

        string absLog = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, LogPath);
        Directory.CreateDirectory(Path.GetDirectoryName(absLog)!);
        File.WriteAllText(absLog, log.ToString());

        Debug.Log($"[DePlastic Phase1] Changed {changed} materials. Log: {LogPath}");
    }

    private enum MatKind
    {
        Tree,
        Bush,
        Grass,
        Foliage,
        Rock,
    }

    private static string[] Find(string folder, string prefix)
    {
        string[] guids = AssetDatabase.FindAssets($"{prefix} t:Material", new[] { folder });
        var paths = new List<string>();
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("Water_Stream"))
            {
                continue;
            }

            paths.Add(path);
        }

        return paths.ToArray();
    }

    private static int ApplyGroup(string[] paths, MatKind kind, StringBuilder log)
    {
        int changed = 0;
        foreach (string path in paths)
        {
            if (path.Contains("Water_Stream"))
            {
                continue;
            }

            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                continue;
            }

            if (ApplyMat(m, path, kind, log))
            {
                changed++;
            }
        }

        return changed;
    }

    private static bool ApplyMat(Material m, string path, MatKind kind, StringBuilder log)
    {
        float targetSmooth = TargetSmoothness(m.name, kind);
        bool any = false;

        float oldSpec = Get(m, "_SpecularHighlights", 1f);
        float oldEnv = Get(m, "_EnvironmentReflections", 1f);
        float oldSmooth = Get(m, "_Smoothness", -1f);
        float oldMetal = Get(m, "_Metallic", -1f);

        if (m.HasProperty("_SpecularHighlights") && !Mathf.Approximately(oldSpec, 0f))
        {
            m.SetFloat("_SpecularHighlights", 0f);
            any = true;
        }

        if (m.HasProperty("_EnvironmentReflections") && !Mathf.Approximately(oldEnv, 0f))
        {
            m.SetFloat("_EnvironmentReflections", 0f);
            any = true;
        }

        if (m.HasProperty("_Smoothness") && oldSmooth >= 0f && !Mathf.Approximately(oldSmooth, targetSmooth))
        {
            m.SetFloat("_Smoothness", targetSmooth);
            any = true;
        }

        if (m.HasProperty("_Metallic") && !Mathf.Approximately(oldMetal, 0f))
        {
            m.SetFloat("_Metallic", 0f);
            any = true;
        }

        if (m.enableInstancing == false)
        {
            m.enableInstancing = true;
            any = true;
        }

        if (!any)
        {
            return false;
        }

        EditorUtility.SetDirty(m);
        log.AppendLine(path);
        log.AppendLine($"  Kind: {kind}");
        if (m.HasProperty("_SpecularHighlights"))
        {
            log.AppendLine($"  _SpecularHighlights: {oldSpec} -> 0");
        }

        if (m.HasProperty("_EnvironmentReflections"))
        {
            log.AppendLine($"  _EnvironmentReflections: {oldEnv} -> 0");
        }

        if (m.HasProperty("_Smoothness") && oldSmooth >= 0f)
        {
            log.AppendLine($"  _Smoothness: {oldSmooth} -> {targetSmooth}");
        }

        if (m.HasProperty("_Metallic"))
        {
            log.AppendLine($"  _Metallic: {oldMetal} -> 0");
        }

        log.AppendLine($"  enableInstancing: preserved/true");
        log.AppendLine();
        return true;
    }

    private static int ApplyTerrain(string path, StringBuilder log)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            return 0;
        }

        const float target = 0.03f;
        bool any = false;
        log.AppendLine(path);
        log.AppendLine("  Kind: Terrain");

        for (int i = 0; i < 4; i++)
        {
            string prop = $"_Smoothness{i}";
            if (!m.HasProperty(prop))
            {
                continue;
            }

            float old = m.GetFloat(prop);
            if (!Mathf.Approximately(old, target))
            {
                m.SetFloat(prop, target);
                log.AppendLine($"  {prop}: {old} -> {target}");
                any = true;
            }
        }

        if (m.enableInstancing == false)
        {
            m.enableInstancing = true;
            log.AppendLine("  enableInstancing: false -> true");
            any = true;
        }

        if (!any)
        {
            return 0;
        }

        EditorUtility.SetDirty(m);
        log.AppendLine();
        return 1;
    }

    private static float TargetSmoothness(string matName, MatKind kind)
    {
        if (kind == MatKind.Grass || matName.Contains("Grass"))
        {
            return 0f;
        }

        if (kind == MatKind.Rock || matName.Contains("Rock"))
        {
            if (matName.EndsWith("_B"))
            {
                return 0.04f;
            }

            if (matName.EndsWith("_C"))
            {
                return 0.03f;
            }

            return 0.03f;
        }

        if (kind == MatKind.Tree || matName.StartsWith("Cay_"))
        {
            return 0.02f;
        }

        if (kind == MatKind.Bush || matName.Contains("Fern") || matName.Contains("Flower") ||
            matName.Contains("Leaf") || matName.Contains("Moss"))
        {
            return 0.015f;
        }

        // Foliage default (leaves, bamboo)
        return 0.015f;
    }

    private static float Get(Material m, string prop, float fallback)
    {
        return m.HasProperty(prop) ? m.GetFloat(prop) : fallback;
    }
}

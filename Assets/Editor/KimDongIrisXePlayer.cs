using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Balanced Iris Xe player profile: keep restored village look, soften GPU spikes.
/// Soft shadows ON, High quality, gentle renderScale — NOT Very Low / NOT Ultra.
/// Batch: -executeMethod KimDongIrisXePlayer.ApplyAndBuild
/// Menu: Kim Đồng / Iris Xe Player (Apply + Build)
/// </summary>
public static class KimDongIrisXePlayer
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string UrpAssetPath = "Assets/Settings/KimDong_URP.asset";
    private const string VolumeProfilePath = "Assets/Settings/KimDong_PostFX.asset";
    private const string ReportPath = "Assets/Editor/IrisXe_Player_Report.txt";
    private const string ShotPath = "Assets/Editor/DeepAudit/IrisXe_Player_GameView.png";

    private const float LodBias = 1.15f;
    private const float ShadowDist = 38f;
    private const float RenderScale = 0.85f;

    [MenuItem("Kim Đồng/Iris Xe Player (Apply + Build)", priority = 12)]
    public static void ApplyAndBuildFromMenu()
    {
        ApplyAndBuild();
    }

    /// <summary>Apply profile, save scene/URP, then build Windows exe.</summary>
    public static void ApplyAndBuild()
    {
        Apply();
        KimDongBuild.BuildWindows();
    }

    [MenuItem("Kim Đồng/Iris Xe Player (Apply Only)", priority = 13)]
    public static void ApplyFromMenu()
    {
        Apply();
    }

    public static void Apply()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== Iris Xe Player Profile ===");
        sb.AppendLine("Date: " + DateTime.Now.ToString("o"));
        sb.AppendLine("Target: i7-1255U / Iris Xe / 24GB — balanced (not Very Low, not Ultra)");

        TuneQuality(sb);
        TuneUrp(sb);
        TunePostFxLight(sb);

        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        EnsureProximityStreamerOff(sb);
        TuneLodGroups(sb);
        CaptureGameViewShot(sb);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        sb.AppendLine("SCENE_SAVED=" + ScenePath);
        sb.AppendLine("URP_SAVED=" + UrpAssetPath);
        sb.AppendLine("ProximityStreamer=OFF (prefer LOD)");
        sb.AppendLine("DONE");
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);
        File.WriteAllText(ReportPath, sb.ToString());
        AssetDatabase.Refresh();

        Debug.Log("<color=#7CFC00>[IrisXePlayer] Balanced profile applied + saved. See " + ReportPath + "</color>");
    }

    private static void TuneQuality(StringBuilder sb)
    {
        // Standalone + editor current → High (index 3). Soft shadows = HardAndSoft (2).
        const int high = 3;
        QualitySettings.SetQualityLevel(high, true);

        // Persist High as Standalone default (was Ultra=5 — too heavy for Iris Xe).
        var qso = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        // QualitySettings API for the active level:
        QualitySettings.shadows = UnityEngine.ShadowQuality.All;
        QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Medium;
        QualitySettings.shadowDistance = ShadowDist;
        QualitySettings.shadowCascades = 2;
        QualitySettings.softVegetation = true;
        QualitySettings.antiAliasing = 2; // MSAA 2x
        QualitySettings.lodBias = LodBias;
        QualitySettings.maximumLODLevel = 0;
        QualitySettings.vSyncCount = 1;
        QualitySettings.realtimeReflectionProbes = true;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
        QualitySettings.globalTextureMipmapLimit = 0;
        QualitySettings.particleRaycastBudget = 64;

        // Write High level fields + Standalone default into the asset so builds pick them up.
        string qPath = "ProjectSettings/QualitySettings.asset";
        string text = File.ReadAllText(qPath);
        // Patch via small C# rewrite of known High block using QualitySettings after SetQualityLevel
        // Also set per-platform default through Editor API:
        try
        {
            var method = typeof(QualitySettings).GetMethod(
                "SetQualityLevel",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            QualitySettings.SetQualityLevel(high, true);
        }
        catch { /* ignore */ }

        // Force Standalone default quality via serialized asset edit (reliable).
        PatchStandaloneDefaultQuality(high, sb);
        PatchHighQualityInAsset(sb);

        sb.AppendLine($"Quality=High index={high} lodBias={LodBias} shadowDist={ShadowDist} softShadows=All MSAA=2");
    }

    private static void PatchStandaloneDefaultQuality(int level, StringBuilder sb)
    {
        string path = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "ProjectSettings", "QualitySettings.asset");
        if (!File.Exists(path)) return;
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("Standalone:", StringComparison.Ordinal))
            {
                lines[i] = "    Standalone: " + level;
                sb.AppendLine("StandaloneDefaultQuality=" + level);
            }
            if (lines[i].TrimStart().StartsWith("m_CurrentQuality:", StringComparison.Ordinal))
            {
                lines[i] = "  m_CurrentQuality: " + level;
            }
        }
        File.WriteAllLines(path, lines);
    }

    private static void PatchHighQualityInAsset(StringBuilder sb)
    {
        string path = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "ProjectSettings", "QualitySettings.asset");
        if (!File.Exists(path)) return;
        string[] lines = File.ReadAllLines(path);
        int highStart = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Contains("name: High"))
            {
                highStart = i;
                break;
            }
        }
        if (highStart < 0) return;

        // Patch fields inside High block until next "name:" or end of list.
        for (int i = highStart; i < lines.Length; i++)
        {
            string t = lines[i];
            if (i > highStart && t.Contains("name:")) break;
            if (t.Contains("shadows:")) lines[i] = "    shadows: 2";
            else if (t.Contains("shadowResolution:")) lines[i] = "    shadowResolution: 1";
            else if (t.Contains("shadowDistance:") && !t.Contains("shadowNear"))
                lines[i] = "    shadowDistance: " + ShadowDist.ToString("0.##");
            else if (t.Contains("antiAliasing:")) lines[i] = "    antiAliasing: 2";
            else if (t.Contains("softVegetation:")) lines[i] = "    softVegetation: 1";
            else if (t.TrimStart().StartsWith("lodBias:")) lines[i] = "    lodBias: " + LodBias.ToString("0.##");
            else if (t.Contains("realtimeReflectionProbes:")) lines[i] = "    realtimeReflectionProbes: 1";
        }
        File.WriteAllLines(path, lines);
        sb.AppendLine("Patched High quality block in QualitySettings.asset");
    }

    private static void TuneUrp(StringBuilder sb)
    {
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
        if (urp == null)
        {
            sb.AppendLine("URP_MISSING");
            return;
        }

        var so = new SerializedObject(urp);
        SetFloat(so, "m_RenderScale", RenderScale);
        SetFloat(so, "m_ShadowDistance", ShadowDist);
        SetInt(so, "m_MainLightShadowmapResolution", 1024);
        SetInt(so, "m_AdditionalLightsShadowmapResolution", 512);
        SetInt(so, "m_AdditionalLightsPerObjectLimit", 2);
        SetInt(so, "m_AdditionalLightsRenderingMode", 1); // PerPixel
        SetBool(so, "m_AdditionalLightShadowsSupported", false);
        SetInt(so, "m_MSAA", 2);
        SetBool(so, "m_SoftShadowsSupported", true);
        SetInt(so, "m_SoftShadowQuality", 1); // Medium — soft ON, cheaper than High
        SetInt(so, "m_ShadowCascadeCount", 2);
        SetBool(so, "m_MainLightShadowsSupported", true);
        SetBool(so, "m_SupportsHDR", true);
        SetInt(so, "m_ColorGradingLutSize", 32);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);
        AssetDatabase.SaveAssets();

        sb.AppendLine(
            $"URP renderScale={RenderScale} shadowDist={ShadowDist} mainShadowMap=1024 soft=ON(med) " +
            "addLights=2 addShadows=OFF MSAA=2 cascades=2");
    }

    private static void TunePostFxLight(StringBuilder sb)
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
        if (profile == null)
        {
            sb.AppendLine("PostFX=missing (skipped)");
            return;
        }

        if (profile.TryGet<Bloom>(out var bloom))
        {
            bloom.intensity.Override(Mathf.Min(bloom.intensity.value, 0.18f));
            bloom.threshold.Override(Mathf.Max(bloom.threshold.value, 1.25f));
            EditorUtility.SetDirty(profile);
            sb.AppendLine("PostFX Bloom lightened (kept ON)");
        }
        else
        {
            sb.AppendLine("PostFX profile present — Bloom not found (left as-is, PostFX kept)");
        }

        // Ensure scene Global Volume still enabled / weight 1
        var volumes = UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsInactive.Exclude);
        foreach (var v in volumes)
        {
            if (v.sharedProfile == profile || (v.name.IndexOf("PostFX", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                v.enabled = true;
                v.weight = 1f;
                sb.AppendLine($"Volume '{v.name}' weight=1 enabled");
            }
        }
    }

    private static void EnsureProximityStreamerOff(StringBuilder sb)
    {
        var mbs = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include);
        int n = 0;
        foreach (var mb in mbs)
        {
            if (mb == null) continue;
            if (mb.GetType().Name.IndexOf("ProximityStreamer", StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (mb.enabled)
            {
                mb.enabled = false;
                n++;
            }
            sb.AppendLine($"ProximityStreamer '{mb.gameObject.name}' enabled=False");
        }
        if (n == 0) sb.AppendLine("ProximityStreamer already OFF");
    }

    private static void TuneLodGroups(StringBuilder sb)
    {
        var groups = UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude);
        int veg = 0, house = 0, other = 0;
        foreach (var lg in groups)
        {
            if (lg == null) continue;
            var lods = lg.GetLODs();
            if (lods == null || lods.Length < 2) continue;

            string path = GetHierarchyPath(lg.transform);
            bool isHouse = ContainsAny(path, "House", "Stilt", "Nung_", "Hen_House", "CanBo", "Buffalo");
            bool isVeg = ContainsAny(path, "Bush", "Grass", "Bamboo", "Fern", "Moss", "Weed", "Flower",
                "Understory", "Veg", "Foliage", "TreeBase", "FallenLeaves", "TallGrass");

            float[] thr;
            if (isHouse)
            {
                // Stay on LOD0 longer (lower first threshold).
                thr = lods.Length >= 3
                    ? new[] { 0.36f, 0.14f, 0.04f }
                    : new[] { 0.36f, 0.08f };
                house++;
            }
            else if (isVeg)
            {
                // Decorative veg switches slightly earlier than restored 0.45.
                thr = lods.Length >= 3
                    ? new[] { 0.50f, 0.20f, 0.06f }
                    : new[] { 0.50f, 0.10f };
                veg++;
            }
            else
            {
                thr = lods.Length >= 3
                    ? new[] { 0.42f, 0.17f, 0.05f }
                    : new[] { 0.42f, 0.08f };
                other++;
            }

            for (int i = 0; i < lods.Length && i < thr.Length; i++)
            {
                lods[i].screenRelativeTransitionHeight = thr[i];
            }
            // Preserve last cull height if more levels than thr
            if (lods.Length > thr.Length)
            {
                lods[lods.Length - 1].screenRelativeTransitionHeight =
                    Mathf.Min(lods[lods.Length - 1].screenRelativeTransitionHeight, 0.02f);
            }

            lg.SetLODs(lods);
            // CrossFade can deadlock first frames on Iris Xe — keep None (FinalPerfLodGate).
            lg.fadeMode = LODFadeMode.None;
            EditorUtility.SetDirty(lg);
        }

        sb.AppendLine($"LODGroups tuned: veg={veg} house={house} other={other} total={groups.Length}");
        sb.AppendLine("  veg thr≈0.50/0.20/0.06  house thr≈0.36/0.14/0.04  fade=None");
    }

    /// <summary>Re-capture Game View shot (needs graphics; not -nographics).</summary>
    public static void CaptureOnly()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        var sb = new StringBuilder();
        CaptureGameViewShot(sb);
        File.WriteAllText(
            Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "irisxe_shot.txt"),
            sb.ToString());
        Debug.Log("[IrisXePlayer] CaptureOnly: " + sb);
    }

    private static void CaptureGameViewShot(StringBuilder sb)
    {
        try
        {
            Camera cam = null;
            var named = GameObject.Find("OpenWorldCamera");
            if (named != null) cam = named.GetComponent<Camera>();
            if (cam == null) cam = Camera.main;
            if (cam == null)
            {
                sb.AppendLine("Screenshot=SKIP (no camera)");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ShotPath)!);
            int w = 1280;
            int h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            var prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            cam.targetTexture = prev;
            RenderTexture.active = prevActive;
            UnityEngine.Object.DestroyImmediate(rt);

            string abs = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, ShotPath.Replace('/', Path.DirectorySeparatorChar));
            File.WriteAllBytes(abs, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.Refresh();
            sb.AppendLine("Screenshot=" + ShotPath);
        }
        catch (Exception ex)
        {
            sb.AppendLine("Screenshot=FAIL " + ex.Message);
        }
    }

    private static bool ContainsAny(string hay, params string[] needles)
    {
        foreach (var n in needles)
        {
            if (hay.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    private static string GetHierarchyPath(Transform t)
    {
        var sb = new StringBuilder(t.name);
        while (t.parent != null)
        {
            t = t.parent;
            sb.Insert(0, t.name + "/");
        }
        return sb.ToString();
    }

    private static void SetFloat(SerializedObject so, string name, float v)
    {
        var p = so.FindProperty(name);
        if (p != null) p.floatValue = v;
    }

    private static void SetInt(SerializedObject so, string name, int v)
    {
        var p = so.FindProperty(name);
        if (p != null) p.intValue = v;
    }

    private static void SetBool(SerializedObject so, string name, bool v)
    {
        var p = so.FindProperty(name);
        if (p != null) p.boolValue = v;
    }
}

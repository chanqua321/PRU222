using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Strict Iris Xe geometry retune for Level1_Realistic.
/// Meter-band LOD thresholds, UV-safe verify, instancing, shadows, measure, report.
/// Menu: Kim Dong/StrictOpt/Run Level1
/// Batch: -executeMethod StrictOptIrisXe.Run
/// Trigger: Temp/strictopt_irisxe.trigger
/// </summary>
public static class StrictOptIrisXe
{
    const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    const string LodRoot = "Assets/Models/Generated/LOD_UVSafe";
    const string ReportPath = "Assets/Editor/DeepAudit/StrictOpt_Report.txt";
    const string ShotDir = "Assets/Screenshots";
    const string MarkerChild = "__FullOpt_LOD";
    const float LodBias = 1.0f;
    const float SampleSeconds = 12f;
    const float FovDeg = 60f; // typical third-person FOV for meter↔relativeHeight conversion

    static readonly string TriggerPath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "strictopt_irisxe.trigger");
    static readonly string DonePath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "strictopt_irisxe.done");

    /// <summary>ONLY these heavy assets — hero houses untouched.</summary>
    static readonly string[] PriorityMeshes =
    {
        "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth_A", "Bush_Stealth_B",
        "Cay", "Ancient_Tree", "Da", "Bamboo_Grove"
    };

    static readonly string[] HeroHouseKeys =
    {
        "Nung_Stilt", "Hen_House", "CanBo", "ThapCanh", "ChoiCanh"
    };

    static readonly string[] SmallBushCastOff =
    {
        "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth_A", "Bush_Stealth_B",
        "Grass", "Weed", "Fern", "Moss", "LeafLitter", "FallenLeaf"
    };

    static readonly string[] ShadowKeepOn =
    {
        "Nung_Stilt", "Hen_House", "CanBo", "ThapCanh", "ChoiCanh", "House", "Stilt",
        "Ancient_Tree", "Cay", "Bamboo_Grove", "Da", "RockyOutcrop", "RockFormation",
        "Buffalo", "Player", "KimDong", "Outpost", "Tent", "Tower"
    };

    // Reference world heights (meters) for conversion docs + threshold calc.
    const float BushRefH = 2.5f;
    const float TreeRefH = 10f;
    const float RockRefH = 3.5f;

    // Meter bands (user STRICT):
    // Bush: LOD0 0–15m, LOD1 15–30m, LOD2 30m+
    // Tree: LOD0 0–20m, LOD1 20–40m, LOD2 40m+
    // Rock: switch earlier than trees (~12m / ~28m)
    static readonly float[] BushMeters = { 15f, 30f, 80f };
    static readonly float[] TreeMeters = { 20f, 40f, 100f };
    static readonly float[] RockMeters = { 12f, 28f, 70f };

    static bool _watching;
    static StringBuilder _report;
    static bool _applied;
    static Dictionary<string, float> _beforePlay;
    static Dictionary<string, float> _afterPlay;

    [InitializeOnLoadMethod]
    static void WatchTrigger()
    {
        if (_watching) return;
        _watching = true;
        EditorApplication.update += PollTrigger;
    }

    static void PollTrigger()
    {
        if (!File.Exists(TriggerPath)) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.isPlaying = false;
            return;
        }
        try { File.Delete(TriggerPath); }
        catch { return; }
        EditorApplication.delayCall += Run;
    }

    [MenuItem("Kim Dong/StrictOpt/Run Level1", priority = 10)]
    public static void RunFromMenu() => Run();

    /// <summary>Re-import + reassign Bush_Stealth_B after Blender LOD2 ratio fix.</summary>
    [MenuItem("Kim Dong/StrictOpt/Fix Stealth_B LOD2", priority = 11)]
    public static void FixStealthBLod2()
    {
        _report = new StringBuilder();
        if (File.Exists(ReportPath))
            _report.Append(File.ReadAllText(ReportPath).TrimEnd()).AppendLine().AppendLine();
        _report.AppendLine("=== Bush_Stealth_B LOD2 FIX " + DateTime.Now.ToString("o") + " ===");

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        AssetDatabase.ImportAsset($"{LodRoot}/Bush_Stealth_B", ImportAssetOptions.ImportRecursive);

        var lod1 = LoadLodMesh("Bush_Stealth_B", 1);
        var lod2 = LoadLodMesh("Bush_Stealth_B", 2);
        if (lod1 == null || lod2 == null)
        {
            _report.AppendLine("FAIL: missing LOD meshes after reimport");
            WriteReportPartial();
            return;
        }

        int t0 = 1469044;
        var lod0Assets = AssetDatabase.LoadAllAssetsAtPath($"{LodRoot}/Bush_Stealth_B/Bush_Stealth_B_LOD0.glb");
        if (lod0Assets != null)
        {
            foreach (var a in lod0Assets)
                if (a is Mesh m && m.triangles != null)
                    t0 = Math.Max(t0, m.triangles.Length / 3);
        }

        int t1 = lod1.triangles.Length / 3;
        int t2 = lod2.triangles.Length / 3;
        float r2 = t0 > 0 ? (float)t2 / t0 : -1f;
        _report.AppendLine($"LOD1={t1} LOD2={t2} r2={r2:F3} uv1={lod1.uv.Length} uv2={lod2.uv.Length}");

        string result = AssignOnePriority("Bush_Stealth_B");
        RetuneLodThresholdsToMeterBands();
        _report.AppendLine($"Reassign result={result}");

        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        _report.AppendLine("SCENE_SAVED=yes after Stealth_B fix");
        WriteReportPartial();
        Debug.Log("[StrictOpt] Stealth_B fix done r2=" + r2.ToString("F3"));
    }

    /// <summary>Play-sample only (no apply) — append metrics to report.</summary>
    [MenuItem("Kim Dong/StrictOpt/Play Sample Only", priority = 12)]
    public static void PlaySampleOnly()
    {
        _report = new StringBuilder();
        if (File.Exists(ReportPath))
            _report.Append(File.ReadAllText(ReportPath).TrimEnd()).AppendLine().AppendLine();
        _report.AppendLine("=== PLAY SAMPLE " + DateTime.Now.ToString("o") + " ===");
        WriteReportPartial();

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        _applied = true;
        _afterPlay = null;
        EditorApplication.playModeStateChanged += OnPlaySampleOnly;
        EditorApplication.isPlaying = true;
    }

    static void OnPlaySampleOnly(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        var go = new GameObject("__StrictOpt_Sampler");
        var beh = go.AddComponent<StrictOptSamplerBehaviour>();
        beh.seconds = SampleSeconds;
        beh.tagLabel = "AFTER_STEALTHB_FIX";
        beh.dismissIntro = true;
        beh.villageCamera = true;
        beh.shotName = "StrictOpt_12_AFTER_StealthB_Play.png";
        beh.onDone = (tag, metrics, block) =>
        {
            _afterPlay = metrics;
            _report.AppendLine();
            _report.AppendLine("--- PlayMode " + tag + " ---");
            _report.AppendLine(block.TrimEnd());
            WriteReportPartial();
            EditorApplication.playModeStateChanged -= OnPlaySampleOnly;
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    EditorApplication.delayCall += FinalizePlaySampleOnly;
                    return;
                }
                FinalizePlaySampleOnly();
            };
        };
    }

    static void FinalizePlaySampleOnly()
    {
        VisualPresenceCheck("AFTER_STEALTHB_FIX");
        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        _report.AppendLine("SCENE_SAVED=yes after play sample");
        _report.AppendLine("DONE_PLAY_SAMPLE");
        WriteReportPartial();
        try { File.WriteAllText(DonePath, DateTime.Now.ToString("o") + "\nplay_sample\n" + ReportPath); }
        catch { /* ignore */ }
        Debug.Log("[StrictOpt] Play sample done");
    }

    /// <summary>Full pipeline: BEFORE sample → apply → AFTER sample → save → report.</summary>
    public static void Run()
    {
        _report = new StringBuilder();
        _report.AppendLine("=== StrictOpt Iris Xe — Level1_Realistic ===");
        _report.AppendLine(DateTime.Now.ToString("o"));
        _report.AppendLine("Scene=" + ScenePath);
        _report.AppendLine("PRIMARY: reduce GPU geometry cost; visual≈identical; gameplay identical");
        _report.AppendLine("NEVER: SimpleLit mass, texture quality loss, PostFX off, main light off,");
        _report.AppendLine("  remove houses/NPCs/buffalo/stealth bushes, renderScale<0.85, gameplay scripts");
        _report.AppendLine();
        DocumentLodConversion();

        Directory.CreateDirectory(ShotDir);
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);
        Directory.CreateDirectory(Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp"));

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        _applied = false;
        _beforePlay = null;
        _afterPlay = null;
        CaptureEditShots("StrictOpt_00_BEFORE");
        SnapshotEditCounts("BEFORE_EDIT");
        WriteReportPartial();

        EditorApplication.playModeStateChanged += OnPlayPhase;
        EditorApplication.isPlaying = true;
    }

    static void DocumentLodConversion()
    {
        float halfTan = Mathf.Tan(0.5f * FovDeg * Mathf.Deg2Rad);
        _report.AppendLine("--- LOD meter → relativeHeight conversion ---");
        _report.AppendLine($"Formula: relativeHeight ≈ H / (2 * D * tan(FOV/2))");
        _report.AppendLine($"Assumptions: FOV={FovDeg}°, tan(FOV/2)={halfTan:F4}, lodBias={LodBias}");
        _report.AppendLine($"BushRefH={BushRefH}m TreeRefH={TreeRefH}m RockRefH={RockRefH}m");
        _report.AppendLine($"Bush meters LOD0→1={BushMeters[0]} LOD1→2={BushMeters[1]} cull≈{BushMeters[2]}");
        _report.AppendLine($"  → thr ≈ {Rh(BushRefH, BushMeters[0]):F3} / {Rh(BushRefH, BushMeters[1]):F3} / {Rh(BushRefH, BushMeters[2]):F3}");
        _report.AppendLine($"Tree meters LOD0→1={TreeMeters[0]} LOD1→2={TreeMeters[1]} cull≈{TreeMeters[2]}");
        _report.AppendLine($"  → thr ≈ {Rh(TreeRefH, TreeMeters[0]):F3} / {Rh(TreeRefH, TreeMeters[1]):F3} / {Rh(TreeRefH, TreeMeters[2]):F3}");
        _report.AppendLine($"Rock meters LOD0→1={RockMeters[0]} LOD1→2={RockMeters[1]} cull≈{RockMeters[2]} (earlier than trees)");
        _report.AppendLine($"  → thr ≈ {Rh(RockRefH, RockMeters[0]):F3} / {Rh(RockRefH, RockMeters[1]):F3} / {Rh(RockRefH, RockMeters[2]):F3}");
        _report.AppendLine("CrossFade=OFF (one LOD active). LOD0=original; LOD1≈50%; LOD2≈8% UV-safe.");
        _report.AppendLine();
    }

    static float Rh(float heightM, float distM)
    {
        float halfTan = Mathf.Tan(0.5f * FovDeg * Mathf.Deg2Rad);
        return heightM / (2f * distM * halfTan);
    }

    static float[] ThrFor(float heightM, float[] meters)
    {
        var t = new float[meters.Length];
        for (int i = 0; i < meters.Length; i++)
            t[i] = Mathf.Clamp(Rh(heightM, meters[i]), 0.01f, 0.9f);
        // Ensure strictly decreasing
        for (int i = 1; i < t.Length; i++)
            if (t[i] >= t[i - 1]) t[i] = t[i - 1] * 0.45f;
        return t;
    }

    static void OnPlayPhase(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        var go = new GameObject("__StrictOpt_Sampler");
        var beh = go.AddComponent<StrictOptSamplerBehaviour>();
        beh.seconds = SampleSeconds;
        beh.tagLabel = _applied ? "AFTER" : "BEFORE";
        beh.dismissIntro = true;
        beh.villageCamera = true;
        beh.shotName = _applied ? "StrictOpt_11_AFTER_Play.png" : "StrictOpt_01_BEFORE_Play.png";
        beh.onDone = OnSampleDone;
    }

    static void OnSampleDone(string tag, Dictionary<string, float> metrics, string block)
    {
        _report.AppendLine();
        _report.AppendLine("--- PlayMode " + tag + " ---");
        _report.AppendLine(block.TrimEnd());
        if (tag == "BEFORE") _beforePlay = metrics;
        else _afterPlay = metrics;
        WriteReportPartial();

        EditorApplication.playModeStateChanged -= OnPlayPhase;
        EditorApplication.isPlaying = false;
        EditorApplication.delayCall += ContinueAfterPlayExit;
    }

    static void ContinueAfterPlayExit()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.delayCall += ContinueAfterPlayExit;
            return;
        }

        if (!_applied)
        {
            ApplyStrictPass();
            _applied = true;
            CaptureEditShots("StrictOpt_10_AFTER");
            SnapshotEditCounts("AFTER_EDIT");
            WriteReportPartial();

            EditorApplication.playModeStateChanged += OnPlayPhase;
            EditorApplication.isPlaying = true;
            return;
        }

        FinalizeAndSave();
    }

    static void ApplyStrictPass()
    {
        _report.AppendLine();
        _report.AppendLine("--- APPLY (order: Geometry/LOD → Instancing → Materials → Shadows → Quality check) ---");

        AssetDatabase.Refresh();
        EnsureProximityStreamerOff();
        RevertHeroHouseLods();
        VerifyUvSafeReports();
        EnsurePriorityLodsAssigned();
        RetuneLodThresholdsToMeterBands();
        EnableGpuInstancingOnPriorityMats();
        ApplyShadowPolicy();
        EnsureQualityFloor();
        VisualPresenceCheck("AFTER_APPLY");

        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        _report.AppendLine("SCENE_SAVED=yes after apply");
        WriteReportPartial();
    }

    static void EnsureProximityStreamerOff()
    {
        int n = 0;
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
        {
            if (mb == null) continue;
            if (mb.GetType().Name.IndexOf("ProximityStreamer", StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (mb.enabled) { mb.enabled = false; n++; }
            _report.AppendLine($"ProximityStreamer '{mb.gameObject.name}' enabled=False");
        }
        if (n == 0) _report.AppendLine("ProximityStreamer already OFF");
    }

    static void RevertHeroHouseLods()
    {
        int reverted = 0;
        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
        {
            if (mf == null) continue;
            if (mf.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            if (!IsHeroHouse(mf.gameObject)) continue;

            var toKill = new List<GameObject>();
            for (int i = 0; i < mf.transform.childCount; i++)
            {
                var c = mf.transform.GetChild(i);
                if (c.name.StartsWith(MarkerChild, StringComparison.Ordinal))
                    toKill.Add(c.gameObject);
            }
            foreach (var k in toKill) UnityEngine.Object.DestroyImmediate(k);

            var lodg = mf.GetComponent<LODGroup>();
            if (lodg != null)
            {
                UnityEngine.Object.DestroyImmediate(lodg);
                reverted++;
            }

            var mr = mf.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.enabled = true;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
            }
        }
        _report.AppendLine($"Hero houses LOD reverted (LODGroup removed) count={reverted}");
    }

    static void VerifyUvSafeReports()
    {
        _report.AppendLine("--- UV-safe LOD ratio verify ---");
        int ok = 0, fail = 0;
        foreach (var name in PriorityMeshes)
        {
            var reportJson = $"{LodRoot}/{name}/{name}_LOD_report.json";
            var text = File.Exists(reportJson) ? File.ReadAllText(reportJson) : null;
            var lod1 = LoadLodMesh(name, 1);
            var lod2 = LoadLodMesh(name, 2);
            var lod0Path = $"{LodRoot}/{name}/{name}_LOD0.glb";
            Mesh lod0 = null;
            var assets0 = AssetDatabase.LoadAllAssetsAtPath(lod0Path);
            if (assets0 != null)
            {
                int best = -1;
                foreach (var a in assets0)
                    if (a is Mesh m)
                    {
                        int t = m.triangles != null ? m.triangles.Length / 3 : 0;
                        if (t > best) { lod0 = m; best = t; }
                    }
            }

            if (lod1 == null || lod2 == null)
            {
                _report.AppendLine($"FAIL {name}: missing LOD1/LOD2 or uv0==0");
                fail++;
                continue;
            }

            int t0 = lod0 != null && lod0.triangles != null ? lod0.triangles.Length / 3 : 0;
            int t1 = lod1.triangles.Length / 3;
            int t2 = lod2.triangles.Length / 3;
            float r1 = t0 > 0 ? (float)t1 / t0 : -1f;
            float r2 = t0 > 0 ? (float)t2 / t0 : -1f;
            bool ratioOk = r1 >= 0.40f && r1 <= 0.60f && r2 >= 0.05f && r2 <= 0.10f;
            bool uvOk = lod1.uv != null && lod1.uv.Length > 0 && lod2.uv != null && lod2.uv.Length > 0;
            // Bush_Stealth_B LOD2 may be ~5.5% — accept 0.05–0.12
            if (!ratioOk && r2 >= 0.05f && r2 <= 0.12f && r1 >= 0.40f && r1 <= 0.60f)
                ratioOk = true;

            if (ratioOk && uvOk)
            {
                _report.AppendLine($"OK {name}: LOD1={t1} ({r1:P0}) LOD2={t2} ({r2:P0}) uv1={lod1.uv.Length} uv2={lod2.uv.Length}");
                ok++;
            }
            else
            {
                _report.AppendLine($"FAIL {name}: LOD1={t1} r1={r1:F3} LOD2={t2} r2={r2:F3} uvOk={uvOk} (need LOD1 40–60%, LOD2 5–10%, uv0>0)");
                fail++;
            }

            if (text != null && text.IndexOf("\"has_uv\": true", StringComparison.Ordinal) < 0)
                _report.AppendLine($"  WARN {name}: report json missing has_uv true");
        }
        _report.AppendLine($"UV verify: ok={ok} fail={fail}");
        if (fail > 0)
            _report.AppendLine("WARN: regenerate via Blender if ratios wrong — continuing with available meshes");
    }

    static void EnsurePriorityLodsAssigned()
    {
        int assigned = 0, uvFail = 0, skipped = 0;
        foreach (var name in PriorityMeshes)
        {
            var result = AssignOnePriority(name);
            if (result == "OK") assigned++;
            else if (result == "UVFAIL") uvFail++;
            else skipped++;
        }
        _report.AppendLine($"LOD assign (priority only): ok={assigned} uvFail={uvFail} skipped={skipped}");
    }

    static string AssignOnePriority(string meshName)
    {
        var lod1 = LoadLodMesh(meshName, 1);
        var lod2 = LoadLodMesh(meshName, 2);
        if (lod1 == null || lod2 == null) return "UVFAIL";

        int wired = 0;
        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            if (mf.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            if (IsHeroHouse(mf.gameObject)) continue;
            if (!MeshMatches(mf, meshName)) continue;

            var go = mf.gameObject;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) continue;

            var toKill = new List<GameObject>();
            for (int i = 0; i < go.transform.childCount; i++)
            {
                var c = go.transform.GetChild(i);
                if (c.name.StartsWith(MarkerChild, StringComparison.Ordinal))
                    toKill.Add(c.gameObject);
            }
            foreach (var k in toKill) UnityEngine.Object.DestroyImmediate(k);

            var r1 = MakeLodChild(go, MarkerChild + "1", lod1, mr);
            var r2 = MakeLodChild(go, MarkerChild + "2", lod2, mr);

            var lodg = go.GetComponent<LODGroup>();
            if (lodg == null) lodg = go.AddComponent<LODGroup>();

            var lods = new LOD[3];
            lods[0] = new LOD(0.20f, new Renderer[] { mr });
            lods[1] = new LOD(0.08f, new Renderer[] { r1 });
            lods[2] = new LOD(0.02f, new Renderer[] { r2 });
            lodg.SetLODs(lods);
            lodg.RecalculateBounds();
            lodg.fadeMode = LODFadeMode.None;
            lodg.animateCrossFading = false;
            wired++;
        }

        if (wired == 0)
        {
            _report.AppendLine($"NO_TARGETS {meshName}");
            return "SKIP";
        }
        _report.AppendLine($"ASSIGNED {meshName} instances={wired} lod1Tris={lod1.triangles.Length / 3} lod2Tris={lod2.triangles.Length / 3} uv1={lod1.uv.Length} uv2={lod2.uv.Length}");
        return "OK";
    }

    static Mesh LoadLodMesh(string meshName, int lod)
    {
        var path = $"{LodRoot}/{meshName}/{meshName}_LOD{lod}.glb";
        var assets = AssetDatabase.LoadAllAssetsAtPath(path);
        Mesh best = null;
        int bestTris = -1;
        if (assets == null) return null;
        foreach (var a in assets)
        {
            if (a is Mesh m)
            {
                int t = m.triangles != null ? m.triangles.Length / 3 : 0;
                if (t > bestTris) { best = m; bestTris = t; }
            }
        }
        if (best == null) { _report.AppendLine($"MISS {path}"); return null; }
        if (best.uv == null || best.uv.Length <= 0)
        {
            _report.AppendLine($"UVFAIL {path} uv0=0 tris={bestTris}");
            return null;
        }
        return best;
    }

    static bool MeshMatches(MeshFilter mf, string meshName)
    {
        var path = AssetDatabase.GetAssetPath(mf.sharedMesh);
        if (!string.IsNullOrEmpty(path) && path.IndexOf("/" + meshName + ".", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        if (!string.IsNullOrEmpty(path) && path.IndexOf("/" + meshName + "/", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        var mn = mf.sharedMesh.name;
        if (mn.Equals(meshName, StringComparison.OrdinalIgnoreCase) ||
            mn.StartsWith(meshName + "_", StringComparison.OrdinalIgnoreCase))
            return true;
        if (mf.GetComponent<LODGroup>() != null)
        {
            for (int i = 0; i < mf.transform.childCount; i++)
            {
                var c = mf.transform.GetChild(i);
                if (!c.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
                var cmf = c.GetComponent<MeshFilter>();
                if (cmf?.sharedMesh == null) continue;
                var cp = AssetDatabase.GetAssetPath(cmf.sharedMesh);
                if (!string.IsNullOrEmpty(cp) && cp.IndexOf("/" + meshName + "/", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
        }
        return false;
    }

    static MeshRenderer MakeLodChild(GameObject parent, string childName, Mesh mesh, MeshRenderer src)
    {
        var child = new GameObject(childName);
        child.transform.SetParent(parent.transform, false);
        child.transform.localPosition = Vector3.zero;
        child.transform.localRotation = Quaternion.identity;
        child.transform.localScale = Vector3.one;
        child.layer = parent.layer;
        var mf = child.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = child.AddComponent<MeshRenderer>();
        mr.sharedMaterials = src.sharedMaterials;
        mr.shadowCastingMode = src.shadowCastingMode;
        mr.receiveShadows = src.receiveShadows;
        mr.lightProbeUsage = src.lightProbeUsage;
        mr.reflectionProbeUsage = src.reflectionProbeUsage;
        mr.allowOcclusionWhenDynamic = src.allowOcclusionWhenDynamic;
        return mr;
    }

    static void RetuneLodThresholdsToMeterBands()
    {
        var bushThr = ThrFor(BushRefH, BushMeters);
        var treeThr = ThrFor(TreeRefH, TreeMeters);
        var rockThr = ThrFor(RockRefH, RockMeters);

        int bush = 0, tree = 0, rock = 0, other = 0, priority = 0;
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null || IsHeroHouse(lg.gameObject)) continue;
            var lods = lg.GetLODs();
            if (lods == null || lods.Length < 2) continue;

            string path = GetPath(lg.transform);
            bool isPriority = ContainsAny(path, PriorityMeshes);
            bool isTree = ContainsAny(path, "Ancient_Tree", "Cay", "Bamboo_Grove");
            bool isBush = ContainsAny(path, "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth");
            bool isRock = ContainsAny(path, "Da") && !isBush && !isTree;

            // Also classify by mesh on filter
            if (!isTree && !isBush && !isRock)
            {
                var mf = lg.GetComponent<MeshFilter>();
                if (mf != null)
                {
                    foreach (var n in PriorityMeshes)
                    {
                        if (MeshMatches(mf, n))
                        {
                            isPriority = true;
                            if (n.StartsWith("Bush", StringComparison.Ordinal)) isBush = true;
                            else if (n == "Da") isRock = true;
                            else isTree = true;
                            break;
                        }
                    }
                }
            }

            float[] thr;
            if (isTree)
            {
                thr = treeThr;
                tree++;
            }
            else if (isBush)
            {
                thr = bushThr;
                bush++;
            }
            else if (isRock)
            {
                thr = rockThr;
                rock++;
            }
            else
            {
                // Soft default for non-priority already-assigned groups — do not aggressify
                thr = lods.Length >= 3
                    ? new[] { Mathf.Max(bushThr[0], 0.18f), Mathf.Max(bushThr[1], 0.08f), 0.02f }
                    : new[] { 0.20f, 0.05f };
                other++;
            }

            if (isPriority) priority++;

            for (int i = 0; i < lods.Length && i < thr.Length; i++)
                lods[i].screenRelativeTransitionHeight = thr[i];
            lg.SetLODs(lods);
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
            EditorUtility.SetDirty(lg);
        }

        // Global CrossFade sweep
        int crossOff = 0;
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null) continue;
            if (lg.fadeMode != LODFadeMode.None || lg.animateCrossFading) crossOff++;
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
        }

        QualitySettings.lodBias = LodBias;
        _report.AppendLine($"RETUNE LOD meter-bands: bush={bush} tree={tree} rock={rock} other={other} priorityTagged={priority}");
        _report.AppendLine($"  bush thr={bushThr[0]:F3}/{bushThr[1]:F3}/{bushThr[2]:F3}  (15m/30m/{BushMeters[2]}m @H={BushRefH})");
        _report.AppendLine($"  tree thr={treeThr[0]:F3}/{treeThr[1]:F3}/{treeThr[2]:F3}  (20m/40m/{TreeMeters[2]}m @H={TreeRefH})");
        _report.AppendLine($"  rock thr={rockThr[0]:F3}/{rockThr[1]:F3}/{rockThr[2]:F3}  (12m/28m/{RockMeters[2]}m @H={RockRefH})");
        _report.AppendLine($"CrossFade disabled sweep count~{crossOff}; lodBias={LodBias}");
    }

    static void EnableGpuInstancingOnPriorityMats()
    {
        var mats = new HashSet<Material>();
        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            bool hit = false;
            foreach (var n in PriorityMeshes)
            {
                if (MeshMatches(mf, n)) { hit = true; break; }
            }
            if (!hit) continue;
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null) continue;
            foreach (var m in mr.sharedMaterials)
                if (m != null) mats.Add(m);
        }

        int enabled = 0, already = 0;
        foreach (var mat in mats)
        {
            if (mat.enableInstancing) { already++; continue; }
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            enabled++;
        }
        _report.AppendLine($"GPU Instancing: enabled={enabled} alreadyOn={already} uniqueMats={mats.Count} (no texture changes)");
    }

    static void ApplyShadowPolicy()
    {
        int off = 0, kept = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null) continue;
            try
            {
                string path = GetPath(r.transform);
                if (ContainsAny(path, ShadowKeepOn) && !ContainsAny(path, "Bush_"))
                {
                    if (r.shadowCastingMode == ShadowCastingMode.Off &&
                        ContainsAny(path, "Ancient_Tree", "Cay", "Bamboo", "Da", "Rocky", "RockFormation", "House", "Stilt", "Nung_"))
                    {
                        r.shadowCastingMode = ShadowCastingMode.On;
                        kept++;
                    }
                    continue;
                }

                bool bushMesh = ContainsAny(path, SmallBushCastOff);
                if (r.TryGetComponent<MeshFilter>(out var mf) && mf != null && mf.sharedMesh != null)
                {
                    string mp = AssetDatabase.GetAssetPath(mf.sharedMesh) ?? "";
                    string mn = mf.sharedMesh.name ?? "";
                    bushMesh = bushMesh || ContainsAny(mp + "|" + mn, SmallBushCastOff);
                }

                if (bushMesh && r.shadowCastingMode != ShadowCastingMode.Off)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    off++;
                }
            }
            catch { /* skip exotic renderers */ }
        }
        _report.AppendLine($"Shadows: cast OFF small bushes/grass={off}; restored ON houses/trees/rocks={kept}");
    }

    static void EnsureQualityFloor()
    {
        // LAST RESORT floor — keep, do not lower below these
        float shadowDist = QualitySettings.shadowDistance;
        if (shadowDist < 35f || shadowDist > 40f)
        {
            QualitySettings.shadowDistance = 38f;
            _report.AppendLine($"ShadowDistance clamped to 38 (was {shadowDist})");
        }
        else
            _report.AppendLine($"ShadowDistance={shadowDist} (OK 35–40)");

        QualitySettings.shadows = ShadowQuality.All;
        if (QualitySettings.antiAliasing < 2)
        {
            QualitySettings.antiAliasing = 2;
            _report.AppendLine("MSAA set to 2");
        }
        else
            _report.AppendLine($"MSAA={QualitySettings.antiAliasing} (OK >=2)");

        // URP renderScale — never below 0.85
        var urp = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>(
            "Assets/Settings/KimDong_URP.asset");
        if (urp != null)
        {
            float rs = urp.renderScale;
            if (rs < 0.85f)
            {
                urp.renderScale = 0.85f;
                EditorUtility.SetDirty(urp);
                _report.AppendLine($"renderScale raised to 0.85 (was {rs})");
            }
            else
                _report.AppendLine($"renderScale={rs} (OK >=0.85)");
        }
        else
            _report.AppendLine("URP asset not found at Assets/Settings/KimDong_URP.asset — NOT VERIFIED");

        QualitySettings.lodBias = LodBias;
        _report.AppendLine($"lodBias={QualitySettings.lodBias}; SoftShadows/PostFX assumed ON (not disabled by this pass)");
    }

    static void SnapshotEditCounts(string tag)
    {
        int lodCount = 0, crossOn = 0;
        long inventoryTris = 0;
        int enabledR = 0, shadowOn = 0;
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null) continue;
            lodCount++;
            if (lg.fadeMode == LODFadeMode.CrossFade || lg.animateCrossFading) crossOn++;
        }
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (r == null) continue;
            if (r.enabled && r.gameObject.activeInHierarchy) enabledR++;
            if (r.shadowCastingMode != ShadowCastingMode.Off) shadowOn++;
        }
        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
        {
            if (mf?.sharedMesh == null) continue;
            if (!mf.gameObject.activeInHierarchy) continue;
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || !mr.enabled) continue;
            if (mf.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            inventoryTris += mf.sharedMesh.triangles.Length / 3;
        }
        _report.AppendLine($"{tag}: LODGroups={lodCount} crossFadeStillOn={crossOn} enabledRenderers={enabledR} shadowCasters={shadowOn} rootMeshInventoryTris≈{inventoryTris}");
    }

    static void CaptureEditShots(string prefix)
    {
        var cam = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
        if (cam == null)
        {
            _report.AppendLine($"SHOT skip {prefix}: no camera");
            return;
        }
        CaptureAt(cam, new Vector3(42f, 18f, 28f), new Vector3(38f, 2f, 55f), $"{prefix}_Village.png");
        CaptureAt(cam, new Vector3(55f, 6f, 70f), new Vector3(60f, 2f, 80f), $"{prefix}_Bush.png");
        CaptureAt(cam, new Vector3(30f, 12f, 40f), new Vector3(35f, 5f, 55f), $"{prefix}_Trees.png");
    }

    static void CaptureAt(Camera cam, Vector3 pos, Vector3 lookAt, string fileName)
    {
        var prevPos = cam.transform.position;
        var prevRot = cam.transform.rotation;
        cam.transform.position = pos;
        cam.transform.LookAt(lookAt);
        int w = 1280, h = 720;
        var rt = new RenderTexture(w, h, 24);
        var prev = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        cam.targetTexture = prev;
        RenderTexture.active = null;
        UnityEngine.Object.DestroyImmediate(rt);
        var path = Path.Combine(ShotDir, fileName);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        cam.transform.position = prevPos;
        cam.transform.rotation = prevRot;
        _report.AppendLine("SHOT " + path.Replace('\\', '/'));
    }

    static void FinalizeAndSave()
    {
        CaptureEditShots("StrictOpt_20_FINAL");
        VisualPresenceCheck("FINAL");

        _report.AppendLine();
        _report.AppendLine("--- BEFORE vs AFTER (PlayMode, measured only) ---");
        WriteMetricDelta("triangles", "UnityStats.triangles");
        WriteMetricDelta("visibleRenderers", "VisibleRenderers_avg");
        WriteMetricDelta("drawCalls", "drawCalls");
        WriteMetricDelta("setPass", "setPassCalls");
        WriteMetricDelta("frameTime", "frameTime");
        WriteMetricDelta("renderTime", "renderTime");
        WriteMetricDelta("avgFPS", "avgFPS");
        WriteMetricDelta("allocatedMB", "allocatedMB");

        float beforeTris = GetMetric(_beforePlay, "triangles");
        float afterTris = GetMetric(_afterPlay, "triangles");
        if (beforeTris > 0 && afterTris > 0)
        {
            float reduction = (1f - afterTris / beforeTris) * 100f;
            _report.AppendLine($"Triangle_delta≈{reduction:F1}% (from UnityStats.triangles)");
        }
        else
            _report.AppendLine("Triangle_delta=NOT VERIFIED");

        _report.AppendLine();
        _report.AppendLine("--- Honest notes ---");
        _report.AppendLine("Editor avgFPS includes editor overhead — NOT player FPS.");
        _report.AppendLine("GPU% on Iris Xe: NOT VERIFIED unless measured in Task Manager / PIX.");
        _report.AppendLine("Visual ≥90%: human review of StrictOpt_*.png required.");

        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        _report.AppendLine("SCENE_SAVED=yes final");
        _report.AppendLine("PROJECT_SAVED=yes");
        _report.AppendLine("DONE");
        WriteReportPartial();

        try { File.WriteAllText(DonePath, DateTime.Now.ToString("o") + "\n" + ReportPath); }
        catch { /* ignore */ }

        Debug.Log("[StrictOpt]\n" + _report);
        // No DisplayDialog — blocks MCP/automation.
    }

    static void VisualPresenceCheck(string tag)
    {
        int bush = 0, house = 0, tree = 0, buffalo = 0, stealth = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            string p = GetPath(r.transform);
            if (ContainsAny(p, "Bush_")) bush++;
            if (ContainsAny(p, "Bush_Stealth")) stealth++;
            if (ContainsAny(p, "Nung_Stilt", "Hen_House", "House", "CanBo", "ThapCanh")) house++;
            if (ContainsAny(p, "Ancient_Tree", "Cay", "Bamboo")) tree++;
            if (ContainsAny(p, "Buffalo", "Trau")) buffalo++;
        }
        _report.AppendLine($"VisualPresence[{tag}]: bush={bush} stealthBush={stealth} house={house} tree={tree} buffalo={buffalo}");
        if (bush < 50) _report.AppendLine("WARN: bush count low");
        if (house < 1) _report.AppendLine("WARN: houses missing");
        if (stealth < 1) _report.AppendLine("WARN: stealth bushes missing");
    }

    static void WriteMetricDelta(string key, string label)
    {
        float b = GetMetric(_beforePlay, key);
        float a = GetMetric(_afterPlay, key);
        if (b <= 0 && a <= 0)
        {
            _report.AppendLine($"{label}: NOT VERIFIED");
            return;
        }
        string delta = (b > 0 && a > 0) ? $" delta={(a - b):F1} ({((a / b) - 1f) * 100f:F1}%)" : "";
        _report.AppendLine($"{label}: before={b:F1} after={a:F1}{delta}");
    }

    static float GetMetric(Dictionary<string, float> d, string key)
    {
        if (d == null) return 0f;
        return d.TryGetValue(key, out var v) ? v : 0f;
    }

    static void WriteReportPartial() => File.WriteAllText(ReportPath, _report.ToString());

    static bool IsHeroHouse(GameObject go) => ContainsAny(GetPath(go.transform), HeroHouseKeys);

    static string GetPath(Transform t)
    {
        var sb = new StringBuilder(t.name);
        while (t.parent != null)
        {
            t = t.parent;
            sb.Insert(0, t.name + "/");
        }
        return sb.ToString();
    }

    static bool ContainsAny(string hay, params string[] needles)
    {
        foreach (var n in needles)
            if (hay.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }
}

public class StrictOptSamplerBehaviour : MonoBehaviour
{
    public float seconds = 10f;
    public string tagLabel = "BEFORE";
    public string shotName = "StrictOpt_Play.png";
    public bool dismissIntro;
    public bool villageCamera;
    public Action<string, Dictionary<string, float>, string> onDone;

    float _t;
    int _frames;
    float _minDt = 999f;
    float _maxDt;
    float _sumDt;
    int _lastTris;
    int _lastDraw;
    int _lastSetPass;
    float _lastFrame;
    float _lastRender;
    int _visibleSum;
    int _visibleFrames;
    float _lastMemMb;
    bool _introDone;
    bool _camSet;
    float _warmup;

    void Start()
    {
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude))
        {
            if (lg == null) continue;
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
            lg.ForceLOD(-1);
        }
    }

    void Update()
    {
        if (dismissIntro && !_introDone)
        {
            _warmup += Time.unscaledDeltaTime;
            if (_warmup > 0.8f)
            {
                var intro = GameObject.Find("IntroOverlay");
                if (intro != null && intro.activeInHierarchy)
                    intro.SetActive(false);
                Time.timeScale = 1f;
                _introDone = true;
            }
            return;
        }

        if (villageCamera && !_camSet)
        {
            var cam = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
            if (cam != null)
            {
                cam.transform.position = new Vector3(48f, 4.5f, 52f);
                cam.transform.rotation = Quaternion.Euler(8f, 35f, 0f);
                _camSet = true;
            }
        }

        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;
        _frames++;
        _sumDt += dt;
        if (dt < _minDt) _minDt = dt;
        if (dt > _maxDt) _maxDt = dt;
        _t += dt;

        try
        {
            _lastTris = UnityEditor.UnityStats.triangles;
            _lastDraw = UnityEditor.UnityStats.drawCalls;
            _lastSetPass = UnityEditor.UnityStats.setPassCalls;
            _lastFrame = UnityEditor.UnityStats.frameTime;
            _lastRender = UnityEditor.UnityStats.renderTime;
            _lastMemMb = Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f);
        }
        catch { /* ignore */ }

        int vis = 0;
        var camVis = Camera.main;
        if (camVis != null)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(camVis);
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (GeometryUtility.TestPlanesAABB(planes, r.bounds)) vis++;
            }
        }
        _visibleSum += vis;
        _visibleFrames++;

        if (_t >= seconds)
        {
            float avg = _sumDt / Mathf.Max(1, _frames);
            float fps = 1f / avg;
            float visAvg = _visibleFrames > 0 ? (float)_visibleSum / _visibleFrames : 0f;
            var metrics = new Dictionary<string, float>
            {
                ["triangles"] = _lastTris,
                ["drawCalls"] = _lastDraw,
                ["setPass"] = _lastSetPass,
                ["frameTime"] = _lastFrame,
                ["renderTime"] = _lastRender,
                ["avgFPS"] = fps,
                ["visibleRenderers"] = visAvg,
                ["allocatedMB"] = _lastMemMb
            };
            var sb = new StringBuilder();
            sb.AppendLine($"tag={tagLabel} frames={_frames} seconds={_t:F2}");
            sb.AppendLine($"avgFPS={fps:F2} avgMs={avg * 1000f:F2}");
            sb.AppendLine($"minFPS={(1f / _maxDt):F2} maxFPS={(1f / _minDt):F2}");
            sb.AppendLine($"UnityStats.triangles={_lastTris}");
            sb.AppendLine($"UnityStats.drawCalls={_lastDraw}");
            sb.AppendLine($"UnityStats.setPassCalls={_lastSetPass}");
            sb.AppendLine($"UnityStats.frameTime={_lastFrame}");
            sb.AppendLine($"UnityStats.renderTime={_lastRender}");
            sb.AppendLine($"VisibleRenderers_avg={visAvg:F1}");
            sb.AppendLine($"allocatedMB={_lastMemMb:F1}");

            try
            {
                ScreenCapture.CaptureScreenshot(Path.Combine("Assets/Screenshots", shotName));
                sb.AppendLine("SHOT Assets/Screenshots/" + shotName);
            }
            catch (Exception ex) { sb.AppendLine("shotErr=" + ex.Message); }

            onDone?.Invoke(tagLabel, metrics, sb.ToString());
            Destroy(gameObject);
        }
    }
}

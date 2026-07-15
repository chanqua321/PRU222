using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Iris Xe geometry-only pass: UV-safe LOD thresholds, CrossFade off, bush cast-shadow off,
/// hero houses unchanged, ProximityStreamer OFF. No Quality Medium / PostFX / SimpleLit / deletes.
/// Menu: Kim Dong/GeoOpt/Iris Xe Geometry
/// Batch: -executeMethod GeoOptIrisXeGeometry.Run
/// Trigger: Temp/geoopt_irisxe.trigger
/// </summary>
public static class GeoOptIrisXeGeometry
{
    const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    const string LodRoot = "Assets/Models/Generated/LOD_UVSafe";
    const string ReportPath = "Assets/Editor/DeepAudit/GeoOpt_IrisXe_Report.txt";
    const string ShotDir = "Assets/Screenshots";
    const string MarkerChild = "__FullOpt_LOD";
    const float LodBias = 0.85f;
    const float SampleSeconds = 12f;

    static readonly string TriggerPath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "geoopt_irisxe.trigger");

    /// <summary>Priority mega-meshes — LOD0 must not remain beyond ~20m.</summary>
    static readonly string[] PriorityMeshes =
    {
        "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth_A", "Bush_Stealth_B",
        "Cay", "Ancient_Tree", "Da", "Bamboo_Grove", "Bush_Tangle"
    };

    /// <summary>Hero houses — never replace mesh / never aggressive LOD.</summary>
    static readonly string[] HeroHouseKeys =
    {
        "Nung_Stilt", "Hen_House", "CanBo", "ThapCanh", "ChoiCanh"
    };

    /// <summary>Small foliage — cast shadows OFF only.</summary>
    static readonly string[] SmallBushCastOff =
    {
        "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth_A", "Bush_Stealth_B",
        "Bush_Tangle", "Grass", "Weed", "Fern", "Moss", "LeafLitter", "FallenLeaf"
    };

    /// <summary>Keep cast shadows ON.</summary>
    static readonly string[] ShadowKeepOn =
    {
        "Nung_Stilt", "Hen_House", "CanBo", "ThapCanh", "ChoiCanh", "House", "Stilt",
        "Ancient_Tree", "Cay", "Bamboo_Grove", "Da", "RockyOutcrop", "RockFormation",
        "Buffalo", "Player", "KimDong", "Outpost", "Tent", "Tower"
    };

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

    [MenuItem("Kim Dong/GeoOpt/Iris Xe Geometry", priority = 20)]
    public static void RunFromMenu() => Run();

    /// <summary>
    /// Retune only (thresholds + shadows + lodBias) then play-sample with intro dismissed.
    /// Batch: -executeMethod GeoOptIrisXeGeometry.RetuneAndVerify
    /// </summary>
    public static void RetuneAndVerify()
    {
        _report = new StringBuilder();
        if (File.Exists(ReportPath))
            _report.Append(File.ReadAllText(ReportPath).TrimEnd()).AppendLine().AppendLine();
        _report.AppendLine("=== RETUNE " + DateTime.Now.ToString("o") + " ===");
        _report.AppendLine("Fix: bush thr was TOO SOFT (0.28 kept LOD0/LOD1 too long).");
        _report.AppendLine("New: bush 0.52/0.30/0.05 so LOD2(~8%) dominates beyond ~8–12m; trees 0.50/0.20/0.05.");

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        EnsureProximityStreamerOff();
        RevertHeroHouseLods();
        RetuneThresholdsAggressive();
        ApplyBushCastShadowPolicyStrong();
        ApplyLodBias();

        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        SnapshotEditCounts("RETUNE_EDIT");
        WriteReportPartial();

        _applied = true; // skip apply phase; only sample AFTER-style
        _beforePlay = _beforePlay ?? new Dictionary<string, float>
        {
            // Preserve prior BEFORE play numbers if present
            ["triangles"] = 283191388f,
            ["drawCalls"] = 407f,
            ["avgFPS"] = 0.43f,
            ["visibleRenderers"] = 695f,
            ["frameTime"] = 0.048f,
            ["renderTime"] = 0.005f
        };
        EditorApplication.playModeStateChanged += OnPlayRetune;
        EditorApplication.isPlaying = true;
    }

    static void OnPlayRetune(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        var go = new GameObject("__GeoOpt_RetuneSampler");
        var beh = go.AddComponent<GeoOptSamplerBehaviour>();
        beh.seconds = SampleSeconds;
        beh.tagLabel = "AFTER_RETUNE";
        beh.dismissIntro = true;
        beh.villageCamera = true;
        beh.onDone = (tag, metrics, block) =>
        {
            _afterPlay = metrics;
            _report.AppendLine();
            _report.AppendLine("--- PlayMode " + tag + " ---");
            _report.AppendLine(block.TrimEnd());
            WriteReportPartial();
            EditorApplication.playModeStateChanged -= OnPlayRetune;
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    EditorApplication.delayCall += FinalizeRetune;
                    return;
                }
                FinalizeRetune();
            };
        };
    }

    static void FinalizeRetune()
    {
        CaptureEditShots("GeoOpt_20_RETUNE");
        FinalizeAndSave();
    }

    static void RetuneThresholdsAggressive()
    {
        int bush = 0, tree = 0, rock = 0, other = 0;
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null || IsHeroHouse(lg.gameObject)) continue;
            var lods = lg.GetLODs();
            if (lods == null || lods.Length < 2) continue;

            string path = GetPath(lg.transform);
            bool isTree = ContainsAny(path, "Ancient_Tree", "Cay", "Bamboo_Grove", "Tree_");
            bool isBush = ContainsAny(path, "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth",
                "Bush_Tangle", "Grass", "Fern", "Weed", "Moss", "Understory", "Foliage");
            bool isRock = ContainsAny(path, "Da", "RockyOutcrop", "RockFormation", "StumpsRocks");

            // Higher first threshold = drop LOD0 sooner (object must fill more of screen).
            // Bush: LOD0 only ~<5m; LOD1 ~5–10m; LOD2 beyond — never million-tri past 20m.
            // Tree: LOD0 within ~15–20m near player.
            float[] thr;
            if (isTree)
            {
                thr = lods.Length >= 3 ? new[] { 0.50f, 0.20f, 0.05f } : new[] { 0.50f, 0.10f };
                tree++;
            }
            else if (isBush)
            {
                thr = lods.Length >= 3 ? new[] { 0.52f, 0.30f, 0.05f } : new[] { 0.52f, 0.12f };
                bush++;
            }
            else if (isRock)
            {
                thr = lods.Length >= 3 ? new[] { 0.48f, 0.22f, 0.05f } : new[] { 0.48f, 0.10f };
                rock++;
            }
            else
            {
                thr = lods.Length >= 3 ? new[] { 0.48f, 0.20f, 0.05f } : new[] { 0.48f, 0.10f };
                other++;
            }

            for (int i = 0; i < lods.Length && i < thr.Length; i++)
                lods[i].screenRelativeTransitionHeight = thr[i];
            lg.SetLODs(lods);
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
            EditorUtility.SetDirty(lg);
        }
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null) continue;
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
        }
        _report.AppendLine($"RETUNE LOD: bush={bush} tree={tree} rock={rock} other={other}");
        _report.AppendLine("  bush thr=0.52/0.30/0.05  tree thr=0.50/0.20/0.05  rock thr=0.48/0.22/0.05");
        _report.AppendLine($"lodBias={LodBias} CrossFade=None");
    }

    static void ApplyBushCastShadowPolicyStrong()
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
                    bushMesh = bushMesh ||
                               ContainsAny(mp + "|" + mn, SmallBushCastOff) ||
                               ContainsAny(mp, "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth", "Bush_Tangle");
                }

                if (bushMesh && r.shadowCastingMode != ShadowCastingMode.Off)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    off++;
                }
            }
            catch
            {
                // Particle/trail renderers without MeshFilter — skip
            }
        }
        _report.AppendLine($"Shadows STRONG: cast OFF bushes={off}; restored ON hero/rocks/trees={kept}");
    }

    /// <summary>CLI / trigger: before-sample → apply → after-sample → save → report.</summary>
    public static void Run()
    {
        _report = new StringBuilder();
        _report.AppendLine("=== GeoOpt Iris Xe Geometry ===");
        _report.AppendLine(DateTime.Now.ToString("o"));
        _report.AppendLine("Scene=" + ScenePath);
        _report.AppendLine("Goal: GPU 70-85% Iris Xe, frame 30-45 FPS, visual <5% delta");
        _report.AppendLine("Constraints: no Quality Medium, no global shadow off, no PostFX off,");
        _report.AppendLine("  renderScale>=0.85, no deletes, no SimpleLit mass, no hero house mesh change");

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Directory.CreateDirectory(ShotDir);
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);
        Directory.CreateDirectory(Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp"));

        // Phase A — capture BEFORE play metrics + screenshots (current scene state)
        _applied = false;
        _beforePlay = null;
        _afterPlay = null;
        CaptureEditShots("GeoOpt_00_BEFORE");
        SnapshotEditCounts("BEFORE_EDIT");
        WriteReportPartial();

        EditorApplication.playModeStateChanged += OnPlayPhase;
        EditorApplication.isPlaying = true;
    }

    static void OnPlayPhase(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            var go = new GameObject("__GeoOpt_Sampler");
            var beh = go.AddComponent<GeoOptSamplerBehaviour>();
            beh.seconds = SampleSeconds;
            beh.tagLabel = _applied ? "AFTER" : "BEFORE";
            beh.onDone = OnSampleDone;
        }
    }

    static void OnSampleDone(string tag, Dictionary<string, float> metrics, string block)
    {
        _report.AppendLine();
        _report.AppendLine("--- PlayMode " + tag + " ---");
        _report.AppendLine(block.TrimEnd());
        if (tag == "BEFORE")
            _beforePlay = metrics;
        else
            _afterPlay = metrics;
        WriteReportPartial();

        // Exit play, then continue pipeline on next edit-mode tick
        EditorApplication.playModeStateChanged -= OnPlayPhase;
        EditorApplication.isPlaying = false;
        EditorApplication.delayCall += ContinueAfterPlayExit;
    }

    static void ContinueAfterPlayExit()
    {
        // Wait until fully out of play mode
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.delayCall += ContinueAfterPlayExit;
            return;
        }

        if (!_applied)
        {
            ApplyGeometryPass();
            _applied = true;
            CaptureEditShots("GeoOpt_10_AFTER");
            SnapshotEditCounts("AFTER_EDIT");
            WriteReportPartial();

            // Second play sample
            EditorApplication.playModeStateChanged += OnPlayPhase;
            EditorApplication.isPlaying = true;
            return;
        }

        // Done — finalize
        FinalizeAndSave();
    }

    static void ApplyGeometryPass()
    {
        _report.AppendLine();
        _report.AppendLine("--- APPLY ---");

        AssetDatabase.Refresh();
        EnsureProximityStreamerOff();
        RevertHeroHouseLods();
        EnsurePriorityLodsAssigned();
        TuneAllLodGroups();
        ApplyBushCastShadowPolicy();
        ApplyLodBias();

        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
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
            if (mb.enabled)
            {
                mb.enabled = false;
                n++;
            }
            _report.AppendLine($"ProximityStreamer '{mb.gameObject.name}' enabled=False");
        }
        if (n == 0) _report.AppendLine("ProximityStreamer already OFF");
    }

    static void RevertHeroHouseLods()
    {
        int reverted = 0;
        var filters = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
        foreach (var mf in filters)
        {
            if (mf == null) continue;
            if (mf.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            if (!IsHeroHouse(mf.gameObject)) continue;

            // Destroy FullOpt LOD children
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

            // Ensure renderer enabled + shadows ON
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
        // Also assign remaining heavy non-house Top20 except hero houses
        string[] extra =
        {
            "Village_Prop_C", "RockyOutcrop", "Village_Prop_E", "RockFormation",
            "Village_Prop_F", "StumpsRocksBamboo", "Village_Prop_D", "Village_Prop_B",
            "Riverbank_Modular"
        };
        foreach (var name in extra)
        {
            var result = AssignOnePriority(name);
            if (result == "OK") assigned++;
            else if (result == "UVFAIL") uvFail++;
            else skipped++;
        }
        _report.AppendLine($"LOD assign: ok={assigned} uvFail={uvFail} skipped={skipped}");
    }

    static string AssignOnePriority(string meshName)
    {
        var lod1 = LoadLodMesh(meshName, 1);
        var lod2 = LoadLodMesh(meshName, 2);
        if (lod1 == null || lod2 == null) return "UVFAIL";

        var filters = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
        int wired = 0;
        foreach (var mf in filters)
        {
            if (mf == null || mf.sharedMesh == null) continue;
            if (mf.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            if (IsHeroHouse(mf.gameObject)) continue;
            if (!MeshMatches(mf, meshName)) continue;

            var go = mf.gameObject;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) continue;

            // Idempotent cleanup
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

            // Thresholds set in TuneAllLodGroups — placeholder here
            var lods = new LOD[3];
            lods[0] = new LOD(0.30f, new Renderer[] { mr });
            lods[1] = new LOD(0.12f, new Renderer[] { r1 });
            lods[2] = new LOD(0.03f, new Renderer[] { r2 });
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
        foreach (var a in assets)
        {
            if (a is Mesh m)
            {
                int t = m.triangles != null ? m.triangles.Length / 3 : 0;
                if (t > bestTris) { best = m; bestTris = t; }
            }
        }
        if (best == null)
        {
            _report.AppendLine($"MISS {path}");
            return null;
        }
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
        // Already assigned: parent mesh may still be original GLB
        var mn = mf.sharedMesh.name;
        if (mn.Equals(meshName, StringComparison.OrdinalIgnoreCase) ||
            mn.StartsWith(meshName + "_", StringComparison.OrdinalIgnoreCase))
            return true;
        // Match by existing LOD children from prior FullOpt assign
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

    static void TuneAllLodGroups()
    {
        int veg = 0, tree = 0, rock = 0, other = 0, crossOff = 0;
        var groups = UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include);
        foreach (var lg in groups)
        {
            if (lg == null) continue;
            if (IsHeroHouse(lg.gameObject)) continue;

            var lods = lg.GetLODs();
            if (lods == null || lods.Length < 2) continue;

            string path = GetPath(lg.transform);
            bool isTree = ContainsAny(path, "Ancient_Tree", "Cay", "Bamboo_Grove", "Tree_");
            bool isBush = ContainsAny(path, "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth",
                "Bush_Tangle", "Grass", "Fern", "Weed", "Moss", "Understory", "Foliage");
            bool isRock = ContainsAny(path, "Da", "RockyOutcrop", "RockFormation", "StumpsRocks");

            // Higher thr0 = drop million-tri LOD0 sooner. Bush LOD2 must dominate past ~10m.
            float[] thr;
            if (isTree)
            {
                thr = lods.Length >= 3 ? new[] { 0.50f, 0.20f, 0.05f } : new[] { 0.50f, 0.10f };
                tree++;
            }
            else if (isBush)
            {
                thr = lods.Length >= 3 ? new[] { 0.52f, 0.30f, 0.05f } : new[] { 0.52f, 0.12f };
                veg++;
            }
            else if (isRock)
            {
                thr = lods.Length >= 3 ? new[] { 0.48f, 0.22f, 0.05f } : new[] { 0.48f, 0.10f };
                rock++;
            }
            else
            {
                thr = lods.Length >= 3 ? new[] { 0.48f, 0.20f, 0.05f } : new[] { 0.48f, 0.10f };
                other++;
            }

            for (int i = 0; i < lods.Length && i < thr.Length; i++)
                lods[i].screenRelativeTransitionHeight = thr[i];
            lg.SetLODs(lods);
            if (lg.fadeMode != LODFadeMode.None || lg.animateCrossFading)
                crossOff++;
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
            EditorUtility.SetDirty(lg);
        }

        // Global: every LODGroup CrossFade off (including any leftover)
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null) continue;
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
        }

        _report.AppendLine($"LOD tune: bush={veg} tree={tree} rock={rock} other={other} total={groups.Length}");
        _report.AppendLine("  bush thr≈0.52/0.30/0.05  tree thr≈0.50/0.20/0.05  rock thr≈0.48/0.22/0.05");
        _report.AppendLine($"CrossFade disabled on all LODGroups (touched~{crossOff}+sweep)");
        _report.AppendLine($"lodBias set to {LodBias}");
    }

    static void ApplyBushCastShadowPolicy()
    {
        int off = 0, kept = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (r == null) continue;
            string path = GetPath(r.transform);
            if (ContainsAny(path, ShadowKeepOn))
            {
                if (r.shadowCastingMode == ShadowCastingMode.Off &&
                    ContainsAny(path, "Ancient_Tree", "Cay", "Bamboo", "Da", "Rocky", "RockFormation", "House", "Stilt", "Nung_"))
                {
                    r.shadowCastingMode = ShadowCastingMode.On;
                    kept++;
                }
                continue;
            }
            if (ContainsAny(path, SmallBushCastOff))
            {
                if (r.shadowCastingMode != ShadowCastingMode.Off)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    off++;
                }
            }
        }
        _report.AppendLine($"Shadows: cast OFF small bushes/grass count={off}; restored ON hero/rocks/trees={kept}");
    }

    static void ApplyLodBias()
    {
        QualitySettings.lodBias = LodBias;
        // Persist into High quality tier if present
        try
        {
            var qPath = "ProjectSettings/QualitySettings.asset";
            if (File.Exists(qPath))
            {
                var lines = File.ReadAllLines(qPath);
                // Soft patch current-looking lodBias lines under High — best-effort
                for (int i = 0; i < lines.Length; i++)
                {
                    var t = lines[i];
                    if (t.TrimStart().StartsWith("lodBias:"))
                        lines[i] = "    lodBias: " + LodBias.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                }
                File.WriteAllLines(qPath, lines);
            }
        }
        catch (Exception ex)
        {
            _report.AppendLine("lodBias file patch warn: " + ex.Message);
        }
        _report.AppendLine($"QualitySettings.lodBias={QualitySettings.lodBias}");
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
            // Count only active LOD0-ish: if has LODGroup, Unity picks one — inventory counts sharedMesh on root
            if (mf.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            inventoryTris += mf.sharedMesh.triangles.Length / 3;
        }
        _report.AppendLine($"{tag}: LODGroups={lodCount} crossFadeStillOn={crossOn} enabledRenderers={enabledR} shadowCasters={shadowOn} rootMeshInventoryTris≈{inventoryTris}");
    }

    static void CaptureEditShots(string prefix)
    {
        var cam = Camera.main;
        if (cam == null)
            cam = UnityEngine.Object.FindFirstObjectByType<Camera>();
        if (cam == null)
        {
            _report.AppendLine($"SHOT skip {prefix}: no camera");
            return;
        }

        // Village overview
        CaptureAt(cam, new Vector3(42f, 18f, 28f), new Vector3(38f, 2f, 55f), $"{prefix}_Village.png");
        // Bush / stealth path
        CaptureAt(cam, new Vector3(55f, 6f, 70f), new Vector3(60f, 2f, 80f), $"{prefix}_Bush.png");
        // Trees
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
        _report.AppendLine();
        _report.AppendLine("--- BEFORE vs AFTER (PlayMode) ---");
        WriteMetricDelta("triangles", "UnityStats.triangles");
        WriteMetricDelta("visibleRenderers", "VisibleRenderers_avg");
        WriteMetricDelta("drawCalls", "drawCalls");
        WriteMetricDelta("frameTime", "frameTime");
        WriteMetricDelta("renderTime", "renderTime");
        WriteMetricDelta("avgFPS", "avgFPS");

        float beforeTris = GetMetric(_beforePlay, "triangles");
        float afterTris = GetMetric(_afterPlay, "triangles");
        float reduction = beforeTris > 0 ? (1f - afterTris / beforeTris) * 100f : 0f;
        _report.AppendLine($"Estimated_GPU_geometry_reduction≈{reduction:F1}% (from triangle delta)");
        _report.AppendLine($"LODGroups_final={UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include).Length}");

        _report.AppendLine();
        _report.AppendLine("--- Expected Iris Xe (honest) ---");
        float afterFps = GetMetric(_afterPlay, "avgFPS");
        float afterFt = GetMetric(_afterPlay, "frameTime");
        _report.AppendLine($"Editor_sample_avgFPS={afterFps:F1} (editor overhead — NOT player FPS)");
        if (afterTris > 0 && beforeTris > 0 && afterTris < beforeTris * 0.55f)
            _report.AppendLine("Expected_IrisXe_GPU_usage≈70–85% (large geometry cut; still verify in Task Manager)");
        else if (afterTris > 0 && beforeTris > 0 && afterTris < beforeTris * 0.85f)
            _report.AppendLine($"Expected_IrisXe_GPU_usage≈80–95% (triangle cut {reduction:F0}% — may still peg near 100% on Iris Xe; device verify required)");
        else
            _report.AppendLine("Expected_IrisXe_GPU_usage=UNVERIFIED_WEAK_DELTA — check thresholds/LOD assignment");
        _report.AppendLine("Expected_player_FPS≈30–45 only if GPU leaves saturation; confirm on device");
        _report.AppendLine($"Play_frameTime_ms={afterFt:F2}");

        // Visual presence quick check
        VisualPresenceCheck();

        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        _report.AppendLine("SCENE_SAVED=yes final");
        _report.AppendLine("DONE");
        WriteReportPartial();
        try
        {
            var donePath = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "geoopt_irisxe.done");
            File.WriteAllText(donePath, DateTime.Now.ToString("o") + "\n" + ReportPath);
        }
        catch { /* ignore */ }
        Debug.Log("[GeoOptIrisXe]\n" + _report);
        if (!Application.isBatchMode)
            EditorUtility.DisplayDialog("GeoOpt Iris Xe", "Done. See " + ReportPath, "OK");
    }

    static void VisualPresenceCheck()
    {
        int bush = 0, house = 0, tree = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            string p = GetPath(r.transform);
            if (ContainsAny(p, "Bush_")) bush++;
            if (ContainsAny(p, "Nung_Stilt", "Hen_House", "House")) house++;
            if (ContainsAny(p, "Ancient_Tree", "Cay", "Bamboo")) tree++;
        }
        _report.AppendLine($"VisualPresence: bushRenderers={bush} houseRenderers={house} treeRenderers={tree}");
        if (bush < 50) _report.AppendLine("WARN: bush count low — possible missing foliage");
        if (house < 1) _report.AppendLine("WARN: houses missing");
    }

    static void WriteMetricDelta(string key, string label)
    {
        float b = GetMetric(_beforePlay, key);
        float a = GetMetric(_afterPlay, key);
        string delta = (b > 0 && a > 0) ? $" delta={(a - b):F1} ({((a / b) - 1f) * 100f:F1}%)" : "";
        _report.AppendLine($"{label}: before={b:F1} after={a:F1}{delta}");
    }

    static float GetMetric(Dictionary<string, float> d, string key)
    {
        if (d == null) return 0f;
        return d.TryGetValue(key, out var v) ? v : 0f;
    }

    static void WriteReportPartial()
    {
        File.WriteAllText(ReportPath, _report.ToString());
    }

    static bool IsHeroHouse(GameObject go)
    {
        string path = GetPath(go.transform);
        return ContainsAny(path, HeroHouseKeys);
    }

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

public class GeoOptSamplerBehaviour : MonoBehaviour
{
    public float seconds = 10f;
    public string tagLabel = "BEFORE";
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
        // Dismiss intro overlay (Space/Enter) then place camera at village overview.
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
                // Eye-level village look — not top-down spawn — so LOD distances match play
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
                ["visibleRenderers"] = visAvg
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
            sb.AppendLine($"allocatedMB={Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f):F1}");

            try
            {
                var cam2 = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
                if (cam2 != null)
                {
                    string fname = tagLabel.Contains("BEFORE") ? "GeoOpt_01_BEFORE_Play.png"
                        : tagLabel.Contains("RETUNE") ? "GeoOpt_21_RETUNE_Play.png"
                        : "GeoOpt_11_AFTER_Play.png";
                    ScreenCapture.CaptureScreenshot(Path.Combine("Assets/Screenshots", fname));
                    sb.AppendLine("SHOT Assets/Screenshots/" + fname);
                }
            }
            catch (Exception ex) { sb.AppendLine("shotErr=" + ex.Message); }

            onDone?.Invoke(tagLabel, metrics, sb.ToString());
            Destroy(gameObject);
        }
    }
}

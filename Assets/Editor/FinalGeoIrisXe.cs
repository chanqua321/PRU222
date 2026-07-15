using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Final Geo for Iris Xe (i7-1255U): aggressive tris cut, visual ~75–85% OK.
/// UV-safe LOD only, ProximityStreamer 35/40m decorative, maxLOD=2, shadows trimmed.
/// Menu: Kim Dong/FinalGeo/Iris Xe Aggressive
/// Trigger: Temp/finalgeo_irisxe.trigger
/// </summary>
public static class FinalGeoIrisXe
{
    const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    const string LodRoot = "Assets/Models/Generated/LOD_UVSafe";
    const string ReportPath = "Assets/Editor/DeepAudit/FinalGeo_Tris_Report.txt";
    const string ShotDir = "Assets/Screenshots";
    const string MarkerChild = "__FullOpt_LOD";
    const float LodBias = 0.75f;
    const float FovDeg = 60f;
    const float SampleSeconds = 10f;

    // LOD1 by ~10–12m, LOD2 by ~20–25m (screen-relative via Thr).
    static readonly float[] BushMeters = { 10f, 22f, 38f };
    static readonly float[] TreeMeters = { 12f, 25f, 45f };
    static readonly float[] RockMeters = { 10f, 22f, 40f };

    static readonly string[] PriorityMeshes =
    {
        "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth_A", "Bush_Stealth_B",
        "Cay", "Ancient_Tree", "Da", "Bamboo_Grove", "Bush_Tangle",
        "Village_Prop_C", "RockyOutcrop", "Village_Prop_E", "RockFormation",
        "Village_Prop_F", "StumpsRocksBamboo", "Village_Prop_D", "Village_Prop_B"
    };

    static readonly string[] HeroKeys =
    {
        "Nung_Stilt", "Hen_House", "CanBo", "ThapCanh", "ChoiCanh", "Bridge", "Buffalo", "Trau"
    };

    static readonly string TriggerPath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "finalgeo_irisxe.trigger");
    static readonly string DonePath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "finalgeo_irisxe.done");

    static bool _watching;
    static StringBuilder _report;
    static bool _applied;
    static bool _doBuild = true;
    static Dictionary<string, float> _before;
    static Dictionary<string, float> _after;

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

    [MenuItem("Kim Dong/FinalGeo/Iris Xe Aggressive", priority = 1)]
    public static void RunFromMenu()
    {
        _doBuild = true;
        Run();
    }

    [MenuItem("Kim Dong/FinalGeo/Apply Only (no build)", priority = 2)]
    public static void RunApplyOnly()
    {
        _doBuild = false;
        Run();
    }

    public static void Run()
    {
        _report = new StringBuilder();
        _report.AppendLine("=== FinalGeo Iris Xe Aggressive ===");
        _report.AppendLine(DateTime.Now.ToString("o"));
        _report.AppendLine("Target: i7-1255U + Iris Xe + 24GB | village ~30+ FPS | tris <20M if possible");
        _report.AppendLine("Visual budget: 75–85% OK (university). UV-safe LOD only. No SimpleLit mass.");
        _report.AppendLine("Scene=" + ScenePath);
        Directory.CreateDirectory(ShotDir);
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(TriggerPath)!);

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        _applied = false;
        _before = null;
        _after = null;

        try
        {
            SnapshotEdit("BEFORE_EDIT");
            WriteReport();

            // Quick play BEFORE sample
            EditorApplication.playModeStateChanged += OnPlayPhase;
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            _report.AppendLine("START_EXCEPTION: " + ex);
            WriteReport();
            File.WriteAllText(DonePath, "FAIL\n" + ex);
        }
    }

    static bool _pendingApply;
    static bool _pendingFinalize;

    static void OnPlayPhase(PlayModeStateChange st)
    {
        if (st == PlayModeStateChange.EnteredPlayMode)
        {
            if (!_applied)
                EditorApplication.delayCall += () => SamplePlay("BEFORE", afterSample: () =>
                {
                    _pendingApply = true;
                    EditorApplication.isPlaying = false;
                });
            else
                EditorApplication.delayCall += () => SamplePlay("AFTER", afterSample: () =>
                {
                    _pendingFinalize = true;
                    EditorApplication.isPlaying = false;
                });
            return;
        }
        if (st == PlayModeStateChange.EnteredEditMode)
        {
            if (_pendingApply && !_applied)
            {
                _pendingApply = false;
                EditorApplication.delayCall += () =>
                {
                    try
                    {
                        ApplyAll();
                        _applied = true;
                        SnapshotEdit("AFTER_EDIT");
                        WriteReport();
                        EditorApplication.isPlaying = true;
                    }
                    catch (Exception ex)
                    {
                        _report.AppendLine("APPLY_EXCEPTION: " + ex);
                        WriteReport();
                        File.WriteAllText(DonePath, "FAIL\n" + ex);
                        EditorApplication.playModeStateChanged -= OnPlayPhase;
                    }
                };
                return;
            }
            if (_pendingFinalize && _applied && _after != null)
            {
                _pendingFinalize = false;
                EditorApplication.playModeStateChanged -= OnPlayPhase;
                EditorApplication.delayCall += FinalizeSaveBuild;
            }
        }
    }

    static void ApplyAll()
    {
        _report.AppendLine();
        _report.AppendLine("--- APPLY ---");

        int assigned = AssignUvSafeLods();
        RetuneLodsAggressive();
        int shadowOff = ApplyShadowPolicy();
        int thinned = ThinStackedDecorative();
        int torches = TuneTorches();
        ConfigureProximityStreamer();
        EnsureQualityAndDisableSsao();
        int matFixed = VerifyAndFixMaterials();

        _report.AppendLine($"LOD_assigned_families={assigned}");
        _report.AppendLine($"shadowOff={shadowOff} thinnedDecorative={thinned} torches={torches} matFixed={matFixed}");
        _report.AppendLine($"verify stillBadSkin={CountBadSkinned()} stillBadTree={CountBadTrees()}");

        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        _report.AppendLine("SCENE_SAVED=yes after apply");
        CaptureShot("FinalGeo_AFTER_Village", "Nung_Stilt", "Hen_House", "CanBo_GiaoLien");
    }

    static int AssignUvSafeLods()
    {
        int ok = 0, uvFail = 0, skip = 0;
        foreach (var name in PriorityMeshes)
        {
            string r = AssignOne(name);
            if (r == "OK") ok++;
            else if (r == "UVFAIL") uvFail++;
            else skip++;
        }
        _report.AppendLine($"AssignUVSafe ok={ok} uvFail={uvFail} skipped={skip}");
        return ok;
    }

    static string AssignOne(string meshName)
    {
        var lod1 = LoadLodMesh(meshName, 1);
        var lod2 = LoadLodMesh(meshName, 2);
        if (lod1 == null || lod2 == null) return "UVFAIL";

        int wired = 0;
        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            if (mf.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            if (IsProtectedHero(mf.gameObject)) continue;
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
            lods[0] = new LOD(0.45f, new Renderer[] { mr });
            lods[1] = new LOD(0.20f, new Renderer[] { r1 });
            lods[2] = new LOD(0.05f, new Renderer[] { r2 });
            lodg.SetLODs(lods);
            lodg.RecalculateBounds();
            lodg.fadeMode = LODFadeMode.None;
            lodg.animateCrossFading = false;
            EditorUtility.SetDirty(lodg);
            wired++;
        }
        if (wired == 0) return "SKIP";
        _report.AppendLine($"  ASSIGNED {meshName} n={wired} lod1Tris={lod1.triangles.Length / 3} lod2Tris={lod2.triangles.Length / 3} uv1={lod1.uv.Length} uv2={lod2.uv.Length}");
        return "OK";
    }

    static Mesh LoadLodMesh(string meshName, int lod)
    {
        var path = $"{LodRoot}/{meshName}/{meshName}_LOD{lod}.glb";
        var assets = AssetDatabase.LoadAllAssetsAtPath(path);
        Mesh best = null;
        int bestTris = -1;
        if (assets == null) { _report.AppendLine("MISS " + path); return null; }
        foreach (var a in assets)
        {
            if (a is Mesh m)
            {
                int t = m.triangles != null ? m.triangles.Length / 3 : 0;
                if (t > bestTris) { best = m; bestTris = t; }
            }
        }
        if (best == null) { _report.AppendLine("MISS " + path); return null; }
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
        if (!string.IsNullOrEmpty(path) &&
            (path.IndexOf("/" + meshName + ".", StringComparison.OrdinalIgnoreCase) >= 0 ||
             path.IndexOf("/" + meshName + "/", StringComparison.OrdinalIgnoreCase) >= 0))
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
                if (cmf == null || cmf.sharedMesh == null) continue;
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
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = src.receiveShadows;
        mr.lightProbeUsage = src.lightProbeUsage;
        mr.reflectionProbeUsage = src.reflectionProbeUsage;
        mr.allowOcclusionWhenDynamic = src.allowOcclusionWhenDynamic;
        return mr;
    }

    static void RetuneLodsAggressive()
    {
        float halfTan = Mathf.Tan(0.5f * FovDeg * Mathf.Deg2Rad);
        float[] bushThr = Thr(2.5f, BushMeters, halfTan);
        float[] treeThr = Thr(10f, TreeMeters, halfTan);
        float[] rockThr = Thr(3.5f, RockMeters, halfTan);
        int bush = 0, tree = 0, rock = 0, other = 0, fadeOff = 0;

        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null) continue;
            if (IsProtectedHero(lg.gameObject)) continue;
            var lods = lg.GetLODs();
            if (lods == null || lods.Length < 2) continue;

            string path = GetPath(lg.transform);
            float[] thr;
            if (Contains(path, "Ancient_Tree") || Contains(path, "Cay") || Contains(path, "Bamboo") || Contains(path, "Restore_Tree"))
            { thr = treeThr; tree++; }
            else if (Contains(path, "Bush_"))
            { thr = bushThr; bush++; }
            else if (Contains(path, "Da") || Contains(path, "Rocky") || Contains(path, "RockFormation") || Contains(path, "StumpsRocks"))
            { thr = rockThr; rock++; }
            else
            { thr = bushThr; other++; }

            for (int i = 0; i < lods.Length && i < thr.Length; i++)
                lods[i].screenRelativeTransitionHeight = thr[i];
            lg.SetLODs(lods);
            if (lg.fadeMode != LODFadeMode.None || lg.animateCrossFading) fadeOff++;
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
            EditorUtility.SetDirty(lg);
        }

        QualitySettings.lodBias = LodBias;
        QualitySettings.maximumLODLevel = 2; // force LOD2+ as best — Iris Xe tris budget
        _report.AppendLine($"LOD tune bush={bush} tree={tree} rock={rock} other={other} crossFadeCleared={fadeOff}");
        _report.AppendLine($"  bushThr={bushThr[0]:F3}/{bushThr[1]:F3}/{bushThr[2]:F3} (~10/22/38m)");
        _report.AppendLine($"  treeThr={treeThr[0]:F3}/{treeThr[1]:F3}/{treeThr[2]:F3} (~12/25/45m)");
        _report.AppendLine($"  lodBias={LodBias} maximumLODLevel=2 CrossFade=OFF");
    }

    static float[] Thr(float refH, float[] meters, float halfTan)
    {
        var thr = new float[meters.Length];
        for (int i = 0; i < meters.Length; i++)
            thr[i] = Mathf.Clamp((refH * 0.5f) / (meters[i] * halfTan), 0.01f, 0.9f);
        return thr;
    }

    static int ApplyShadowPolicy()
    {
        string[] small =
        {
            "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth", "Bush_Tangle",
            "Grass", "Weed", "Fern", "Moss", "LeafLitter", "FallenLeaf", "Flower", "TallGrass",
            "Mushroom", "Basket", "Pot", "Fence", "FarmTool", "Firewood", "Log", "Da"
        };
        string[] keep =
        {
            "Nung_Stilt", "Hen_House", "ThapCanh", "ChoiCanh", "CanBo", "Bridge",
            "Ancient_Tree", "Cay", "Bamboo", "Buffalo", "Player", "KimDong",
            "Outpost", "Tent", "Tower", "Trau"
        };
        int off = 0, kept = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null) continue;
            string path = GetPath(r.transform);
            bool keepOn = false;
            foreach (var k in keep)
            {
                if (Contains(path, k) && !Contains(path, "Bush_")) { keepOn = true; break; }
            }
            // Near large trees keep cast ON
            if (keepOn)
            {
                if (r.shadowCastingMode == ShadowCastingMode.Off &&
                    (Contains(path, "Ancient_Tree") || Contains(path, "Cay") || Contains(path, "Bamboo") ||
                     Contains(path, "Nung_Stilt") || Contains(path, "Hen_House") || Contains(path, "Bridge")))
                {
                    r.shadowCastingMode = ShadowCastingMode.On;
                    kept++;
                    EditorUtility.SetDirty(r);
                }
                continue;
            }

            bool isSmall = false;
            foreach (var k in small)
                if (Contains(path, k)) { isSmall = true; break; }
            if (!isSmall && r.bounds.size.magnitude < 2.2f &&
                !Contains(path, "Player") && !Contains(path, "Guard") && !Contains(path, "CanBo"))
                isSmall = true;

            if (isSmall && r.shadowCastingMode != ShadowCastingMode.Off)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                off++;
                EditorUtility.SetDirty(r);
            }
        }
        _report.AppendLine($"Shadows castOFF={off} restoredON={kept}");
        return off;
    }

    static int ThinStackedDecorative()
    {
        // Keep stealth. For decorative bushes: if 3+ stacked in ~1.6m, disable extras (keep 2).
        var bushes = new List<(Renderer r, Vector3 p, float score)>();
        foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            string path = GetPath(r.transform);
            if (Contains(path, "Bush_Stealth") || Contains(path, "NupBui")) continue;
            if (!Contains(path, "Bush_Dense") && !Contains(path, "Bush_Highland") &&
                !Contains(path, "Bush_Thick") && !Contains(path, "Bush_Tangle"))
                continue;
            bushes.Add((r, r.transform.position, r.bounds.size.magnitude));
        }
        bushes.Sort((a, b) => b.score.CompareTo(a.score));
        var kept = new List<Vector3>();
        int disabled = 0;
        const float radius = 1.6f;
        foreach (var b in bushes)
        {
            int near = 0;
            foreach (var k in kept)
            {
                float dx = k.x - b.p.x;
                float dz = k.z - b.p.z;
                if (dx * dx + dz * dz <= radius * radius) near++;
            }
            if (near >= 2) // 3rd+ in same spot
            {
                b.r.enabled = false;
                disabled++;
                EditorUtility.SetDirty(b.r);
            }
            else kept.Add(b.p);
        }
        return disabled;
    }

    static int TuneTorches()
    {
        var torches = new List<Light>();
        foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (light == null || light.type == LightType.Directional) continue;
            string n = light.name.ToLowerInvariant();
            if (n.Contains("torch") || n.Contains("fire") || n.Contains("lamp") ||
                n.Contains("den") || n.Contains("lua") || n.Contains("flame"))
                torches.Add(light);
        }
        Vector3 village = new Vector3(15f, 2f, 6f);
        torches.Sort((a, b) =>
            (a.transform.position - village).sqrMagnitude.CompareTo(
                (b.transform.position - village).sqrMagnitude));
        for (int i = 0; i < torches.Count; i++)
        {
            var L = torches[i];
            L.intensity = Mathf.Min(L.intensity, 1.4f);
            if (L.range > 7f) L.range = 7f;
            L.shadows = i < 1 ? LightShadows.Soft : LightShadows.None; // max 1 shadow torch
            EditorUtility.SetDirty(L);
        }
        _report.AppendLine($"torches={torches.Count} intensityCap=1.4 rangeCap=7 shadowTorches=1");
        return torches.Count;
    }

    static void ConfigureProximityStreamer()
    {
        var ps = UnityEngine.Object.FindAnyObjectByType<PlayerProximityStreamer>(FindObjectsInactive.Include);
        if (ps == null)
        {
            var go = new GameObject("ProximityStreamer");
            ps = go.AddComponent<PlayerProximityStreamer>();
            _report.AppendLine("ProximityStreamer created");
        }

        var so = new SerializedObject(ps);
        so.FindProperty("enableRadius").floatValue = 35f;
        so.FindProperty("disableRadius").floatValue = 40f;
        so.FindProperty("mountainCullRadius").floatValue = 45f;
        so.FindProperty("scanInterval").floatValue = 0.5f;
        so.FindProperty("deactivateHeavyLeaves").boolValue = false;
        so.FindProperty("maxEnablesPerTick").intValue = 64;

        // Protect stealth / gameplay from decorative cull list via alwaysOnNameHints
        var hints = so.FindProperty("alwaysOnNameHints");
        string[] must =
        {
            "Bush_Stealth", "NupBui", "Buffalo", "Trau", "Bridge", "CanBo",
            "Nung_Stilt", "Hen_House", "ThapCanh", "ChoiCanh", "Player", "Guard"
        };
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < hints.arraySize; i++)
            existing.Add(hints.GetArrayElementAtIndex(i).stringValue);
        foreach (var m in must)
        {
            if (existing.Contains(m)) continue;
            hints.arraySize++;
            hints.GetArrayElementAtIndex(hints.arraySize - 1).stringValue = m;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        ps.enabled = true;
        EditorUtility.SetDirty(ps);
        _report.AppendLine("ProximityStreamer enabled=True enable=35 disable=40 mountain=45 (stealth/houses/NPC protected)");
    }

    static void EnsureQualityAndDisableSsao()
    {
        QualitySettings.shadowDistance = 32f;
        // Soft shadows — fully qualify to avoid URP ShadowQuality ambiguity
        QualitySettings.shadows = (UnityEngine.ShadowQuality)2; // All
        QualitySettings.antiAliasing = 2;
        QualitySettings.lodBias = LodBias;
        QualitySettings.maximumLODLevel = 2;
        QualitySettings.vSyncCount = 0;

        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/KimDong_URP.asset");
        if (urp == null)
        {
            var guids = AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset");
            if (guids != null && guids.Length > 0)
                urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }
        if (urp != null)
        {
            urp.renderScale = 0.85f;
            urp.shadowDistance = 32f;
            EditorUtility.SetDirty(urp);
            _report.AppendLine($"URP renderScale={urp.renderScale} shadowDistance={urp.shadowDistance} MSAA=2 Soft=ON PostFX=ON");
        }

        int ssaoOff = 0;
        // Disable SSAO on URP renderer data features
        var rGuids = AssetDatabase.FindAssets("t:UniversalRendererData");
        foreach (var g in rGuids)
        {
            var path = AssetDatabase.GUIDToAssetPath(g);
            var data = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
            if (data == null) continue;
            var so = new SerializedObject(data);
            var features = so.FindProperty("m_RendererFeatures");
            if (features == null || !features.isArray) continue;
            for (int i = 0; i < features.arraySize; i++)
            {
                var feat = features.GetArrayElementAtIndex(i).objectReferenceValue;
                if (feat == null) continue;
                string tn = feat.GetType().Name;
                if (tn.IndexOf("SSAO", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tn.IndexOf("ScreenSpaceAmbientOcclusion", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var fso = new SerializedObject(feat);
                    var active = fso.FindProperty("m_Active");
                    if (active != null && active.boolValue)
                    {
                        active.boolValue = false;
                        fso.ApplyModifiedPropertiesWithoutUndo();
                        ssaoOff++;
                        EditorUtility.SetDirty(feat);
                    }
                }
            }
        }

        // Also strip SSAO from volumes if present
        foreach (var vol in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsInactive.Include))
        {
            if (vol?.profile == null) continue;
            foreach (var c in vol.profile.components)
            {
                if (c == null) continue;
                string cn = c.GetType().Name;
                if (cn.IndexOf("AmbientOcclusion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    cn.IndexOf("SSAO", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    c.active = false;
                    ssaoOff++;
                    EditorUtility.SetDirty(vol.profile);
                }
            }
        }
        _report.AppendLine($"SSAO disabled features/volumes touched={ssaoOff}");
        _report.AppendLine($"Quality shadowDistance=32 lodBias={LodBias} maxLOD=2 vSync=0");
    }

    static int VerifyAndFixMaterials()
    {
        int fixedN = 0;
        // Restore tree mats from source GLBs if bush mats leaked
        var src = new Dictionary<string, Material[]>(StringComparer.OrdinalIgnoreCase);
        TryLoadMats(src, "Cay", "Assets/Models/Environment/Cay.glb");
        TryLoadMats(src, "Ancient_Tree", "Assets/Models/MapComplete/Ancient_Tree.glb");
        TryLoadMats(src, "Bamboo_Grove", "Assets/Models/MapComplete/Bamboo_Grove.glb");

        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null) continue;
            string path = GetPath(r.transform);
            string family = null;
            if (Contains(path, "Bamboo")) family = "Bamboo_Grove";
            else if (Contains(path, "Ancient_Tree") || Contains(path, "Restore_Tree")) family = "Ancient_Tree";
            else if (Contains(path, "Cay")) family = "Cay";
            if (family == null || !src.TryGetValue(family, out var mats)) continue;
            if (!HasBushMat(r.sharedMaterials)) continue;
            r.sharedMaterials = mats;
            EditorUtility.SetDirty(r);
            fixedN++;
        }

        // Characters: never bush mats
        foreach (var r in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include))
        {
            if (r == null) continue;
            string path = GetPath(r.transform);
            if (!Contains(path, "Player") && !Contains(path, "KimDong") && !Contains(path, "CanBo") &&
                !Contains(path, "Guard"))
                continue;
            if (!HasBushMat(r.sharedMaterials)) continue;
            // leave materials but log — ForceCharacterMaterials lives in DualFix; here we only flag
            _report.AppendLine("WARN bush-mat on character: " + path);
        }
        return fixedN;
    }

    static void TryLoadMats(Dictionary<string, Material[]> map, string key, string glb)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(glb);
        if (go == null) return;
        var mr = go.GetComponentInChildren<MeshRenderer>(true);
        if (mr?.sharedMaterials == null || mr.sharedMaterials.Length == 0) return;
        map[key] = mr.sharedMaterials;
    }

    static bool HasBushMat(Material[] mats)
    {
        if (mats == null) return false;
        foreach (var m in mats)
        {
            if (m == null) continue;
            string p = AssetDatabase.GetAssetPath(m) + "|" + m.name;
            if (Contains(p, "Bush_") || Contains(p, "MapComplete/Bush")) return true;
        }
        return false;
    }

    static int CountBadSkinned()
    {
        int bad = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include))
        {
            if (r == null) continue;
            string path = GetPath(r.transform);
            if (!Contains(path, "Player") && !Contains(path, "KimDong") && !Contains(path, "CanBo") &&
                !Contains(path, "Guard"))
                continue;
            if (HasBushMat(r.sharedMaterials)) bad++;
        }
        return bad;
    }

    static int CountBadTrees()
    {
        int bad = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null || r is SkinnedMeshRenderer) continue;
            string path = GetPath(r.transform);
            if (!Contains(path, "Cay") && !Contains(path, "Ancient_Tree") && !Contains(path, "Bamboo"))
                continue;
            if (HasBushMat(r.sharedMaterials)) bad++;
        }
        return bad;
    }

    static void SamplePlay(string tag, Action afterSample)
    {
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlaying) return;
            DismissIntroIfAny();
            float t0 = Time.realtimeSinceStartup;
            int frames = 0;
            float sumDt = 0f;
            long sumTris = 0;
            int sumDc = 0;
            float sumVis = 0f;

            void Tick()
            {
                if (!EditorApplication.isPlaying)
                {
                    EditorApplication.update -= Tick;
                    return;
                }
                float dt = Time.unscaledDeltaTime;
                if (dt > 0f && dt < 2f)
                {
                    frames++;
                    sumDt += dt;
                    sumTris += UnityEditor.UnityStats.triangles;
                    sumDc += UnityEditor.UnityStats.drawCalls;
                    int vis = 0;
                    foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
                        if (r != null && r.enabled && r.isVisible) vis++;
                    sumVis += vis;
                }
                if (Time.realtimeSinceStartup - t0 >= SampleSeconds && frames >= 5)
                {
                    EditorApplication.update -= Tick;
                    float avgDt = sumDt / Mathf.Max(1, frames);
                    float fps = avgDt > 0f ? 1f / avgDt : 0f;
                    var dict = new Dictionary<string, float>
                    {
                        { "avgFPS", fps },
                        { "avgMs", avgDt * 1000f },
                        { "triangles", sumTris / (float)Mathf.Max(1, frames) },
                        { "drawCalls", sumDc / (float)Mathf.Max(1, frames) },
                        { "visible", sumVis / Mathf.Max(1, frames) },
                        { "frames", frames },
                    };
                    if (tag == "BEFORE") _before = dict;
                    else _after = dict;

                    _report.AppendLine();
                    _report.AppendLine($"--- PlayMode {tag} ---");
                    _report.AppendLine($"frames={frames} avgFPS={fps:F2} avgMs={avgDt * 1000f:F1}");
                    _report.AppendLine($"UnityStats.triangles≈{dict["triangles"]:F0}");
                    _report.AppendLine($"UnityStats.drawCalls≈{dict["drawCalls"]:F0}");
                    _report.AppendLine($"VisibleRenderers_avg≈{dict["visible"]:F0}");
                    CaptureShot("FinalGeo_" + tag + "_Play", "Nung_Stilt", "Hen_House");
                    WriteReport();
                    afterSample?.Invoke();
                }
            }
            EditorApplication.update += Tick;
        };
    }

    static void DismissIntroIfAny()
    {
        try
        {
            foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude))
            {
                if (mb == null) continue;
                string n = mb.GetType().Name;
                if (n.IndexOf("Intro", StringComparison.OrdinalIgnoreCase) < 0 &&
                    n.IndexOf("Cutscene", StringComparison.OrdinalIgnoreCase) < 0 &&
                    n.IndexOf("Cinematic", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                var m = mb.GetType().GetMethod("Skip", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                     ?? mb.GetType().GetMethod("Dismiss", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                     ?? mb.GetType().GetMethod("ForceEnd", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (m != null && m.GetParameters().Length == 0) m.Invoke(mb, null);
                // disable blocking canvases
                var canvas = mb.GetComponentInChildren<Canvas>(true);
                if (canvas != null && canvas.gameObject.activeSelf) canvas.gameObject.SetActive(false);
            }
        }
        catch { /* best-effort */ }
    }

    static void FinalizeSaveBuild()
    {
        _report.AppendLine();
        _report.AppendLine("--- BEFORE vs AFTER ---");
        WriteDelta("avgFPS");
        WriteDelta("triangles");
        WriteDelta("drawCalls");
        WriteDelta("visible");

        CaptureShot("FinalGeo_FINAL_Village", "Nung_Stilt", "Hen_House", "CanBo_GiaoLien");
        CaptureShot("FinalGeo_FINAL_Bush", "Bush_Stealth_A", "Bush_Dense");
        CaptureShot("FinalGeo_FINAL_Player", "Player_KimDong");

        _report.AppendLine($"verify_final stillBadSkin={CountBadSkinned()} stillBadTree={CountBadTrees()}");
        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        _report.AppendLine("SCENE_SAVED=yes final");

        float fps = _after != null && _after.ContainsKey("avgFPS") ? _after["avgFPS"] : -1f;
        float tris = _after != null && _after.ContainsKey("triangles") ? _after["triangles"] : -1f;
        _report.AppendLine();
        _report.AppendLine("--- HONEST Iris Xe (i7-1255U) ---");
        _report.AppendLine("Editor Play Mode FPS is NOT player FPS (editor overhead). Prefer standalone exe.");
        if (tris > 0 && tris < 20_000_000f)
            _report.AppendLine($"Tris≈{tris:F0} < 20M target — good geometry budget for Iris Xe.");
        else if (tris > 0)
            _report.AppendLine($"Tris≈{tris:F0} still above 20M — dense village may hitch; exe usually better than Editor.");
        if (fps >= 25f)
            _report.AppendLine($"Editor sample ~{fps:F1} FPS — standalone likely closer to 30+ in quieter camera angles.");
        else
            _report.AppendLine($"Editor sample ~{fps:F1} FPS — expect better in Build/Windows/KimDong.exe (no editor tax).");
        _report.AppendLine("Expect: village walk ~25–40 FPS; looking into dense bush walls may dip. Visual ~75–85%.");

        if (_doBuild)
        {
            try
            {
                KimDongBuild.BuildWindows();
                _report.AppendLine("BUILD=OK path=D:/KD/Build/Windows/KimDong.exe");
            }
            catch (Exception ex)
            {
                _report.AppendLine("BUILD_EXCEPTION: " + ex.Message);
            }
        }

        WriteReport();
        File.WriteAllText(DonePath, _report.ToString());
        Debug.Log("[FinalGeo] DONE — " + ReportPath);
    }

    static void WriteDelta(string key)
    {
        float b = _before != null && _before.ContainsKey(key) ? _before[key] : -1f;
        float a = _after != null && _after.ContainsKey(key) ? _after[key] : -1f;
        if (b < 0 || a < 0) { _report.AppendLine($"{key}: before={b} after={a}"); return; }
        float d = a - b;
        float pct = b > 0.001f ? 100f * d / b : 0f;
        _report.AppendLine($"{key}: before={b:F1} after={a:F1} delta={d:F1} ({pct:F1}%)");
    }

    static void SnapshotEdit(string tag)
    {
        int lods = UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include).Length;
        int fade = 0;
        foreach (var g in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
            if (g != null && g.fadeMode != LODFadeMode.None) fade++;
        int en = 0;
        long sum = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (r == null || !r.enabled) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null) continue; // Unity fake-null — do not use ?.
            Mesh mesh = mf.sharedMesh;
            if (mesh == null) continue;
            if (r.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            en++;
            sum += mesh.triangles.Length / 3;
        }
        var ps = UnityEngine.Object.FindAnyObjectByType<PlayerProximityStreamer>(FindObjectsInactive.Include);
        _report.AppendLine($"{tag}: LODGroups={lods} crossFadeOn={fade} enabledMF={en} inventoryTris≈{sum} lodBias={QualitySettings.lodBias} maxLOD={QualitySettings.maximumLODLevel} PS={(ps != null ? ps.enabled.ToString() : "null")}");
    }

    static void CaptureShot(string file, params string[] targets)
    {
        try
        {
            string name = targets != null && targets.Length > 0 ? targets[0] : null;
            GameObject go = null;
            if (!string.IsNullOrEmpty(name)) go = GameObject.Find(name);
            if (go == null && targets != null)
            {
                foreach (var t in targets)
                {
                    foreach (var tr in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
                    {
                        if (tr != null && Contains(tr.name, t)) { go = tr.gameObject; break; }
                    }
                    if (go != null) break;
                }
            }
            var cam = Camera.main;
            if (cam == null || go == null) return;
            Bounds b = new Bounds(go.transform.position, Vector3.one * 4f);
            var r = go.GetComponentInChildren<Renderer>();
            if (r != null) b = r.bounds;
            Vector3 center = b.center;
            float rad = Mathf.Max(b.extents.magnitude, 3f);
            cam.transform.position = center + new Vector3(rad * 1.4f, rad * 0.7f, rad * 1.4f);
            cam.transform.LookAt(center);
            string path = $"{ShotDir}/{file}.png";
            ScreenCapture.CaptureScreenshot(path);
            _report.AppendLine("SHOT " + path);
        }
        catch (Exception ex)
        {
            _report.AppendLine("SHOT_WARN: " + ex.Message);
        }
    }

    static bool IsProtectedHero(GameObject go)
    {
        string path = GetPath(go.transform);
        foreach (var k in HeroKeys)
            if (Contains(path, k)) return true;
        return false;
    }

    static string GetPath(Transform t)
    {
        var p = t.name;
        while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }

    static bool Contains(string hay, string needle) =>
        !string.IsNullOrEmpty(hay) && hay.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

    static void WriteReport()
    {
        File.WriteAllText(ReportPath, _report.ToString());
        AssetDatabase.Refresh();
    }
}

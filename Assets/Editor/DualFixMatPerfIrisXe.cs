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
/// Urgent dual fix: restore character/tree materials (bush merge damage) + aggressive Iris Xe opts.
/// Menu: Kim Dong/DualFix/Run Mat+Perf Level1
/// Trigger: Temp/dualfix_matperf.trigger
/// </summary>
public static class DualFixMatPerfIrisXe
{
    const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    const string ReportPath = "Assets/Editor/DeepAudit/DualFix_MatPerf_Report.txt";
    const string ShotDir = "Assets/Screenshots";
    const float LodBias = 0.9f;
    const float FovDeg = 60f;
    const float SampleSeconds = 10f;

    static readonly float[] BushMeters = { 8f, 16f, 40f };
    static readonly float[] TreeMeters = { 10f, 20f, 50f };
    static readonly float[] RockMeters = { 8f, 18f, 45f };

    static readonly string TriggerPath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "dualfix_matperf.trigger");
    static readonly string DonePath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "dualfix_matperf.done");

    static bool _watching;
    static StringBuilder _report;
    static bool _applied;
    static bool _doBuild = true;
    static Dictionary<string, float> _playStats;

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

    [MenuItem("Kim Dong/DualFix/Run Mat+Perf Level1", priority = 3)]
    public static void RunFromMenu()
    {
        _doBuild = true;
        Run();
    }

    public static void Run()
    {
        _report = new StringBuilder();
        _report.AppendLine("=== DualFix Mat+Perf Iris Xe ===");
        _report.AppendLine(DateTime.Now.ToString("o"));
        Directory.CreateDirectory(ShotDir);
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(TriggerPath)!);

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        _applied = false;
        _playStats = null;

        try
        {
            ApplyMaterialsAndOpts();
            _applied = true;
            CaptureShots("DualFix_AFTER_Edit");
            WriteReport();
            EditorApplication.playModeStateChanged += OnPlayPhase;
            EditorApplication.isPlaying = true;
        }
        catch (Exception ex)
        {
            _report.AppendLine("APPLY_EXCEPTION: " + ex);
            WriteReport();
            Debug.LogError("[DualFix] " + ex);
            File.WriteAllText(DonePath, "FAIL\n" + ex);
        }
    }

    static void OnPlayPhase(PlayModeStateChange st)
    {
        if (st == PlayModeStateChange.EnteredPlayMode)
        {
            EditorApplication.delayCall += () => SamplePlay("AFTER");
            return;
        }
        if (st == PlayModeStateChange.EnteredEditMode && _applied)
        {
            EditorApplication.playModeStateChanged -= OnPlayPhase;
            EditorApplication.delayCall += FinalizeSaveBuild;
        }
    }

    static void ApplyMaterialsAndOpts()
    {
        _report.AppendLine("--- MATERIALS ---");
        int treeFixed = RestoreTreeMaterials();
        int charForced = ForceCharacterMaterials();
        int matteTrees = MatteTreeMaterials();
        int cayLit = ApplyCayLitVariants();
        int stillBadSkin = CountBadSkinned();
        int stillBadTree = CountBadTrees();
        _report.AppendLine($"treeFixed={treeFixed} charForced={charForced} matteTrees={matteTrees} cayLit={cayLit}");
        _report.AppendLine($"stillBadSkin={stillBadSkin} stillBadTree={stillBadTree}");

        _report.AppendLine("--- PERF ---");
        RetuneLods();
        int shadowOff = ApplyShadowPolicy();
        int thinned = ThinDecorativeBushes();
        int torches = TuneTorches();
        EnsureQuality();
        _report.AppendLine($"shadowOff={shadowOff} thinnedBushes={thinned} torches={torches}");
        _report.AppendLine($"verify stillBadSkin={CountBadSkinned()} stillBadTree={CountBadTrees()}");

        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        _report.AppendLine("SCENE_SAVED=yes after apply");
    }

    static int RestoreTreeMaterials()
    {
        var src = new Dictionary<string, Material[]>(StringComparer.OrdinalIgnoreCase);
        TryLoadMats(src, "Cay", "Assets/Models/Environment/Cay.glb");
        TryLoadMats(src, "Ancient_Tree", "Assets/Models/MapComplete/Ancient_Tree.glb");
        TryLoadMats(src, "Bamboo_Grove", "Assets/Models/MapComplete/Bamboo_Grove.glb");

        int fixedN = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null || r is SkinnedMeshRenderer) continue;
            string path = GetPath(r.transform);
            string family = null;
            if (Contains(path, "Bamboo_Grove") || Contains(path, "Bamboo")) family = "Bamboo_Grove";
            else if (Contains(path, "Ancient_Tree")) family = "Ancient_Tree";
            else if (Contains(path, "Cay")) family = "Cay";
            else if (Contains(path, "Restore_Tree")) family = "Ancient_Tree";
            if (family == null)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null)
                {
                    var mesh = mf.sharedMesh;
                    if (mesh != null)
                    {
                        string mp = AssetDatabase.GetAssetPath(mesh) + "|" + mesh.name;
                        if (Contains(mp, "Bamboo")) family = "Bamboo_Grove";
                        else if (Contains(mp, "Ancient_Tree")) family = "Ancient_Tree";
                        else if (Contains(mp, "Cay")) family = "Cay";
                    }
                }
            }
            if (family == null || !src.TryGetValue(family, out var mats)) continue;
            if (!NeedsRestore(r.sharedMaterials, family)) continue;
            Undo.RecordObject(r, "Restore tree materials");
            r.sharedMaterials = mats;
            EditorUtility.SetDirty(r);
            fixedN++;
        }
        return fixedN;
    }

    static void TryLoadMats(Dictionary<string, Material[]> map, string key, string glb)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(glb);
        if (go == null) { _report.AppendLine("MISS " + glb); return; }
        var mr = go.GetComponentInChildren<MeshRenderer>(true);
        if (mr?.sharedMaterials == null || mr.sharedMaterials.Length == 0)
        {
            _report.AppendLine("NOMAT " + glb);
            return;
        }
        map[key] = mr.sharedMaterials;
        _report.AppendLine($"SRC {key} path={AssetDatabase.GetAssetPath(mr.sharedMaterials[0])}");
    }

    static bool NeedsRestore(Material[] mats, string family)
    {
        if (mats == null || mats.Length == 0) return true;
        foreach (var m in mats)
        {
            if (m == null) return true;
            string p = AssetDatabase.GetAssetPath(m) + "|" + m.name;
            if (Contains(p, "Bush_Stealth") || Contains(p, "Bush_Dense") || Contains(p, "Bush_Highland") ||
                Contains(p, "Bush_Thick") || Contains(p, "Bush_Tangle") || Contains(p, "MapComplete/Bush"))
                return true;
            if (!Contains(p, family) && Contains(p, "Bush"))
                return true;
        }
        return false;
    }

    static int ForceCharacterMaterials()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Player", "Assets/Models/Characters/FromUser/KimDong/Meshy_AI_Nung_Ethnic_Attire_biped_Animation_Walking_withSkin.glb" },
            { "KimDong", "Assets/Models/Characters/FromUser/KimDong/Meshy_AI_Nung_Ethnic_Attire_biped_Animation_Walking_withSkin.glb" },
            { "CanBo", "Assets/Models/Characters/FromUser/CanBo/Meshy_AI_Vietnamese_Revolution_biped_Animation_Walking_withSkin.glb" },
            { "Guard", "Assets/Models/Characters/FromUser/Linh/Meshy_AI_French_Colonial_Soldi_biped_Animation_Walking_withSkin.glb" },
            { "Linh", "Assets/Models/Characters/FromUser/Linh/Meshy_AI_French_Colonial_Soldi_biped_Animation_Walking_withSkin.glb" },
        };
        int n = 0;
        foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include))
        {
            if (smr == null) continue;
            string path = GetPath(smr.transform);
            string glb = null;
            foreach (var kv in map)
            {
                if (Contains(path, kv.Key)) { glb = kv.Value; break; }
            }
            if (glb == null) continue;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(glb);
            var src = prefab != null ? prefab.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            if (src?.sharedMaterials == null) continue;
            Undo.RecordObject(smr, "Force character materials");
            smr.sharedMaterials = src.sharedMaterials;
            EditorUtility.SetDirty(smr);
            n++;
        }
        return n;
    }

    /// <summary>
    /// Kill glTF emissive on tree/bamboo mats (Meshy emissiveTexture = neon canopy).
    /// Saves family matte assets under Assets/Materials/DualFix_*.
    /// </summary>
    static int MatteTreeMaterials()
    {
        EnsureFolder("Assets/Materials");
        var cache = new Dictionary<Material, Material>();
        int n = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null || r is SkinnedMeshRenderer) continue;
            string path = GetPath(r.transform);
            if (!Contains(path, "Cay") && !Contains(path, "Ancient_Tree") && !Contains(path, "Bamboo") &&
                !Contains(path, "Restore_Tree"))
                continue;
            // Cay gets Cay_Lit variants separately
            if (Contains(path, "Cay") && !Contains(path, "Ancient") && !Contains(path, "Bamboo"))
                continue;

            var mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0) continue;
            bool dirty = false;
            var outm = new Material[mats.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null) { outm[i] = null; continue; }
                if (!cache.TryGetValue(m, out var clone))
                {
                    string family = Contains(path, "Bamboo") ? "Bamboo" :
                        Contains(path, "Ancient") || Contains(path, "Restore_Tree") ? "Ancient_Tree" : "Tree";
                    string assetPath = $"Assets/Materials/DualFix_{family}_Matte.mat";
                    clone = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
                    if (clone == null)
                    {
                        clone = new Material(m) { name = $"DualFix_{family}_Matte" };
                        AssetDatabase.CreateAsset(clone, assetPath);
                    }
                    else
                    {
                        clone.CopyPropertiesFromMaterial(m);
                        clone.name = $"DualFix_{family}_Matte";
                    }
                    KillEmissiveAndMetal(clone);
                    EditorUtility.SetDirty(clone);
                    cache[m] = clone;
                }
                outm[i] = clone;
                if (clone != m) dirty = true;
            }
            if (dirty)
            {
                Undo.RecordObject(r, "Matte tree materials");
                r.sharedMaterials = outm;
                EditorUtility.SetDirty(r);
                n++;
            }
        }
        AssetDatabase.SaveAssets();
        return n;
    }

    static int ApplyCayLitVariants()
    {
        var variants = new List<Material>();
        for (int i = 0; i < 4; i++)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Cay_Lit_v{i}.mat");
            if (m != null) variants.Add(m);
        }
        var baseLit = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cay_Lit.mat");
        if (variants.Count == 0 && baseLit != null) variants.Add(baseLit);
        if (variants.Count == 0) return 0;

        int n = 0;
        int idx = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null || r is SkinnedMeshRenderer) continue;
            string path = GetPath(r.transform);
            bool isCay = Contains(path, "Cay") && !Contains(path, "Ancient") && !Contains(path, "Bamboo");
            if (!isCay)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null)
                {
                    var mesh = mf.sharedMesh;
                    if (mesh != null)
                    {
                        string mp = AssetDatabase.GetAssetPath(mesh) + "|" + mesh.name;
                        isCay = Contains(mp, "Cay") && !Contains(mp, "Ancient");
                    }
                }
            }
            if (!isCay) continue;

            var cm = variants[idx % variants.Count];
            idx++;
            Undo.RecordObject(r, "Apply Cay_Lit");
            var slots = new Material[Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1)];
            for (int i = 0; i < slots.Length; i++) slots[i] = cm;
            r.sharedMaterials = slots;
            EditorUtility.SetDirty(r);
            n++;
        }
        return n;
    }

    static void KillEmissiveAndMetal(Material clone)
    {
        foreach (string mapProp in new[] { "_MetallicGlossMap", "_SpecGlossMap", "metallicRoughnessTexture" })
        {
            if (clone.HasProperty(mapProp)) clone.SetTexture(mapProp, null);
        }
        clone.DisableKeyword("_METALLICSPECGLOSSMAP");
        clone.DisableKeyword("_METALLICGLOSSMAP");
        clone.DisableKeyword("_SPECGLOSSMAP");
        if (clone.HasProperty("metallicFactor")) clone.SetFloat("metallicFactor", 0f);
        if (clone.HasProperty("roughnessFactor")) clone.SetFloat("roughnessFactor", 1f);
        if (clone.HasProperty("emissiveFactor")) clone.SetColor("emissiveFactor", Color.black);
        if (clone.HasProperty("emissiveTexture")) clone.SetTexture("emissiveTexture", null);
        if (clone.HasProperty("_Metallic")) clone.SetFloat("_Metallic", 0f);
        if (clone.HasProperty("_Smoothness")) clone.SetFloat("_Smoothness", 0.1f);
        if (clone.HasProperty("_Glossiness")) clone.SetFloat("_Glossiness", 0.1f);
        if (clone.HasProperty("_EmissionMap")) clone.SetTexture("_EmissionMap", null);
        if (clone.HasProperty("_EmissionColor")) clone.SetColor("_EmissionColor", Color.black);
        clone.DisableKeyword("_EMISSION");
        clone.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
        string name = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent ?? "Assets", name);
    }

    static int CountBadSkinned()
    {
        int bad = 0;
        foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include))
        {
            if (smr?.sharedMaterials == null) continue;
            foreach (var m in smr.sharedMaterials)
            {
                if (m == null) continue;
                string p = AssetDatabase.GetAssetPath(m);
                if (Contains(p, "Bush_") || Contains(p, "MapComplete/Bush")) bad++;
            }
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
            if (!Contains(path, "Cay") && !Contains(path, "Ancient_Tree") && !Contains(path, "Bamboo") &&
                !Contains(path, "Restore_Tree"))
                continue;
            if (r.sharedMaterials == null) continue;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                string p = AssetDatabase.GetAssetPath(m);
                if (Contains(p, "Bush_") || Contains(p, "MapComplete/Bush")) bad++;
            }
        }
        return bad;
    }

    static void RetuneLods()
    {
        float halfTan = Mathf.Tan(0.5f * FovDeg * Mathf.Deg2Rad);
        float[] bushThr = Thr(2.5f, BushMeters, halfTan);
        float[] treeThr = Thr(10f, TreeMeters, halfTan);
        float[] rockThr = Thr(3.5f, RockMeters, halfTan);
        int bush = 0, tree = 0, rock = 0, other = 0;

        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null) continue;
            string path = GetPath(lg.transform);
            if (Contains(path, "Nung_Stilt") || Contains(path, "Hen_House") || Contains(path, "ThapCanh") ||
                Contains(path, "ChoiCanh"))
                continue;
            var lods = lg.GetLODs();
            if (lods == null || lods.Length < 2) continue;

            bool isTree = Contains(path, "Ancient_Tree") || Contains(path, "Cay") || Contains(path, "Bamboo") ||
                          Contains(path, "Restore_Tree");
            bool isBush = Contains(path, "Bush_");
            bool isRock = Contains(path, "Da") || Contains(path, "Rocky") || Contains(path, "RockFormation");
            float[] thr;
            if (isTree) { thr = treeThr; tree++; }
            else if (isBush) { thr = bushThr; bush++; }
            else if (isRock) { thr = rockThr; rock++; }
            else { thr = bushThr; other++; }

            for (int i = 0; i < lods.Length && i < thr.Length; i++)
                lods[i].screenRelativeTransitionHeight = thr[i];
            lg.SetLODs(lods);
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
            EditorUtility.SetDirty(lg);
        }

        QualitySettings.lodBias = LodBias;
        // Skip LOD0+LOD1 million/half-million meshes — Iris Xe village needs LOD2 as best.
        QualitySettings.maximumLODLevel = 2;
        _report.AppendLine($"LOD bush={bush} tree={tree} rock={rock} other={other}");
        _report.AppendLine($"  bushThr={bushThr[0]:F3}/{bushThr[1]:F3}/{bushThr[2]:F3}");
        _report.AppendLine($"  treeThr={treeThr[0]:F3}/{treeThr[1]:F3}/{treeThr[2]:F3}");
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
            "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth", "Grass", "Weed", "Fern", "Moss",
            "LeafLitter", "FallenLeaf", "Flower", "TallGrass", "Mushroom", "Basket", "Pot", "Fence",
            "FarmTool", "Firewood", "Log"
        };
        string[] keep =
        {
            "Nung_Stilt", "Hen_House", "ThapCanh", "ChoiCanh", "Ancient_Tree", "Cay", "Bamboo", "Da",
            "Rocky", "RockFormation", "Buffalo", "Player", "KimDong", "Outpost", "Tent", "Tower", "Bridge"
        };
        int off = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null) continue;
            string path = GetPath(r.transform);
            bool keepOn = false;
            foreach (var k in keep)
            {
                if (Contains(path, k) && !Contains(path, "Bush_")) { keepOn = true; break; }
            }
            if (keepOn) continue;

            bool isSmall = false;
            foreach (var k in small)
                if (Contains(path, k)) { isSmall = true; break; }
            if (!isSmall && r.bounds.size.magnitude < 1.8f &&
                !Contains(path, "Player") && !Contains(path, "Guard") && !Contains(path, "CanBo"))
                isSmall = true;
            if (!isSmall && Contains(path, "__FullOpt_LOD") &&
                (Contains(path, "Bush_") || Contains(path, "Cay") || Contains(path, "Ancient_Tree") ||
                 Contains(path, "Bamboo")))
                isSmall = true;

            if (isSmall && r.shadowCastingMode != ShadowCastingMode.Off)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                off++;
                EditorUtility.SetDirty(r);
            }
        }
        return off;
    }

    static int ThinDecorativeBushes()
    {
        var bushes = new List<(Renderer r, Vector3 p, float score)>();
        foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r.gameObject.name.StartsWith("__FullOpt_LOD", StringComparison.Ordinal)) continue;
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
        const float radius = 1.5f;
        foreach (var b in bushes)
        {
            int near = 0;
            foreach (var k in kept)
            {
                float dx = k.x - b.p.x;
                float dz = k.z - b.p.z;
                if (dx * dx + dz * dz <= radius * radius) near++;
            }
            if (near >= 1)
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
            L.intensity = Mathf.Min(L.intensity, 2.2f);
            if (L.range > 8f) L.range = 8f;
            L.shadows = i < 2 ? LightShadows.Soft : LightShadows.None;
            EditorUtility.SetDirty(L);
        }
        _report.AppendLine($"torchIntensityCap=2.2 rangeCap=8 shadowsOn={Mathf.Min(2, torches.Count)}");
        return torches.Count;
    }

    static void EnsureQuality()
    {
        QualitySettings.shadowDistance = 35f;
        QualitySettings.shadows = UnityEngine.ShadowQuality.All;
        QualitySettings.antiAliasing = 2;
        QualitySettings.lodBias = LodBias;
        QualitySettings.maximumLODLevel = 2;

        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/KimDong_URP.asset");
        if (urp == null)
        {
            var guids = AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset");
            if (guids != null && guids.Length > 0)
                urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }
        if (urp != null)
        {
            urp.renderScale = Mathf.Max(0.85f, Mathf.Min(urp.renderScale, 0.85f));
            EditorUtility.SetDirty(urp);
            _report.AppendLine($"Quality renderScale={urp.renderScale} MSAA=2 ShadowDistance=35 Soft=ON lodBias={LodBias} maxLOD=2 PostFX=ON");
        }
        else
            _report.AppendLine("Quality URP missing");
    }

    static void SamplePlay(string tag)
    {
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlaying) return;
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
                    sumTris += UnityStats.triangles;
                    sumDc += UnityStats.drawCalls;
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
                    _playStats = new Dictionary<string, float>
                    {
                        { "avgFPS", fps },
                        { "avgMs", avgDt * 1000f },
                        { "triangles", sumTris / (float)Mathf.Max(1, frames) },
                        { "drawCalls", sumDc / (float)Mathf.Max(1, frames) },
                        { "visible", sumVis / Mathf.Max(1, frames) },
                        { "frames", frames },
                    };
                    _report.AppendLine();
                    _report.AppendLine($"--- PlayMode {tag} ---");
                    _report.AppendLine($"frames={frames} avgFPS={fps:F2} avgMs={avgDt * 1000f:F1}");
                    _report.AppendLine($"UnityStats.triangles≈{_playStats["triangles"]:F0}");
                    _report.AppendLine($"UnityStats.drawCalls≈{_playStats["drawCalls"]:F0}");
                    _report.AppendLine($"VisibleRenderers_avg≈{_playStats["visible"]:F0}");
                    CaptureShots("DualFix_Play");
                    WriteReport();
                    EditorApplication.isPlaying = false;
                }
            }
            EditorApplication.update += Tick;
        };
    }

    static void FinalizeSaveBuild()
    {
        CaptureShots("DualFix_FINAL");
        _report.AppendLine($"verify_final stillBadSkin={CountBadSkinned()} stillBadTree={CountBadTrees()}");
        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        _report.AppendLine("SCENE_SAVED=yes final");

        if (_doBuild)
        {
            try
            {
                KimDongBuild.BuildWindows();
                _report.AppendLine("BUILD=triggered KimDongBuild.BuildWindows -> D:/KD/Build/Windows/KimDong.exe");
            }
            catch (Exception ex)
            {
                _report.AppendLine("BUILD_EXCEPTION: " + ex.Message);
            }
        }

        // Honest Iris Xe note
        float fps = _playStats != null && _playStats.ContainsKey("avgFPS") ? _playStats["avgFPS"] : -1f;
        float tris = _playStats != null && _playStats.ContainsKey("triangles") ? _playStats["triangles"] : -1f;
        _report.AppendLine();
        _report.AppendLine("--- HONEST Iris Xe ---");
        if (fps >= 28f)
            _report.AppendLine($"Measured ~{fps:F1} FPS — near/above 30 target with maxLOD=1 + early LOD.");
        else
        {
            _report.AppendLine($"Measured ~{fps:F1} FPS / ~{tris:F0} tris — Iris Xe may still miss steady 30 in dense village.");
            _report.AppendLine("Would need: further decimate LOD2 (~20k tris), bake/atlas foliage, or distance-disable");
            _report.AppendLine("  non-stealth bushes beyond ~40m, and/or lower renderScale to 0.75 (user asked >=0.85 floor).");
        }

        WriteReport();
        File.WriteAllText(DonePath, _report.ToString());
        Debug.Log("[DualFix] DONE — see " + ReportPath);
    }

    static void CaptureShots(string prefix)
    {
        try
        {
            FrameAndShot(prefix + "_CanBo", "CanBo_GiaoLien");
            FrameAndShot(prefix + "_Player", "Player_KimDong");
            FrameAndShot(prefix + "_Trees", FindAny("Ancient_Tree", "Cay", "Bamboo_Grove"));
            FrameAndShot(prefix + "_Village", FindAny("Nung_Stilt", "Hen_House", "CanBo_GiaoLien"));
        }
        catch (Exception ex)
        {
            _report.AppendLine("SHOT_WARN: " + ex.Message);
        }
    }

    static string FindAny(params string[] names)
    {
        foreach (var n in names)
        {
            var go = GameObject.Find(n);
            if (go != null) return n;
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            {
                if (t != null && Contains(t.name, n)) return t.name;
            }
        }
        return names[0];
    }

    static void FrameAndShot(string file, string targetName)
    {
        var go = GameObject.Find(targetName);
        if (go == null)
        {
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            {
                if (t != null && Contains(t.name, targetName)) { go = t.gameObject; break; }
            }
        }
        if (go == null) return;
        var view = SceneView.lastActiveSceneView;
        if (view != null)
        {
            Selection.activeGameObject = go;
            view.FrameSelected();
        }
        string path = $"{ShotDir}/{file}.png";
        // Prefer game-view capture path via ScreenCapture when playing; else SceneView
        if (EditorApplication.isPlaying)
        {
            ScreenCapture.CaptureScreenshot(path);
            _report.AppendLine("SHOT " + path + " (play)");
        }
        else if (view != null)
        {
            // Fallback: mark intent; manage_camera used separately for verification shots
            _report.AppendLine("SHOT_FRAME " + path + " target=" + go.name);
        }
    }

    static void WriteReport()
    {
        File.WriteAllText(ReportPath, _report.ToString());
    }

    static string GetPath(Transform t)
    {
        string s = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            s = t.name + "/" + s;
        }
        return s;
    }

    static bool Contains(string hay, string needle) =>
        hay != null && needle != null &&
        hay.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
}

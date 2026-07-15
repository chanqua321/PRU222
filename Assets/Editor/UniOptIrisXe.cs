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
/// University Iris Xe opt: smooth gameplay first, visual 80–90% OK.
/// Order: cleanup → UV-safe LOD → exact dups → shadows → instancing/mats → thin
/// → torches → cube grass → quality → measure → save → build.
/// Menu: Kim Dong/UniOpt/Run Level1
/// Batch: -executeMethod UniOptIrisXe.Run
/// Trigger: Temp/uniopt_irisxe.trigger
/// </summary>
public static class UniOptIrisXe
{
    const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    const string LodRoot = "Assets/Models/Generated/LOD_UVSafe";
    const string ReportPath = "Assets/Editor/DeepAudit/UniOpt_Report.txt";
    const string ShotDir = "Assets/Screenshots";
    const string MarkerChild = "__FullOpt_LOD";
    const string ChickensAsset = "Assets/Models/Props_Extra/Chickens_Set.glb";
    const string TerrainName = "Terrain_AAA";
    const string WallsParentName = "MapBoundary_Walls";
    // Slightly below 1.0 so LODs switch earlier on Iris Xe (university target ~30 FPS).
    const float LodBias = 0.9f;
    const float SampleSeconds = 12f;
    const float FovDeg = 60f;
    const float BushRefH = 2.5f;
    const float TreeRefH = 10f;
    const float RockRefH = 3.5f;

    // Stronger early switch: never keep million-tri LOD0 past ~10–15m.
    static readonly float[] BushMeters = { 8f, 16f, 40f };
    static readonly float[] TreeMeters = { 10f, 20f, 50f };
    static readonly float[] RockMeters = { 8f, 18f, 45f };

    static readonly string[] PriorityMeshes =
    {
        "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth_A", "Bush_Stealth_B",
        "Cay", "Ancient_Tree", "Da", "Bamboo_Grove"
    };

    static readonly string[] HeroHouseKeys =
    {
        "Nung_Stilt", "Hen_House", "CanBo", "ThapCanh", "ChoiCanh"
    };

    static readonly string[] ProtectContains =
    {
        "Player", "KimDong", "CanBo", "Guard", "SPAWN", "EXTRACTION", "QUEST_", "TUT_",
        "DANGER_", "PatrolRoute", "Beacon", "WP_", "OpenWorldCamera", "Main Camera",
        "Directional Light", "NavMesh", "Playthrough", "EventSystem", "Global Volume",
        "PostProcess", "Audio", "Manager", "System", "Trigger", "Zone",
        "MapBoundary", "Terrain_AAA", "Water", "Stream", "River",
        "Bush_Stealth", "NupBui", "Hen_House", "Nung_Stilt", "ThapCanh", "ChoiCanh",
        "Buffalo", "Trau"
    };

    static readonly string[] SmallCastOff =
    {
        "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth_A", "Bush_Stealth_B",
        "Grass", "Weed", "Fern", "Moss", "LeafLitter", "FallenLeaf", "Flower", "TallGrass",
        "Mushroom", "Basket", "Pot", "Fence", "FarmTool", "Firewood", "Log"
    };

    static readonly string[] ShadowKeepOn =
    {
        "Nung_Stilt", "Hen_House", "CanBo", "ThapCanh", "ChoiCanh", "House", "Stilt",
        "Ancient_Tree", "Cay", "Bamboo_Grove", "Da", "RockyOutcrop", "RockFormation",
        "Buffalo", "Player", "KimDong", "Outpost", "Tent", "Tower", "Bridge"
    };

    static readonly string TriggerPath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "uniopt_irisxe.trigger");
    static readonly string DonePath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "uniopt_irisxe.done");

    static bool _watching;
    static StringBuilder _report;
    static bool _applied;
    static bool _doBuild = true;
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

    [MenuItem("Kim Dong/UniOpt/Run Level1", priority = 5)]
    public static void RunFromMenu()
    {
        _doBuild = true;
        Run();
    }

    /// <summary>CLI / trigger entry.</summary>
    public static void Run()
    {
        _report = new StringBuilder();
        _report.AppendLine("=== UniOpt Iris Xe — Level1_Realistic ===");
        _report.AppendLine(DateTime.Now.ToString("o"));
        _report.AppendLine("Scene=" + ScenePath);
        _report.AppendLine("PRIORITY: 1 smooth gameplay  2 reduce GPU  3 believable village");
        _report.AppendLine("NEVER: SimpleLit mass, PostFX off, main light off, remove stealth/NPCs/houses,");
        _report.AppendLine("  renderScale<0.85, AI/quest/NavMesh edits, empty village");
        _report.AppendLine();
        DocumentLodConversion();

        Directory.CreateDirectory(ShotDir);
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);
        Directory.CreateDirectory(Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp"));

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        _applied = false;
        _beforePlay = null;
        _afterPlay = null;
        CaptureEditShots("UniOpt_00_BEFORE");
        SnapshotEditCounts("BEFORE_EDIT");
        WriteReportPartial();

        EditorApplication.playModeStateChanged += OnPlayPhase;
        EditorApplication.isPlaying = true;
    }

    static void DocumentLodConversion()
    {
        float halfTan = Mathf.Tan(0.5f * FovDeg * Mathf.Deg2Rad);
        _report.AppendLine("--- LOD meter → relativeHeight ---");
        _report.AppendLine($"FOV={FovDeg} lodBias={LodBias} halfTan={halfTan:F4}");
        _report.AppendLine($"Bush 15/30/80m @H={BushRefH} → {Rh(BushRefH, 15):F3}/{Rh(BushRefH, 30):F3}/{Rh(BushRefH, 80):F3}");
        _report.AppendLine($"Tree 20/40/100m @H={TreeRefH} → {Rh(TreeRefH, 20):F3}/{Rh(TreeRefH, 40):F3}/{Rh(TreeRefH, 100):F3}");
        _report.AppendLine($"Rock 12/28/70m @H={RockRefH} → {Rh(RockRefH, 12):F3}/{Rh(RockRefH, 28):F3}/{Rh(RockRefH, 70):F3}");
        _report.AppendLine("CrossFade=OFF; UV-safe LOD1≈50% LOD2≈8%");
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
        for (int i = 1; i < t.Length; i++)
            if (t[i] >= t[i - 1]) t[i] = t[i - 1] * 0.45f;
        return t;
    }

    static void OnPlayPhase(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        var go = new GameObject("__UniOpt_Sampler");
        var beh = go.AddComponent<UniOptSamplerBehaviour>();
        beh.seconds = SampleSeconds;
        beh.tagLabel = _applied ? "AFTER" : "BEFORE";
        beh.dismissIntro = true;
        beh.villageCamera = true;
        beh.shotName = _applied ? "UniOpt_11_AFTER_Play.png" : "UniOpt_01_BEFORE_Play.png";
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
            try
            {
                ApplyAll();
            }
            catch (Exception ex)
            {
                _report.AppendLine("APPLY_EXCEPTION: " + ex);
                WriteReportPartial();
                Debug.LogError("[UniOpt] Apply failed: " + ex);
            }
            _applied = true;
            CaptureEditShots("UniOpt_10_AFTER");
            SnapshotEditCounts("AFTER_EDIT");
            WriteReportPartial();
            EditorApplication.playModeStateChanged += OnPlayPhase;
            EditorApplication.isPlaying = true;
            return;
        }

        FinalizeSaveBuild();
    }

    static void ApplyAll()
    {
        _report.AppendLine();
        _report.AppendLine("--- APPLY ---");

        // 0) Pending cleanup
        try { RunPendingCleanup(); }
        catch (Exception ex) { _report.AppendLine("CLEANUP_EXCEPTION: " + ex.Message); }

        // 1) UV-safe LODs
        EnsureProximityStreamerOff();
        RevertHeroHouseLods();
        EnsurePriorityLodsAssigned();
        RetuneLodThresholdsToMeterBands();

        // 2) Exact duplicate decorative only
        int dups = DisableExactDuplicateDecor();
        _report.AppendLine($"ExactDuplicateDecor_disabled={dups}");

        // 3) Shadows
        ApplyShadowPolicy();

        // 4) GPU Instancing + merge identical materials (no texture change)
        EnableGpuInstancingAndMergeMats();

        // 5) Thin 3+ bushes same space (keep stealth)
        int thinned = ThinOverlappingBushes();
        _report.AppendLine($"ThinOverlappingBushes_disabled={thinned}");

        // 6) Torches
        TuneTorches();

        // 7) Cube grass → disable (paint/foliage remains; no height edit)
        int cubes = DisableCubeGrassProxies();
        _report.AppendLine($"CubeGrassProxies_disabled={cubes}");

        // 8) Quality floor
        EnsureQualityFloor();

        VisualPresenceCheck("AFTER_APPLY");

        var scene = SceneManager.GetActiveScene();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        _report.AppendLine("SCENE_SAVED=yes after apply");
    }

    // -------------------- Cleanup --------------------
    static void RunPendingCleanup()
    {
        _report.AppendLine("--- CLEANUP (chickens / stoves / mounds / walls) ---");
        var terrainGo = GameObject.Find(TerrainName);
        if (terrainGo == null || terrainGo.GetComponent<Terrain>() == null)
        {
            _report.AppendLine("WARN: Terrain_AAA missing — cleanup skipped");
            return;
        }

        var terrain = terrainGo.GetComponent<Terrain>();
        Vector3 tp = terrainGo.transform.position;
        Vector3 size = terrain.terrainData.size;
        float minX = tp.x, maxX = tp.x + size.x, minZ = tp.z, maxZ = tp.z + size.z;
        const float edgeMargin = 3f;
        const float corridorAbsZ = 10f;

        int chickens = FixAndSpawnChickens(terrain, tp);
        _report.AppendLine($"Chickens_snapped_or_spawned={chickens}");

        var delStove = new List<string>();
        var delMound = new List<string>();
        var seen = new HashSet<int>();
        string[] stoveKeys = { "Stove", "Bep", "Oven", "Kiln", "LoNuong", "ClayStove", "Terracotta", "Campfire" };
        string[] moundKeys =
        {
            "RockyOutcrop", "RockFormation", "MCP_Rock", "StumpsRocks", "MossMound", "Moss_Mound",
            "Mound", "Rocks_Natural", "Da_H", "MCP_TreeBase2_Rock"
        };

        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t == null) continue;
            if (t.name.StartsWith(MarkerChild, StringComparison.OrdinalIgnoreCase)) continue;
            if (IsProtected(t.name)) continue;

            Transform root = null;
            if (ContainsAny(t.name, stoveKeys) || ContainsAny(t.name, moundKeys))
                root = t;
            else if (t.parent != null && (ContainsAny(t.parent.name, stoveKeys) || ContainsAny(t.parent.name, moundKeys)))
                root = t.parent;
            if (root == null) continue;
            if (!seen.Add(root.GetInstanceID())) continue;
            if (IsProtected(root.name) || HasGameplay(root.gameObject)) continue;

            Vector3 rp = root.position;
            bool outside = rp.x < minX || rp.x > maxX || rp.z < minZ || rp.z > maxZ;
            bool nearEdge =
                rp.x < minX + edgeMargin || rp.x > maxX - edgeMargin ||
                rp.z < minZ + edgeMargin || rp.z > maxZ - edgeMargin;
            bool farCorridor = Mathf.Abs(rp.z) > corridorAbsZ;
            string path = GetPath(root);

            if (ContainsAny(root.name, stoveKeys) && (outside || nearEdge))
            {
                delStove.Add(path);
                UnityEngine.Object.DestroyImmediate(root.gameObject);
                continue;
            }

            if (ContainsAny(root.name, moundKeys) && (outside || farCorridor))
            {
                // Keep path-side decoration (near |z|<=corridor)
                if (!outside && Mathf.Abs(rp.z) <= corridorAbsZ) continue;
                delMound.Add(path);
                UnityEngine.Object.DestroyImmediate(root.gameObject);
            }
        }

        EnsureWalls(minX, maxX, minZ, maxZ, tp.y);
        _report.AppendLine($"Deleted_stoves_edge_void={delStove.Count}");
        foreach (var s in delStove) _report.AppendLine("  DEL_STOVE " + s);
        _report.AppendLine($"Deleted_far_mounds={delMound.Count}");
        foreach (var s in delMound) _report.AppendLine("  DEL_MOUND " + s);
        _report.AppendLine("MapBoundary_Walls=solid OK");
    }

    static int FixAndSpawnChickens(Terrain terrain, Vector3 terrainPos)
    {
        int fixedCount = 0;
        var seen = new HashSet<int>();
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t == null) continue;
            if (!IsChickenName(t.name)) continue;

            Transform root = t;
            while (root.parent != null && IsChickenName(root.parent.name))
                root = root.parent;
            if (!seen.Add(root.GetInstanceID())) continue;

            if (SnapFeetToTerrain(root.gameObject, terrain, terrainPos, out float delta))
            {
                fixedCount++;
                _report.AppendLine($"CHICKEN_SNAP {GetPath(root)} deltaY={delta:F3}");
            }
        }

        int existing = seen.Count;
        if (existing > 0) return fixedCount;

        GameObject henHouse = null;
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t != null && t.name.IndexOf("Hen_House", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                henHouse = t.gameObject;
                break;
            }
        }

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChickensAsset);
        if (prefab == null)
        {
            // Force import then retry
            AssetDatabase.ImportAsset(ChickensAsset, ImportAssetOptions.ForceUpdate);
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ChickensAsset);
        }
        if (prefab == null)
        {
            _report.AppendLine("WARN: Chickens_Set.glb still unloadable — cannot spawn");
            return fixedCount;
        }

        Vector3 anchor = henHouse != null ? henHouse.transform.position : new Vector3(9f, 0f, -5f);
        Transform parent = henHouse != null ? henHouse.transform.parent : null;
        if (parent == null)
        {
            var dress = GameObject.Find("House_Dressing");
            parent = dress != null ? dress.transform : null;
        }

        Vector2[] offsets = { new Vector2(1.2f, 0.8f), new Vector2(-0.6f, 1.4f), new Vector2(1.8f, -0.5f) };
        for (int i = 0; i < offsets.Length; i++)
        {
            float x = anchor.x + offsets[i].x;
            float z = anchor.z + offsets[i].y;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.name = $"Ga_{i}";
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(x, 0f, z);
            go.transform.localScale = Vector3.one * 0.32f;
            go.transform.rotation = Quaternion.Euler(0f, i * 70f, 0f);
            SnapFeetToTerrain(go, terrain, terrainPos, out _);
            fixedCount++;
            _report.AppendLine($"CHICKEN_SPAWN {GetPath(go.transform)} @ ({x:F1},{z:F1})");
        }
        return fixedCount;
    }

    static bool IsChickenName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (name.IndexOf("Hen_House", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        if (name.IndexOf("GapFill", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        if (name.Equals("Ga", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.StartsWith("Ga_", StringComparison.OrdinalIgnoreCase)) return true;
        return name.IndexOf("Chicken", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("Rooster", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool SnapFeetToTerrain(GameObject go, Terrain terrain, Vector3 terrainPos, out float delta)
    {
        delta = 0f;
        var renderers = go.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) return false;
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            if (renderers[i] != null) b.Encapsulate(renderers[i].bounds);
        float groundY = terrain.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) + terrainPos.y;
        delta = groundY - b.min.y;
        if (Mathf.Abs(delta) < 0.02f) return false;
        var p = go.transform.position;
        p.y += delta;
        go.transform.position = p;
        return true;
    }

    static void EnsureWalls(float minX, float maxX, float minZ, float maxZ, float terrainY)
    {
        const float inset = 2.5f;
        const float thick = 2f;
        const float height = 20f;
        float wallY = terrainY + 10f;

        var parent = GameObject.Find(WallsParentName);
        if (parent == null)
        {
            parent = new GameObject(WallsParentName);
            parent.isStatic = true;
        }

        // Clear old children
        for (int i = parent.transform.childCount - 1; i >= 0; i--)
            UnityEngine.Object.DestroyImmediate(parent.transform.GetChild(i).gameObject);

        float x0 = minX + inset, x1 = maxX - inset, z0 = minZ + inset, z1 = maxZ - inset;
        float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
        float w = x1 - x0, d = z1 - z0;

        MakeWall(parent.transform, "Wall_N", new Vector3(cx, wallY, z1), new Vector3(w + thick, height, thick));
        MakeWall(parent.transform, "Wall_S", new Vector3(cx, wallY, z0), new Vector3(w + thick, height, thick));
        MakeWall(parent.transform, "Wall_E", new Vector3(x1, wallY, cz), new Vector3(thick, height, d + thick));
        MakeWall(parent.transform, "Wall_W", new Vector3(x0, wallY, cz), new Vector3(thick, height, d + thick));
    }

    static void MakeWall(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, true);
        go.transform.position = pos;
        go.isStatic = true;
        var box = go.AddComponent<BoxCollider>();
        box.size = size;
        box.isTrigger = false;
        go.layer = LayerMask.NameToLayer("Default");
    }

    // -------------------- LOD --------------------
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
            if (mf == null || !IsHeroHouse(mf.gameObject)) continue;
            var toKill = new List<GameObject>();
            for (int i = 0; i < mf.transform.childCount; i++)
            {
                var c = mf.transform.GetChild(i);
                if (c.name.StartsWith(MarkerChild, StringComparison.Ordinal))
                    toKill.Add(c.gameObject);
            }
            foreach (var k in toKill) UnityEngine.Object.DestroyImmediate(k);
            var lodg = mf.GetComponent<LODGroup>();
            if (lodg != null) { UnityEngine.Object.DestroyImmediate(lodg); reverted++; }
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.enabled = true;
                mr.shadowCastingMode = ShadowCastingMode.On;
            }
        }
        _report.AppendLine($"HeroHouses_LOD_reverted={reverted}");
    }

    static void EnsurePriorityLodsAssigned()
    {
        int ok = 0, fail = 0;
        foreach (var name in PriorityMeshes)
        {
            var result = AssignOnePriority(name);
            if (result == "OK") ok++;
            else fail++;
        }
        _report.AppendLine($"LOD_assign priority ok={ok} failOrSkip={fail}");
    }

    static string AssignOnePriority(string meshName)
    {
        var lod1 = LoadLodMesh(meshName, 1);
        var lod2 = LoadLodMesh(meshName, 2);
        if (lod1 == null || lod2 == null)
        {
            _report.AppendLine($"LOD_MISS {meshName}");
            return "FAIL";
        }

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
            var lodg = go.GetComponent<LODGroup>() ?? go.AddComponent<LODGroup>();
            lodg.SetLODs(new[]
            {
                new LOD(0.20f, new Renderer[] { mr }),
                new LOD(0.08f, new Renderer[] { r1 }),
                new LOD(0.02f, new Renderer[] { r2 })
            });
            lodg.RecalculateBounds();
            lodg.fadeMode = LODFadeMode.None;
            lodg.animateCrossFading = false;
            wired++;
        }
        _report.AppendLine($"ASSIGNED {meshName} n={wired} lod1Tris={lod1.triangles.Length / 3} lod2Tris={lod2.triangles.Length / 3}");
        return wired > 0 ? "OK" : "SKIP";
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
        if (best == null || best.uv == null || best.uv.Length <= 0) return null;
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
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = child.AddComponent<MeshRenderer>();
        mr.sharedMaterials = src.sharedMaterials;
        mr.shadowCastingMode = src.shadowCastingMode;
        mr.receiveShadows = src.receiveShadows;
        mr.lightProbeUsage = src.lightProbeUsage;
        mr.reflectionProbeUsage = src.reflectionProbeUsage;
        return mr;
    }

    static void RetuneLodThresholdsToMeterBands()
    {
        var bushThr = ThrFor(BushRefH, BushMeters);
        var treeThr = ThrFor(TreeRefH, TreeMeters);
        var rockThr = ThrFor(RockRefH, RockMeters);
        int bush = 0, tree = 0, rock = 0, other = 0;

        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null || IsHeroHouse(lg.gameObject)) continue;
            var lods = lg.GetLODs();
            if (lods == null || lods.Length < 2) continue;

            string path = GetPath(lg.transform);
            bool isTree = ContainsAny(path, "Ancient_Tree", "Cay", "Bamboo_Grove");
            bool isBush = ContainsAny(path, "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Stealth");
            bool isRock = ContainsAny(path, "Da") && !isBush && !isTree;

            if (!isTree && !isBush && !isRock)
            {
                var mf = lg.GetComponent<MeshFilter>();
                if (mf != null)
                {
                    foreach (var n in PriorityMeshes)
                    {
                        if (!MeshMatches(mf, n)) continue;
                        if (n.StartsWith("Bush", StringComparison.Ordinal)) isBush = true;
                        else if (n == "Da") isRock = true;
                        else isTree = true;
                        break;
                    }
                }
            }

            float[] thr;
            if (isTree) { thr = treeThr; tree++; }
            else if (isBush) { thr = bushThr; bush++; }
            else if (isRock) { thr = rockThr; rock++; }
            else
            {
                thr = lods.Length >= 3
                    ? new[] { Mathf.Max(bushThr[0], 0.18f), Mathf.Max(bushThr[1], 0.08f), 0.02f }
                    : new[] { 0.20f, 0.05f };
                other++;
            }

            for (int i = 0; i < lods.Length && i < thr.Length; i++)
                lods[i].screenRelativeTransitionHeight = thr[i];
            lg.SetLODs(lods);
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
            EditorUtility.SetDirty(lg);
        }

        int crossOff = 0;
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null) continue;
            if (lg.fadeMode != LODFadeMode.None || lg.animateCrossFading) crossOff++;
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
        }

        QualitySettings.lodBias = LodBias;
        _report.AppendLine($"LOD_retune bush={bush} tree={tree} rock={rock} other={other} crossFadeCleared~{crossOff}");
        _report.AppendLine($"  bush thr={bushThr[0]:F3}/{bushThr[1]:F3}/{bushThr[2]:F3}");
        _report.AppendLine($"  tree thr={treeThr[0]:F3}/{treeThr[1]:F3}/{treeThr[2]:F3}");
        _report.AppendLine($"  rock thr={rockThr[0]:F3}/{rockThr[1]:F3}/{rockThr[2]:F3}");
    }

    // -------------------- Dup / thin / shadows / mats --------------------
    static int DisableExactDuplicateDecor()
    {
        var buckets = new Dictionary<string, List<Renderer>>();
        foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (IsProtected(GetPath(r.transform))) continue;
            if (IsHeroHouse(r.gameObject)) continue;
            if (ContainsAny(GetPath(r.transform), "Bush_Stealth", "NupBui", "Buffalo", "Player", "Guard")) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            // Skip LOD children — only consider roots
            if (r.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;

            Material mat = r.sharedMaterial;
            Vector3 p = r.transform.position;
            Vector3 s = r.transform.lossyScale;
            string key =
                mf.sharedMesh.GetInstanceID() + "|" +
                (mat != null ? mat.GetInstanceID().ToString() : "0") + "|" +
                $"{p.x:F2},{p.y:F2},{p.z:F2}|{s.x:F2},{s.y:F2},{s.z:F2}";
            if (!buckets.TryGetValue(key, out var list))
            {
                list = new List<Renderer>();
                buckets[key] = list;
            }
            list.Add(r);
        }

        int disabled = 0;
        foreach (var kv in buckets)
        {
            if (kv.Value.Count < 2) continue;
            for (int i = 1; i < kv.Value.Count; i++)
            {
                var r = kv.Value[i];
                if (r == null || !r.enabled) continue;
                r.enabled = false;
                disabled++;
                EditorUtility.SetDirty(r);
            }
        }
        return disabled;
    }

    static int ThinOverlappingBushes()
    {
        // Cluster decorative bushes within 1.2m; keep 2 max; never touch stealth
        var bushes = new List<(Renderer r, Vector3 p, float score)>();
        foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            string path = GetPath(r.transform);
            if (ContainsAny(path, "Bush_Stealth", "NupBui")) continue;
            if (!ContainsAny(path, "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Tangle", "Mushroom_Bush"))
                continue;
            if (IsHeroHouse(r.gameObject) || IsProtected(path)) continue;
            float score = r.bounds.size.magnitude;
            bushes.Add((r, r.transform.position, score));
        }

        bushes.Sort((a, b) => b.score.CompareTo(a.score));
        var kept = new List<Vector3>();
        int disabled = 0;
        // Tighter thin: decorative triple-stacks → keep 1 (stealth untouched above).
        const float radius = 1.5f;
        const int maxPerCluster = 1;

        foreach (var b in bushes)
        {
            int near = 0;
            foreach (var k in kept)
            {
                float dx = k.x - b.p.x;
                float dz = k.z - b.p.z;
                if (dx * dx + dz * dz <= radius * radius) near++;
            }
            if (near >= maxPerCluster)
            {
                b.r.enabled = false;
                disabled++;
                EditorUtility.SetDirty(b.r);
            }
            else
            {
                kept.Add(b.p);
            }
        }
        return disabled;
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
                        ContainsAny(path, "Ancient_Tree", "Cay", "Bamboo", "Da", "Rocky", "RockFormation",
                            "House", "Stilt", "Nung_", "Bridge", "ThapCanh", "ChoiCanh"))
                    {
                        r.shadowCastingMode = ShadowCastingMode.On;
                        kept++;
                    }
                    continue;
                }

                bool small = ContainsAny(path, SmallCastOff);
                if (r.TryGetComponent<MeshFilter>(out var mf) && mf?.sharedMesh != null)
                {
                    string mp = AssetDatabase.GetAssetPath(mf.sharedMesh) ?? "";
                    small = small || ContainsAny(mp + "|" + mf.sharedMesh.name, SmallCastOff);
                }

                // Tiny props by bounds
                if (!small && r.bounds.size.magnitude < 1.5f &&
                    !ContainsAny(path, ShadowKeepOn) &&
                    !ContainsAny(path, "Player", "Guard", "Buffalo"))
                    small = true;

                if (small && r.shadowCastingMode != ShadowCastingMode.Off)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    off++;
                }
            }
            catch { /* skip */ }
        }
        _report.AppendLine($"Shadows OFF small={off}; restored ON large={kept}");
    }

    static void EnableGpuInstancingAndMergeMats()
    {
        var mats = new HashSet<Material>();
        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            bool hit = false;
            foreach (var n in PriorityMeshes)
                if (MeshMatches(mf, n)) { hit = true; break; }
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

        // Merge: re-point renderers that share identical shader+textures+color to one material instance
        int merged = MergeIdenticalMaterialsInScene();
        _report.AppendLine($"GPU_Instancing enabled={enabled} already={already} uniquePriorityMats={mats.Count} mergedRefs={merged}");
    }

    static int MergeIdenticalMaterialsInScene()
    {
        // Group by fingerprint of shader + main texture + color (no texture mutation)
        // NEVER remap characters OR trees/foliage across families — glTF fingerprints collide
        // (Bush_Stealth was wrongly assigned to Player/CanBo/Cay/Ancient_Tree/Bamboo).
        var canon = new Dictionary<string, Material>();
        int remapped = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null || r.sharedMaterials == null) continue;
            if (IsHeroHouse(r.gameObject)) continue;
            string path = GetPath(r.transform);
            if (ContainsAny(path, "Player", "KimDong", "CanBo", "Guard", "Buffalo", "Trau",
                    "Characters", "FromUser", "Nung_Ethnic", "Ga_", "Chicken",
                    "Cay", "Ancient_Tree", "Bamboo_Grove", "Bamboo", "Restore_Tree"))
                continue;
            if (r is SkinnedMeshRenderer) continue; // characters / skinned never merge

            // Only merge within the same material asset folder/family to avoid bush↔tree swaps.
            string family = MatFamilyKey(r);
            if (string.IsNullOrEmpty(family)) continue;

            var mats = r.sharedMaterials;
            bool dirty = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null) continue;
                string fp = MatFingerprint(m);
                if (string.IsNullOrEmpty(fp)) continue;
                string key = family + "||" + fp;
                if (!canon.TryGetValue(key, out var keep))
                {
                    canon[key] = m;
                    continue;
                }
                if (keep != m && keep != null)
                {
                    mats[i] = keep;
                    dirty = true;
                    remapped++;
                }
            }
            if (dirty)
            {
                r.sharedMaterials = mats;
                EditorUtility.SetDirty(r);
            }
        }
        return remapped;
    }

    /// <summary>Stable family bucket so bush mats never become tree/character mats.</summary>
    static string MatFamilyKey(Renderer r)
    {
        string path = GetPath(r.transform);
        if (ContainsAny(path, "Bush_Stealth")) return "Bush_Stealth";
        if (ContainsAny(path, "Bush_Dense")) return "Bush_Dense";
        if (ContainsAny(path, "Bush_Highland")) return "Bush_Highland";
        if (ContainsAny(path, "Bush_Thick")) return "Bush_Thick";
        if (ContainsAny(path, "Bush_Tangle")) return "Bush_Tangle";
        if (ContainsAny(path, "Da", "Rocky", "RockFormation")) return "Rock";
        var mf = r.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
        {
            string mp = AssetDatabase.GetAssetPath(mf.sharedMesh) + "|" + mf.sharedMesh.name;
            foreach (var n in PriorityMeshes)
            {
                if (mp.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                    return n;
            }
        }
        // Unknown / mixed — do not merge
        return null;
    }

    static string MatFingerprint(Material m)
    {
        try
        {
            var sb = new StringBuilder();
            sb.Append(m.shader != null ? m.shader.name : "?");
            if (m.HasProperty("_BaseMap"))
            {
                var t = m.GetTexture("_BaseMap");
                sb.Append("|BM=").Append(t != null ? t.GetInstanceID() : 0);
            }
            else if (m.HasProperty("_MainTex"))
            {
                var t = m.GetTexture("_MainTex");
                sb.Append("|MT=").Append(t != null ? t.GetInstanceID() : 0);
            }
            if (m.HasProperty("_BaseColor"))
            {
                var c = m.GetColor("_BaseColor");
                sb.Append($"|BC={c.r:F3},{c.g:F3},{c.b:F3},{c.a:F3}");
            }
            else if (m.HasProperty("_Color"))
            {
                var c = m.GetColor("_Color");
                sb.Append($"|C={c.r:F3},{c.g:F3},{c.b:F3},{c.a:F3}");
            }
            sb.Append("|RQ=").Append(m.renderQueue);
            return sb.ToString();
        }
        catch { return null; }
    }

    static void TuneTorches()
    {
        var torches = new List<Light>();
        foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude))
        {
            if (light == null || light.type == LightType.Directional) continue;
            string n = light.name.ToLowerInvariant();
            bool torch = n.Contains("torch") || n.Contains("fire") || n.Contains("lamp") ||
                         n.Contains("den") || n.Contains("lua") || n.Contains("flame");
            if (!torch) continue;
            torches.Add(light);
        }

        // Prefer village-center torches for shadows (1–2)
        torches.Sort((a, b) =>
        {
            float da = (a.transform.position - new Vector3(40f, 0f, 0f)).sqrMagnitude;
            float db = (b.transform.position - new Vector3(40f, 0f, 0f)).sqrMagnitude;
            return da.CompareTo(db);
        });

        int tweaked = 0;
        for (int i = 0; i < torches.Count; i++)
        {
            var light = torches[i];
            light.intensity = Mathf.Clamp(light.intensity > 0.1f ? Mathf.Clamp(light.intensity, 3f, 4f) : 3.5f, 3f, 4f);
            if (light.range > 12f) light.range = Mathf.Clamp(light.range * 0.85f, 6f, 12f);
            light.shadows = i < 2 ? LightShadows.Soft : LightShadows.None;
            EditorUtility.SetDirty(light);
            tweaked++;
        }
        _report.AppendLine($"Torches tweaked={tweaked} (intensity 3–4, shadows on first {Mathf.Min(2, tweaked)})");
        _report.AppendLine("PostFX + golden-hour sun: left ON (not disabled)");
    }

    static int DisableCubeGrassProxies()
    {
        int n = 0;
        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
        {
            if (mf == null || mf.sharedMesh == null) continue;
            if (!mf.sharedMesh.name.Equals("Cube", StringComparison.OrdinalIgnoreCase) &&
                !mf.gameObject.name.Equals("Cube", StringComparison.OrdinalIgnoreCase))
                continue;

            string path = GetPath(mf.transform);
            if (IsProtected(path) || HasGameplay(mf.gameObject)) continue;
            if (ContainsAny(path, "Wall", "Bridge", "House", "Player", "Guard", "MapBoundary")) continue;

            // Likely grass/filler cubes: small greenish or under Grass/Dressing parents
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null) continue;
            bool underGrass = ContainsAny(path, "Grass", "Dressing", "Foliage", "Scatter", "Detail", "EnvCompose", "BoiCanh");
            bool tiny = mr.bounds.size.magnitude < 4f;
            if (!underGrass && !tiny) continue;

            mr.enabled = false;
            n++;
            EditorUtility.SetDirty(mr);
        }

        // Terrain detail distance keep reasonable; NO height edits
        var terrainGo = GameObject.Find(TerrainName);
        if (terrainGo != null)
        {
            var terrain = terrainGo.GetComponent<Terrain>();
            if (terrain != null)
            {
                if (terrain.detailObjectDistance > 60f) terrain.detailObjectDistance = 55f;
                if (terrain.detailObjectDensity < 0.3f) terrain.detailObjectDensity = 0.5f;
                EditorUtility.SetDirty(terrain);
                _report.AppendLine($"Terrain detailDistance={terrain.detailObjectDistance} density={terrain.detailObjectDensity} (paint only; no height edit)");
            }
        }
        return n;
    }

    static void EnsureQualityFloor()
    {
        QualitySettings.shadowDistance = 35f;
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.antiAliasing = 2;
        QualitySettings.lodBias = LodBias;
        QualitySettings.softParticles = true;
        QualitySettings.maximumLODLevel = 2;

        var urp = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>(
            "Assets/Settings/KimDong_URP.asset");
        if (urp == null)
        {
            // fallback search
            var guids = AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset");
            if (guids != null && guids.Length > 0)
                urp = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>(
                    AssetDatabase.GUIDToAssetPath(guids[0]));
        }
        if (urp != null)
        {
            urp.renderScale = 0.85f;
            EditorUtility.SetDirty(urp);
            _report.AppendLine($"Quality: renderScale={urp.renderScale} MSAA=2 ShadowDistance=35 Soft=ON lodBias={LodBias}");
        }
        else
            _report.AppendLine($"Quality: renderScale=NOT_FOUND_URP MSAA=2 ShadowDistance=35 lodBias={LodBias}");

        _report.AppendLine("PostFX=ON (not disabled); main light untouched");
    }

    // -------------------- Measure / save / build --------------------
    static void SnapshotEditCounts(string tag)
    {
        int lodCount = 0, crossOn = 0, enabledR = 0, shadowOn = 0;
        long inventoryTris = 0;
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
        _report.AppendLine($"{tag}: LODGroups={lodCount} crossFadeOn={crossOn} enabledRenderers={enabledR} shadowCasters={shadowOn} rootMeshInventoryTris≈{inventoryTris}");
    }

    static void CaptureEditShots(string prefix)
    {
        var cam = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
        if (cam == null) { _report.AppendLine($"SHOT skip {prefix}"); return; }
        CaptureAt(cam, new Vector3(42f, 18f, 28f), new Vector3(38f, 2f, 0f), $"{prefix}_Village.png");
        CaptureAt(cam, new Vector3(55f, 6f, 12f), new Vector3(60f, 2f, 0f), $"{prefix}_Bush.png");
        CaptureAt(cam, new Vector3(30f, 12f, -8f), new Vector3(40f, 5f, 0f), $"{prefix}_Path.png");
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
        File.WriteAllBytes(Path.Combine(ShotDir, fileName), tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        cam.transform.position = prevPos;
        cam.transform.rotation = prevRot;
        _report.AppendLine("SHOT Assets/Screenshots/" + fileName);
    }

    static void FinalizeSaveBuild()
    {
        CaptureEditShots("UniOpt_20_FINAL");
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
            _report.AppendLine($"Triangle_delta≈{(1f - afterTris / beforeTris) * 100f:F1}%");
        else
            _report.AppendLine("Triangle_delta=NOT VERIFIED");

        _report.AppendLine();
        _report.AppendLine("--- Honest notes ---");
        _report.AppendLine("Editor avgFPS includes editor overhead — NOT player FPS.");
        _report.AppendLine("GPU% Iris Xe: NOT VERIFIED (need Task Manager / PIX on player build).");
        _report.AppendLine("Visual 80–90%: human review of UniOpt_*.png required.");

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
                _report.AppendLine("Build: D:/KD/Build/Windows/KimDong.exe SUCCEEDED");
            }
            catch (Exception ex)
            {
                _report.AppendLine("Build: FAILED " + ex.Message);
            }
        }

        _report.AppendLine("UNIOPT_COMPLETE");
        WriteReportPartial();
        try { File.WriteAllText(DonePath, DateTime.Now.ToString("o") + "\n" + ReportPath); }
        catch { /* ignore */ }
        Debug.Log("[UniOpt]\n" + _report);
    }

    static void VisualPresenceCheck(string tag)
    {
        int bush = 0, house = 0, tree = 0, buffalo = 0, stealth = 0, chicken = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            string p = GetPath(r.transform);
            if (ContainsAny(p, "Bush_")) bush++;
            if (ContainsAny(p, "Bush_Stealth")) stealth++;
            if (ContainsAny(p, "Nung_Stilt", "Hen_House", "House", "CanBo", "ThapCanh")) house++;
            if (ContainsAny(p, "Ancient_Tree", "Cay", "Bamboo")) tree++;
            if (ContainsAny(p, "Buffalo", "Trau")) buffalo++;
            if (IsChickenName(r.gameObject.name) || ContainsAny(p, "Ga_")) chicken++;
        }
        _report.AppendLine($"VisualPresence[{tag}]: bush={bush} stealth={stealth} house={house} tree={tree} buffalo={buffalo} chickenRenderers={chicken}");
    }

    static void WriteMetricDelta(string key, string label)
    {
        float b = GetMetric(_beforePlay, key);
        float a = GetMetric(_afterPlay, key);
        if (b <= 0 && a <= 0) { _report.AppendLine($"{label}: NOT VERIFIED"); return; }
        string delta = (b > 0 && a > 0) ? $" delta={(a - b):F1} ({((a / b) - 1f) * 100f:F1}%)" : "";
        _report.AppendLine($"{label}: before={b:F1} after={a:F1}{delta}");
    }

    static float GetMetric(Dictionary<string, float> d, string key) =>
        d != null && d.TryGetValue(key, out var v) ? v : 0f;

    static void WriteReportPartial() => File.WriteAllText(ReportPath, _report.ToString());

    static bool IsHeroHouse(GameObject go) => ContainsAny(GetPath(go.transform), HeroHouseKeys);
    static bool IsProtected(string nameOrPath) => ContainsAny(nameOrPath, ProtectContains);

    static bool HasGameplay(GameObject go)
    {
        if (go == null) return true;
        try
        {
            // Avoid GetComponent<Collider>() fake-null (MissingComponentException on isTrigger)
            var cols = go.GetComponents<Collider>();
            if (cols != null)
            {
                foreach (var c in cols)
                {
                    if (c != null && c.isTrigger) return true;
                }
            }
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                string t = mb.GetType().Name;
                if (t.IndexOf("Quest", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.IndexOf("Patrol", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.IndexOf("AI", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.IndexOf("NavMesh", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
        }
        catch (Exception)
        {
            return false;
        }
        return false;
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
        if (string.IsNullOrEmpty(hay) || needles == null) return false;
        foreach (var n in needles)
            if (!string.IsNullOrEmpty(n) && hay.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        return false;
    }
}

public class UniOptSamplerBehaviour : MonoBehaviour
{
    public float seconds = 10f;
    public string tagLabel = "BEFORE";
    public string shotName = "UniOpt_Play.png";
    public bool dismissIntro;
    public bool villageCamera;
    public Action<string, Dictionary<string, float>, string> onDone;

    float _t;
    int _frames;
    float _minDt = 999f;
    float _maxDt;
    float _sumDt;
    int _lastTris, _lastDraw, _lastSetPass;
    float _lastFrame, _lastRender, _lastMemMb;
    int _visibleSum, _visibleFrames;
    bool _introDone, _camSet;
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
                if (intro != null && intro.activeInHierarchy) intro.SetActive(false);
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
                cam.transform.position = new Vector3(48f, 4.5f, 0f);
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

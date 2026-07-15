using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Path-corridor clutter cleanup + chicken snap + MapBoundary_Walls + balanced Iris Xe smoothness.
/// Visual floor: renderScale≥0.85, Soft shadows ON, PostFX ON, MSAA 2.
/// Batch: -executeMethod PathCorridorCleanup.BatchRunAndBuild
/// </summary>
public static class PathCorridorCleanup
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string TerrainName = "Terrain_AAA";
    private const string WallsParentName = "MapBoundary_Walls";
    private const string ReportPath = "Assets/Editor/DeepAudit/PathCorridor_Cleanup_Report.txt";
    private const string ChickensAsset = "Assets/Models/Props_Extra/Chickens_Set.glb";
    private const string UrpAssetPath = "Assets/Settings/KimDong_URP.asset";

    private const float EdgeMargin = 8f;
    private const float CorridorAbsZ = 8f;
    private const float WestCliffMaxX = 10f; // void/cliff side of Terrain_AAA
    private const float WallInset = 2.5f;
    private const float WallHeight = 20f;
    private const float WallThickness = 2f;
    private const float WallY = 10f;

    private const float LodBias = 1.0f;
    private const float ShadowDist = 38f;
    private const float RenderScaleFloor = 0.85f;
    private const float FovDeg = 60f;
    private const float BushRefH = 2.5f;
    private const float TreeRefH = 10f;
    private const float SampleSeconds = 8f;

    private static readonly float[] BushMeters = { 15f, 30f, 80f };
    private static readonly float[] TreeMeters = { 20f, 40f, 100f };

    private static readonly string[] ProtectContains =
    {
        "Player", "KimDong", "CanBo", "Guard", "SPAWN", "EXTRACTION", "QUEST_", "TUT_",
        "DANGER_", "PatrolRoute", "Beacon", "WP_", "OpenWorldCamera", "Main Camera",
        "Directional Light", "NavMesh", "Playthrough", "EventSystem", "Global Volume",
        "PostProcess", "Audio", "Manager", "System", "Trigger", "Zone",
        "MapBoundary", "Terrain_AAA", "Water", "Stream", "River",
        "Bush_Stealth", "NupBui", "Hen_House", "Nung_Stilt", "ThapCanh", "ChoiCanh",
        "Buffalo", "Trau", "Chicken", "Chickens"
    };

    private static readonly string[] StoveContains =
    {
        "Stove", "Bep", "Oven", "Kiln", "LoNuong", "ClayStove", "Terracotta", "Campfire", "ClayJar"
    };

    private static readonly string[] MoundContains =
    {
        "RockyOutcrop", "RockFormation", "MCP_Rock", "StumpsRocks", "MossMound", "Moss_Mound",
        "Mound", "Rocks_Natural", "Da_H", "MCP_TreeBase2_Rock"
    };

    private static readonly string[] VillagePropContains = { "Village_Prop" };

    private static readonly string[] ChickenContains =
    {
        "Chicken", "Chickens_Set", "Chickens", "Rooster", "Ga_"
    };

    private static readonly string[] ChickenExclude =
    {
        "Hen_House", "GapFill", "Gate", "TramGac", "Gameplay", "Manager"
    };

    private static readonly string[] SmallBushShadowOff =
    {
        "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Tangle",
        "Grass", "Weed", "Fern", "Moss", "LeafLitter", "FallenLeaf", "Pebble"
    };

    private static readonly string[] KeepShadowOn =
    {
        "Nung_Stilt", "Hen_House", "CanBo", "ThapCanh", "ChoiCanh", "House", "Stilt",
        "Ancient_Tree", "Cay", "Bamboo_Grove", "Buffalo", "Player", "KimDong",
        "Outpost", "Tent", "Tower", "Bush_Stealth"
    };

    private static StringBuilder _sb;
    private static int _chickensFixed;
    private static int _delStove;
    private static int _delMound;
    private static int _delEdgeProp;
    private static bool _buildAfterSample;
    private static float _sampleAccum;
    private static int _sampleFrames;
    private static long _trisSum;
    private static int _drawSum;

    [MenuItem("Kim Đồng/Path Corridor Cleanup + Chickens", priority = 17)]
    public static void RunFromMenu() => Run(false);

    public static void BatchRun() => Run(true);

    public static void BatchRunAndBuild()
    {
        // Skip Play sample in -nographics (tris always 0); cleanup → smoothness → build → exit.
        Run(exitWhenDone: false, startPlaySample: false);
        try
        {
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("KimDong"))
            {
                try { p.Kill(); p.WaitForExit(5000); } catch { /* ignore */ }
            }
            KimDongBuild.BuildWindows();
            string exe = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Build", "Windows", "KimDong.exe");
            long size = File.Exists(exe) ? new FileInfo(exe).Length : 0;
            DateTime t = File.Exists(exe) ? File.GetLastWriteTime(exe) : DateTime.MinValue;
            _sb.AppendLine();
            _sb.AppendLine("--- Play tris ---");
            _sb.AppendLine("PlayMode tris: N/A in batch -nographics (no fake FPS). Verify in player build.");
            _sb.AppendLine($"BUILD_PATH={exe.Replace('\\', '/')}");
            _sb.AppendLine($"BUILD_EXE_SIZE={size} BUILD_TIME={t:o}");
            _sb.AppendLine("DONE");
            WriteReport();
        }
        catch (Exception ex)
        {
            _sb.AppendLine("BUILD_FAIL=" + ex.Message);
            WriteReport();
        }
        EditorApplication.Exit(0);
    }

    public static void Run() => Run(false);

    public static void Run(bool exitWhenDone) => Run(exitWhenDone, startPlaySample: false);

    public static void Run(bool exitWhenDone, bool startPlaySample)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () => Run(exitWhenDone, startPlaySample);
            return;
        }

        var scene = SceneManager.GetActiveScene();
        if (scene.path == null || !scene.path.Replace('\\', '/').EndsWith("Level1_Realistic.unity"))
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var terrainGo = GameObject.Find(TerrainName);
        if (terrainGo == null || terrainGo.GetComponent<Terrain>() == null)
        {
            Debug.LogError("[PathCorridorCleanup] Terrain_AAA missing");
            if (exitWhenDone) EditorApplication.Exit(1);
            return;
        }

        var terrain = terrainGo.GetComponent<Terrain>();
        Vector3 tp = terrainGo.transform.position;
        Vector3 size = terrain.terrainData.size;
        float minX = tp.x, maxX = tp.x + size.x, minZ = tp.z, maxZ = tp.z + size.z;

        _sb = new StringBuilder();
        _sb.AppendLine("=== PathCorridor Cleanup + Balanced Iris Xe ===");
        _sb.AppendLine(DateTime.Now.ToString("o"));
        _sb.AppendLine($"Terrain AABB X[{minX:F1},{maxX:F1}] Z[{minZ:F1},{maxZ:F1}]");
        _sb.AppendLine($"EdgeMargin={EdgeMargin} CorridorAbsZ={CorridorAbsZ} WallInset={WallInset}");
        _sb.AppendLine("Priority: mượt Iris Xe nhưng giữ visual floor (renderScale≥0.85 Soft/PostFX/MSAA2)");
        _sb.AppendLine();

        int chickensSpawned;
        _chickensFixed = FixChickens(terrain, tp, out chickensSpawned);
        _chickensFixed += chickensSpawned;

        var delStove = new List<string>();
        var delMound = new List<string>();
        var delEdgeProp = new List<string>();
        var seen = new HashSet<int>();

        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t == null) continue;
            string n = t.name;
            if (n.StartsWith("__FullOpt_LOD", StringComparison.OrdinalIgnoreCase)) continue;
            if (IsProtected(n)) continue;
            if (IsChickenName(n)) continue;

            Transform root = ResolveDecorativeRoot(t);
            if (root == null) continue;
            if (!seen.Add(root.GetInstanceID())) continue;
            if (IsProtected(root.name) || HasGameplay(root.gameObject)) continue;
            if (IsChickenName(root.name)) continue;

            Vector3 rp = root.position;
            bool outside = IsOutside(rp.x, rp.z, minX, maxX, minZ, maxZ, 0f);
            bool nearEdge = IsWithinEdgeBand(rp.x, rp.z, minX, maxX, minZ, maxZ, EdgeMargin);
            bool westCliff = rp.x < WestCliffMaxX; // left void cliff (terracotta ovens in screenshots)
            bool farCorridor = Mathf.Abs(rp.z) > CorridorAbsZ;
            string path = GetPath(root.gameObject);
            string rn = root.name;

            if (IsStoveName(rn) && (outside || nearEdge || westCliff))
            {
                delStove.Add($"{path} @({rp.x:F1},{rp.z:F1})");
                UnityEngine.Object.DestroyImmediate(root.gameObject);
                continue;
            }

            if (IsMoundName(rn) && (outside || farCorridor || nearEdge))
            {
                delMound.Add($"{path} @({rp.x:F1},{rp.z:F1})");
                UnityEngine.Object.DestroyImmediate(root.gameObject);
                continue;
            }

            // Edge / west-cliff Village_Prop (clay oven clusters) — keep path-side village center
            if (IsVillagePropName(rn) && (outside || nearEdge || westCliff))
            {
                // Keep props near path center village (x in [8,40] and |z|<=6) even if westCliff false
                bool pathSideVillage = rp.x >= 8f && rp.x <= 45f && Mathf.Abs(rp.z) <= 6f;
                if (!pathSideVillage || outside || nearEdge)
                {
                    delEdgeProp.Add($"{path} @({rp.x:F1},{rp.z:F1})");
                    UnityEngine.Object.DestroyImmediate(root.gameObject);
                }
            }
        }

        _delStove = delStove.Count;
        _delMound = delMound.Count;
        _delEdgeProp = delEdgeProp.Count;

        EnsureWalls(minX, maxX, minZ, maxZ, tp.y);
        ApplyBalancedSmoothness();

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();

        _sb.AppendLine();
        _sb.AppendLine("--- Cleanup counts ---");
        _sb.AppendLine($"Chickens fixed/spawned: {_chickensFixed} (spawned={chickensSpawned})");
        _sb.AppendLine($"Deleted stoves/ovens (edge/void): {_delStove}");
        foreach (var s in delStove) _sb.AppendLine($"  DEL_STOVE {s}");
        _sb.AppendLine($"Deleted mounds/ụ (outside/far corridor): {_delMound}");
        foreach (var s in delMound) _sb.AppendLine($"  DEL_MOUND {s}");
        _sb.AppendLine($"Deleted edge Village_Prop: {_delEdgeProp}");
        foreach (var s in delEdgeProp) _sb.AppendLine($"  DEL_EDGEPROP {s}");
        _sb.AppendLine($"Walls: {WallsParentName} OK inset={WallInset} thick={WallThickness} h={WallHeight}");
        _sb.AppendLine("Scene saved after cleanup+smoothness.");
        WriteReport();

        Debug.Log($"[PathCorridorCleanup] chickens={_chickensFixed} stoves={_delStove} mounds={_delMound} edgeProps={_delEdgeProp}");

        if (startPlaySample)
        {
            _sampleAccum = 0f;
            _sampleFrames = 0;
            _trisSum = 0;
            _drawSum = 0;
            EditorApplication.playModeStateChanged += OnPlaySample;
            EditorApplication.isPlaying = true;
            return;
        }

        if (exitWhenDone) EditorApplication.Exit(0);
    }

    private static void OnPlaySample(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            EditorApplication.update += SampleUpdate;
            return;
        }

        if (state != PlayModeStateChange.EnteredEditMode) return;
        EditorApplication.playModeStateChanged -= OnPlaySample;

        if (_buildAfterSample)
        {
            _buildAfterSample = false;
            EditorApplication.delayCall += () =>
            {
                try
                {
                    foreach (var p in System.Diagnostics.Process.GetProcessesByName("KimDong"))
                    {
                        try { p.Kill(); p.WaitForExit(5000); } catch { /* ignore */ }
                    }
                    KimDongBuild.BuildWindows();
                    string exe = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Build", "Windows", "KimDong.exe");
                    long size = File.Exists(exe) ? new FileInfo(exe).Length : 0;
                    _sb.AppendLine($"BUILD_PATH={exe.Replace('\\', '/')}");
                    _sb.AppendLine($"BUILD_EXE_SIZE={size}");
                    _sb.AppendLine("DONE");
                    WriteReport();
                }
                catch (Exception ex)
                {
                    _sb.AppendLine("BUILD_FAIL=" + ex.Message);
                    WriteReport();
                }
                EditorApplication.Exit(0);
            };
        }
    }

    private static void SampleUpdate()
    {
        if (!EditorApplication.isPlaying) return;
        _sampleAccum += Time.unscaledDeltaTime;
        _sampleFrames++;
        try
        {
            _trisSum += UnityEditor.UnityStats.triangles;
            _drawSum += UnityEditor.UnityStats.drawCalls;
        }
        catch { /* UnityStats may be unavailable early */ }

        if (_sampleAccum < SampleSeconds) return;

        EditorApplication.update -= SampleUpdate;
        long avgTris = _sampleFrames > 0 ? _trisSum / _sampleFrames : 0;
        int avgDraw = _sampleFrames > 0 ? _drawSum / _sampleFrames : 0;
        _sb.AppendLine();
        _sb.AppendLine("--- PlayMode UnityStats (measured, not estimated FPS) ---");
        _sb.AppendLine($"frames={_sampleFrames} seconds={_sampleAccum:F2}");
        _sb.AppendLine($"UnityStats.triangles_avg={avgTris}");
        _sb.AppendLine($"UnityStats.drawCalls_avg={avgDraw}");
        _sb.AppendLine("Note: no fake FPS reported; use player build + Task Manager for GPU%.");
        WriteReport();
        EditorApplication.isPlaying = false;
    }

    private static void ApplyBalancedSmoothness()
    {
        _sb.AppendLine();
        _sb.AppendLine("--- Balanced Iris Xe smoothness (geometry first) ---");

        // ProximityStreamer off
        int ps = 0;
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
        {
            if (mb == null) continue;
            if (mb.GetType().Name.IndexOf("ProximityStreamer", StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (mb.enabled) { mb.enabled = false; ps++; }
        }
        _sb.AppendLine($"ProximityStreamer disabled count={ps}");

        // LOD meter-bands + CrossFade OFF
        float[] bushThr = ThrFor(BushRefH, BushMeters);
        float[] treeThr = ThrFor(TreeRefH, TreeMeters);
        int bush = 0, tree = 0, other = 0, crossOff = 0;
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null) continue;
            string path = GetPath(lg.gameObject);
            if (ContainsAny(path, "Nung_Stilt", "Hen_House", "CanBo", "ThapCanh", "ChoiCanh"))
            {
                // Hero: keep LOD0 longer / remove aggressive fade
                lg.fadeMode = LODFadeMode.None;
                lg.animateCrossFading = false;
                continue;
            }

            var lods = lg.GetLODs();
            if (lods == null || lods.Length == 0) continue;
            bool isBush = ContainsAny(path, "Bush_", "Grass", "Fern", "Weed");
            bool isTree = ContainsAny(path, "Ancient_Tree", "Cay", "Bamboo_Grove", "Tree");
            float[] thr = isBush ? bushThr : isTree ? treeThr : bushThr;
            if (isBush) bush++; else if (isTree) tree++; else other++;

            for (int i = 0; i < lods.Length && i < thr.Length; i++)
                lods[i].screenRelativeTransitionHeight = thr[i];
            lg.SetLODs(lods);
            if (lg.fadeMode != LODFadeMode.None || lg.animateCrossFading) crossOff++;
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
            EditorUtility.SetDirty(lg);
        }
        // Global CrossFade sweep
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
        {
            if (lg == null) continue;
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
        }
        QualitySettings.lodBias = LodBias;
        _sb.AppendLine($"LOD retune: bush={bush} tree={tree} other={other} CrossFadeOff~{crossOff}");
        _sb.AppendLine($"  bush thr={bushThr[0]:F3}/{bushThr[1]:F3}/{bushThr[2]:F3} (~15/30/80m)");
        _sb.AppendLine($"  tree thr={treeThr[0]:F3}/{treeThr[1]:F3}/{treeThr[2]:F3} (~20/40/100m)");

        // Cast shadows OFF tiny/small bushes only
        int shadowOff = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (r == null) continue;
            string path = GetPath(r.gameObject);
            if (ContainsAny(path, KeepShadowOn) && !ContainsAny(path, "Bush_Dense", "Bush_Highland", "Bush_Thick", "Bush_Tangle"))
                continue;
            if (!ContainsAny(path, SmallBushShadowOff)) continue;
            // Keep stealth bushes casting if large cover — only dense/tangle/grass off
            if (ContainsAny(path, "Bush_Stealth")) continue;
            if (r.shadowCastingMode != ShadowCastingMode.Off)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                shadowOff++;
            }
        }
        _sb.AppendLine($"Shadows OFF small bushes/grass={shadowOff} (houses/large trees/stealth kept)");

        // GPU instancing on shared materials in scene
        int instOn = 0;
        var mats = new HashSet<Material>();
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
        {
            if (r?.sharedMaterials == null) continue;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null || !mats.Add(m)) continue;
                string ap = AssetDatabase.GetAssetPath(m);
                if (string.IsNullOrEmpty(ap) || !ap.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                if (!m.enableInstancing)
                {
                    m.enableInstancing = true;
                    EditorUtility.SetDirty(m);
                    instOn++;
                }
            }
        }
        _sb.AppendLine($"GPU Instancing newly enabled={instOn} uniqueMats={mats.Count}");

        // Quality floor
        QualitySettings.SetQualityLevel(3, true); // High
        QualitySettings.shadows = UnityEngine.ShadowQuality.All;
        QualitySettings.shadowDistance = ShadowDist;
        QualitySettings.shadowCascades = 2;
        QualitySettings.antiAliasing = Mathf.Max(2, QualitySettings.antiAliasing);
        QualitySettings.lodBias = LodBias;
        QualitySettings.vSyncCount = 1;
        QualitySettings.globalTextureMipmapLimit = 0;
        QualitySettings.softVegetation = true;

        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
        if (urp != null)
        {
            var so = new SerializedObject(urp);
            float rs = so.FindProperty("m_RenderScale") != null ? so.FindProperty("m_RenderScale").floatValue : RenderScaleFloor;
            if (rs < RenderScaleFloor) rs = RenderScaleFloor;
            SetFloat(so, "m_RenderScale", rs);
            SetFloat(so, "m_ShadowDistance", ShadowDist);
            SetInt(so, "m_MSAA", 2);
            SetBool(so, "m_SoftShadowsSupported", true);
            SetInt(so, "m_SoftShadowQuality", 1);
            SetBool(so, "m_MainLightShadowsSupported", true);
            SetInt(so, "m_ShadowCascadeCount", 2);
            SetInt(so, "m_MainLightShadowmapResolution", 1024);
            SetBool(so, "m_SupportsHDR", true);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urp);
            _sb.AppendLine($"URP renderScale={rs} MSAA=2 SoftShadows=ON shadowDist={ShadowDist}");
        }
        else
            _sb.AppendLine("WARN: KimDong_URP.asset missing");

        try { GraphicsSettings.useScriptableRenderPipelineBatching = true; }
        catch { /* ignore */ }

        // Ensure PostFX volume stays on
        int volOn = 0;
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t == null) continue;
            if (t.name.IndexOf("Global Volume", StringComparison.OrdinalIgnoreCase) < 0
                && t.name.IndexOf("PostProcess", StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            if (!t.gameObject.activeSelf) { t.gameObject.SetActive(true); volOn++; }
        }
        _sb.AppendLine($"PostFX/Global Volume re-enabled={volOn}");
        _sb.AppendLine("KEPT for look: houses textured, stealth bushes, CanBo, buffalo, village props on path, Soft+PostFX+MSAA2, renderScale≥0.85");
        _sb.AppendLine("NOT done: SimpleLit mass, empty village, delete all trees, lower renderScale");
    }

    private static float Rh(float heightM, float distM)
    {
        float halfTan = Mathf.Tan(0.5f * FovDeg * Mathf.Deg2Rad);
        return heightM / (2f * distM * halfTan);
    }

    private static float[] ThrFor(float heightM, float[] meters)
    {
        var t = new float[meters.Length];
        for (int i = 0; i < meters.Length; i++)
            t[i] = Mathf.Clamp(Rh(heightM, meters[i]), 0.01f, 0.9f);
        for (int i = 1; i < t.Length; i++)
            if (t[i] >= t[i - 1]) t[i] = t[i - 1] * 0.45f;
        return t;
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

    private static bool ContainsAny(string hay, params string[] needles)
    {
        foreach (var n in needles)
        {
            if (hay.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static void WriteReport()
    {
        if (_sb == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);
        File.WriteAllText(ReportPath, _sb.ToString());
    }

    private static int FixChickens(Terrain terrain, Vector3 terrainPos, out int spawned)
    {
        spawned = 0;
        int fixedCount = 0;
        var seen = new HashSet<int>();
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t == null) continue;
            if (!IsChickenName(t.name)) continue;

            Transform root = t;
            if (t.parent != null && IsChickenName(t.parent.name))
                root = t.parent;
            while (root.parent != null && IsChickenName(root.parent.name))
                root = root.parent;

            if (!seen.Add(root.GetInstanceID())) continue;

            if (SnapFeetToTerrain(root.gameObject, terrain, terrainPos, out float delta))
            {
                fixedCount++;
                _sb.AppendLine($"CHICKEN_SNAP {GetPath(root.gameObject)} deltaY={delta:F3}");
            }
            else
                _sb.AppendLine($"CHICKEN_OK {GetPath(root.gameObject)}");
        }

        if (seen.Count > 0) return fixedCount;

        var henHouse = FindHenHouse();
        Vector3 anchor = henHouse != null ? henHouse.transform.position : new Vector3(9f, 0f, -5f);
        var prefab = LoadChickensPrefab();
        if (prefab == null)
        {
            _sb.AppendLine("WARN: Chickens_Set.glb unavailable — spawning procedural chickens");
            prefab = BuildProceduralChickenPrefab();
        }
        if (prefab == null)
        {
            _sb.AppendLine("WARN: cannot spawn chickens");
            return fixedCount;
        }

        Transform parent = henHouse != null ? henHouse.transform.parent : null;
        if (parent == null)
        {
            var dress = GameObject.Find("House_Dressing");
            parent = dress != null ? dress.transform : null;
        }

        Vector2[] offsets = { new Vector2(1.2f, 0.8f), new Vector2(-0.6f, 1.4f), new Vector2(1.8f, -0.5f) };
        bool procedural = prefab.name.StartsWith("__ProcChicken", StringComparison.Ordinal);
        for (int i = 0; i < offsets.Length; i++)
        {
            float x = anchor.x + offsets[i].x;
            float z = anchor.z + offsets[i].y;
            GameObject go = null;
            if (!procedural)
            {
                try { go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); }
                catch { go = null; }
            }
            if (go == null) go = UnityEngine.Object.Instantiate(prefab);
            go.name = $"Chicken_{i}";
            go.hideFlags = HideFlags.None;
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(x, 0f, z);
            go.transform.localScale = Vector3.one * (procedural ? 1f : 0.32f);
            go.transform.rotation = Quaternion.Euler(0f, i * 70f, 0f);
            SnapFeetToTerrain(go, terrain, terrainPos, out _);
            spawned++;
            _sb.AppendLine($"CHICKEN_SPAWN {GetPath(go)} @ ({x:F1}, {z:F1}) proc={procedural}");
        }
        if (procedural)
            UnityEngine.Object.DestroyImmediate(prefab);
        return fixedCount;
    }

    private static GameObject BuildProceduralChickenPrefab()
    {
        var root = new GameObject("__ProcChicken");
        root.hideFlags = HideFlags.HideAndDontSave;
        var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        body.name = "Body";
        body.transform.SetParent(root.transform, false);
        body.transform.localScale = new Vector3(0.35f, 0.28f, 0.45f);
        body.transform.localPosition = new Vector3(0f, 0.18f, 0f);
        var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head";
        head.transform.SetParent(root.transform, false);
        head.transform.localScale = new Vector3(0.18f, 0.18f, 0.18f);
        head.transform.localPosition = new Vector3(0f, 0.34f, 0.22f);
        var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat = new Material(shader);
        mat.color = new Color(0.85f, 0.78f, 0.65f);
        foreach (var r in root.GetComponentsInChildren<Renderer>())
            r.sharedMaterial = mat;
        foreach (var c in root.GetComponentsInChildren<Collider>())
            UnityEngine.Object.DestroyImmediate(c);
        return root;
    }

    private static GameObject FindHenHouse()
    {
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t != null && t.name.IndexOf("Hen_House", StringComparison.OrdinalIgnoreCase) >= 0)
                return t.gameObject;
        }
        return null;
    }

    private static GameObject LoadChickensPrefab()
    {
        if (!File.Exists(Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, ChickensAsset.Replace('/', Path.DirectorySeparatorChar))))
        {
            // Resolve via AssetDatabase path only
        }

        AssetDatabase.ImportAsset(ChickensAsset, ImportAssetOptions.ForceSynchronousImport);
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(ChickensAsset);
        if (go != null) return go;
        var main = AssetDatabase.LoadMainAssetAtPath(ChickensAsset);
        if (main is GameObject mg) return mg;

        // glTFast sometimes exposes only meshes — wrap first mesh child into a temp prefab instance
        var all = AssetDatabase.LoadAllAssetsAtPath(ChickensAsset);
        GameObject firstMeshGo = null;
        foreach (var a in all)
        {
            if (a is GameObject g)
            {
                if (g.GetComponentInChildren<MeshFilter>(true) != null || g.GetComponentInChildren<MeshRenderer>(true) != null)
                    return g;
                firstMeshGo ??= g;
            }
            if (a is Mesh mesh)
            {
                var wrap = new GameObject("Chicken_MeshWrap");
                wrap.hideFlags = HideFlags.HideAndDontSave;
                var mf = wrap.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                wrap.AddComponent<MeshRenderer>();
                return wrap;
            }
        }
        if (firstMeshGo != null) return firstMeshGo;

        string[] guids = AssetDatabase.FindAssets("Chickens_Set");
        foreach (var guid in guids)
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceSynchronousImport);
            var m = AssetDatabase.LoadMainAssetAtPath(p) as GameObject;
            if (m != null) return m;
            foreach (var a in AssetDatabase.LoadAllAssetsAtPath(p))
                if (a is GameObject g2) return g2;
        }
        _sb?.AppendLine("LoadChickensPrefab: assets@path=" + (all?.Length ?? -1));
        return null;
    }

    private static bool SnapFeetToTerrain(GameObject go, Terrain terrain, Vector3 terrainPos, out float delta)
    {
        delta = 0f;
        var renderers = go.GetComponentsInChildren<Renderer>(true);
        if (renderers == null || renderers.Length == 0) return false;

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            if (renderers[i] != null) b.Encapsulate(renderers[i].bounds);
        }

        float groundY = terrain.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) + terrainPos.y;
        delta = groundY - b.min.y;
        if (Mathf.Abs(delta) < 0.02f) return false;

        Vector3 p = go.transform.position;
        p.y += delta;
        go.transform.position = p;
        return true;
    }

    private static Transform ResolveDecorativeRoot(Transform t)
    {
        if (IsStoveName(t.name) || IsMoundName(t.name) || IsVillagePropName(t.name))
            return t;
        if (t.parent != null && (IsStoveName(t.parent.name) || IsMoundName(t.parent.name) || IsVillagePropName(t.parent.name)))
            return t.parent;
        return null;
    }

    private static bool IsChickenName(string name)
    {
        if (IsChickenExcluded(name)) return false;
        foreach (var c in ChickenContains)
        {
            if (name.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return string.Equals(name, "Ga", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsChickenExcluded(string name)
    {
        foreach (var e in ChickenExclude)
        {
            if (name.IndexOf(e, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static bool IsStoveName(string name)
    {
        foreach (var s in StoveContains)
            if (name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static bool IsMoundName(string name)
    {
        foreach (var m in MoundContains)
            if (name.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static bool IsVillagePropName(string name)
    {
        foreach (var v in VillagePropContains)
            if (name.IndexOf(v, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static bool IsProtected(string name)
    {
        foreach (var p in ProtectContains)
            if (name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static bool HasGameplay(GameObject go)
    {
        if (go.CompareTag("Player")) return true;
        if (go.GetComponentInChildren<NavMeshAgent>(true) != null) return true;
        if (go.GetComponentInChildren<CharacterController>(true) != null) return true;
        foreach (var b in go.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (b == null) continue;
            string tn = b.GetType().Name;
            if (tn.IndexOf("Quest", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Guard", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Stealth", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Hide", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Buffalo", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Trigger", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static bool IsOutside(float x, float z, float minX, float maxX, float minZ, float maxZ, float margin)
    {
        return x < minX - margin || x > maxX + margin || z < minZ - margin || z > maxZ + margin;
    }

    private static bool IsWithinEdgeBand(float x, float z, float minX, float maxX, float minZ, float maxZ, float band)
    {
        if (IsOutside(x, z, minX, maxX, minZ, maxZ, 0f)) return false;
        float dx = Mathf.Min(x - minX, maxX - x);
        float dz = Mathf.Min(z - minZ, maxZ - z);
        return Mathf.Min(dx, dz) <= band;
    }

    private static void EnsureWalls(float minX, float maxX, float minZ, float maxZ, float terrainY)
    {
        var existing = GameObject.Find(WallsParentName);
        if (existing != null)
            UnityEngine.Object.DestroyImmediate(existing);

        var parent = new GameObject(WallsParentName);
        float inset = WallInset;
        float innerMinX = minX + inset;
        float innerMaxX = maxX - inset;
        float innerMinZ = minZ + inset;
        float innerMaxZ = maxZ - inset;
        float width = innerMaxX - innerMinX;
        float depth = innerMaxZ - innerMinZ;
        float midX = (innerMinX + innerMaxX) * 0.5f;
        float midZ = (innerMinZ + innerMaxZ) * 0.5f;
        float y = terrainY + WallY;

        MakeWall(parent.transform, "Wall_North", new Vector3(midX, y, innerMaxZ), new Vector3(width + WallThickness, WallHeight, WallThickness));
        MakeWall(parent.transform, "Wall_South", new Vector3(midX, y, innerMinZ), new Vector3(width + WallThickness, WallHeight, WallThickness));
        MakeWall(parent.transform, "Wall_East", new Vector3(innerMaxX, y, midZ), new Vector3(WallThickness, WallHeight, depth + WallThickness));
        MakeWall(parent.transform, "Wall_West", new Vector3(innerMinX, y, midZ), new Vector3(WallThickness, WallHeight, depth + WallThickness));
    }

    private static void MakeWall(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, true);
        go.transform.position = pos;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = false;
        box.size = size;
    }

    private static string GetPath(GameObject go)
    {
        var stack = new Stack<string>();
        var t = go.transform;
        while (t != null) { stack.Push(t.name); t = t.parent; }
        return string.Join("/", stack);
    }
}

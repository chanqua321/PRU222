using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Live env pass trên scene đang mở:
/// xóa sáo, sơn terrain, lấp khoảng trống, dressing cầu/cây/nhà.
/// Trigger: tạo file Assets/Editor/.run_live_env_pass
/// Menu: Kim Đồng / ★ Live Env Pass (scene đang mở)
/// </summary>
[InitializeOnLoad]
public static class KimDongLiveEnvPass
{
    private const string TriggerPath = "Assets/Editor/.run_live_env_pass";
    private const string GroupName = "LiveEnvPass_Dressing";

    private static readonly string[] VillagePropPaths =
    {
        "Assets/Models/MapComplete/Village_Prop_A.glb",
        "Assets/Models/MapComplete/Village_Prop_B.glb",
        "Assets/Models/MapComplete/Village_Prop_C.glb",
        "Assets/Models/MapComplete/Village_Prop_D.glb",
        "Assets/Models/MapComplete/Village_Prop_E.glb",
        "Assets/Models/MapComplete/Village_Prop_F.glb",
        "Assets/Models/MapComplete/Village_Prop_G.glb",
        "Assets/Models/MapComplete/Village_Prop_H.glb",
    };

    private static readonly string[] BushPaths =
    {
        "Assets/Models/MapComplete/Bush_Dense.glb",
        "Assets/Models/MapComplete/Bush_Highland.glb",
        "Assets/Models/MapComplete/Bush_Stealth_A.glb",
        "Assets/Models/MapComplete/Bush_Stealth_B.glb",
        "Assets/Models/MapComplete/Bush_Tangle.glb",
        "Assets/Models/MapComplete/Bush_Thick.glb",
    };

    private static readonly string[] RockPaths =
    {
        "Assets/Models/Environment/Da.glb",
        "Assets/Models/Environment_Extra/RockFormation.glb",
        "Assets/Models/Environment_Extra/RockyOutcrop.glb",
        "Assets/Models/Environment_Extra/StumpsRocksBamboo.glb",
    };

    private static readonly HashSet<string> GameplayProtect = new HashSet<string>
    {
        "Player_KimDong", "CanBo_GiaoLien", "SPAWN_KimDong", "EXTRACTION_BiaRung",
        "QUEST_NhatThuMat", "TUT_NupBui", "TUT_NguyTrangTrau", "TUT_LoiSuoiXoaMui",
        "DANGER_TramGac", "PatrolRoute_Outpost",
    };

    private static readonly Vector2[] PathKeepClear =
    {
        new Vector2(6f, 1f), new Vector2(15f, 2.5f), new Vector2(30f, 2f),
        new Vector2(46f, -1f), new Vector2(58f, 0f), new Vector2(72f, 1f),
        new Vector2(92f, 3f), new Vector2(104f, 0f),
    };

    private static Terrain _terrain;

    static KimDongLiveEnvPass()
    {
        EditorApplication.delayCall += TryAutoRun;
    }

    private static void TryAutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        if (!File.Exists(Path.Combine(Application.dataPath, "Editor/.run_live_env_pass")))
        {
            return;
        }

        try
        {
            File.Delete(Path.Combine(Application.dataPath, "Editor/.run_live_env_pass"));
            AssetDatabase.Refresh();
        }
        catch
        {
            // ignore
        }

        Run();
    }

    [MenuItem("Kim Đồng/★ Live Env Pass (scene đang mở)", priority = 0)]
    public static void RunFromMenu() => Run();

    public static void Run()
    {
        if (EditorApplication.isPlaying)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += Run;
            return;
        }

        const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
        Scene scene = EditorSceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path) || scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        _terrain = Terrain.activeTerrain ?? GameObject.Find("Terrain_AAA")?.GetComponent<Terrain>();
        if (_terrain == null)
        {
            foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                _terrain = t;
                break;
            }
        }

        if (_terrain == null)
        {
            Debug.LogError("[LiveEnv] Khong thay Terrain.");
            return;
        }

        Random.InitState(20260711);
        Undo.IncrementCurrentGroup();
        int undo = Undo.GetCurrentGroup();

        int flutes = RemoveAllFlutes();
        PaintTerrainBlend();
        List<Vector2> empties = DetectEmptyPatches(2.1f);

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
        {
            Undo.DestroyObjectImmediate(old);
        }

        var group = new GameObject(GroupName);
        Undo.RegisterCreatedObjectUndo(group, "LiveEnvPass");

        FillEmptyPatches(group.transform, empties);
        ScatterGeneral(group.transform);
        DressBridges(group.transform);
        DressLargeTrees(group.transform);
        DressHouses(group.transform);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Undo.CollapseUndoOperations(undo);

        Debug.Log($"<color=#7CFC00>[LiveEnv] DONE — removed {flutes} flutes, filled {empties.Count} empty patches, scene saved: {scene.path}</color>");
    }

    // ------------------------------------------------------------------ 1) remove flutes
    private static int RemoveAllFlutes()
    {
        int n = 0;
        var doomed = new List<GameObject>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t == null)
            {
                continue;
            }

            string name = t.name;
            bool hit =
                name.Equals("Sao", System.StringComparison.OrdinalIgnoreCase) ||
                name.IndexOf("Sao", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("Flute", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("BambooFlute", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("cay sao", System.StringComparison.OrdinalIgnoreCase) >= 0;

            // Oversized cylinder-like Sao mesh (longest axis > 4m)
            if (!hit && TryBounds(t, out Bounds b))
            {
                float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (longest > 4f && name.IndexOf("Sao", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    hit = true;
                }
            }

            if (!hit)
            {
                continue;
            }

            // Prefer root named Sao
            Transform root = t;
            while (root.parent != null &&
                   root.parent.name.IndexOf("Sao", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                root = root.parent;
            }

            if (!doomed.Contains(root.gameObject))
            {
                doomed.Add(root.gameObject);
            }
        }

        // Also destroy by Prefab/asset name Sao
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r == null)
            {
                continue;
            }

            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(r.gameObject);
            if (!string.IsNullOrEmpty(path) && path.IndexOf("Sao.glb", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                GameObject root = PrefabUtility.GetNearestPrefabInstanceRoot(r.gameObject) ?? r.gameObject;
                if (!doomed.Contains(root))
                {
                    doomed.Add(root);
                }
            }
        }

        foreach (var go in doomed)
        {
            if (go == null)
            {
                continue;
            }

            Undo.DestroyObjectImmediate(go);
            n++;
        }

        Debug.Log($"[LiveEnv] Removed {n} bamboo flute objects.");
        return n;
    }

    // ------------------------------------------------------------------ 2-3) terrain paint
    private static void PaintTerrainBlend()
    {
        // Reuse stylized layers (grass/dirt/mud-gravel).
        KimDongTerrainStylize.Run();

        TerrainData td = _terrain.terrainData;
        if (td.terrainLayers == null || td.alphamapLayers < 3)
        {
            return;
        }

        Vector3 tpos = _terrain.transform.position;
        Vector3 size = td.size;
        int aRes = td.alphamapResolution;
        int layers = td.alphamapLayers;
        float[,,] alpha = td.GetAlphamaps(0, 0, aRes, aRes);

        int grassL = 0;
        int grassD = Mathf.Min(1, layers - 1);
        int dirt = Mathf.Min(2, layers - 1);
        int gravel = Mathf.Min(3, layers - 1);

        List<Vector3> bridges = FindByNameContains("Cau", "Bridge", "bridge");
        List<Vector3> houses = FindHousePositions();
        List<Vector3> trees = FindLargeTrees();

        for (int y = 0; y < aRes; y++)
        {
            float wz = tpos.z + (y / (float)(aRes - 1)) * size.z;
            for (int x = 0; x < aRes; x++)
            {
                float wx = tpos.x + (x / (float)(aRes - 1)) * size.x;
                float n = Mathf.PerlinNoise(wx * 0.07f + 3f, wz * 0.07f + 9f);
                float n2 = Mathf.PerlinNoise(wx * 0.18f, wz * 0.18f);

                float dPath = DistToPath(wx, wz);
                float path = Mathf.Clamp01(1f - Mathf.InverseLerp(0.5f, 2.8f, dPath));

                float mud = 0f;
                foreach (Vector3 b in bridges)
                {
                    float d = Vector2.Distance(new Vector2(wx, wz), new Vector2(b.x, b.z));
                    mud = Mathf.Max(mud, Mathf.Clamp01(1f - Mathf.InverseLerp(1.5f, 7f, d)) * 0.7f);
                }

                // Village yard dirt
                float yard = 0f;
                foreach (Vector3 h in houses)
                {
                    float d = Vector2.Distance(new Vector2(wx, wz), new Vector2(h.x, h.z));
                    yard = Mathf.Max(yard, Mathf.Clamp01(1f - Mathf.InverseLerp(2f, 8f, d)) * 0.45f);
                }

                // Under trees: darker grass / leaves dirt
                float shade = 0f;
                foreach (Vector3 tr in trees)
                {
                    float d = Vector2.Distance(new Vector2(wx, wz), new Vector2(tr.x, tr.z));
                    shade = Mathf.Max(shade, Mathf.Clamp01(1f - Mathf.InverseLerp(1f, 5.5f, d)) * 0.4f);
                }

                float dirtW = Mathf.Clamp01(path * 0.85f + yard * 0.5f + mud * 0.35f);
                float gravelW = Mathf.Clamp01(path * 0.2f * n2 + mud * 0.25f);
                float mudW = Mathf.Clamp01(mud * (0.55f + n * 0.3f));
                float grassDW = Mathf.Clamp01(shade * 0.6f + (1f - path) * n * 0.35f);
                float grassLW = Mathf.Clamp01(1f - dirtW - gravelW - mudW - grassDW * 0.5f);

                float sum = grassLW + grassDW + dirtW + gravelW + mudW + 1e-5f;
                for (int l = 0; l < layers; l++)
                {
                    alpha[y, x, l] = 0f;
                }

                alpha[y, x, grassL] = grassLW / sum;
                alpha[y, x, grassD] = grassDW / sum;
                alpha[y, x, dirt] = (dirtW + mudW * 0.5f) / sum;
                alpha[y, x, gravel] = (gravelW + mudW * 0.5f) / sum;
            }
        }

        td.SetAlphamaps(0, 0, alpha);
        Debug.Log("[LiveEnv] Terrain painted — grass/dirt/mud/gravel blend.");
    }

    // ------------------------------------------------------------------ empty patches
    private static List<Vector2> DetectEmptyPatches(float cell)
    {
        var empties = new List<Vector2>();
        var occupied = new List<Bounds>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (r == null || !r.enabled)
            {
                continue;
            }

            if (r.GetComponentInParent<Terrain>() != null)
            {
                continue;
            }

            Bounds b = r.bounds;
            if (b.size.x * b.size.z < 0.05f)
            {
                continue;
            }

            occupied.Add(b);
        }

        for (float x = 2f; x < 105f; x += cell)
        {
            for (float z = -22f; z <= 22f; z += cell)
            {
                if (DistToPath(x, z) < 2.2f)
                {
                    continue;
                }

                if (IsNearGameplay(x, z, 3f))
                {
                    continue;
                }

                bool blocked = false;
                foreach (Bounds b in occupied)
                {
                    if (x > b.min.x - 0.5f && x < b.max.x + 0.5f &&
                        z > b.min.z - 0.5f && z < b.max.z + 0.5f)
                    {
                        blocked = true;
                        break;
                    }
                }

                if (!blocked)
                {
                    empties.Add(new Vector2(x + Rand(-0.4f, 0.4f), z + Rand(-0.4f, 0.4f)));
                }
            }
        }

        Debug.Log($"[LiveEnv] Empty patches >~2x2m: {empties.Count}");
        return empties;
    }

    private static void FillEmptyPatches(Transform parent, List<Vector2> empties)
    {
        var zone = new GameObject("EmptyPatch_Fill").transform;
        zone.SetParent(parent, false);
        List<GameObject> bushes = Load(BushPaths);
        List<GameObject> rocks = Load(RockPaths);

        // Cap for perf — prioritize spread
        int step = Mathf.Max(1, empties.Count / 120);
        for (int i = 0; i < empties.Count; i += step)
        {
            Vector2 p = empties[i];
            float pick = Hash01(p.x, p.y);
            if (pick < 0.45f)
            {
                BuildGrass(zone, p.x, p.y, tall: pick < 0.25f);
                if (pick < 0.15f)
                {
                    BuildFlower(zone, p.x + 0.3f, p.y - 0.2f);
                }
            }
            else if (pick < 0.7f && bushes.Count > 0)
            {
                Place(bushes[(i / step) % bushes.Count], zone, p.x, p.y, Rand(0.45f, 0.9f), shadows: false);
            }
            else if (rocks.Count > 0)
            {
                PlaceRock(rocks[(i / step) % rocks.Count], zone, p.x, p.y, Rand(0.2f, 0.5f), 0.3f);
            }
            else
            {
                BuildBranch(zone, p.x, p.y);
            }
        }
    }

    // ------------------------------------------------------------------ scatter
    private static void ScatterGeneral(Transform parent)
    {
        var zone = new GameObject("Scatter_Details").transform;
        zone.SetParent(parent, false);
        List<GameObject> bushes = Load(BushPaths);
        List<GameObject> rocks = Load(RockPaths);

        for (int i = 0; i < 80; i++)
        {
            float x = Rand(4f, 100f);
            float z = Rand(-20f, 20f);
            if (DistToPath(x, z) < 2.4f || IsNearGameplay(x, z, 2.5f))
            {
                continue;
            }

            float pick = Random.value;
            if (pick < 0.35f)
            {
                for (int k = 0; k < Random.Range(2, 5); k++)
                {
                    BuildGrass(zone, x + Rand(-1.2f, 1.2f), z + Rand(-1.2f, 1.2f), tall: Random.value > 0.4f);
                }

                if (Random.value < 0.4f)
                {
                    BuildFlower(zone, x + Rand(-0.8f, 0.8f), z + Rand(-0.8f, 0.8f));
                }
            }
            else if (pick < 0.6f && bushes.Count > 0)
            {
                Place(bushes[Random.Range(0, bushes.Count)], zone, x, z, Rand(0.5f, 1.0f), shadows: false);
            }
            else if (pick < 0.85f && rocks.Count > 0)
            {
                PlaceRock(rocks[Random.Range(0, rocks.Count)], zone, x, z, Rand(0.2f, 0.7f), Rand(0.15f, 0.4f));
            }
            else
            {
                BuildBranch(zone, x, z);
            }
        }
    }

    // ------------------------------------------------------------------ bridges
    private static void DressBridges(Transform parent)
    {
        var zone = new GameObject("Bridge_Dressing").transform;
        zone.SetParent(parent, false);
        List<GameObject> rocks = Load(RockPaths);
        List<Vector3> bridges = FindByNameContains("Cau", "Bridge", "CAU");

        // Known stream crossing near x~58
        if (bridges.Count == 0)
        {
            bridges.Add(new Vector3(58f, 0f, 0f));
        }

        foreach (Vector3 b in bridges)
        {
            for (int i = 0; i < 10; i++)
            {
                float ang = Rand(0f, 360f) * Mathf.Deg2Rad;
                float r = Rand(2.5f, 6.5f);
                float x = b.x + Mathf.Cos(ang) * r;
                float z = b.z + Mathf.Sin(ang) * r;
                if (DistToPath(x, z) < 1.2f)
                {
                    continue;
                }

                if (rocks.Count > 0 && Random.value < 0.55f)
                {
                    PlaceRock(rocks[i % rocks.Count], zone, x, z, Rand(0.25f, 0.7f), 0.35f);
                }
                else
                {
                    BuildReed(zone, x, z);
                }

                BuildGrass(zone, x + Rand(-0.5f, 0.5f), z + Rand(-0.5f, 0.5f), tall: true);
            }
        }
    }

    // ------------------------------------------------------------------ large trees
    private static void DressLargeTrees(Transform parent)
    {
        var zone = new GameObject("TreeBase_Dressing").transform;
        zone.SetParent(parent, false);
        List<GameObject> bushes = Load(BushPaths);
        List<Vector3> trees = FindLargeTrees();

        foreach (Vector3 t in trees)
        {
            // Roots (proxy)
            for (int i = 0; i < 3; i++)
            {
                float ang = (i * 120f + Rand(-20f, 20f)) * Mathf.Deg2Rad;
                BuildRoot(zone, t.x + Mathf.Cos(ang) * Rand(0.6f, 1.4f), t.z + Mathf.Sin(ang) * Rand(0.6f, 1.4f));
            }

            if (bushes.Count > 0)
            {
                Place(bushes[Random.Range(0, bushes.Count)], zone,
                    t.x + Rand(-2.2f, 2.2f), t.z + Rand(-2.2f, 2.2f), Rand(0.4f, 0.8f), shadows: false);
            }

            for (int i = 0; i < 3; i++)
            {
                BuildMushroom(zone, t.x + Rand(-1.5f, 1.5f), t.z + Rand(-1.5f, 1.5f));
            }

            for (int i = 0; i < 4; i++)
            {
                BuildLeafPatch(zone, t.x + Rand(-2.5f, 2.5f), t.z + Rand(-2.5f, 2.5f));
            }
        }
    }

    // ------------------------------------------------------------------ houses
    private static void DressHouses(Transform parent)
    {
        var zone = new GameObject("House_Dressing").transform;
        zone.SetParent(parent, false);
        List<GameObject> props = Load(VillagePropPaths);
        List<Vector3> houses = FindHousePositions();
        if (houses.Count == 0)
        {
            houses.AddRange(new[]
            {
                new Vector3(1f, 0f, -9f), new Vector3(12f, 0f, 11f), new Vector3(-6f, 0f, 2f),
                new Vector3(-3f, 0f, 7f), new Vector3(9f, 0f, -12f),
            });
        }

        foreach (Vector3 h in houses)
        {
            BuildFence(zone, h.x + Rand(2.2f, 4f), h.z + Rand(1.5f, 3.2f), Rand(-30f, 90f));
            BuildFirewood(zone, h.x + Rand(-2.8f, -1.2f), h.z + Rand(1.2f, 2.8f));
            BuildJar(zone, h.x + Rand(1.5f, 3f), h.z + Rand(-2.5f, -1f));
            BuildBasket(zone, h.x + Rand(-1.5f, 1.5f), h.z + Rand(2f, 3.5f));
            BuildTool(zone, h.x + Rand(2f, 3.5f), h.z + Rand(0.5f, 2f));

            if (props.Count > 0)
            {
                for (int i = 0; i < 4; i++)
                {
                    float ang = (i * 70f + 15f) * Mathf.Deg2Rad;
                    float r = 2.5f + (i % 2) * 0.8f;
                    float x = h.x + Mathf.Cos(ang) * r;
                    float z = h.z + Mathf.Sin(ang) * r;
                    if (DistToPath(x, z) < 1.5f)
                    {
                        continue;
                    }

                    Place(props[i % props.Count], zone, x, z, Rand(0.45f, 0.85f));
                }
            }
        }
    }

    // ------------------------------------------------------------------ builders
    private static void BuildGrass(Transform parent, float x, float z, bool tall)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = tall ? "TallGrass" : "ShortGrass";
        g.transform.SetParent(parent, false);
        float h = tall ? Rand(0.4f, 0.8f) : Rand(0.15f, 0.32f);
        g.transform.position = new Vector3(x, GroundY(x, z) + h * 0.5f, z);
        g.transform.rotation = Quaternion.Euler(Rand(-6f, 6f), Rand(0f, 360f), Rand(-6f, 6f));
        g.transform.localScale = new Vector3(Rand(0.07f, 0.15f), h, Rand(0.07f, 0.15f));
        Object.DestroyImmediate(g.GetComponent<Collider>());
        Tint(g, tall ? new Color(0.27f, 0.4f, 0.17f) : new Color(0.35f, 0.47f, 0.22f));
    }

    private static void BuildFlower(Transform parent, float x, float z)
    {
        var f = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        f.name = "Flower";
        f.transform.SetParent(parent, false);
        f.transform.position = new Vector3(x, GroundY(x, z) + 0.1f, z);
        f.transform.localScale = Vector3.one * Rand(0.07f, 0.12f);
        Object.DestroyImmediate(f.GetComponent<Collider>());
        Color[] cols = { new Color(0.85f, 0.72f, 0.3f), new Color(0.78f, 0.35f, 0.35f), new Color(0.9f, 0.88f, 0.8f) };
        Tint(f, cols[Random.Range(0, cols.Length)]);
    }

    private static void BuildBranch(Transform parent, float x, float z)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        b.name = "FallenBranch";
        b.transform.SetParent(parent, false);
        b.transform.position = new Vector3(x, GroundY(x, z) + 0.05f, z);
        b.transform.rotation = Quaternion.Euler(0f, Rand(0f, 360f), 90f);
        b.transform.localScale = new Vector3(0.04f, Rand(0.35f, 0.7f), 0.04f);
        Object.DestroyImmediate(b.GetComponent<Collider>());
        Tint(b, new Color(0.3f, 0.22f, 0.14f));
    }

    private static void BuildReed(Transform parent, float x, float z)
    {
        for (int i = 0; i < 3; i++)
        {
            var r = GameObject.CreatePrimitive(PrimitiveType.Cube);
            r.name = "Reed";
            r.transform.SetParent(parent, false);
            float h = Rand(0.7f, 1.2f);
            r.transform.position = new Vector3(x + Rand(-0.2f, 0.2f), GroundY(x, z) + h * 0.5f, z + Rand(-0.2f, 0.2f));
            r.transform.localScale = new Vector3(0.04f, h, 0.04f);
            Object.DestroyImmediate(r.GetComponent<Collider>());
            Tint(r, new Color(0.32f, 0.42f, 0.2f));
        }
    }

    private static void BuildRoot(Transform parent, float x, float z)
    {
        var r = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        r.name = "Root";
        r.transform.SetParent(parent, false);
        r.transform.position = new Vector3(x, GroundY(x, z) + 0.06f, z);
        r.transform.rotation = Quaternion.Euler(Rand(-10f, 10f), Rand(0f, 360f), 85f);
        r.transform.localScale = new Vector3(0.08f, 0.45f, 0.08f);
        Object.DestroyImmediate(r.GetComponent<Collider>());
        Tint(r, new Color(0.25f, 0.18f, 0.12f));
    }

    private static void BuildMushroom(Transform parent, float x, float z)
    {
        var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stem.name = "Mushroom";
        stem.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        stem.transform.position = new Vector3(x, gy + 0.08f, z);
        stem.transform.localScale = new Vector3(0.05f, 0.08f, 0.05f);
        Object.DestroyImmediate(stem.GetComponent<Collider>());
        Tint(stem, new Color(0.85f, 0.8f, 0.7f));
        var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        cap.name = "Cap";
        cap.transform.SetParent(stem.transform, false);
        cap.transform.localPosition = new Vector3(0f, 1.1f, 0f);
        cap.transform.localScale = new Vector3(2.2f, 1.0f, 2.2f);
        Object.DestroyImmediate(cap.GetComponent<Collider>());
        Tint(cap, new Color(0.7f, 0.25f, 0.2f));
    }

    private static void BuildLeafPatch(Transform parent, float x, float z)
    {
        var l = GameObject.CreatePrimitive(PrimitiveType.Cube);
        l.name = "FallenLeaves";
        l.transform.SetParent(parent, false);
        l.transform.position = new Vector3(x, GroundY(x, z) + 0.02f, z);
        l.transform.rotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);
        l.transform.localScale = new Vector3(Rand(0.5f, 1.1f), 0.03f, Rand(0.4f, 0.9f));
        Object.DestroyImmediate(l.GetComponent<Collider>());
        Tint(l, new Color(0.4f, 0.32f, 0.14f));
    }

    private static void BuildFence(Transform parent, float x, float z, float yaw)
    {
        var root = new GameObject("Fence");
        root.transform.SetParent(parent, false);
        root.transform.position = new Vector3(x, GroundY(x, z), z);
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        for (int i = 0; i < 4; i++)
        {
            var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.transform.SetParent(root.transform, false);
            post.transform.localPosition = new Vector3(i * 0.5f, 0.4f, 0f);
            post.transform.localScale = new Vector3(0.05f, 0.4f, 0.05f);
            Object.DestroyImmediate(post.GetComponent<Collider>());
            Tint(post, new Color(0.36f, 0.26f, 0.15f));
            if (i < 3)
            {
                var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rail.transform.SetParent(root.transform, false);
                rail.transform.localPosition = new Vector3(i * 0.5f + 0.25f, 0.5f, 0f);
                rail.transform.localScale = new Vector3(0.45f, 0.04f, 0.04f);
                Object.DestroyImmediate(rail.GetComponent<Collider>());
                Tint(rail, new Color(0.4f, 0.3f, 0.17f));
            }
        }
    }

    private static void BuildFirewood(Transform parent, float x, float z)
    {
        for (int i = 0; i < 3; i++)
        {
            var log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            log.name = "Firewood";
            log.transform.SetParent(parent, false);
            log.transform.position = new Vector3(x + i * 0.1f, GroundY(x, z) + 0.08f + i * 0.04f, z);
            log.transform.rotation = Quaternion.Euler(0f, Rand(0f, 25f), 90f);
            log.transform.localScale = new Vector3(0.07f, 0.32f, 0.07f);
            Object.DestroyImmediate(log.GetComponent<Collider>());
            Tint(log, new Color(0.34f, 0.24f, 0.14f));
        }
    }

    private static void BuildJar(Transform parent, float x, float z)
    {
        var j = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        j.name = "ClayJar";
        j.transform.SetParent(parent, false);
        j.transform.position = new Vector3(x, GroundY(x, z) + 0.28f, z);
        j.transform.localScale = new Vector3(0.32f, 0.28f, 0.32f);
        Object.DestroyImmediate(j.GetComponent<Collider>());
        Tint(j, new Color(0.45f, 0.36f, 0.28f));
    }

    private static void BuildBasket(Transform parent, float x, float z)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        b.name = "Basket";
        b.transform.SetParent(parent, false);
        b.transform.position = new Vector3(x, GroundY(x, z) + 0.16f, z);
        b.transform.localScale = new Vector3(0.4f, 0.16f, 0.4f);
        Object.DestroyImmediate(b.GetComponent<Collider>());
        Tint(b, new Color(0.6f, 0.46f, 0.26f));
    }

    private static void BuildTool(Transform parent, float x, float z)
    {
        var t = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        t.name = "FarmTool";
        t.transform.SetParent(parent, false);
        t.transform.position = new Vector3(x, GroundY(x, z) + 0.5f, z);
        t.transform.rotation = Quaternion.Euler(15f, Rand(0f, 360f), 10f);
        t.transform.localScale = new Vector3(0.035f, 0.5f, 0.035f);
        Object.DestroyImmediate(t.GetComponent<Collider>());
        Tint(t, new Color(0.28f, 0.2f, 0.12f));
    }

    private static void Tint(GameObject go, Color c)
    {
        var r = go.GetComponent<Renderer>();
        if (r == null)
        {
            return;
        }

        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var m = new Material(sh);
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color"))
        {
            m.color = c;
        }

        m.enableInstancing = true;
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

    private static void Place(GameObject src, Transform parent, float x, float z, float height, bool shadows = true)
    {
        if (src == null || IsNearGameplay(x, z, 2f))
        {
            return;
        }

        var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
        if (go == null)
        {
            go = Object.Instantiate(src, parent);
        }

        go.name = src.name;
        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        go.transform.position = new Vector3(x, GroundY(x, z), z);
        go.transform.rotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);
        var rend = go.GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            float h = Mathf.Max(0.05f, rend.bounds.size.y);
            go.transform.localScale = Vector3.one * (height / h);
            SnapBottom(go);
            foreach (var rr in go.GetComponentsInChildren<Renderer>())
            {
                rr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (rr.sharedMaterial != null)
                {
                    rr.sharedMaterial.enableInstancing = true;
                }
            }
        }
    }

    private static void PlaceRock(GameObject src, Transform parent, float x, float z, float scale, float bury)
    {
        if (src == null)
        {
            return;
        }

        var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
        if (go == null)
        {
            go = Object.Instantiate(src, parent);
        }

        go.name = "Rock";
        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        go.transform.position = new Vector3(x, GroundY(x, z), z);
        go.transform.rotation = Quaternion.Euler(Rand(-12f, 12f), Rand(0f, 360f), Rand(-12f, 12f));
        go.transform.localScale = Vector3.one * scale;
        SnapBottom(go);
        go.transform.position += Vector3.down * (scale * bury * 0.35f);
    }

    private static void SnapBottom(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0)
        {
            return;
        }

        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++)
        {
            b.Encapsulate(rs[i].bounds);
        }

        Vector3 p = go.transform.position;
        go.transform.position = new Vector3(p.x, p.y + (GroundY(p.x, p.z) - b.min.y), p.z);
    }

    private static List<GameObject> Load(string[] paths)
    {
        var list = new List<GameObject>();
        foreach (string p in paths)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go != null && go.GetComponentInChildren<MeshRenderer>(true) != null)
            {
                list.Add(go);
            }
        }

        return list;
    }

    private static List<Vector3> FindHousePositions()
    {
        var list = new List<Vector3>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (t == null)
            {
                continue;
            }

            string n = t.name;
            if (n.IndexOf("Nung_Stilt", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Hen_House", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.Equals("Home", System.StringComparison.OrdinalIgnoreCase))
            {
                list.Add(t.position);
            }
        }

        return list;
    }

    private static List<Vector3> FindLargeTrees()
    {
        var list = new List<Vector3>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r == null)
            {
                continue;
            }

            string n = r.gameObject.name;
            Transform root = r.transform.root;
            string rn = root.name;
            bool tree =
                rn.IndexOf("Cay", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("Ancient_Tree", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("Tree", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Cay", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (!tree)
            {
                continue;
            }

            if (r.bounds.size.y < 3.5f)
            {
                continue;
            }

            Vector3 p = root.position;
            bool dup = false;
            foreach (Vector3 e in list)
            {
                if (Vector3.Distance(e, p) < 3f)
                {
                    dup = true;
                    break;
                }
            }

            if (!dup)
            {
                list.Add(p);
            }
        }

        return list;
    }

    private static List<Vector3> FindByNameContains(params string[] parts)
    {
        var list = new List<Vector3>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (t == null || t.parent == null && t.childCount == 0)
            {
                // still ok
            }

            if (t == null)
            {
                continue;
            }

            foreach (string p in parts)
            {
                if (t.name.IndexOf(p, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    list.Add(t.position);
                    break;
                }
            }
        }

        return list;
    }

    private static bool TryBounds(Transform t, out Bounds b)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0)
        {
            b = default;
            return false;
        }

        b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++)
        {
            b.Encapsulate(rs[i].bounds);
        }

        return true;
    }

    private static bool IsNearGameplay(float x, float z, float r)
    {
        foreach (string name in GameplayProtect)
        {
            GameObject go = GameObject.Find(name);
            if (go == null)
            {
                continue;
            }

            Vector3 p = go.transform.position;
            float dx = p.x - x;
            float dz = p.z - z;
            if (dx * dx + dz * dz < r * r)
            {
                return true;
            }
        }

        return false;
    }

    private static float DistToPath(float x, float z)
    {
        float best = float.MaxValue;
        for (int i = 0; i < PathKeepClear.Length - 1; i++)
        {
            Vector2 a = PathKeepClear[i];
            Vector2 b = PathKeepClear[i + 1];
            Vector2 p = new Vector2(x, z);
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
            best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
        }

        return best;
    }

    private static float GroundY(float x, float z) =>
        _terrain != null
            ? _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y
            : 0f;

    private static float Rand(float a, float b) => Random.Range(a, b);

    private static float Hash01(float x, float z)
    {
        float n = Mathf.Sin(x * 12.9898f + z * 78.233f) * 43758.5453f;
        return n - Mathf.Floor(n);
    }
}

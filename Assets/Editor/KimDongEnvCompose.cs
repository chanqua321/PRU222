using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// AAA ENV COMPOSE — cải thiện scene HIỆN CÓ trên Terrain_AAA.
/// KHÔNG tạo Terrain mới, KHÔNG đụng Player / CanBo / Guard / marker nhiệm vụ.
///
/// - Bỏ Village_GroundCarpet (nền xanh phẳng)
/// - Điêu khắc nhẹ đồi thoải + dốc quanh làng
/// - Sơn đường đất quanh co spawn → làng → rừng
/// - Blend cỏ/đất/bùn/sỏi
/// - Rải cỏ/hoa/bụi/đá/cụm cây tự nhiên
/// - Dressing kể chuyện quanh nhà (rào, củi, giỏ…)
/// - Lấp khoảng trống &gt; 8m
///
/// Batch: -executeMethod KimDongEnvCompose.Run
/// Menu: Kim Đồng / ★ AAA Env Compose (giữ Terrain)
/// </summary>
public static class KimDongEnvCompose
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "EnvCompose_Dressing";
    private const string MapRoot = "=== MAP CHAN THAT (DOC) ===";

    // Asset thật có mesh (MapComplete / Environment) — Props_Extra & Foliage/*.glb hiện EMPTY.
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
        "Assets/Models/MapComplete/Outpost_OilDrum.glb",
        "Assets/Models/MapComplete/Outpost_Prop_A.glb",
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

    private static readonly string[] TreePaths =
    {
        "Assets/Models/Environment/Cay.glb",
        "Assets/Models/MapComplete/Ancient_Tree.glb",
        "Assets/Models/MapComplete/Bamboo_Grove.glb",
    };

    // Đường mòn quanh co (spawn → làng → rừng → bìa).
    private static readonly Vector2[] WindingPath =
    {
        new Vector2(6f, 1f), new Vector2(10f, -1.5f), new Vector2(15f, 2.5f),
        new Vector2(22f, -1f), new Vector2(30f, 2f), new Vector2(38f, -3f),
        new Vector2(46f, -1f), new Vector2(54f, 2f), new Vector2(62f, -2f),
        new Vector2(72f, 1f), new Vector2(82f, -2f), new Vector2(92f, 3f),
        new Vector2(104f, 0f),
    };

    private static Terrain _terrain;
    private static readonly List<GameObject> _libs = new List<GameObject>();
    private static readonly HashSet<string> GameplayProtect = new HashSet<string>
    {
        "Player_KimDong", "CanBo_GiaoLien", "SPAWN_KimDong", "EXTRACTION_BiaRung",
        "QUEST_NhatThuMat", "TUT_NupBui", "TUT_NguyTrangTrau", "TUT_LoiSuoiXoaMui",
        "DANGER_TramGac", "PatrolRoute_Outpost",
    };

    [MenuItem("Kim Đồng/★ AAA Env Compose (giữ Terrain)", priority = 1)]
    public static void RunFromMenu()
    {
        Run();
        EditorSceneManager.SaveOpenScenes();
    }

    public static void Run()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        _terrain = Terrain.activeTerrain ?? GameObject.Find("Terrain_AAA")?.GetComponent<Terrain>();
        if (_terrain == null || _terrain.terrainData == null)
        {
            Debug.LogError("[EnvCompose] Khong thay Terrain_AAA.");
            return;
        }

        Random.InitState(20260711);

        RemoveFlatCarpets();

        // Soft sculpt chỉ 1 lần — tránh chồng đồi khi chạy lại.
        if (GameObject.Find("EnvCompose_SculptMarker") == null)
        {
            SoftSculptTerrain();
            var marker = new GameObject("EnvCompose_SculptMarker");
            marker.hideFlags = HideFlags.HideInHierarchy;
            GameObject mapRoot0 = GameObject.Find(MapRoot);
            if (mapRoot0 != null)
            {
                marker.transform.SetParent(mapRoot0.transform, true);
            }
        }
        else
        {
            Debug.Log("[EnvCompose] SoftSculpt skip — da sculpt roi.");
        }

        KimDongTerrainStylize.Run(); // splat cỏ/đất/sỏi trên Terrain hiện có
        EnhancePathSplat(); // đậm đường mòn quanh co hơn

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        var group = new GameObject(GroupName);
        GameObject mapRoot = GameObject.Find(MapRoot);
        if (mapRoot != null)
        {
            group.transform.SetParent(mapRoot.transform, true);
        }

        DressVillageStory(group.transform);
        ScatterVegetation(group.transform);
        ScatterRocks(group.transform);
        SoftenForestWall(group.transform);
        FillEmptyGaps(group.transform);

        FinalizeGroup(group);
        CleanupLibs();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("<color=#7CFC00>[EnvCompose] AAA polish DONE — Terrain giu nguyen, boi canh giau hon.</color>");
    }

    // ------------------------------------------------------------------ 0) cleanup
    private static void RemoveFlatCarpets()
    {
        DestroyByName("Village_GroundCarpet");
        DestroyContaining("Village_GroundPatch");
        DestroyContaining("GroundPad_");
    }

    // ------------------------------------------------------------------ 1) soft sculpt
    private static void SoftSculptTerrain()
    {
        TerrainData td = _terrain.terrainData;
        Vector3 tpos = _terrain.transform.position;
        Vector3 size = td.size;
        int res = td.heightmapResolution;
        float[,] h = td.GetHeights(0, 0, res, res);

        Vector2 village = new Vector2(6f, 1f);
        float maxH = size.y;

        for (int hz = 0; hz < res; hz++)
        {
            float wz = tpos.z + (hz / (float)(res - 1)) * size.z;
            for (int hx = 0; hx < res; hx++)
            {
                float wx = tpos.x + (hx / (float)(res - 1)) * size.x;
                float baseH = h[hz, hx];

                // Giữ rãnh suối (x~58) — không lấp.
                float distStream = Mathf.Abs(wx - 58f);
                float streamProtect = Mathf.Clamp01(1f - Mathf.InverseLerp(3f, 9f, distStream));

                // Đồi thoải + noise (biên độ nhỏ — không phá gameplay).
                float n1 = Mathf.PerlinNoise(wx * 0.045f + 11.2f, wz * 0.045f + 3.7f);
                float n2 = Mathf.PerlinNoise(wx * 0.11f + 40f, wz * 0.11f + 8f);
                float hills = (n1 - 0.5f) * 0.035f + (n2 - 0.5f) * 0.012f;

                // Dốc thoải ra xa làng (bowl nhẹ quanh spawn).
                float dVillage = Vector2.Distance(new Vector2(wx, wz), village);
                float bowl = Mathf.Clamp01((dVillage - 8f) / 35f) * 0.028f;

                // Path hơi thấp hơn 1 chút (đất mòn).
                float dPath = DistToPath(wx, wz);
                float pathDip = Mathf.Clamp01(1f - Mathf.InverseLerp(0.8f, 3.2f, dPath)) * -0.008f;

                float delta = (hills + bowl + pathDip) * (1f - streamProtect * 0.85f);
                h[hz, hx] = Mathf.Clamp01(baseH + delta);
            }
        }

        td.SetHeights(0, 0, h);
        Debug.Log("[EnvCompose] SoftSculptTerrain — doi thoai + doc quanh lang (giu suoi).");
    }

    // ------------------------------------------------------------------ path paint boost
    private static void EnhancePathSplat()
    {
        TerrainData td = _terrain.terrainData;
        if (td.terrainLayers == null || td.terrainLayers.Length < 3)
        {
            return;
        }

        Vector3 tpos = _terrain.transform.position;
        Vector3 size = td.size;
        int aRes = td.alphamapResolution;
        int layers = td.alphamapLayers;
        float[,,] alpha = td.GetAlphamaps(0, 0, aRes, aRes);

        // Giả định stylize: 0=cỏ sáng, 1=cỏ đậm, 2=đất, 3=sỏi
        int dirt = Mathf.Min(2, layers - 1);
        int mud = layers > 3 ? 3 : dirt;
        int grassDark = Mathf.Min(1, layers - 1);

        for (int y = 0; y < aRes; y++)
        {
            float wz = tpos.z + (y / (float)(aRes - 1)) * size.z;
            for (int x = 0; x < aRes; x++)
            {
                float wx = tpos.x + (x / (float)(aRes - 1)) * size.x;
                float dPath = DistToPath(wx, wz);
                float pathCore = Mathf.Clamp01(1f - Mathf.InverseLerp(0.4f, 1.8f, dPath));
                float pathEdge = Mathf.Clamp01(1f - Mathf.InverseLerp(1.6f, 4.5f, dPath));
                float n = Mathf.PerlinNoise(wx * 0.2f, wz * 0.2f);

                // Đất mòn giữa đường + mép cỏ đậm / sỏi nhẹ.
                float dirtW = Mathf.Clamp01(pathCore * (0.75f + n * 0.25f));
                float gravelW = Mathf.Clamp01(pathEdge * 0.25f * n);
                float mudW = Mathf.Clamp01(pathCore * 0.15f * (1f - n));

                if (dirtW + gravelW + mudW < 0.05f)
                {
                    continue;
                }

                // Trộn vào splat hiện có.
                float keep = 1f - Mathf.Clamp01(dirtW + gravelW + mudW);
                for (int l = 0; l < layers; l++)
                {
                    alpha[y, x, l] *= keep;
                }

                alpha[y, x, dirt] += dirtW;
                alpha[y, x, mud] += gravelW + mudW * 0.5f;
                if (grassDark != dirt)
                {
                    alpha[y, x, grassDark] += pathEdge * 0.15f;
                }

                // Normalize
                float sum = 0f;
                for (int l = 0; l < layers; l++)
                {
                    sum += alpha[y, x, l];
                }

                if (sum > 1e-5f)
                {
                    for (int l = 0; l < layers; l++)
                    {
                        alpha[y, x, l] /= sum;
                    }
                }
            }
        }

        td.SetAlphamaps(0, 0, alpha);
        Debug.Log("[EnvCompose] EnhancePathSplat — duong dat quanh co spawn→rung.");
    }

    // ------------------------------------------------------------------ village storytelling
    private static void DressVillageStory(Transform parent)
    {
        var zone = new GameObject("Village_StoryDress").transform;
        zone.SetParent(parent, false);

        List<GameObject> props = LoadSingles(VillagePropPaths);
        List<GameObject> rocks = LoadSingles(RockPaths);

        Vector3[] houses = FindHousePositions();
        if (houses.Length == 0)
        {
            houses = new[]
            {
                new Vector3(1f, 0f, -9f), new Vector3(12f, 0f, 11f), new Vector3(-6f, 0f, 2f),
                new Vector3(-3f, 0f, 7f), new Vector3(9f, 0f, -12f),
            };
        }

        int placed = 0;
        foreach (Vector3 hp in houses)
        {
            for (int i = 0; i < 8; i++)
            {
                float ang = (i * 47f + hp.x * 13f) * Mathf.Deg2Rad;
                float r = 2.4f + (i % 3) * 0.9f + Rand(0f, 0.7f);
                float x = hp.x + Mathf.Cos(ang) * r;
                float z = hp.z + Mathf.Sin(ang) * r;
                if (DistToPath(x, z) < 1.6f)
                {
                    continue;
                }

                if (props.Count > 0)
                {
                    PlaceClone(props[i % props.Count], zone, x, z, Rand(0.45f, 0.85f), yaw: Rand(0f, 360f));
                    placed++;
                }
            }

            BuildFenceSegment(zone, hp.x + Rand(2.5f, 4.5f), hp.z + Rand(1.5f, 3.5f), Rand(0f, 90f));
            placed++;

            if (rocks.Count > 0)
            {
                PlaceRock(rocks[Random.Range(0, rocks.Count)], zone,
                    hp.x + Rand(-3f, 3f), hp.z + Rand(-3f, 3f), Rand(0.25f, 0.55f), bury: 0.28f);
                placed++;
            }

            BuildFirewoodPile(zone, hp.x + Rand(-2.5f, -1.2f), hp.z + Rand(1.5f, 2.8f));
            placed++;
        }

        Vector2[] storySpots =
        {
            new Vector2(3f, 8f), new Vector2(5f, 10f), new Vector2(9f, -9f),
            new Vector2(12f, -7f), new Vector2(2f, -8f), new Vector2(14f, 9f),
            new Vector2(-4f, 5f), new Vector2(8f, 6f), new Vector2(0f, -5f),
            new Vector2(6f, -11f), new Vector2(-7f, -3f), new Vector2(15f, 4f),
        };
        for (int i = 0; i < storySpots.Length && props.Count > 0; i++)
        {
            PlaceClone(props[i % props.Count], zone, storySpots[i].x, storySpots[i].y,
                Rand(0.5f, 0.9f), yaw: Rand(0f, 360f));
            placed++;
        }

        BuildFenceSegment(zone, 2f, 12.5f, 8f);
        BuildFenceSegment(zone, 13f, 13.2f, -5f);
        BuildFenceSegment(zone, -1f, -11f, 95f);
        placed += 3;

        BuildHayPile(zone, 8f, -10f);
        BuildHayPile(zone, -2f, 6f);
        BuildHayPile(zone, 11f, 8f);
        BuildWaterJar(zone, 4.5f, -7f);
        BuildWaterJar(zone, -5f, 3.5f);
        BuildWaterJar(zone, 13f, -4f);
        BuildBasket(zone, 10f, -8.5f);
        BuildBasket(zone, 1.5f, 9f);
        BuildBasket(zone, -3f, -8f);
        BuildFarmTool(zone, 7f, -11f);
        BuildFarmTool(zone, -4.5f, 8f);
        BuildCrate(zone, 5f, 7.5f);
        BuildCrate(zone, 10.5f, -6f);
        placed += 14;

        Debug.Log($"[EnvCompose] Village_StoryDress — {placed} props (houses={houses.Length}, glbProps={props.Count}).");
    }

    private static void BuildFenceSegment(Transform parent, float x, float z, float yaw)
    {
        var root = new GameObject("Fence");
        root.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        root.transform.position = new Vector3(x, gy, z);
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        for (int i = 0; i < 4; i++)
        {
            var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = "Post";
            post.transform.SetParent(root.transform, false);
            post.transform.localPosition = new Vector3(i * 0.55f, 0.45f, 0f);
            post.transform.localScale = new Vector3(0.06f, 0.45f, 0.06f);
            Object.DestroyImmediate(post.GetComponent<Collider>());
            Tint(post, new Color(0.38f, 0.28f, 0.16f));
            if (i < 3)
            {
                var rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rail.name = "Rail";
                rail.transform.SetParent(root.transform, false);
                rail.transform.localPosition = new Vector3(i * 0.55f + 0.275f, 0.55f, 0f);
                rail.transform.localScale = new Vector3(0.5f, 0.05f, 0.04f);
                Object.DestroyImmediate(rail.GetComponent<Collider>());
                Tint(rail, new Color(0.42f, 0.32f, 0.18f));
            }
        }
    }

    private static void BuildCrate(Transform parent, float x, float z)
    {
        var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
        c.name = "WoodCrate";
        c.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        c.transform.position = new Vector3(x, gy + 0.25f, z);
        c.transform.rotation = Quaternion.Euler(0f, Rand(0f, 40f), 0f);
        c.transform.localScale = new Vector3(0.55f, 0.5f, 0.55f);
        Object.DestroyImmediate(c.GetComponent<Collider>());
        Tint(c, new Color(0.4f, 0.28f, 0.16f));
    }

    private static void BuildWaterJar(Transform parent, float x, float z)
    {
        var jar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        jar.name = "WaterJar";
        jar.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        jar.transform.position = new Vector3(x, gy + 0.28f, z);
        jar.transform.localScale = new Vector3(0.35f, 0.28f, 0.35f);
        Object.DestroyImmediate(jar.GetComponent<Collider>());
        Tint(jar, new Color(0.42f, 0.38f, 0.32f));
    }

    private static void BuildBasket(Transform parent, float x, float z)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        b.name = "BambooBasket";
        b.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        b.transform.position = new Vector3(x, gy + 0.18f, z);
        b.transform.localScale = new Vector3(0.45f, 0.18f, 0.45f);
        Object.DestroyImmediate(b.GetComponent<Collider>());
        Tint(b, new Color(0.62f, 0.48f, 0.28f));
    }

    private static void BuildFarmTool(Transform parent, float x, float z)
    {
        var handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        handle.name = "FarmTool";
        handle.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        handle.transform.position = new Vector3(x, gy + 0.55f, z);
        handle.transform.rotation = Quaternion.Euler(12f, Rand(0f, 360f), 8f);
        handle.transform.localScale = new Vector3(0.04f, 0.55f, 0.04f);
        Object.DestroyImmediate(handle.GetComponent<Collider>());
        Tint(handle, new Color(0.28f, 0.2f, 0.12f));
    }

    // ------------------------------------------------------------------ vegetation
    private static void ScatterVegetation(Transform parent)
    {
        var zone = new GameObject("Vegetation_Natural").transform;
        zone.SetParent(parent, false);

        List<GameObject> bushes = LoadSingles(BushPaths);
        int placed = 0;

        // Cụm bụi + cỏ procedural — Poisson-ish, né path & làng lõi.
        int clumps = 48;
        for (int i = 0; i < clumps; i++)
        {
            float x = Rand(2f, 100f);
            float z = Rand(-22f, 22f);
            if (DistToPath(x, z) < 2.5f)
            {
                continue;
            }

            if (Vector2.Distance(new Vector2(x, z), new Vector2(6f, 1f)) < 7f)
            {
                continue;
            }

            int n = Random.Range(3, 7);
            for (int k = 0; k < n; k++)
            {
                float ox = x + Rand(-1.8f, 1.8f);
                float oz = z + Rand(-1.8f, 1.8f);
                BuildGrassTuft(zone, ox, oz, tall: Random.value > 0.45f);
                placed++;
                if (Random.value < 0.25f)
                {
                    BuildFlower(zone, ox + Rand(-0.4f, 0.4f), oz + Rand(-0.4f, 0.4f));
                    placed++;
                }
            }
        }

        Vector2[] bushAnchors =
        {
            new Vector2(18f, 8f), new Vector2(24f, -9f), new Vector2(33f, 10f),
            new Vector2(41f, -8f), new Vector2(50f, 9f), new Vector2(67f, -10f),
            new Vector2(78f, 8f), new Vector2(95f, -7f), new Vector2(14f, -12f),
            new Vector2(28f, 12f), new Vector2(58f, 12f), new Vector2(86f, 11f),
        };
        foreach (Vector2 a in bushAnchors)
        {
            int n = Random.Range(2, 5);
            for (int i = 0; i < n; i++)
            {
                float ang = Rand(0f, 360f) * Mathf.Deg2Rad;
                float r = Rand(0.8f, 2.4f);
                float bx = a.x + Mathf.Cos(ang) * r;
                float bz = a.y + Mathf.Sin(ang) * r;
                if (bushes.Count > 0)
                {
                    PlaceClone(bushes[i % bushes.Count], zone, bx, bz,
                        Rand(0.55f, 1.05f), yaw: Rand(0f, 360f), shadows: false);
                }
                else
                {
                    BuildBushProxy(zone, bx, bz);
                }

                placed++;
            }
        }

        Debug.Log($"[EnvCompose] Vegetation_Natural — {placed} (bushes={bushes.Count}).");
    }

    private static void BuildGrassTuft(Transform parent, float x, float z, bool tall)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = tall ? "TallGrass" : "ShortGrass";
        g.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        float h = tall ? Rand(0.45f, 0.85f) : Rand(0.18f, 0.35f);
        g.transform.position = new Vector3(x, gy + h * 0.5f, z);
        g.transform.rotation = Quaternion.Euler(Rand(-8f, 8f), Rand(0f, 360f), Rand(-8f, 8f));
        g.transform.localScale = new Vector3(Rand(0.08f, 0.18f), h, Rand(0.08f, 0.18f));
        Object.DestroyImmediate(g.GetComponent<Collider>());
        Tint(g, tall ? new Color(0.28f, 0.4f, 0.18f) : new Color(0.36f, 0.48f, 0.22f));
    }

    private static void BuildFlower(Transform parent, float x, float z)
    {
        var f = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        f.name = "Flower";
        f.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        f.transform.position = new Vector3(x, gy + 0.12f, z);
        f.transform.localScale = Vector3.one * Rand(0.08f, 0.14f);
        Object.DestroyImmediate(f.GetComponent<Collider>());
        Color[] cols =
        {
            new Color(0.85f, 0.75f, 0.35f), new Color(0.75f, 0.35f, 0.35f), new Color(0.9f, 0.9f, 0.85f),
        };
        Tint(f, cols[Random.Range(0, cols.Length)]);
    }

    private static void BuildBushProxy(Transform parent, float x, float z)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        b.name = "BushProxy";
        b.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        b.transform.position = new Vector3(x, gy + 0.35f, z);
        b.transform.localScale = new Vector3(Rand(0.7f, 1.2f), Rand(0.5f, 0.85f), Rand(0.7f, 1.2f));
        Object.DestroyImmediate(b.GetComponent<Collider>());
        Tint(b, new Color(0.22f, 0.34f, 0.16f));
    }

    // ------------------------------------------------------------------ rocks
    private static void ScatterRocks(Transform parent)
    {
        var zone = new GameObject("Rocks_Natural").transform;
        zone.SetParent(parent, false);

        List<GameObject> rocks = LoadSingles(RockPaths);
        if (rocks.Count == 0)
        {
            return;
        }

        int placed = 0;
        for (int i = 0; i < 40; i++)
        {
            float x = Rand(3f, 102f);
            float z = Rand(-20f, 20f);
            if (DistToPath(x, z) < 2.0f)
            {
                continue;
            }

            GameObject src = rocks[Random.Range(0, rocks.Count)];
            float scale = Random.value < 0.25f ? Rand(0.7f, 1.2f) : Rand(0.22f, 0.55f);
            PlaceRock(src, zone, x, z, scale, bury: Rand(0.18f, 0.42f));
            placed++;
        }

        Debug.Log($"[EnvCompose] Rocks_Natural — {placed}.");
    }

    // ------------------------------------------------------------------ forest clusters (not walls)
    private static void SoftenForestWall(Transform parent)
    {
        var zone = new GameObject("Forest_Clusters").transform;
        zone.SetParent(parent, false);

        List<GameObject> trees = LoadSingles(TreePaths);
        if (trees.Count == 0)
        {
            return;
        }

        Vector2[] clusters =
        {
            new Vector2(8f, 20f), new Vector2(20f, -20f), new Vector2(35f, 18f),
            new Vector2(48f, -19f), new Vector2(70f, 17f), new Vector2(88f, -18f),
            new Vector2(100f, 16f), new Vector2(55f, 20f), new Vector2(12f, -18f),
            new Vector2(96f, 20f), new Vector2(42f, -20f),
        };

        int placed = 0;
        foreach (Vector2 c in clusters)
        {
            int n = Random.Range(4, 9);
            for (int i = 0; i < n; i++)
            {
                float ang = Rand(0f, 360f) * Mathf.Deg2Rad;
                float r = Rand(1.5f, 7f);
                float x = c.x + Mathf.Cos(ang) * r;
                float z = c.y + Mathf.Sin(ang) * r;
                if (DistToPath(x, z) < 5f)
                {
                    continue;
                }

                float s = Random.value < 0.3f ? Rand(1.2f, 1.8f) : Rand(0.65f, 1.15f);
                PlaceClone(trees[i % trees.Count], zone, x, z, s, yaw: Rand(0f, 360f), shadows: true);
                placed++;
            }
        }

        Debug.Log($"[EnvCompose] Forest_Clusters — {placed} trees.");
    }

    // ------------------------------------------------------------------ fill gaps > 8m
    private static void FillEmptyGaps(Transform parent)
    {
        var zone = new GameObject("GapFill_Props").transform;
        zone.SetParent(parent, false);

        List<GameObject> bushes = LoadSingles(BushPaths);
        List<GameObject> rocks = LoadSingles(RockPaths);

        int placed = 0;
        for (float x = 8f; x < 100f; x += 8f)
        {
            for (float z = -18f; z <= 18f; z += 8f)
            {
                float jx = x + Rand(-2.5f, 2.5f);
                float jz = z + Rand(-2.5f, 2.5f);
                if (DistToPath(jx, jz) < 3.5f)
                {
                    continue;
                }

                if (Vector2.Distance(new Vector2(jx, jz), new Vector2(6f, 1f)) < 10f)
                {
                    continue;
                }

                float pick = Random.value;
                if (pick < 0.45f)
                {
                    BuildGrassTuft(zone, jx, jz, tall: true);
                    BuildGrassTuft(zone, jx + 0.5f, jz - 0.3f, tall: false);
                }
                else if (pick < 0.75f && bushes.Count > 0)
                {
                    PlaceClone(bushes[0], zone, jx, jz, Rand(0.5f, 0.9f), yaw: Rand(0f, 360f), shadows: false);
                }
                else if (rocks.Count > 0)
                {
                    PlaceRock(rocks[0], zone, jx, jz, Rand(0.22f, 0.45f), bury: 0.3f);
                }
                else
                {
                    BuildBushProxy(zone, jx, jz);
                }

                placed++;
            }
        }

        Debug.Log($"[EnvCompose] GapFill_Props — {placed}.");
    }

    // ------------------------------------------------------------------ helpers
    private static void BuildFirewoodPile(Transform parent, float x, float z)
    {
        var pile = new GameObject("Firewood");
        pile.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        for (int i = 0; i < 3; i++)
        {
            var log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            log.name = "Log";
            log.transform.SetParent(pile.transform, false);
            log.transform.position = new Vector3(x + i * 0.12f, gy + 0.08f + i * 0.05f, z + Rand(-0.1f, 0.1f));
            log.transform.rotation = Quaternion.Euler(0f, Rand(0f, 30f), 90f);
            log.transform.localScale = new Vector3(0.07f, 0.35f, 0.07f);
            Object.DestroyImmediate(log.GetComponent<Collider>());
            Tint(log, new Color(0.35f, 0.24f, 0.14f));
        }
    }

    private static void BuildHayPile(Transform parent, float x, float z)
    {
        var hay = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        hay.name = "HayPile";
        hay.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        hay.transform.position = new Vector3(x, gy + 0.35f, z);
        hay.transform.localScale = new Vector3(1.4f, 0.7f, 1.1f);
        Object.DestroyImmediate(hay.GetComponent<Collider>());
        Tint(hay, new Color(0.72f, 0.62f, 0.32f));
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

    private static Vector3[] FindHousePositions()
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
                n.IndexOf("Hen_House", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                list.Add(t.position);
            }
        }

        return list.ToArray();
    }

    private static void PlaceClone(
        GameObject src, Transform parent, float x, float z, float height,
        float yaw = 0f, bool shadows = true)
    {
        if (src == null || IsNearGameplay(x, z, 2.5f))
        {
            return;
        }

        var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
        if (go == null)
        {
            go = Object.Instantiate(src, parent);
        }

        go.name = src.name;
        StripCollidersLights(go);
        go.transform.position = new Vector3(x, GroundY(x, z), z);
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        var rend = go.GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            float h = Mathf.Max(0.05f, rend.bounds.size.y);
            go.transform.localScale = Vector3.one * (height / h);
            SnapBottom(go);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (r.sharedMaterial != null)
                {
                    r.sharedMaterial.enableInstancing = true;
                }
            }
        }
    }

    private static void PlaceRock(GameObject src, Transform parent, float x, float z, float scale, float bury)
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

        go.name = "Rock";
        StripCollidersLights(go);
        go.transform.position = new Vector3(x, GroundY(x, z), z);
        go.transform.rotation = Quaternion.Euler(Rand(-12f, 12f), Rand(0f, 360f), Rand(-12f, 12f));
        go.transform.localScale = Vector3.one * scale;
        SnapBottom(go);
        // Chôn một phần vào đất.
        go.transform.position += Vector3.down * (scale * bury * 0.35f);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = ShadowCastingMode.On;
            if (r.sharedMaterial != null)
            {
                r.sharedMaterial.enableInstancing = true;
            }
        }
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
        float g = GroundY(p.x, p.z);
        go.transform.position = new Vector3(p.x, p.y + (g - b.min.y), p.z);
    }

    private static void StripCollidersLights(GameObject go)
    {
        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        foreach (var l in go.GetComponentsInChildren<Light>(true))
        {
            Object.DestroyImmediate(l);
        }

        foreach (var cam in go.GetComponentsInChildren<Camera>(true))
        {
            Object.DestroyImmediate(cam);
        }
    }

    private static void FinalizeGroup(GameObject group)
    {
        foreach (var t in group.GetComponentsInChildren<Transform>(true))
        {
            GameObjectUtility.SetStaticEditorFlags(
                t.gameObject,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }
    }

    private static List<GameObject> LoadSingles(string[] paths)
    {
        var items = new List<GameObject>();
        foreach (string path in paths)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null)
            {
                Debug.LogWarning($"[EnvCompose] Missing: {path}");
                continue;
            }

            if (go.GetComponentInChildren<MeshRenderer>(true) == null)
            {
                Debug.LogWarning($"[EnvCompose] Empty mesh: {path}");
                continue;
            }

            items.Add(go);
        }

        return items;
    }

    private static void CleanupLibs()
    {
        foreach (var g in _libs)
        {
            if (g != null)
            {
                Object.DestroyImmediate(g);
            }
        }

        _libs.Clear();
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
        for (int i = 0; i < WindingPath.Length - 1; i++)
        {
            best = Mathf.Min(best, DistPointSegment(x, z, WindingPath[i], WindingPath[i + 1]));
        }

        return best;
    }

    private static float DistPointSegment(float x, float z, Vector2 a, Vector2 b)
    {
        Vector2 p = new Vector2(x, z);
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
        return Vector2.Distance(p, a + ab * t);
    }

    private static float GroundY(float x, float z)
    {
        return _terrain != null
            ? _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y
            : 0f;
    }

    private static float Rand(float a, float b) => Random.Range(a, b);

    private static void DestroyByName(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go != null)
        {
            Object.DestroyImmediate(go);
        }
    }

    private static void DestroyContaining(string part)
    {
        var all = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
        for (int i = all.Length - 1; i >= 0; i--)
        {
            if (all[i] != null && all[i].name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Object.DestroyImmediate(all[i].gameObject);
            }
        }
    }
}

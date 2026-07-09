using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// POLISH PASS — làm giàu bối cảnh rừng đã có mà KHÔNG dựng lại/đổi layout, path, mission,
/// asset pack hay cơ chế. Chỉ BỔ SUNG chi tiết kể chuyện thành cụm tự nhiên + đảm bảo mọi thứ
/// bám đất, không collider chắn đường, và tối ưu (static batching / shadow off / instancing /
/// được ChunkStreamer cull theo khoảng cách).
///
/// Tất cả đồ thêm nằm dưới 1 nhóm "Polish_Detail" — xoá & dựng lại mỗi lần chạy (idempotent).
/// Dùng đúng các GLB đã có sẵn trong dự án (kể cả set chưa dùng: Village_Props, EnemyCamp_Props,
/// Fences, Fog_Mist_Cards, Mud_Puddles, Chickens) — KHÔNG thêm asset pack mới.
/// Batch: -executeMethod KimDongPolishPass.Run
/// </summary>
public static class KimDongPolishPass
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "Polish_Detail";
    private const string MapRoot = "=== MAP CHAN THAT (DOC) ===";

    private const string VillageProps = "Assets/Models/Props_Extra/Village_Props_Set.glb";
    private const string EnemyProps = "Assets/Models/Props_Extra/EnemyCamp_Props_Set.glb";
    private const string Fences = "Assets/Models/Props_Extra/Fences_Bamboo_Wood.glb";
    private const string Chickens = "Assets/Models/Props_Extra/Chickens_Set.glb";
    private const string RocksSet = "Assets/Models/Foliage/Rocks_Set.glb";
    private const string BushSet = "Assets/Models/Foliage/Bushes_Stealth_Set.glb";
    private const string MistCards = "Assets/Models/Environment_Extra/Fog_Mist_Cards_Set.glb";
    private const string MudPuddles = "Assets/Models/Environment_Extra/Mud_Puddles_Set.glb";

    // Đường mòn chính (copy từ KimDongMapDesigner) — để né, không chắn lối đi.
    private static readonly Vector2[] MainPath =
    {
        new Vector2(4f, 0f), new Vector2(16f, 2f), new Vector2(30f, -2f), new Vector2(44f, -4f),
        new Vector2(58f, 0f), new Vector2(74f, -2f), new Vector2(90f, 4f), new Vector2(104f, 0f),
    };

    private static Terrain _terrain;
    private static readonly List<GameObject> _libs = new List<GameObject>();

    [MenuItem("Kim Đồng/✨ Polish bối cảnh (chi tiết + kể chuyện)", priority = 8)]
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

        _terrain = Terrain.activeTerrain;

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        var group = new GameObject(GroupName);
        GameObject root = GameObject.Find(MapRoot);
        if (root != null)
        {
            group.transform.SetParent(root.transform, true);
        }

        Random.InitState(20251109); // ổn định giữa các lần build

        BuildForestFloorClusters(group.transform);
        BuildMeadowFlowers(group.transform);
        BuildVillageLife(group.transform);
        BuildEnemyCampDressing(group.transform);
        BuildTrailWear(group.transform);
        BuildAtmosphereMist(group.transform);
        BuildBackgroundLandmarks(group.transform);

        FinalizeDetail(group);
        CleanupLibs();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("<color=#7CFC00>[Polish] Da lam giau boi canh (Polish_Detail). DONE</color>");
    }

    // ---------------------------------------------------------------------
    // 1) Cụm chi tiết nền rừng: gỗ mục + đá rải + nấm + hoa dại (ven đường, né path).
    // ---------------------------------------------------------------------
    private static void BuildForestFloorClusters(Transform parent)
    {
        Vector2[] centers =
        {
            new Vector2(22f, 9f), new Vector2(20f, -11f), new Vector2(34f, 12f),
            new Vector2(40f, -10f), new Vector2(52f, 11f), new Vector2(64f, -12f),
            new Vector2(72f, 10f), new Vector2(80f, -9f), new Vector2(96f, 9f),
            new Vector2(100f, -8f),
        };

        GameObject logTemplate = FindByName("FallenLog");
        GameObject rockTemplate = FindRockTemplate();
        List<GameObject> rockSet = LoadSet(RocksSet);
        GameObject flowerTemplate = FindByName("Flower");

        var floor = new GameObject("ForestFloor_Clusters");
        floor.transform.SetParent(parent, false);

        foreach (Vector2 c in centers)
        {
            if (!SafeSpot(c.x, c.y, 4f))
            {
                continue;
            }

            // gỗ mục (chỉ 1, ~60% cụm).
            if (logTemplate != null && Random.value < 0.6f)
            {
                var log = Clone(logTemplate, floor.transform, "Log");
                Normalize(log, c.x + Rand(-0.6f, 0.6f), c.y + Rand(-0.6f, 0.6f),
                    Rand(0.45f, 0.7f), yaw: Rand(0f, 360f));
            }

            // đá rải 3-5 viên.
            int stones = Random.Range(3, 6);
            for (int i = 0; i < stones; i++)
            {
                GameObject src = rockSet != null && rockSet.Count > 0
                    ? rockSet[Random.Range(0, rockSet.Count)]
                    : rockTemplate;
                if (src == null)
                {
                    break;
                }

                Vector2 o = Random.insideUnitCircle * 1.8f;
                var s = Clone(src, floor.transform, "Stone");
                Normalize(s, c.x + o.x, c.y + o.y, Rand(0.18f, 0.5f), yaw: Rand(0f, 360f));
            }

            // nấm 2-3 cụm nhỏ.
            int mush = Random.Range(2, 4);
            for (int i = 0; i < mush; i++)
            {
                Vector2 o = Random.insideUnitCircle * 1.6f;
                BuildMushroom(floor.transform, c.x + o.x, c.y + o.y);
            }

            // hoa dại 2-4.
            if (flowerTemplate != null)
            {
                int fl = Random.Range(2, 5);
                for (int i = 0; i < fl; i++)
                {
                    Vector2 o = Random.insideUnitCircle * 2.0f;
                    var f = Clone(flowerTemplate, floor.transform, "Flower");
                    Normalize(f, c.x + o.x, c.y + o.y, Rand(0.18f, 0.32f), yaw: Rand(0f, 360f));
                }
            }
        }
    }

    // ---------------------------------------------------------------------
    // 2) Đồng cỏ (Zone3): mảng hoa dại thưa cho sức sống.
    // ---------------------------------------------------------------------
    private static void BuildMeadowFlowers(Transform parent)
    {
        GameObject flowerTemplate = FindByName("Flower");
        if (flowerTemplate == null)
        {
            return;
        }

        var meadow = new GameObject("Meadow_Flowers");
        meadow.transform.SetParent(parent, false);

        Vector2[] patches = { new Vector2(36f, 8f), new Vector2(42f, -8f), new Vector2(48f, 9f) };
        foreach (Vector2 p in patches)
        {
            int n = Random.Range(6, 10);
            for (int i = 0; i < n; i++)
            {
                Vector2 o = Random.insideUnitCircle * 3.2f;
                float x = p.x + o.x;
                float z = p.y + o.y;
                if (!SafeSpot(x, z, 3.5f))
                {
                    continue;
                }

                var f = Clone(flowerTemplate, meadow.transform, "Flower");
                Normalize(f, x, z, Rand(0.16f, 0.3f), yaw: Rand(0f, 360f));
            }
        }
    }

    // ---------------------------------------------------------------------
    // 3) Sức sống làng Nà Mạ: giỏ/vại/củi + hàng rào + đống lửa nguội + gà.
    // ---------------------------------------------------------------------
    private static void BuildVillageLife(Transform parent)
    {
        var village = new GameObject("Village_Life");
        village.transform.SetParent(parent, false);

        List<GameObject> props = LoadSet(VillageProps);
        if (props != null && props.Count > 0)
        {
            Vector2[] spots =
            {
                new Vector2(3f, 8f), new Vector2(5f, 10f), new Vector2(9f, -9f),
                new Vector2(12f, -7f), new Vector2(2f, -8f), new Vector2(14f, 9f),
            };
            foreach (Vector2 s in spots)
            {
                if (!SafeSpot(s.x, s.y, 3f))
                {
                    continue;
                }

                var g = Clone(props[Random.Range(0, props.Count)], village.transform, "VillageProp");
                Normalize(g, s.x, s.y, Rand(0.45f, 0.75f), yaw: Rand(0f, 360f));
            }
        }

        List<GameObject> fence = LoadSet(Fences);
        if (fence != null && fence.Count > 0)
        {
            PlaceFenceLine(village.transform, fence, new Vector2(2f, 12.5f), new Vector2(13f, 13.5f), 2.2f);
        }

        BuildCampfireRemains(village.transform, 7f, 10f, ember: true);

        List<GameObject> hens = LoadSet(Chickens);
        if (hens != null && hens.Count > 0)
        {
            Vector2[] spots = { new Vector2(10f, -6f), new Vector2(11.5f, -5f), new Vector2(9f, -4.5f) };
            foreach (Vector2 s in spots)
            {
                var g = Clone(hens[Random.Range(0, hens.Count)], village.transform, "Chicken");
                Normalize(g, s.x, s.y, Rand(0.28f, 0.36f), yaw: Rand(0f, 360f));
            }
        }
    }

    // ---------------------------------------------------------------------
    // 4) Trạm gác địch (Zone5): bao cát / thùng đạn + hàng rào tre (né path).
    // ---------------------------------------------------------------------
    private static void BuildEnemyCampDressing(Transform parent)
    {
        var camp = new GameObject("EnemyCamp_Dressing");
        camp.transform.SetParent(parent, false);

        List<GameObject> props = LoadSet(EnemyProps);
        if (props != null && props.Count > 0)
        {
            Vector2[] clusters = { new Vector2(82f, 7f), new Vector2(92f, -7f), new Vector2(86f, 8f) };
            foreach (Vector2 c in clusters)
            {
                int n = Random.Range(2, 4);
                for (int i = 0; i < n; i++)
                {
                    Vector2 o = Random.insideUnitCircle * 1.6f;
                    float x = c.x + o.x;
                    float z = c.y + o.y;
                    if (!SafeSpot(x, z, 3.5f))
                    {
                        continue;
                    }

                    var g = Clone(props[Random.Range(0, props.Count)], camp.transform, "CampProp");
                    Normalize(g, x, z, Rand(0.6f, 0.95f), yaw: Rand(0f, 360f));
                }
            }
        }

        List<GameObject> fence = LoadSet(Fences);
        if (fence != null && fence.Count > 0)
        {
            PlaceFenceLine(camp.transform, fence, new Vector2(80f, 6.5f), new Vector2(95f, 7.5f), 2.4f);
        }
    }

    // ---------------------------------------------------------------------
    // 5) Vệt mòn đường mòn: vũng bùn nhỏ ngay MÉP đường (không chắn giữa lối).
    // ---------------------------------------------------------------------
    private static void BuildTrailWear(Transform parent)
    {
        List<GameObject> mud = LoadSet(MudPuddles); // có thể null -> dùng đĩa bùn procedural.

        var wear = new GameObject("Trail_Wear");
        wear.transform.SetParent(parent, false);

        // Điểm ngay cạnh path (~3-4.5m lệch) -> đọc là mép đường bị giẫm mòn.
        Vector2[] spots =
        {
            new Vector2(24f, -5.2f), new Vector2(38f, 1.5f), new Vector2(50f, -4.8f),
            new Vector2(66f, 1.8f), new Vector2(80f, -5f),
        };
        foreach (Vector2 s in spots)
        {
            float d = DistanceToPath(s.x, s.y);
            if (d < 2.5f || d > 5.5f)
            {
                continue; // giữ ở mép, không giữa đường, không quá xa
            }

            if (mud != null && mud.Count > 0)
            {
                var g = Clone(mud[Random.Range(0, mud.Count)], wear.transform, "MudPatch");
                Normalize(g, s.x, s.y, Rand(0.05f, 0.1f), yaw: Rand(0f, 360f));
            }
            else
            {
                BuildMudDisk(wear.transform, s.x, s.y);
            }
        }
    }

    // Đĩa bùn dẹt (đất ẩm sẫm) làm vết giẫm mòn khi thiếu model Mud_Puddles.
    private static void BuildMudDisk(Transform parent, float x, float z)
    {
        var disk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disk.name = "MudPatch";
        disk.transform.SetParent(parent, false);
        Object.DestroyImmediate(disk.GetComponent<Collider>());
        float r = Rand(0.9f, 1.6f);
        disk.transform.localScale = new Vector3(r, 0.02f, r * Rand(0.7f, 1.1f));
        disk.transform.rotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);
        disk.GetComponent<MeshRenderer>().sharedMaterial = MudMat();

        float gy = GroundY(x, z);
        disk.transform.position = new Vector3(x, gy + 0.03f, z);
    }

    // ---------------------------------------------------------------------
    // 6) Không khí chiều sâu: vài tấm sương (fog card) sát đất ở vùng thấp/rìa.
    // ---------------------------------------------------------------------
    private static void BuildAtmosphereMist(Transform parent)
    {
        List<GameObject> mist = LoadSet(MistCards);
        if (mist == null || mist.Count == 0)
        {
            return;
        }

        var fog = new GameObject("Atmosphere_Mist");
        fog.transform.SetParent(parent, false);

        Vector2[] spots =
        {
            new Vector2(58f, -13f), new Vector2(58f, 13f), new Vector2(30f, -16f),
            new Vector2(76f, 15f), new Vector2(46f, 16f), new Vector2(90f, -15f),
        };
        foreach (Vector2 s in spots)
        {
            var g = Clone(mist[Random.Range(0, mist.Count)], fog.transform, "MistCard");
            Normalize(g, s.x, s.y, Rand(2.5f, 4f), yaw: Rand(0f, 360f));
            // nhấc nhẹ để tấm sương lơ lửng sát mặt đất.
            g.transform.position += Vector3.up * 0.6f;
        }
    }

    // ---------------------------------------------------------------------
    // 7) Bố cục hậu cảnh: 3 mỏm đá lớn dẫn mắt (midground), né path & rìa.
    // ---------------------------------------------------------------------
    private static void BuildBackgroundLandmarks(Transform parent)
    {
        GameObject rock = FindRockTemplate();
        if (rock == null)
        {
            return;
        }

        var land = new GameObject("Background_Landmarks");
        land.transform.SetParent(parent, false);

        Vector2[] spots = { new Vector2(30f, 18f), new Vector2(70f, -18f), new Vector2(16f, -17f) };
        foreach (Vector2 s in spots)
        {
            if (!SafeSpot(s.x, s.y, 6f))
            {
                continue;
            }

            // cụm 2-3 tảng chồng để thành mỏm đá đọc rõ.
            int n = Random.Range(2, 4);
            for (int i = 0; i < n; i++)
            {
                Vector2 o = Random.insideUnitCircle * 1.4f;
                var g = Clone(rock, land.transform, "Outcrop");
                Normalize(g, s.x + o.x, s.y + o.y, Rand(2.6f, 4.2f), yaw: Rand(0f, 360f));
            }
        }
    }

    // ---------------------------------------------------------------------
    // Procedural: nấm (thân + mũ) & đống lửa nguội.
    // ---------------------------------------------------------------------
    private static void BuildMushroom(Transform parent, float x, float z)
    {
        if (!SafeSpot(x, z, 3f))
        {
            return;
        }

        float scale = Rand(0.7f, 1.3f);
        var root = new GameObject("Mushroom");
        root.transform.SetParent(parent, false);

        var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stem.name = "Stem";
        stem.transform.SetParent(root.transform, false);
        stem.transform.localScale = new Vector3(0.04f, 0.06f, 0.04f) * scale;
        stem.transform.localPosition = new Vector3(0f, 0.06f * scale, 0f);
        Object.DestroyImmediate(stem.GetComponent<Collider>());
        stem.GetComponent<MeshRenderer>().sharedMaterial = MushroomStemMat();

        var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        cap.name = "Cap";
        cap.transform.SetParent(root.transform, false);
        cap.transform.localScale = new Vector3(0.16f, 0.09f, 0.16f) * scale;
        cap.transform.localPosition = new Vector3(0f, 0.13f * scale, 0f);
        Object.DestroyImmediate(cap.GetComponent<Collider>());
        cap.GetComponent<MeshRenderer>().sharedMaterial = MushroomCapMat();

        float gy = GroundY(x, z);
        root.transform.position = new Vector3(x, gy, z);
    }

    private static void BuildCampfireRemains(Transform parent, float x, float z, bool ember)
    {
        var root = new GameObject("CampfireRemains");
        root.transform.SetParent(parent, false);
        float gy = GroundY(x, z);
        root.transform.position = new Vector3(x, gy, z);

        // Vòng đá quanh lửa.
        GameObject rockSrc = FindRockTemplate();
        List<GameObject> rockSet = LoadSet(RocksSet);
        for (int i = 0; i < 6; i++)
        {
            float a = i / 6f * Mathf.PI * 2f;
            float rx = x + Mathf.Cos(a) * 0.55f;
            float rz = z + Mathf.Sin(a) * 0.55f;
            GameObject src = rockSet != null && rockSet.Count > 0
                ? rockSet[Random.Range(0, rockSet.Count)]
                : rockSrc;
            if (src == null)
            {
                break;
            }

            var s = Clone(src, root.transform, "RingStone");
            Normalize(s, rx, rz, Rand(0.18f, 0.28f), yaw: Rand(0f, 360f));
        }

        // Củi cháy dở (3 thanh gỗ sẫm bắt chéo).
        for (int i = 0; i < 3; i++)
        {
            var logGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            logGo.name = "CharredLog";
            logGo.transform.SetParent(root.transform, false);
            Object.DestroyImmediate(logGo.GetComponent<Collider>());
            logGo.transform.localScale = new Vector3(0.05f, 0.35f, 0.05f);
            logGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            logGo.transform.localRotation = Quaternion.Euler(78f, i * 60f, 0f);
            logGo.GetComponent<MeshRenderer>().sharedMaterial = CharcoalMat();
        }

        // Tro (đĩa dẹt xám).
        var ash = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ash.name = "Ash";
        ash.transform.SetParent(root.transform, false);
        Object.DestroyImmediate(ash.GetComponent<Collider>());
        ash.transform.localScale = new Vector3(0.55f, 0.01f, 0.55f);
        ash.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        ash.GetComponent<MeshRenderer>().sharedMaterial = AshMat();

        if (ember)
        {
            var lg = new GameObject("Ember");
            lg.transform.SetParent(root.transform, false);
            lg.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.5f, 0.2f);
            l.intensity = 1.3f;
            l.range = 4f;
            l.shadows = LightShadows.None;
        }
    }

    // ---------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------

    private static void PlaceFenceLine(
        Transform parent, List<GameObject> set, Vector2 a, Vector2 b, float step)
    {
        Vector2 dir = (b - a);
        float len = dir.magnitude;
        dir /= Mathf.Max(len, 0.001f);
        float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
        for (float d = 0f; d <= len; d += step)
        {
            Vector2 p = a + dir * d;
            if (!SafeSpot(p.x, p.y, 2.5f))
            {
                continue;
            }

            var g = Clone(set[Random.Range(0, set.Count)], parent, "Fence");
            Normalize(g, p.x, p.y, Rand(1.0f, 1.25f), yaw: yaw + Rand(-4f, 4f));
        }
    }

    // Lấy danh sách "template" con có renderer từ 1 GLB set (nạp tạm rồi huỷ ở CleanupLibs).
    private static List<GameObject> LoadSet(string path)
    {
        var glb = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (glb == null)
        {
            Debug.LogWarning($"[Polish] Khong thay set: {path}");
            return null;
        }

        var lib = (GameObject)PrefabUtility.InstantiatePrefab(glb);
        lib.name = "__polishlib";
        lib.hideFlags = HideFlags.HideAndDontSave;
        _libs.Add(lib);

        var items = new List<GameObject>();
        foreach (Transform c in lib.transform)
        {
            if (c.GetComponentInChildren<MeshRenderer>() != null)
            {
                items.Add(c.gameObject);
            }
        }

        if (items.Count == 0 && lib.GetComponentInChildren<MeshRenderer>() != null)
        {
            items.Add(lib);
        }

        return items;
    }

    private static void CleanupLibs()
    {
        foreach (var l in _libs)
        {
            if (l != null)
            {
                Object.DestroyImmediate(l);
            }
        }

        _libs.Clear();
    }

    private static GameObject Clone(GameObject src, Transform parent, string name)
    {
        var go = (GameObject)Object.Instantiate(src, parent);
        go.name = name;
        go.hideFlags = HideFlags.None;
        go.SetActive(true);
        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c); // đồ trang trí: KHÔNG chắn đường / không tường không khí
        }

        return go;
    }

    private static void Normalize(GameObject go, float x, float z, float height, float yaw)
    {
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one;
        if (WorldBounds(go, out Bounds b) && b.size.y > 0.02f)
        {
            go.transform.localScale *= height / b.size.y;
        }

        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy, z);
        if (WorldBounds(go, out Bounds nb))
        {
            go.transform.position += Vector3.up * (gy - nb.min.y);
        }
    }

    // Static batching + tắt đổ bóng (chi tiết nhỏ) + bật instancing cho vật liệu.
    private static void FinalizeDetail(GameObject group)
    {
        foreach (var r in group.GetComponentsInChildren<MeshRenderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(
                r.gameObject,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);

            foreach (var mat in r.sharedMaterials)
            {
                if (mat != null)
                {
                    mat.enableInstancing = true;
                }
            }
        }
    }

    private static bool SafeSpot(float x, float z, float pathClear)
    {
        if (x < 1f || x > 109f || z < -26f || z > 26f)
        {
            return false;
        }

        if (DistanceToPath(x, z) < pathClear)
        {
            return false;
        }

        // Né các mốc gameplay chính (thư/cải trang/suối/rút + trâu).
        Vector2[] keepClear =
        {
            new Vector2(6f, 1f), new Vector2(13f, 0f), new Vector2(44f, -4f),
            new Vector2(58f, 0f), new Vector2(104f, 0f), new Vector2(88f, 4f),
        };
        foreach (Vector2 k in keepClear)
        {
            if ((new Vector2(x, z) - k).sqrMagnitude < 5f * 5f)
            {
                return false;
            }
        }

        return true;
    }

    private static GameObject FindByName(string exact)
    {
        var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
        foreach (var mf in filters)
        {
            Transform cur = mf.transform;
            while (cur != null)
            {
                if (cur.name == exact)
                {
                    return cur.gameObject;
                }

                cur = cur.parent;
            }
        }

        return null;
    }

    private static GameObject FindRockTemplate()
    {
        var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
        foreach (var mf in filters)
        {
            Transform cur = mf.transform;
            while (cur != null)
            {
                if ((cur.name == "Da" || cur.name.StartsWith("Da ")) &&
                    !cur.IsChildOf(GameObject.Find(GroupName)?.transform ?? cur))
                {
                    return cur.gameObject;
                }

                cur = cur.parent;
            }
        }

        return null;
    }

    private static bool WorldBounds(GameObject go, out Bounds b)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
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

    private static float GroundY(float x, float z)
    {
        return _terrain != null
            ? _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y
            : 0f;
    }

    private static float Rand(float a, float b)
    {
        return Random.Range(a, b);
    }

    private static float DistanceToPath(float x, float z)
    {
        var p = new Vector2(x, z);
        float min = float.MaxValue;
        for (int i = 0; i < MainPath.Length - 1; i++)
        {
            Vector2 a = MainPath[i];
            Vector2 b = MainPath[i + 1];
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            float d = Vector2.Distance(p, a + t * ab);
            if (d < min)
            {
                min = d;
            }
        }

        return min;
    }

    // ---------------------------------------------------------------------
    // Materials dùng chung (procedural props)
    // ---------------------------------------------------------------------
    private static Material _stem, _capA, _capB, _charcoal, _ash;

    private static Material MushroomStemMat()
    {
        return _stem ??= MakeMat("Polish_MushStem", new Color(0.88f, 0.85f, 0.74f), 0.05f);
    }

    private static Material MushroomCapMat()
    {
        if (_capA == null)
        {
            _capA = MakeMat("Polish_MushCapA", new Color(0.68f, 0.22f, 0.16f), 0.15f);
        }

        if (_capB == null)
        {
            _capB = MakeMat("Polish_MushCapB", new Color(0.55f, 0.42f, 0.26f), 0.1f);
        }

        return Random.value < 0.5f ? _capA : _capB;
    }

    private static Material CharcoalMat()
    {
        return _charcoal ??= MakeMat("Polish_Charcoal", new Color(0.09f, 0.08f, 0.08f), 0.05f);
    }

    private static Material AshMat()
    {
        return _ash ??= MakeMat("Polish_Ash", new Color(0.28f, 0.26f, 0.24f), 0.05f);
    }

    private static Material _mud;

    private static Material MudMat()
    {
        return _mud ??= MakeMat("Polish_Mud", new Color(0.20f, 0.15f, 0.10f), 0.35f);
    }

    private static Material MakeMat(string name, Color color, float smooth)
    {
        string path = $"Assets/Materials/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            {
                System.IO.Directory.CreateDirectory("Assets/Materials");
                AssetDatabase.Refresh();
            }

            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            AssetDatabase.CreateAsset(m, path);
        }

        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", 0f);
        m.enableInstancing = true;
        return m;
    }
}

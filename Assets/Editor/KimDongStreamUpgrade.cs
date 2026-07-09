using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Nâng cấp CON SUỐI (Stream_Water, X≈58) thành suối rừng nông chân thật — GIỮ NGUYÊN
/// vị trí/bề rộng/chỗ băng qua & cơ chế xóa mùi:
///  1) Khoét lòng suối nông vào terrain (thấy chiều sâu thay vì mặt phẳng). Idempotent:
///     hạ về đáy MỤC TIÊU (min) lấy mốc bờ ngoài dải -> chạy lại không lún thêm.
///  2) Vật liệu nước: trong hơn (thấy đáy = có chiều sâu), bóng/phản chiếu, giữ dòng chảy.
///  3) Bờ & lòng suối: đá to/nhỏ, sỏi, lau sậy, cỏ, rêu, rễ, lá, thân gỗ mục — hòa mép,
///     KHÔNG collider (không chắn lối băng qua), chừa thoáng ngay chỗ đường mòn cắt suối.
///  4) Gắn KD_WaterWade (tia nước + tiếng bì bõm khi lội).
///  5) Tối ưu: tắt đổ bóng, static batching, GPU instancing.
/// Batch: -executeMethod KimDongStreamUpgrade.Run
/// </summary>
public static class KimDongStreamUpgrade
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "Stream_Detail";
    private const string WaterMatPath = "Assets/Materials/Water_Stream.mat";

    private const float StreamX = 58f;
    private const float HalfWidth = 3.5f;
    private const float ChannelDepth = 0.35f;
    private const float MapMinX = 0f, MapMaxX = 110f, MapMinZ = -28f, MapMaxZ = 28f;
    private const float TerrainMaxHeight = 7f;

    private const string TallGrass = "Assets/Models/Foliage/TallGrass_Set.glb";
    private const string Ferns = "Assets/Models/Foliage/Ferns_Vines_Set.glb";
    private const string RocksSet = "Assets/Models/Foliage/Rocks_Set.glb";
    private const string Leaves = "Assets/Models/Foliage/Leaves_Debris_Ground_Set.glb";

    private static Terrain _terrain;
    private static readonly List<GameObject> _libs = new List<GameObject>();

    [MenuItem("Kim Đồng/💧 Nâng cấp con suối", priority = 9)]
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
        if (_terrain == null)
        {
            Debug.LogWarning("[Stream] Khong thay Terrain.");
            return;
        }

        CarveChannel();
        UpgradeWaterMaterial();
        RepositionWater();
        ResnapBandDecor();

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        var group = new GameObject(GroupName);
        BuildStreamDressing(group.transform);
        FinalizeDetail(group);
        CleanupLibs();

        AttachWade();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("<color=#7CFC00>[Stream] Da nang cap con suoi. DONE</color>");
    }

    // 1) Khoét lòng suối (idempotent bằng min về đáy mục tiêu tính từ bờ ngoài dải).
    private static void CarveChannel()
    {
        TerrainData td = _terrain.terrainData;
        int hr = td.heightmapResolution;
        float width = MapMaxX - MapMinX;
        float[,] h = td.GetHeights(0, 0, hr, hr);

        float channelNorm = ChannelDepth / TerrainMaxHeight;
        int centerIx = Mathf.RoundToInt((StreamX - MapMinX) / width * (hr - 1));
        int halfIdx = Mathf.CeilToInt(HalfWidth / width * (hr - 1));
        int refOffset = halfIdx + 3;

        for (int y = 0; y < hr; y++)
        {
            int refA = Mathf.Clamp(centerIx - refOffset, 0, hr - 1);
            int refB = Mathf.Clamp(centerIx + refOffset, 0, hr - 1);
            float bank = (h[y, refA] + h[y, refB]) * 0.5f; // mốc bờ (ngoài dải, không đổi)

            for (int d = -halfIdx; d <= halfIdx; d++)
            {
                int x = centerIx + d;
                if (x < 0 || x >= hr)
                {
                    continue;
                }

                float taper = Mathf.Cos(d / (float)halfIdx * Mathf.PI * 0.5f); // 1 giữa -> 0 mép
                taper = Mathf.Clamp01(taper);
                float target = bank - channelNorm * taper;
                if (target < h[y, x])
                {
                    h[y, x] = target;
                }
            }
        }

        td.SetHeights(0, 0, h);
    }

    // 2) Nước trong hơn + bóng/phản chiếu, giữ dòng chảy (KD_WaterFlow đã có).
    private static void UpgradeWaterMaterial()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(WaterMatPath);
        if (m == null)
        {
            return;
        }

        // Màu lục lam theo chiều sâu, hơi trong để lộ đáy (đọc nông/sâu).
        m.SetColor("_BaseColor", new Color(0.20f, 0.42f, 0.45f, 0.62f));
        m.SetFloat("_Smoothness", 0.92f);
        m.SetFloat("_Metallic", 0f);
        if (m.HasProperty("_SpecularHighlights"))
        {
            m.SetFloat("_SpecularHighlights", 1f);
        }

        if (m.HasProperty("_EnvironmentReflections"))
        {
            m.SetFloat("_EnvironmentReflections", 1f);
        }

        EditorUtility.SetDirty(m);
    }

    // 3) Hạ mặt nước xuống lòng suối để bờ nhô lên (thấy chiều sâu).
    private static void RepositionWater()
    {
        GameObject stream = GameObject.Find("Stream_Water");
        if (stream == null)
        {
            return;
        }

        float ground = GroundY(StreamX, 0f);
        Vector3 p = stream.transform.position;
        p.y = ground + 0.16f; // mặt nước dưới mép bờ ~0.2m
        stream.transform.position = p;

        // Hạ foam theo mép nước.
        foreach (string fn in new[] { "Foam_East", "Foam_West" })
        {
            GameObject f = GameObject.Find(fn);
            if (f != null)
            {
                Vector3 fp = f.transform.position;
                fp.y = ground + 0.18f;
                f.transform.position = fp;
            }
        }
    }

    // Re-ground đồ trang trí nhỏ trong dải suối sau khi khoét (tránh lơ lửng).
    private static void ResnapBandDecor()
    {
        string[] groups =
        {
            "ThamThucVat_Foliage", "ChiTiet_NenRung", "Polish_Detail",
            "AAA_WorldDressing", "Zone4_ConSuoiCauGo",
        };
        foreach (string g in groups)
        {
            GameObject grp = GameObject.Find(g);
            if (grp == null)
            {
                continue;
            }

            foreach (var r in grp.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.GetComponent<KD_WaterFlow>() != null)
                {
                    continue;
                }

                Vector3 p = r.transform.position;
                if (Mathf.Abs(p.x - StreamX) > HalfWidth + 3f)
                {
                    continue;
                }

                // hạ vật thể xuống nền mới nếu đang lơ lửng.
                if (WorldBounds(r.gameObject, out Bounds b))
                {
                    float gy = GroundY(b.center.x, b.center.z);
                    float delta = gy - b.min.y;
                    if (delta < -0.05f)
                    {
                        r.transform.position += Vector3.up * delta;
                    }
                }
            }
        }
    }

    // 4) Bờ + lòng suối: đá, sỏi, lau sậy, cỏ, rêu, rễ, lá, gỗ mục.
    private static void BuildStreamDressing(Transform parent)
    {
        List<GameObject> grass = LoadSet(TallGrass);
        List<GameObject> ferns = LoadSet(Ferns);
        List<GameObject> rocks = LoadSet(RocksSet);
        List<GameObject> leaves = LoadSet(Leaves);
        GameObject rockBig = FindRockTemplate();
        GameObject logTemplate = FindByName("FallenLog");

        // Đá TO trong lòng suối (một phần chìm) — tránh ngay chỗ băng qua (|z|<2.2).
        for (int i = 0; i < 12; i++)
        {
            float z = RandZ();
            if (Mathf.Abs(z) < 2.2f)
            {
                continue;
            }

            float x = StreamX + Rand(-HalfWidth + 0.6f, HalfWidth - 0.6f);
            GameObject src = rocks != null && rocks.Count > 0 ? rocks[Random.Range(0, rocks.Count)] : rockBig;
            if (src == null)
            {
                break;
            }

            var s = Clone(src, parent, "StreamRock");
            NormalizeSubmerged(s, x, z, Rand(0.35f, 0.7f), submerge: 0.12f);
        }

        // Sỏi trên bờ + mép nước (2 bên).
        for (int i = 0; i < 16; i++)
        {
            bool east = Random.value < 0.5f;
            float x = east ? StreamX + Rand(3.2f, 5.5f) : StreamX - Rand(3.2f, 5.5f);
            float z = RandZ();
            GameObject src = rocks != null && rocks.Count > 0 ? rocks[Random.Range(0, rocks.Count)] : rockBig;
            if (src == null)
            {
                break;
            }

            var s = Clone(src, parent, "Pebble");
            Normalize(s, x, z, Rand(0.12f, 0.28f));
        }

        // Lau sậy + cỏ ven bờ (dùng cỏ cao, cao hơn để ra dáng lau).
        if (grass != null && grass.Count > 0)
        {
            for (int i = 0; i < 22; i++)
            {
                bool east = Random.value < 0.5f;
                float x = east ? StreamX + Rand(3.0f, 5.8f) : StreamX - Rand(3.0f, 5.8f);
                float z = RandZ();
                var g = Clone(grass[Random.Range(0, grass.Count)], parent, "Reed");
                NormalizeSway(g, x, z, Rand(0.7f, 1.35f), 0.13f);
            }
        }

        // Dương xỉ + lá rụng mép bờ.
        ScatterBank(parent, ferns, 6, 3.2f, 5.5f, 0.4f, 0.7f, "Fern", 0.1f);
        ScatterBank(parent, leaves, 8, 2.6f, 5.5f, 0.06f, 0.1f, "Leaves", 0f);

        // Rêu 2 dải mép nước.
        BuildMossStrip(parent, StreamX - HalfWidth + 0.2f);
        BuildMossStrip(parent, StreamX + HalfWidth - 0.2f);

        // Gỗ mục bắc chéo (lệch khỏi chỗ băng qua).
        if (logTemplate != null)
        {
            float lz = Random.value < 0.5f ? Rand(6f, 12f) : Rand(-12f, -6f);
            var log = Clone(logTemplate, parent, "StreamLog");
            Normalize(log, StreamX, lz, Rand(0.5f, 0.75f));
            log.transform.rotation = Quaternion.Euler(0f, 90f, Rand(-6f, 6f));
            SnapMin(log, StreamX, lz);
        }
    }

    private static void ScatterBank(
        Transform parent, List<GameObject> set, int count,
        float rMin, float rMax, float hMin, float hMax, string name, float sway)
    {
        if (set == null || set.Count == 0)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            bool east = Random.value < 0.5f;
            float x = east ? StreamX + Rand(rMin, rMax) : StreamX - Rand(rMin, rMax);
            float z = RandZ();
            var g = Clone(set[Random.Range(0, set.Count)], parent, name);
            if (sway > 0f)
            {
                NormalizeSway(g, x, z, Rand(hMin, hMax), sway);
            }
            else
            {
                Normalize(g, x, z, Rand(hMin, hMax));
            }
        }
    }

    private static void BuildMossStrip(Transform parent, float x)
    {
        for (float z = MapMinZ + 4f; z <= MapMaxZ - 4f; z += Rand(5f, 8f))
        {
            var moss = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            moss.name = "MossEdge";
            moss.transform.SetParent(parent, false);
            Object.DestroyImmediate(moss.GetComponent<Collider>());
            float r = Rand(0.5f, 1.1f);
            moss.transform.localScale = new Vector3(r, 0.01f, r);
            float gx = x + Rand(-0.3f, 0.3f);
            moss.transform.position = new Vector3(gx, GroundY(gx, z) + 0.02f, z);
            moss.GetComponent<MeshRenderer>().sharedMaterial = MossMat();
        }
    }

    // 5) Gắn hiệu ứng lội nước.
    private static void AttachWade()
    {
        GameObject stream = GameObject.Find("Stream_Water");
        if (stream != null && stream.GetComponent<KD_WaterWade>() == null)
        {
            stream.AddComponent<KD_WaterWade>();
        }
    }

    // ---------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------

    private static float RandZ()
    {
        return Rand(MapMinZ + 3f, MapMaxZ - 3f);
    }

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

    private static GameObject Clone(GameObject src, Transform parent, string name)
    {
        var go = (GameObject)Object.Instantiate(src, parent);
        go.name = name;
        go.hideFlags = HideFlags.None;
        go.SetActive(true);
        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        return go;
    }

    private static void Normalize(GameObject go, float x, float z, float height)
    {
        go.transform.rotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);
        go.transform.localScale = Vector3.one;
        if (WorldBounds(go, out Bounds b) && b.size.y > 0.02f)
        {
            go.transform.localScale *= height / b.size.y;
        }

        SnapMin(go, x, z);
    }

    private static void NormalizeSubmerged(GameObject go, float x, float z, float height, float submerge)
    {
        Normalize(go, x, z, height);
        go.transform.position -= Vector3.up * submerge; // chìm một phần dưới nước
    }

    private static void NormalizeSway(GameObject go, float x, float z, float height, float sway)
    {
        Normalize(go, x, z, height);
        var w = go.GetComponent<KD_WindSway>();
        if (w == null)
        {
            w = go.AddComponent<KD_WindSway>();
        }

        w.swayAmount = sway;
        w.swaySpeed = Rand(0.5f, 0.8f);
        w.phaseOffset = Rand(0f, 6.28f);
    }

    private static void SnapMin(GameObject go, float x, float z)
    {
        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy, z);
        if (WorldBounds(go, out Bounds b))
        {
            go.transform.position += Vector3.up * (gy - b.min.y);
        }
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
                if (cur.name == "Da" || cur.name.StartsWith("Da "))
                {
                    return cur.gameObject;
                }

                cur = cur.parent;
            }
        }

        return null;
    }

    private static List<GameObject> LoadSet(string path)
    {
        var glb = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (glb == null)
        {
            return null;
        }

        var lib = (GameObject)PrefabUtility.InstantiatePrefab(glb);
        lib.name = "__streamlib";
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

    private static Material _moss;

    private static Material MossMat()
    {
        if (_moss == null)
        {
            _moss = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Polish_Moss.mat");
        }

        if (_moss == null)
        {
            _moss = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Polish_Moss" };
            _moss.SetColor("_BaseColor", new Color(0.18f, 0.30f, 0.15f));
            _moss.SetFloat("_Metallic", 0f);
            _moss.enableInstancing = true;
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            {
                System.IO.Directory.CreateDirectory("Assets/Materials");
                AssetDatabase.Refresh();
            }

            AssetDatabase.CreateAsset(_moss, "Assets/Materials/Polish_Moss.mat");
        }

        return _moss;
    }
}

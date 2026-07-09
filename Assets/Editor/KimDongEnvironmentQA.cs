using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// QA MÔI TRƯỜNG — sửa mọi lỗi phá vỡ nhập vai MÀ KHÔNG thiết kế lại màn:
///  1) Trải "váy nền" (ground skirt) rộng ra tới dãy núi -> hết khoảng trống/void, không lộ trời ở chân trời.
///  2) Dựng "tường rừng" viền sát mép chơi -> người chơi không bao giờ nhìn ra ngoài thế giới.
///  3) Snap thảm thực vật / chi tiết nền / prop về đúng mặt đất -> hết vật lơ lửng / cắm chìm.
///  4) Tăng sương mù hoà tan mép bản đồ.
/// Idempotent (chạy lại không nhân đôi). Không đụng layout gameplay / công trình / mốc nhiệm vụ.
/// Batch: -executeMethod KimDongEnvironmentQA.Run
/// </summary>
public static class KimDongEnvironmentQA
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";

    private const float MapMinX = 0f;
    private const float MapMaxX = 110f;
    private const float MapMinZ = -28f;
    private const float MapMaxZ = 28f;

    private const string SkirtName = "QA_Nen_SkirtXa";
    private const string BorderName = "QA_TuongRungVien";

    // Nhóm trang trí cần snap về đất (không đụng công trình / mốc / núi xa / rừng nền xa).
    private static readonly string[] SnapGroups =
    {
        "ThamThucVat_Foliage", "ChiTiet_NenRung", "BoiCanh_Props", "AAA_WorldDressing",
    };

    private static float _skirtY;

    [MenuItem("Kim Đồng/QA Môi Trường (che viền · snap đất · sương)", priority = 30)]
    public static void RunFromMenu()
    {
        Run();
        EditorSceneManager.SaveOpenScenes();
    }

    // Chẩn đoán: liệt kê vật thể nằm PHÍA TRÊN đầu nhân vật quanh spawn (tìm "trần" che khuất).
    public static void DiagnoseOverhead()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject spawn = GameObject.Find("SPAWN_KimDong") ?? GameObject.Find("Player_KimDong");
        Vector3 sp = spawn != null ? spawn.transform.position : new Vector3(13f, 0f, 0f);
        float eyeY = sp.y + 2.0f;
        Debug.Log($"[Overhead] spawn={sp:F1} eyeY={eyeY:F1}");

        var rends = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        var hits = new List<(float dist, string info)>();
        foreach (var r in rends)
        {
            if (r is ParticleSystemRenderer)
            {
                continue;
            }

            Bounds b = r.bounds;
            float hdist = Vector2.Distance(new Vector2(b.center.x, b.center.z), new Vector2(sp.x, sp.z));
            // Vật có đáy cao hơn tầm mắt (nằm trên đầu) và ở gần theo phương ngang.
            if (b.min.y > eyeY && hdist < 30f)
            {
                hits.Add((hdist, $"'{Path(r.transform)}' baseY={b.min.y:F1} topY={b.max.y:F1} size={b.size:F1} hDist={hdist:F1}"));
            }
        }

        hits.Sort((a, c) => a.dist.CompareTo(c.dist));
        Debug.Log($"[Overhead] {hits.Count} vat tren dau (hDist<30m):");
        for (int i = 0; i < Mathf.Min(25, hits.Count); i++)
        {
            Debug.Log($"[Overhead] {hits[i].info}");
        }

        Debug.Log("[Overhead] DONE");
    }

    private static string Path(Transform t)
    {
        string p = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            p = t.name + "/" + p;
        }

        return p;
    }

    // Chẩn đoán quanh chỗ ngụy trang trâu: liệt kê object, đèn, vật phát sáng, và con trâu.
    public static void DiagnoseCow()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject marker = GameObject.Find("TUT_NguyTrangTrau");
        GameObject trau = GameObject.Find("Trau");
        Vector3 c = marker != null ? marker.transform.position
                    : (trau != null ? trau.transform.position : new Vector3(50f, 0f, 0f));
        Debug.Log($"[Cow] marker={(marker != null ? marker.transform.position.ToString("F1") : "null")} trau={(trau != null ? trau.transform.position.ToString("F1") : "null")}");

        if (trau != null)
        {
            Bounds tb = WorldBounds(trau);
            float g = GroundYAny(tb.center.x, tb.center.z);
            Debug.Log($"[Cow] TRAU baseY={tb.min.y:F2} groundY={g:F2} lechY={(tb.min.y - g):F2} size={tb.size:F2} path={FullPath(trau.transform)}");
        }

        var rends = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        foreach (var r in rends)
        {
            float d = Vector2.Distance(new Vector2(r.bounds.center.x, r.bounds.center.z), new Vector2(c.x, c.z));
            if (d > 6f)
            {
                continue;
            }

            bool emis = false;
            var m = r.sharedMaterial;
            if (m != null && m.IsKeywordEnabled("_EMISSION"))
            {
                emis = true;
            }

            Debug.Log($"[Cow][near d={d:F1}] '{FullPath(r.transform)}' emissive={emis} topY={r.bounds.max.y:F1} size={r.bounds.size:F1}");
        }

        var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        foreach (var l in lights)
        {
            float d = Vector2.Distance(new Vector2(l.transform.position.x, l.transform.position.z), new Vector2(c.x, c.z));
            if (d <= 25f)
            {
                Debug.Log($"[Cow][LIGHT d={d:F1}] '{FullPath(l.transform)}' type={l.type} intensity={l.intensity} range={l.range}");
            }
        }

        Debug.Log("[Cow] DONE");
    }

    private static string FullPath(Transform t)
    {
        string p = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            p = t.name + "/" + p;
        }

        return p;
    }

    public static void Run()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null)
        {
            Debug.LogError("[EnvQA] Khong tim thay Terrain — bo qua.");
            return;
        }

        // Váy nền phải nằm DƯỚI toàn bộ terrain (đáy = height 0) để chỉ lộ ra NGOÀI mép,
        // không bao giờ phủ lên vùng chơi (bug trước: đặt theo mép cao -> thành "trần" đen).
        _skirtY = terrain.transform.position.y - 0.4f;

        int skirt = BuildGroundSkirt();
        int wall = BuildBorderForestWall(terrain);
        int snapped = SnapDecorToGround(terrain);
        RemoveStrayLetter();
        int beacons = RemoveWaypointBeacons();
        ReseatKeyProps(terrain);
        TuneFog();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        Debug.Log($"<color=#7CFC00>[EnvQA] DONE — skirt={skirt}, tuong rung={wall} cay, snap={snapped} vat, bo {beacons} cot sang. Da lap void + che vien + snap dat + dat lai trau.</color>");
    }

    // =====================================================================
    // 1) VÁY NỀN — plane forest-floor rộng ra tới núi, lấp mọi khoảng trống.
    // =====================================================================
    private static int BuildGroundSkirt()
    {
        GameObject old = GameObject.Find(SkirtName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        var root = new GameObject(SkirtName);
        Material mat = ForestFloorMat();

        // 1 tấm nền lớn ngay dưới mép terrain + 1 tấm tối hơn ở xa để chuyển sang chân núi.
        MakeSkirtQuad(root.transform, mat, center: new Vector3(55f, _skirtY, 0f),
            size: new Vector2(720f, 620f));

        return 1;
    }

    private static void MakeSkirtQuad(Transform parent, Material mat, Vector3 center, Vector2 size)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
        go.name = "SkirtQuad";
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.localScale = new Vector3(size.x / 10f, 1f, size.y / 10f); // Plane mặc định = 10x10

        var col = go.GetComponent<Collider>();
        if (col != null)
        {
            Object.DestroyImmediate(col);
        }

        var mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = true;
    }

    private static Material ForestFloorMat()
    {
        const string path = "Assets/Models/Generated/QA_ForestFloor.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            return existing;
        }

        EnsureFolder("Assets/Models/Generated");
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(sh);
        m.SetColor("_BaseColor", new Color(0.20f, 0.26f, 0.15f)); // nền rừng ẩm
        if (m.HasProperty("_Smoothness"))
        {
            m.SetFloat("_Smoothness", 0.05f);
        }

        if (m.HasProperty("_Metallic"))
        {
            m.SetFloat("_Metallic", 0f);
        }

        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // =====================================================================
    // 2) TƯỜNG RỪNG VIỀN — 2 hàng cây dày sát mép, bịt khoảng hở tới rừng nền xa.
    // =====================================================================
    private static int BuildBorderForestWall(Terrain terrain)
    {
        GameObject old = GameObject.Find(BorderName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        // Dùng lại CÂY RỪNG NỀN XA đã tối ưu (mesh nhẹ + material silhouette) làm nguồn nhân bản
        // -> không nạp Cay.glb thô (1.1M tris/cây) nên không tăng poly đáng kể.
        var pool = CollectSourceTrees();
        if (pool.Count == 0)
        {
            Debug.LogWarning("[EnvQA] Khong tim thay cay nguon (Rung_Nen_Xa) — bo qua tuong rung.");
            return 0;
        }

        var root = new GameObject(BorderName);
        int count = 0;

        // Hàng trong (sát mép) + hàng giữa -> nối liền vào rừng nền xa (offset ~8).
        float[] offs = { 2.5f, 6f };
        foreach (float off in offs)
        {
            for (float x = MapMinX - 6f; x <= MapMaxX + 6f; x += Random.Range(5f, 7.5f))
            {
                count += CloneBorderTree(pool, root.transform, x, MapMaxZ + off);
                count += CloneBorderTree(pool, root.transform, x, MapMinZ - off);
            }

            for (float z = MapMinZ - 6f; z <= MapMaxZ + 6f; z += Random.Range(5f, 7.5f))
            {
                count += CloneBorderTree(pool, root.transform, MapMaxX + off, z);
                count += CloneBorderTree(pool, root.transform, MapMinX - off, z);
            }
        }

        return count;
    }

    private static List<GameObject> CollectSourceTrees()
    {
        var pool = new List<GameObject>();
        GameObject forest = GameObject.Find("Rung_Nen_Xa");
        if (forest != null)
        {
            foreach (Transform c in forest.transform)
            {
                if (c.GetComponentInChildren<MeshRenderer>() != null)
                {
                    pool.Add(c.gameObject);
                }
            }
        }

        return pool;
    }

    private static int CloneBorderTree(List<GameObject> pool, Transform parent, float x, float z)
    {
        GameObject src = pool[Random.Range(0, pool.Count)];
        var t = Object.Instantiate(src, parent); // giữ nguyên sharedMesh nhẹ + material silhouette
        t.name = "CayVien";
        t.transform.position = new Vector3(x, 0f, z);
        t.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        foreach (var r in t.GetComponentsInChildren<MeshRenderer>())
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        foreach (var c in t.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        // Chuẩn hoá về chiều cao cây thật (~9–15m) — cây rừng-nền-xa vốn scale cực lớn (35m+)
        // sẽ trùm lên đầu như "trần" tối; phải ép về kích thước cây bình thường.
        float curH = WorldBounds(t).size.y;
        if (curH > 0.01f)
        {
            float target = Random.Range(8f, 12f);
            t.transform.localScale *= target / curH;
        }

        // Hạ gốc chạm nền (đo lại sau khi đổi scale).
        Bounds b = WorldBounds(t);
        float g = GroundYAny(x, z);
        t.transform.position += Vector3.up * (g - b.min.y);
        return 1;
    }

    private static Bounds WorldBounds(GameObject go)
    {
        var rends = go.GetComponentsInChildren<Renderer>();
        Bounds b = rends.Length > 0 ? rends[0].bounds : new Bounds(go.transform.position, Vector3.one);
        for (int i = 1; i < rends.Length; i++)
        {
            b.Encapsulate(rends[i].bounds);
        }

        return b;
    }

    // =====================================================================
    // 3) SNAP TRANG TRÍ VỀ ĐẤT — hết lơ lửng / cắm chìm / hở gốc.
    // =====================================================================
    private static int SnapDecorToGround(Terrain terrain)
    {
        int snapped = 0;
        foreach (string groupName in SnapGroups)
        {
            GameObject group = GameObject.Find(groupName);
            if (group == null)
            {
                continue;
            }

            foreach (Transform child in AllLeafRoots(group.transform))
            {
                Vector3 p = child.position;

                // Chỉ xử lý trong (và sát) vùng chơi — không đụng rừng nền / núi xa.
                if (p.x < MapMinX - 3f || p.x > MapMaxX + 3f || p.z < MapMinZ - 3f || p.z > MapMaxZ + 3f)
                {
                    continue;
                }

                var rends = child.GetComponentsInChildren<Renderer>();
                if (rends.Length == 0)
                {
                    continue;
                }

                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++)
                {
                    b.Encapsulate(rends[i].bounds);
                }

                float g = terrain.SampleHeight(new Vector3(p.x, 0f, p.z)) + terrain.transform.position.y;
                float delta = g - b.min.y;

                // Lơ lửng (>0.35m) hoặc chìm sâu (>0.6m) -> kéo về mặt đất.
                if (delta > 0.35f || delta < -0.6f)
                {
                    child.position += Vector3.up * delta;
                    snapped++;
                }
            }
        }

        return snapped;
    }

    // Lấy các "cụm" con trực tiếp đáng snap: đi 1 cấp; nếu cấp 1 là zone lồng thì xuống tiếp.
    private static IEnumerable<Transform> AllLeafRoots(Transform group)
    {
        var result = new List<Transform>();
        foreach (Transform c in group)
        {
            bool hasOwnRenderer = c.GetComponent<Renderer>() != null;
            if (hasOwnRenderer || c.childCount == 0)
            {
                result.Add(c);
            }
            else
            {
                // Zone lồng (vd Ferns/TallGrass/…) -> snap từng phần tử bên trong.
                foreach (Transform gc in c)
                {
                    result.Add(gc);
                }
            }
        }

        return result;
    }

    // Bỏ các "cột sáng" waypoint (Beacon) — đã có HUD/hướng dẫn nên không cần, gây chói/xấu.
    private static int RemoveWaypointBeacons()
    {
        int n = 0;

        GameObject wp = GameObject.Find("Waypoints");
        if (wp != null)
        {
            n += wp.GetComponentsInChildren<Renderer>(true).Length;
            Object.DestroyImmediate(wp);
        }

        // Dọn nốt beacon lẻ (nếu có) nằm rải rác.
        var all = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
        foreach (var t in all)
        {
            if (t == null)
            {
                continue;
            }

            if (t.name == "Beacon" || t.name.StartsWith("WP_", System.StringComparison.OrdinalIgnoreCase))
            {
                Object.DestroyImmediate(t.gameObject);
                n++;
            }
        }

        return n;
    }

    // Đặt lại các prop gameplay quan trọng cho ĐỨNG ĐÚNG trên mặt đất (trâu bị lún 0.7m…).
    private static void ReseatKeyProps(Terrain terrain)
    {
        string[] names = { "Trau", "Sao" };
        foreach (string nm in names)
        {
            GameObject go = GameObject.Find(nm);
            if (go == null)
            {
                continue;
            }

            var rends = go.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0)
            {
                continue;
            }

            Bounds b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++)
            {
                b.Encapsulate(rends[i].bounds);
            }

            float g = terrain.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) + terrain.transform.position.y;
            float delta = g - b.min.y;
            if (Mathf.Abs(delta) > 0.05f)
            {
                go.transform.position += Vector3.up * delta;
                Debug.Log($"[EnvQA] Dat lai '{nm}' len mat dat (lech {delta:F2}m).");
            }
        }
    }

    // Bỏ cuộn thư trang trí cũ ("Thu") đang lơ lửng trên mái nhà — cán bộ giao liên đã cầm thư thật.
    private static void RemoveStrayLetter()
    {
        GameObject thu = GameObject.Find("Thu");
        if (thu != null)
        {
            Object.DestroyImmediate(thu);
        }
    }

    // =====================================================================
    // 4) SƯƠNG MÙ — hoà tan mép bản đồ ở xa.
    // =====================================================================
    private static void TuneFog()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.80f, 0.74f, 0.62f); // ấm, khớp chân trời chiều
        RenderSettings.fogDensity = 0.0032f;                       // dày hơn chút để giấu mép xa
    }

    // =====================================================================
    // HELPERS
    // =====================================================================
    private static float GroundYAny(float x, float z)
    {
        Terrain t = Terrain.activeTerrain;
        if (t == null)
        {
            return _skirtY;
        }

        // Kẹp toạ độ vào trong terrain rồi lấy độ cao mép -> cây viền cắm sát gờ đất
        // (không bị thụt xuống mức váy nền).
        float cx = Mathf.Clamp(x, MapMinX + 0.1f, MapMaxX - 0.1f);
        float cz = Mathf.Clamp(z, MapMinZ + 0.1f, MapMaxZ - 0.1f);
        return t.SampleHeight(new Vector3(cx, 0f, cz)) + t.transform.position.y;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }

        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string leaf = System.IO.Path.GetFileName(path);
        if (!AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }

        AssetDatabase.CreateFolder(parent, leaf);
    }
}

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Sửa bố cục scene:
///  1) Nâng nhà bị lún (nhà sàn pivot ở sàn -> chân cột thọc xuống đất) lên đúng mặt đất.
///  2) Dời điểm spawn + player ra chỗ trống trên đường mòn, KHÔNG nằm trong collider nhà
///     (hết "tường vô hình" nhốt người chơi).
/// Batch: -executeMethod KimDongSceneFix.Fix
/// </summary>
public static class KimDongSceneFix
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";

    // Chỗ spawn mới: trên đường mòn +X, thoáng, ngoài collider làng.
    private static readonly Vector3 SpawnXZ = new Vector3(13f, 0f, 0f);

    [MenuItem("Kim Đồng/🏠 Sửa nhà lún + spawn kẹt", priority = 8)]
    public static void FixFromMenu()
    {
        Fix();
        EditorSceneManager.SaveOpenScenes();
    }

    public static void Fix()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        EnlargeHome();
        EnlargeOutpost();
        FixFlute();
        int reseated = ReseatSunkHouses();
        int resized = ResizeOversizedProps();
        int houseCol = FixHouseColliders();
        int cliffCol = FixCliffColliders();
        MoveSpawnClear();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[SceneFix] Nang {reseated} nha + thu nho {resized} prop + {houseCol} nha mesh + {cliffCol} vach mesh + doi spawn. DONE");
    }

    // Phóng to ngôi nhà sàn chính ("Home") cho hoành tráng + đủ chỗ bước vào xem.
    private const float HomeScaleFactor = 1.6f;

    private static void EnlargeHome()
    {
        GameObject home = GameObject.Find("Home");
        if (home == null)
        {
            return;
        }

        // Chỉ phóng to 1 lần (idempotent): đánh dấu bằng child ẩn để chạy lại không nở mãi.
        if (home.transform.Find("__enlarged") != null)
        {
            return;
        }

        home.transform.localScale *= HomeScaleFactor;
        var mark = new GameObject("__enlarged");
        mark.transform.SetParent(home.transform, false);

        if (TryBounds(home.transform, out Bounds b))
        {
            float g = GroundY(b.center.x, b.center.z);
            home.transform.position += Vector3.up * (g - b.min.y);
        }

        Debug.Log($"[SceneFix] Phong to nha 'Home' x{HomeScaleFactor} -> scale {home.transform.localScale.x:F2}.");
    }

    // Phóng to trạm gác (ThapCanh) + gán MeshCollider chuẩn để lính đứng trên sàn được.
    private const float OutpostScaleFactor = 1.7f;

    private static void EnlargeOutpost()
    {
        GameObject thap = GameObject.Find("ThapCanh");
        if (thap == null)
        {
            return;
        }

        if (thap.transform.Find("__enlarged") == null)
        {
            thap.transform.localScale *= OutpostScaleFactor;
            var mark = new GameObject("__enlarged");
            mark.transform.SetParent(thap.transform, false);

            if (TryBounds(thap.transform, out Bounds b))
            {
                float g = GroundY(b.center.x, b.center.z);
                thap.transform.position += Vector3.up * (g - b.min.y);
            }

            Debug.Log($"[SceneFix] Phong to tram gac 'ThapCanh' x{OutpostScaleFactor}.");
        }

        // MeshCollider chính xác -> raycast tìm được mặt sàn để đặt lính + đi lên được.
        foreach (var c in thap.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        foreach (var mf in thap.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null)
            {
                continue;
            }

            var mc = mf.gameObject.GetComponent<MeshCollider>();
            if (mc == null)
            {
                mc = mf.gameObject.AddComponent<MeshCollider>();
            }

            mc.sharedMesh = mf.sharedMesh;
            mc.convex = false;
        }
    }

    // Cây sáo (Sao) lúc import bị scale theo chiều cao nên phình to & cắm xuyên con trâu.
    // Ép về cỡ sáo trúc thật (~0.55m) rồi đặt nằm trên cỏ cạnh trâu, không đè lên trâu.
    private static void FixFlute()
    {
        GameObject sao = GameObject.Find("Sao");
        if (sao == null)
        {
            return;
        }

        sao.transform.SetParent(null, true);

        if (!TryBounds(sao.transform, out Bounds b) || b.size == Vector3.zero)
        {
            return;
        }

        float longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        const float target = 0.55f;
        if (longest > 0.001f)
        {
            sao.transform.localScale *= target / longest;
        }

        // Nằm ngang trên cỏ, xích ra cạnh trâu (không cắm vào mình trâu).
        GameObject trau = GameObject.Find("Trau");
        Vector3 basePos = trau != null ? trau.transform.position : sao.transform.position;
        Vector3 p = basePos + new Vector3(1.4f, 0f, 1.4f);
        sao.transform.rotation = Quaternion.Euler(0f, 35f, 90f); // đặt nằm ngang
        sao.transform.position = p;

        if (TryBounds(sao.transform, out Bounds nb))
        {
            float gY = GroundY(nb.center.x, nb.center.z);
            sao.transform.position += Vector3.up * (gY - nb.min.y + 0.03f);
        }

        Debug.Log($"[SceneFix] Thu nho cay sao -> {target}m, dat canh trau.");
    }

    private static int ReseatSunkHouses()
    {
        int count = 0;
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        // Gom theo object gốc "nhà" để nâng cả cụm 1 lần (không nâng từng mảnh).
        var processed = new System.Collections.Generic.HashSet<Transform>();

        foreach (var r in renderers)
        {
            Transform houseRoot = FindHouseRoot(r.transform);
            if (houseRoot == null || processed.Contains(houseRoot))
            {
                continue;
            }

            processed.Add(houseRoot);

            if (!TryBounds(houseRoot, out Bounds b))
            {
                continue;
            }

            float gY = GroundY(b.center.x, b.center.z);
            float sink = gY - b.min.y;
            if (sink > 0.3f)
            {
                houseRoot.position += Vector3.up * sink;
                count++;
                Debug.Log($"[SceneFix] Nang '{houseRoot.name}' len {sink:F2}m.");
            }
        }

        return count;
    }

    // Prop cần chuẩn hóa: chiều cao thật + (tuỳ chọn) dời tới chỗ thoáng.
    private static readonly (string nameContains, float targetH, bool reposition, Vector2 posXZ)[] PropSizes =
    {
        ("Hen_House", 1.3f, true, new Vector2(9f, -5f)),   // chuồng gà: nhỏ lại + xích ra khỏi tán lá
    };

    private static int ResizeOversizedProps()
    {
        int count = 0;
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (var t in all)
        {
            foreach (var rule in PropSizes)
            {
                if (!t.name.Contains(rule.nameContains) || HasAncestorNamed(t, rule.nameContains))
                {
                    continue;
                }

                if (!TryBounds(t, out Bounds b) || b.size.y < 0.001f)
                {
                    continue;
                }

                bool changed = false;

                float factor = rule.targetH / b.size.y;
                if (Mathf.Abs(factor - 1f) >= 0.05f)
                {
                    t.localScale *= factor;
                    changed = true;
                    Debug.Log($"[SceneFix] Thu nho '{t.name}' x{factor:F2} -> cao {rule.targetH}m.");
                }

                if (rule.reposition)
                {
                    Vector3 p = t.position;
                    p.x = rule.posXZ.x;
                    p.z = rule.posXZ.y;
                    t.position = p;
                    changed = true;
                    Debug.Log($"[SceneFix] Doi '{t.name}' ra {rule.posXZ}.");
                }

                if (changed && TryBounds(t, out Bounds nb))
                {
                    float gY = GroundY(nb.center.x, nb.center.z);
                    t.position += Vector3.up * (gY - nb.min.y);
                    count++;
                }
            }
        }

        return count;
    }

    // Nhà có BoxCollider bao trọn (kể cả mái) -> tường vô hình cách nhà nhiều mét.
    // Thay bằng MeshCollider theo đúng hình khối -> đi tới sát nhà / chui gầm nhà sàn được.
    private static int FixHouseColliders()
    {
        int count = 0;
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var processed = new System.Collections.Generic.HashSet<Transform>();

        foreach (var r in renderers)
        {
            Transform houseRoot = FindHouseRoot(r.transform);
            if (houseRoot == null || processed.Contains(houseRoot))
            {
                continue;
            }

            // Chuồng gà là prop nhỏ, không xử lý như nhà.
            if (houseRoot.name.Contains("Hen_House"))
            {
                continue;
            }

            processed.Add(houseRoot);

            foreach (var c in houseRoot.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c);
            }

            foreach (var mf in houseRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null)
                {
                    continue;
                }

                var mc = mf.gameObject.GetComponent<MeshCollider>();
                if (mc == null)
                {
                    mc = mf.gameObject.AddComponent<MeshCollider>();
                }

                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
            }

            count++;
            Debug.Log($"[SceneFix] Nha '{houseRoot.name}' -> MeshCollider chinh xac.");
        }

        return count;
    }

    private static bool HasAncestorNamed(Transform t, string nameContains)
    {
        Transform cur = t.parent;
        while (cur != null)
        {
            if (cur.name.Contains(nameContains))
            {
                return true;
            }

            cur = cur.parent;
        }

        return false;
    }

    // Vách đá viền bản đồ (Bien_RungVaVachDa/Da) có BoxCollider AABB khổng lồ (tới 33m)
    // thò vào vùng chơi -> tường không khí. Đổi sang MeshCollider theo đúng hình đá.
    private static int FixCliffColliders()
    {
        int count = 0;
        GameObject group = GameObject.Find("Bien_RungVaVachDa");
        if (group == null)
        {
            return 0;
        }

        foreach (var box in group.GetComponentsInChildren<BoxCollider>(true))
        {
            GameObject go = box.gameObject;
            Object.DestroyImmediate(box);

            var mf = go.GetComponent<MeshFilter>();
            if (mf == null)
            {
                mf = go.GetComponentInChildren<MeshFilter>();
            }

            if (mf != null && mf.sharedMesh != null)
            {
                var mc = go.GetComponent<MeshCollider>();
                if (mc == null)
                {
                    mc = go.AddComponent<MeshCollider>();
                }

                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
                count++;
            }
        }

        if (count > 0)
        {
            Debug.Log($"[SceneFix] Vach da: doi {count} BoxCollider khong lo -> MeshCollider chinh xac.");
        }

        return count;
    }

    private static void MoveSpawnClear()
    {
        Vector3 pos = SpawnXZ;
        pos.y = GroundY(pos.x, pos.z);

        GameObject spawn = GameObject.Find("SPAWN_KimDong");
        if (spawn != null)
        {
            spawn.transform.position = pos;
        }

        GameObject player = GameObject.Find("Player_KimDong");
        if (player != null)
        {
            var cc = player.GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.enabled = false;
            }

            player.transform.position = pos + Vector3.up * 0.1f;

            if (cc != null)
            {
                cc.enabled = true;
            }

            Debug.Log($"[SceneFix] Doi player ve {pos:F2} (terrainY={pos.y:F2}).");
        }
    }

    // Xác định object gốc của một ngôi nhà (dừng ở cấp dưới zone).
    private static Transform FindHouseRoot(Transform t)
    {
        string n = t.name.ToLower();
        string root = TopName(t).ToLower();
        bool isHouse = n.Contains("home") || n.Contains("nha") || n.Contains("house") || n.Contains("hut") ||
                       root.Contains("lang") || root.Contains("hamlet");
        if (!isHouse)
        {
            return null;
        }

        // Leo lên tới con trực tiếp của zone (cha có tên chứa "zone"/"lang"/"aaa"/"map").
        Transform cur = t;
        while (cur.parent != null)
        {
            string p = cur.parent.name.ToLower();
            if (p.Contains("zone") || p.Contains("lang") || p.Contains("hamlet") ||
                p.Contains("aaa") || p.Contains("map") || p.Contains("dressing"))
            {
                return cur;
            }

            cur = cur.parent;
        }

        return t;
    }

    private static bool TryBounds(Transform root, out Bounds b)
    {
        var rs = root.GetComponentsInChildren<Renderer>();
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

    private static string TopName(Transform t)
    {
        while (t.parent != null)
        {
            t = t.parent;
        }

        return t.name;
    }

    private static float GroundY(float x, float z)
    {
        Terrain t = Terrain.activeTerrain;
        return t != null ? t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y : 0f;
    }
}

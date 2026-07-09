using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Dọn một HÀNH LANG thông thoáng dọc tuyến đường chính (qua các điểm mục tiêu) để
/// người chơi đi không bị tán cây che kín:
///  - Bỏ cây thân gỗ (Cay) có TÁN vươn ra đè lên lối đi (tính theo bounds tán, không chỉ gốc).
///  - Thưa lá/tre/cỏ cao (ThamThucVat_Foliage) sát lối đi.
///  - Thưa bụi rậm (BR) ngay trên lối đi, GIỮ cụm bụi quanh mốc nấp (TUT_NupBui).
/// Giữ nguyên rừng hai bên, viền map, và các mốc gameplay.
/// Batch: -executeMethod KimDongPathClear.Clear
/// </summary>
public static class KimDongPathClear
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";

    private const float TreeClearBuffer = 1.2f;    // tán cây lấn vào trong khoảng này -> bỏ
    private const float FoliageCorridorHalf = 2.4f; // lá/tre/cỏ cao
    private const float BushCorridorHalf = 1.8f;    // bụi rậm trên lối đi
    private const float KeepBushAroundHide = 6f;    // giữ bụi quanh mốc nấp

    private static readonly Vector2[] DefaultPath =
    {
        new Vector2(13f, 0f), new Vector2(26f, -2f), new Vector2(44f, -4f),
        new Vector2(58f, 0f), new Vector2(85f, 0f), new Vector2(104f, 0f),
    };

    [MenuItem("Kim Đồng/🌿 Dọn hành lang lối đi", priority = 11)]
    public static void ClearFromMenu()
    {
        Clear();
        EditorSceneManager.SaveOpenScenes();
    }

    public static void Clear()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        Vector2[] path = BuildPath();
        Vector2 hide = HideMarkerXZ();

        int trees = ClearTrees(path, hide);
        int foliage = ClearFoliage(path);
        int bushes = ClearBushes(path, hide);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"<color=#7CFC00>[PathClear] Hanh lang: bo {trees} cay + {foliage} la/tre + {bushes} bui. DONE</color>");
    }

    private static Vector2[] BuildPath()
    {
        string[] markers =
        {
            "Player_KimDong", "TUT_NupBui", "TUT_NguyTrangTrau",
            "TUT_LoiSuoiXoaMui", "DANGER_TramGac", "EXTRACTION_BiaRung",
        };

        var pts = new List<Vector2>();
        foreach (string m in markers)
        {
            GameObject go = GameObject.Find(m);
            if (go != null)
            {
                pts.Add(new Vector2(go.transform.position.x, go.transform.position.z));
            }
        }

        return pts.Count >= 2 ? pts.ToArray() : DefaultPath;
    }

    private static Vector2 HideMarkerXZ()
    {
        GameObject go = GameObject.Find("TUT_NupBui");
        return go != null ? new Vector2(go.transform.position.x, go.transform.position.z)
                          : new Vector2(26f, -2f);
    }

    // Cây: bỏ nếu TÁN (bounds) lấn vào lối đi (chừa vùng quanh mốc nấp).
    private static int ClearTrees(Vector2[] path, Vector2 hide)
    {
        var roots = CollectRoots("Cay");
        int removed = 0;
        foreach (Transform root in roots)
        {
            if (root == null || root.name.StartsWith("Cay_Silhouette"))
            {
                continue; // bỏ qua cây bóng xa (nền rừng)
            }

            if (!WorldBounds(root, out Bounds b))
            {
                continue;
            }

            Vector2 center = new Vector2(b.center.x, b.center.z);
            if (Vector2.Distance(center, hide) <= KeepBushAroundHide)
            {
                continue; // giữ tán/cây làm bìa nấp quanh mốc
            }

            float canopyR = Mathf.Max(b.extents.x, b.extents.z);
            float edgeDist = DistToPath(center, path) - canopyR;
            if (edgeDist <= TreeClearBuffer)
            {
                Object.DestroyImmediate(root.gameObject);
                removed++;
            }
        }

        return removed;
    }

    // Lá/tre/cỏ cao: duyệt từng instance trong các sub-zone của ThamThucVat_Foliage.
    private static int ClearFoliage(Vector2[] path)
    {
        GameObject group = GameObject.Find("ThamThucVat_Foliage");
        if (group == null)
        {
            return 0;
        }

        int removed = 0;
        foreach (Transform sub in group.transform)
        {
            // SmallRocks/LeavesDebris thấp -> giữ; chỉ thưa thứ cao che tầm nhìn.
            bool tall = sub.name.Contains("Fern") || sub.name.Contains("Grass") || sub.name.Contains("Bamboo");
            if (!tall)
            {
                continue;
            }

            var kids = new List<Transform>();
            foreach (Transform inst in sub)
            {
                kids.Add(inst);
            }

            foreach (Transform inst in kids)
            {
                if (inst == null)
                {
                    continue;
                }

                Vector2 xz = new Vector2(inst.position.x, inst.position.z);
                if (DistToPath(xz, path) <= FoliageCorridorHalf)
                {
                    Object.DestroyImmediate(inst.gameObject);
                    removed++;
                }
            }
        }

        return removed;
    }

    // Bụi BR trên lối đi (giữ cụm quanh mốc nấp để còn chỗ ẩn).
    private static int ClearBushes(Vector2[] path, Vector2 hide)
    {
        var roots = CollectRoots("BR");
        int removed = 0;
        foreach (Transform root in roots)
        {
            if (root == null)
            {
                continue;
            }

            Vector2 xz = new Vector2(root.position.x, root.position.z);
            if (Vector2.Distance(xz, hide) <= KeepBushAroundHide)
            {
                continue; // giữ bụi để nấp
            }

            if (DistToPath(xz, path) <= BushCorridorHalf)
            {
                Object.DestroyImmediate(root.gameObject);
                removed++;
            }
        }

        return removed;
    }

    private static HashSet<Transform> CollectRoots(string prefix)
    {
        var roots = new HashSet<Transform>();
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
        foreach (var r in renderers)
        {
            Transform root = FindRoot(r.transform, prefix);
            if (root != null)
            {
                roots.Add(root);
            }
        }

        return roots;
    }

    private static Transform FindRoot(Transform t, string prefix)
    {
        Transform cur = t;
        while (cur != null)
        {
            if (cur.name.StartsWith(prefix))
            {
                return cur;
            }

            cur = cur.parent;
        }

        return null;
    }

    private static bool WorldBounds(Transform root, out Bounds b)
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

    private static float DistToPath(Vector2 p, Vector2[] path)
    {
        float best = float.MaxValue;
        for (int i = 0; i < path.Length - 1; i++)
        {
            best = Mathf.Min(best, DistToSegment(p, path[i], path[i + 1]));
        }

        return best;
    }

    private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float len2 = ab.sqrMagnitude;
        if (len2 < 0.0001f)
        {
            return Vector2.Distance(p, a);
        }

        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
        Vector2 proj = a + ab * t;
        return Vector2.Distance(p, proj);
    }
}

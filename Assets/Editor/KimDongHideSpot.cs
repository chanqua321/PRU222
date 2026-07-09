using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Bảo đảm LUÔN có bụi rậm thật tại mốc nấp (TUT_NupBui) — nav chỉ tới đây nên phải
/// nhìn thấy bụi để nấp. Nếu quanh mốc không còn bụi (bị pass dọn hành lang xóa),
/// clone vài khóm bụi (BR) từ mẫu có sẵn, đặt sát mốc, không collider chắn đường.
/// Batch: -executeMethod KimDongHideSpot.Ensure
/// </summary>
public static class KimDongHideSpot
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "HideBush_NupBui";
    private const float NeedRadius = 3.5f;   // trong bán kính này phải có bụi
    private const float BushHeight = 1.4f;

    [MenuItem("Kim Đồng/🌳 Bảo đảm bụi nấp", priority = 12)]
    public static void EnsureFromMenu()
    {
        Ensure();
        EditorSceneManager.SaveOpenScenes();
    }

    public static void Ensure()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject marker = GameObject.Find("TUT_NupBui");
        if (marker == null)
        {
            Debug.LogWarning("[HideSpot] Khong thay m#TUT_NupBui.");
            return;
        }

        Vector3 m = marker.transform.position;

        // LUÔN dựng lại cụm bụi nấp rõ ràng tại mốc (idempotent) — vì bụi cũ có thể đã
        // bị xóa/khuất sau tảng đá nên người chơi không thấy đâu mà nấp.
        // Xóa group cũ TRƯỚC để không clone nhầm chính bụi cũ.
        GameObject oldGroup = GameObject.Find(GroupName);
        if (oldGroup != null)
        {
            Object.DestroyImmediate(oldGroup);
        }

        GameObject template = FindBushTemplate();
        if (template == null)
        {
            Debug.LogWarning("[HideSpot] Khong tim thay mau bui BR de clone.");
            return;
        }

        var group = new GameObject(GroupName);
        group.transform.position = m;

        Vector2[] offsets =
        {
            new Vector2(0f, 0f), new Vector2(1.3f, 0.6f),
            new Vector2(-1.1f, 0.9f), new Vector2(0.4f, -1.2f),
        };

        int made = 0;
        foreach (Vector2 off in offsets)
        {
            var bush = (GameObject)Object.Instantiate(template, group.transform);
            bush.name = "BR_HideCover";

            float x = m.x + off.x;
            float z = m.z + off.y;
            NormalizeBush(bush, x, z);
            made++;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"<color=#7CFC00>[HideSpot] Da tao {made} khom bui nap tai TUT_NupBui. DONE</color>");
    }

    private static bool HasBushNear(Vector2 xz, float radius)
    {
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
        float r2 = radius * radius;
        foreach (var rd in renderers)
        {
            if (!IsBushName(rd.transform))
            {
                continue;
            }

            Vector3 p = rd.transform.position;
            if ((new Vector2(p.x, p.z) - xz).sqrMagnitude <= r2)
            {
                return true;
            }
        }

        return false;
    }

    private static GameObject FindBushTemplate()
    {
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
        foreach (var rd in renderers)
        {
            Transform root = BushRoot(rd.transform);
            if (root != null && root.name != "BR_HideCover")
            {
                return root.gameObject;
            }
        }

        return null;
    }

    private static bool IsBushName(Transform t)
    {
        return BushRoot(t) != null;
    }

    private static Transform BushRoot(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            string n = cur.name;
            if (n.StartsWith("BR") || n.StartsWith("Bui") || n.Contains("Bush"))
            {
                return cur;
            }

            cur = cur.parent;
        }

        return null;
    }

    private static void NormalizeBush(GameObject bush, float x, float z)
    {
        // Bỏ collider (bụi nấp không chắn đường).
        foreach (var c in bush.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        bush.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        bush.transform.localScale = Vector3.one;

        // Scale về chiều cao mong muốn.
        if (WorldBounds(bush, out Bounds b) && b.size.y > 0.05f)
        {
            float f = (BushHeight * Random.Range(0.85f, 1.15f)) / b.size.y;
            bush.transform.localScale *= f;
        }

        float gY = GroundY(x, z);
        bush.transform.position = new Vector3(x, gY, z);
        if (WorldBounds(bush, out Bounds nb))
        {
            bush.transform.position += Vector3.up * (gY - nb.min.y);
        }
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
        Terrain t = Terrain.activeTerrain;
        return t != null ? t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y : 0f;
    }
}

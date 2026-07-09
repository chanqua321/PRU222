using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Sửa lỗi "nhân vật đi trên không": nhiều vật có BoxCollider bao TRỌN khối
/// (cả tán cây, cả bụi) nên người chơi đứng lên nóc hộp vô hình.
///  - Bụi/cỏ/chi tiết nền/rừng nền/núi xa: BỎ collider (đi xuyên, không nâng).
///  - Cây (Cay): đổi BoxCollider -> CapsuleCollider MẢNH quanh THÂN (chặn thân, không đứng trên tán).
///  - Nhà/công trình/đá lớn/vách: GIỮ nguyên (vật cản thật).
/// Menu: Kim Đồng / 🩹 Sửa Collider (hết đi trên không)
/// Batch: -executeMethod KimDongColliderFix.Fix
/// </summary>
public static class KimDongColliderFix
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string MapRootName = "=== MAP CHAN THAT (DOC) ===";

    // Nhóm trang trí, không nên chặn/nâng người chơi -> bỏ hết collider.
    private static readonly string[] RemoveColliderGroups =
    {
        "ThamThucVat_Foliage", "ChiTiet_NenRung", "Rung_Nen_Xa", "Nen_NuiXa",
        "BoiCanh_Props", "VFX_BuiNang", "VFX_ConTrung", "Den_Duoc",
    };

    // Công trình / vật cản thật -> LUÔN giữ collider (gameplay + chắn tầm nhìn AI).
    private static readonly string[] StructureGroups =
    {
        "Lang_NaMa", "CanCu_LinhPhap", "Cau", "Cau_Dressing",
        "Bien_RungVaVachDa", "Landmark",
    };

    // Vật thấp hơn mức này (m) mà đứng lên được -> gây "đi trên không" -> bỏ.
    private const float ShortObstacleHeight = 0.7f;

    // Đáy collider cao hơn mặt đất quá mức này (m) và không phải tường/vách -> collider lơ lửng -> bỏ.
    private const float FloatingClearance = 1.0f;

    [MenuItem("Kim Đồng/🩹 Sửa Collider (hết đi trên không)", priority = 7)]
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

        GameObject mapRoot = GameObject.Find(MapRootName);
        if (mapRoot == null)
        {
            Debug.LogError("[ColliderFix] Không thấy map root.");
            return;
        }

        int removed = 0, trunks = 0, shortRemoved = 0, floatRemoved = 0, kept = 0;

        var colliders = mapRoot.GetComponentsInChildren<Collider>(true);
        foreach (var col in colliders)
        {
            if (col == null || col is TerrainCollider)
            {
                continue;
            }

            Transform t = col.transform;

            // 1) Nhóm trang trí rõ ràng -> bỏ sạch.
            if (InRemoveGroup(t))
            {
                Object.DestroyImmediate(col);
                removed++;
                continue;
            }

            // 2) Cây -> capsule thân mảnh (chặn thân, không đứng trên tán).
            // Bụi rậm (BR): là chỗ NẤP -> phải đi xuyên qua được -> bỏ hết collider.
            if (IsBush(t))
            {
                Object.DestroyImmediate(col);
                removed++;
                continue;
            }

            if (IsTree(t))
            {
                MakeTrunkCapsule(t.gameObject);
                trunks++;
                continue;
            }

            // 3) Công trình / vách đá -> giữ nguyên (vật cản thật + chắn tầm nhìn AI).
            if (IsStructure(t))
            {
                kept++;
                continue;
            }

            // 4) Còn lại: dò collider thấp / lơ lửng gây "đi trên không".
            Bounds wb = ColliderWorldBounds(col);
            float height = wb.size.y;
            float groundY = SampleTerrainY(wb.center.x, wb.center.z);

            if (height < ShortObstacleHeight)
            {
                Object.DestroyImmediate(col);
                shortRemoved++;
                continue;
            }

            if (height < 3f && (wb.min.y - groundY) > FloatingClearance)
            {
                Object.DestroyImmediate(col);
                floatRemoved++;
                continue;
            }

            kept++;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log($"[ColliderFix] Trang trí {removed} | Cây->capsule {trunks} | Thấp {shortRemoved} | Lơ lửng {floatRemoved} | Giữ {kept}. DONE");
    }

    private static bool IsStructure(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            foreach (string g in StructureGroups)
            {
                if (cur.name == g)
                {
                    return true;
                }
            }

            cur = cur.parent;
        }

        return false;
    }

    private static Bounds ColliderWorldBounds(Collider col)
    {
        var renderers = col.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                b.Encapsulate(renderers[i].bounds);
            }

            return b;
        }

        return col.bounds;
    }

    private static float SampleTerrainY(float x, float z)
    {
        Terrain terrain = Terrain.activeTerrain;
        if (terrain != null)
        {
            return terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
        }

        return 0f;
    }

    private static bool InRemoveGroup(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            foreach (string g in RemoveColliderGroups)
            {
                if (cur.name == g)
                {
                    return true;
                }
            }

            cur = cur.parent;
        }

        return false;
    }

    private static bool IsBush(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            // "BR" = bụi rậm (cây bụi nấp). Không tính "BR..." khác nếu có (hiếm).
            if (cur.name == "BR" || cur.name.StartsWith("BR ", System.StringComparison.OrdinalIgnoreCase) ||
                cur.name.StartsWith("BR(", System.StringComparison.OrdinalIgnoreCase) ||
                cur.name.StartsWith("BR_", System.StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            cur = cur.parent;
        }

        return false;
    }

    private static bool IsTree(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            if (cur.name.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            cur = cur.parent;
        }

        return false;
    }

    // Thay mọi collider trên cây bằng 1 capsule mảnh quanh thân.
    private static void MakeTrunkCapsule(GameObject go)
    {
        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return;
        }

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            b.Encapsulate(renderers[i].bounds);
        }

        Vector3 s = go.transform.lossyScale;
        float sx = Mathf.Max(Mathf.Abs(s.x), 0.001f);
        float sy = Mathf.Max(Mathf.Abs(s.y), 0.001f);
        float sz = Mathf.Max(Mathf.Abs(s.z), 0.001f);

        float heightLocal = b.size.y / sy;
        float minXZWorld = Mathf.Min(b.size.x, b.size.z);
        // Thân mảnh: ~12% bề ngang tán, kẹp trong [0.15m .. 0.6m].
        float radiusWorld = Mathf.Clamp(minXZWorld * 0.12f, 0.15f, 0.6f);
        float radiusLocal = radiusWorld / Mathf.Max(sx, sz);

        var cap = go.AddComponent<CapsuleCollider>();
        cap.direction = 1; // trục Y
        cap.height = heightLocal;
        cap.radius = Mathf.Min(radiusLocal, heightLocal * 0.45f);
        Vector3 centerWorld = new Vector3(b.center.x, b.min.y + b.size.y * 0.5f, b.center.z);
        cap.center = go.transform.InverseTransformPoint(centerWorld);
    }
}

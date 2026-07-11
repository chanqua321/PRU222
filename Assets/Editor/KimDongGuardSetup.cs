using KimDong.Gameplay;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Dựng LÍNH GÁC bằng MODEL 3D thật (dùng lại model KimDong — model người duy nhất có),
/// tô đồng phục địch, có Animator (đứng/đi), collider, và KD_Guard tự cấu hình lộ trình.
/// Thay cho lính hình khối (capsule). Dựng edit-time vì GLB chỉ nạp được trong Editor.
/// Batch: -executeMethod KimDongGuardSetup.Setup
/// </summary>
public static class KimDongGuardSetup
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";

    // Lính Pháp từ D:\Model\Model Linh.zip
    private const string SoldierGlb =
        "Assets/Models/Characters/FromUser/Linh/Meshy_AI_French_Colonial_Soldi_biped_Animation_Walking_withSkin.glb";
    private const string SoldierGlbLegacy =
        "Assets/Animations/FrenchSoldier/Meshy_AI_French_Colonial_Soldi_biped_Animation_Walking_withSkin.glb";
    private const string ControllerPath = "Assets/Animations/FrenchSoldier/FrenchSoldier.controller";
    private const string AvatarPath = "Assets/Settings/FrenchSoldier_Avatar.asset";
    private const string RootName = "Guards_Real";
    private const float SoldierHeight = 1.85f;

    public static void Setup()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject old = GameObject.Find(RootName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        var soldier = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierGlb)
                      ?? AssetDatabase.LoadAssetAtPath<GameObject>(SoldierGlbLegacy);
        if (soldier == null)
        {
            Debug.LogWarning("[Guards] Khong thay model Linh Phap tu D:\\Model — bo qua, runtime dung capsule.");
            return;
        }

        var root = new GameObject(RootName);

        // Tất cả lính đều TUẦN TRA (di chuyển) rải khắp bản đồ để "sống động" + dí theo
        // khi phát hiện. Mỗi lính một lộ trình vòng riêng.

        // 1) Trạm gác cuối (dày đặc nhất): 1 lính đi vòng ngoài + 1 lính đi vòng trong cổng.
        EnsureRoute("PatrolRoute_Outpost", new[]
        {
            new Vector3(80f, 0f, -8f), new Vector3(92f, 0f, 8f), new Vector3(98f, 0f, -4f),
        });
        EnsureRoute("PatrolRoute_Gate", new[]
        {
            new Vector3(82f, 0f, 4f), new Vector3(88f, 0f, -6f), new Vector3(90f, 0f, 5f),
        });
        BuildGuard(root.transform, "Guard_Outpost", new Vector3(80f, 0f, -8f), "PatrolRoute_Outpost");
        BuildGuard(root.transform, "Guard_Gate", new Vector3(82f, 0f, 4f), "PatrolRoute_Gate");

        // 2) Lính tuần khu suối/tre (giữa-cuối) — chặn nút thắt qua suối.
        EnsureRoute("PatrolRoute_Stream", new[]
        {
            new Vector3(60f, 0f, 10f), new Vector3(66f, 0f, -8f), new Vector3(70f, 0f, 6f),
        });
        BuildGuard(root.transform, "Guard_Stream", new Vector3(60f, 0f, 10f), "PatrolRoute_Stream");

        // 3) Lính tuần đồng cỏ (giữa) — đi vòng phía Bắc đồng cỏ, né đúng chỗ trâu/tutorial.
        EnsureRoute("PatrolRoute_Pasture", new[]
        {
            new Vector3(38f, 0f, 12f), new Vector3(50f, 0f, 10f), new Vector3(46f, 0f, 14f),
        });
        BuildGuard(root.transform, "Guard_Pasture", new Vector3(38f, 0f, 12f), "PatrolRoute_Pasture");

        // 4) Lính GÁC đứng TRÊN tháp canh, ngó qua lại canh chừng (Idle -> quét trái–phải).
        BuildSentryOnPost(root.transform);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("<color=#7CFC00>[Guards] Da dung linh gac bang model 3D that. DONE</color>");
    }

    // Lính gác đứng trên đỉnh tháp canh, quét trái–phải ngó người chơi.
    private static void BuildSentryOnPost(Transform parent)
    {
        GameObject thap = GameObject.Find("ThapCanh");
        if (thap == null)
        {
            return;
        }

        if (!TryBounds(thap.transform, out Bounds b))
        {
            return;
        }

        Vector3 center = b.center;

        // Raycast từ trên cao xuống tâm tháp để tìm mặt sàn đứng (MeshCollider đã gán).
        float deckY = b.min.y + b.size.y * 0.5f; // dự phòng nếu raycast trượt
        Vector3 from = new Vector3(center.x, b.max.y + 5f, center.z);
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, b.size.y + 10f,
                ~0, QueryTriggerInteraction.Ignore))
        {
            deckY = hit.point.y;
        }

        var guard = BuildGuard(parent, "Guard_Sentry", new Vector3(center.x, 0f, center.z), "");
        if (guard == null)
        {
            return;
        }

        // Nâng lên đứng trên sàn tháp.
        Vector3 p = guard.transform.position;
        p.y = deckY;
        guard.transform.position = p;

        // Quay mặt về hướng người chơi tiến tới (từ phía -X) để canh chừng.
        guard.transform.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
    }

    private static GameObject BuildGuard(Transform parent, string name, Vector3 pos, string patrolRoute)
    {
        pos.y = GroundY(pos.x, pos.z);

        var guard = new GameObject(name);
        guard.transform.SetParent(parent, true);
        guard.transform.position = pos;

        // Model lính Pháp thật (giữ texture gốc) + Animator điều khiển bằng "Speed".
        KimDongCharacterBuilder.Build(
            guard.transform, "Model_LinhPhap", SoldierGlb, ControllerPath, AvatarPath, SoldierHeight);

        // Collider người (chắn đường + chắn tầm nhìn).
        var cap = guard.AddComponent<CapsuleCollider>();
        cap.direction = 1;
        cap.height = 1.7f;
        cap.radius = 0.34f;
        cap.center = new Vector3(0f, 0.9f, 0f);

        var ai = guard.AddComponent<KD_Guard>();
        var so = new SerializedObject(ai);
        var prop = so.FindProperty("patrolRouteName");
        if (prop != null)
        {
            prop.stringValue = patrolRoute;
        }

        // Model có texture thật -> KHÔNG tô màu thân theo trạng thái.
        var tint = so.FindProperty("tintBody");
        if (tint != null)
        {
            tint.boolValue = false;
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        return guard;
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

    private static void EnsureRoute(string routeName, Vector3[] points)
    {
        GameObject route = GameObject.Find(routeName);
        if (route == null)
        {
            route = new GameObject(routeName);
        }

        // Clear existing points (idempotent across builds).
        var toDestroy = new System.Collections.Generic.List<GameObject>();
        foreach (Transform child in route.transform)
        {
            toDestroy.Add(child.gameObject);
        }

        foreach (var go in toDestroy)
        {
            Object.DestroyImmediate(go);
        }

        for (int i = 0; i < points.Length; i++)
        {
            var wp = new GameObject($"WP_{i + 1}");
            wp.transform.SetParent(route.transform, false);
            Vector3 p = points[i];
            p.y = GroundY(p.x, p.z);
            wp.transform.position = p;
        }
    }

    private static Vector3 FindPos(string name, Vector3 fallback)
    {
        GameObject go = GameObject.Find(name);
        return go != null ? go.transform.position : fallback;
    }

    private static float GroundY(float x, float z)
    {
        Terrain t = Terrain.activeTerrain;
        return t != null ? t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y : 0f;
    }
}

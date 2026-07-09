using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Thiết kế lại BƯỚC CUỐI — luồn/cúi ra bìa rừng (EXTRACTION_BiaRung) cho chi tiết & hợp lý:
///  1) Mở một "cửa rừng": xoá vài cây chắn ngay lối ra để đọc rõ đây là đường thoát vào rừng.
///  2) Bày vật che để CÚI NẤP luồn qua tầm mắt lính: khúc gỗ đổ + tảng đá (đặc, chắn line-of-sight,
///     cao ~1.1m nên đứng thì bị thấy, cúi thì khuất) xen kẽ bụi rậm (cho trạng thái "ẩn").
///  3) Đặt ĐỒNG ĐỘI đón ở bìa rừng (cán bộ cách mạng) đứng chờ, mặt hướng về người chơi.
///  4) Đốm lửa trại ấm nhỏ làm mốc an toàn (thay cột beacon chói cũ).
///  5) Dọn beacon/cột sáng cũ tại điểm rút.
/// Vùng chạm hoàn thành do KD_GameplayBootstrap.SetupExtraction() gắn lúc runtime.
/// Batch: -executeMethod KimDongExtractionSetup.Setup
/// </summary>
public static class KimDongExtractionSetup
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "Extraction_BiaRung_Detail";

    private const string OfficerGlb =
        "Assets/Animations/RevolutionaryOfficer/Meshy_AI_Vietnamese_Revolution_biped_Animation_Walking_withSkin.glb";
    private const string ControllerPath = "Assets/Animations/RevolutionaryOfficer/Officer.controller";
    private const string AvatarPath = "Assets/Settings/Officer_Avatar.asset";
    private const float ContactHeight = 1.75f;

    private const float CoverHeight = 1.1f; // đủ thấp để cúi qua, đủ cao để chắn tầm nhìn khi đứng.

    [MenuItem("Kim Đồng/🏁 Thiết kế lại điểm rút (bìa rừng)", priority = 13)]
    public static void SetupFromMenu()
    {
        Setup();
        EditorSceneManager.SaveOpenScenes();
    }

    public static void Setup()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject marker = GameObject.Find("EXTRACTION_BiaRung");
        if (marker == null)
        {
            Debug.LogWarning("[Extraction] Khong thay mocEXTRACTION_BiaRung.");
            return;
        }

        Vector3 m = marker.transform.position;
        m.y = GroundY(m.x, m.z);
        marker.transform.position = m;

        // Hướng thoát: đi từ trạm gác (-X) ra bìa rừng (+X). Cửa rừng nằm sâu hơn marker.
        Vector3 exit = new Vector3(m.x + 4f, 0f, m.z);

        RemoveOldBeacons(m);

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        var group = new GameObject(GroupName);
        group.transform.position = m;

        ClearApproachCorridor(m);
        CarveForestGate(exit, 6.5f);
        BuildCrouchCover(group.transform, m);
        BuildHideBushes(group.transform, m);
        BuildContact(group.transform, exit, m);
        BuildSafeCamp(group.transform, exit);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("<color=#7CFC00>[Extraction] Da thiet ke lai buoc cuoi ra bia rung. DONE</color>");
    }

    // Xoá cột sáng/beacon cũ ở điểm rút (người chơi không thích cột chói).
    private static void RemoveOldBeacons(Vector3 near)
    {
        string[] names = { "EXTRACTION_Zone", "Beacon", "Beacon_Extraction" };
        foreach (string n in names)
        {
            GameObject g = GameObject.Find(n);
            if (g != null)
            {
                Object.DestroyImmediate(g);
            }
        }

        // Bất kỳ object tên chứa "Beacon" trong vòng 12m quanh điểm rút.
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        foreach (var t in all)
        {
            if (t == null || !t.name.Contains("Beacon"))
            {
                continue;
            }

            if ((t.position - near).sqrMagnitude <= 12f * 12f)
            {
                Object.DestroyImmediate(t.gameObject);
            }
        }
    }

    // Mở HÀNH LANG ĐI BỘ xuyên qua cụm đá viền chặn lối tới điểm rút.
    // Chỉ dọn đá NẰM TRONG dải hẹp giữa đường (giữ đá hai bên làm khung cảnh + che biên).
    private static void ClearApproachCorridor(Vector3 m)
    {
        float xMin = m.x - 16f; // từ phía trạm gác
        float xMax = m.x + 8f;  // qua cửa rừng
        float zMin = m.z - 4f;
        float zMax = m.z + 4f;

        var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
        var seen = new HashSet<GameObject>();
        var kill = new List<GameObject>();
        foreach (var mf in filters)
        {
            Transform rock = RockRoot(mf.transform);
            if (rock == null || seen.Contains(rock.gameObject))
            {
                continue;
            }

            seen.Add(rock.gameObject);
            if (!WorldBounds(rock.gameObject, out Bounds b))
            {
                continue;
            }

            // Đá có bao (bounds) giao với dải hành lang trên mặt phẳng XZ -> chặn đường -> dọn.
            bool overlap = b.max.x >= xMin && b.min.x <= xMax && b.max.z >= zMin && b.min.z <= zMax;
            if (overlap)
            {
                kill.Add(rock.gameObject);
            }
        }

        foreach (var g in kill)
        {
            if (g != null)
            {
                Object.DestroyImmediate(g);
            }
        }
    }

    private static Transform RockRoot(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            if (cur.name == "Da" || cur.name.StartsWith("Da "))
            {
                return cur;
            }

            cur = cur.parent;
        }

        return null;
    }

    // Mở khoảng trống trong hàng cây bìa rừng để đọc rõ "cửa thoát vào rừng".
    private static void CarveForestGate(Vector3 center, float radius)
    {
        float r2 = radius * radius;
        var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
        var kill = new List<GameObject>();
        foreach (var mf in filters)
        {
            Transform tree = TreeRoot(mf.transform);
            if (tree == null)
            {
                continue;
            }

            Vector3 p = tree.position;
            // Chỉ mở phía lối ra (x >= center) để không thủng cả rừng nền.
            if (p.x < center.x - 1.5f)
            {
                continue;
            }

            if ((new Vector2(p.x, p.z) - new Vector2(center.x, center.z)).sqrMagnitude <= r2)
            {
                kill.Add(tree.gameObject);
            }
        }

        foreach (var g in kill)
        {
            if (g != null)
            {
                Object.DestroyImmediate(g);
            }
        }
    }

    // Vật che ĐẶC để cúi nấp luồn qua tầm mắt lính (khúc gỗ + đá), có collider chắn LOS.
    private static void BuildCrouchCover(Transform parent, Vector3 m)
    {
        GameObject log = FindTemplate(t => t.name == "FallenLog");
        GameObject rock = FindTemplate(t => IsRock(t));

        // Đặt lệch trục đường (z) để chắn tầm nhìn từ trạm gác nhưng vẫn chừa lối cúi qua.
        if (log != null)
        {
            PlaceSolid(log, parent, m.x - 5f, m.z + 1.6f, 88f, CoverHeight, "Cover_Log_A");
            PlaceSolid(log, parent, m.x - 1.5f, m.z - 2.0f, 96f, CoverHeight, "Cover_Log_B");
        }

        if (rock != null)
        {
            PlaceSolid(rock, parent, m.x - 3.2f, m.z - 1.4f, 0f, CoverHeight * 1.05f, "Cover_Rock_A");
            PlaceSolid(rock, parent, m.x + 0.5f, m.z + 2.2f, 0f, CoverHeight, "Cover_Rock_B");
        }
    }

    // Bụi rậm cho trạng thái "ẩn" khi băng qua (không collider chắn đường).
    private static void BuildHideBushes(Transform parent, Vector3 m)
    {
        GameObject bush = FindTemplate(t => BushRoot(t) != null);
        if (bush == null)
        {
            return;
        }

        Vector2[] spots =
        {
            new Vector2(-4f, -1.0f), new Vector2(-2.2f, 2.0f),
            new Vector2(0.2f, -2.6f), new Vector2(1.8f, 1.0f),
        };

        foreach (Vector2 s in spots)
        {
            var b = (GameObject)Object.Instantiate(bush, parent);
            b.name = "Cover_Bush";
            foreach (var c in b.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c);
            }

            NormalizeToGround(b, m.x + s.x, m.z + s.y, 1.3f, randomYaw: true);
        }
    }

    // Đồng đội đón ở bìa rừng — đứng chờ, mặt hướng về người chơi (đi tới từ -X).
    private static void BuildContact(Transform parent, Vector3 exit, Vector3 approach)
    {
        var officer = AssetDatabase.LoadAssetAtPath<GameObject>(OfficerGlb);
        if (officer == null)
        {
            Debug.LogWarning("[Extraction] Khong thay model Officer — bo qua dong doi don.");
            return;
        }

        var root = new GameObject("LienLac_BiaRung");
        root.transform.SetParent(parent, true);
        Vector3 pos = new Vector3(exit.x + 1.0f, 0f, exit.z - 0.5f);
        pos.y = GroundY(pos.x, pos.z);
        root.transform.position = pos;

        Vector3 look = new Vector3(approach.x, pos.y, approach.z) - pos;
        if (look.sqrMagnitude > 0.01f)
        {
            root.transform.rotation = Quaternion.LookRotation(look);
        }

        KimDongCharacterBuilder.Build(
            root.transform, "Model_LienLac", OfficerGlb, ControllerPath, AvatarPath, ContactHeight);

        var cap = root.AddComponent<CapsuleCollider>();
        cap.direction = 1;
        cap.height = 1.8f;
        cap.radius = 0.35f;
        cap.center = new Vector3(0f, 0.9f, 0f);
    }

    // Lửa trại ấm nhỏ làm mốc an toàn (thay cột beacon chói).
    private static void BuildSafeCamp(Transform parent, Vector3 exit)
    {
        var camp = new GameObject("SafeCamp");
        camp.transform.SetParent(parent, true);
        Vector3 pos = new Vector3(exit.x + 0.2f, 0f, exit.z + 2.0f);
        pos.y = GroundY(pos.x, pos.z);
        camp.transform.position = pos;

        // Vòng đá quanh lửa.
        GameObject rock = FindTemplate(t => IsRock(t));
        if (rock != null)
        {
            for (int i = 0; i < 5; i++)
            {
                float a = i / 5f * Mathf.PI * 2f;
                float rx = pos.x + Mathf.Cos(a) * 0.7f;
                float rz = pos.z + Mathf.Sin(a) * 0.7f;
                var r = (GameObject)Object.Instantiate(rock, camp.transform);
                r.name = "CampStone";
                foreach (var c in r.GetComponentsInChildren<Collider>(true))
                {
                    Object.DestroyImmediate(c);
                }

                NormalizeToGround(r, rx, rz, 0.35f, randomYaw: true);
            }
        }

        // Đốm lửa (quả cầu phát sáng nhỏ) + đèn điểm ấm.
        var fire = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        fire.name = "CampFire";
        fire.transform.SetParent(camp.transform, true);
        fire.transform.position = pos + Vector3.up * 0.25f;
        fire.transform.localScale = Vector3.one * 0.4f;
        Object.DestroyImmediate(fire.GetComponent<Collider>());

        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.name = "CampFire_Emit";
        mat.SetColor("_BaseColor", new Color(1f, 0.55f, 0.15f));
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", new Color(1f, 0.5f, 0.12f) * 3f);
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        fire.GetComponent<MeshRenderer>().sharedMaterial = mat;

        var lightGo = new GameObject("CampLight");
        lightGo.transform.SetParent(camp.transform, true);
        lightGo.transform.position = pos + Vector3.up * 0.6f;
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.62f, 0.28f);
        l.intensity = 4.5f;
        l.range = 9f;
        l.shadows = LightShadows.None;
    }

    // ---------- helpers ----------

    private static void PlaceSolid(
        GameObject template, Transform parent, float x, float z, float yaw, float height, string name)
    {
        var go = (GameObject)Object.Instantiate(template, parent);
        go.name = name;

        // Xoá collider cũ, gắn MeshCollider đặc (chắn tầm nhìn của lính).
        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        var mf = go.GetComponentInChildren<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
        {
            var mc = mf.gameObject.GetComponent<MeshCollider>();
            if (mc == null)
            {
                mc = mf.gameObject.AddComponent<MeshCollider>();
            }

            mc.sharedMesh = mf.sharedMesh;
        }

        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        NormalizeToGround(go, x, z, height, randomYaw: false);
    }

    private static void NormalizeToGround(GameObject go, float x, float z, float height, bool randomYaw)
    {
        if (randomYaw)
        {
            go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        }

        go.transform.localScale = Vector3.one;
        if (WorldBounds(go, out Bounds b) && b.size.y > 0.05f)
        {
            go.transform.localScale *= (height * Random.Range(0.9f, 1.1f)) / b.size.y;
        }

        float gY = GroundY(x, z);
        go.transform.position = new Vector3(x, gY, z);
        if (WorldBounds(go, out Bounds nb))
        {
            go.transform.position += Vector3.up * (gY - nb.min.y);
        }
    }

    private static GameObject FindTemplate(System.Func<Transform, bool> match)
    {
        GameObject group = GameObject.Find(GroupName);
        Transform groupT = group != null ? group.transform : null;

        var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
        foreach (var mf in filters)
        {
            // Đừng clone lại chính đồ vừa đặt trong group.
            if (groupT != null && mf.transform.IsChildOf(groupT))
            {
                continue;
            }

            if (match(mf.transform))
            {
                return TemplateRoot(mf.transform).gameObject;
            }
        }

        return null;
    }

    private static Transform TemplateRoot(Transform t)
    {
        Transform bush = BushRoot(t);
        if (bush != null)
        {
            return bush;
        }

        // Với đá/gỗ: leo lên tới con trực tiếp của scene-root-ish (giữ nguyên cụm mesh).
        return t;
    }

    private static bool IsRock(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            if (cur.name == "Da" || cur.name.StartsWith("Da "))
            {
                return true;
            }

            cur = cur.parent;
        }

        return false;
    }

    private static Transform TreeRoot(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            string n = cur.name;
            if (n.StartsWith("Cay") || n.Contains("Tree") || n.Contains("Silhouette"))
            {
                return cur;
            }

            cur = cur.parent;
        }

        return null;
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

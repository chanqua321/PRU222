using KimDong.Gameplay;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Dựng NPC "cán bộ giao liên" bằng MODEL 3D thật (dùng lại model KimDong — model người
/// duy nhất có trong dự án) thay cho hình khối. Chỉnh cao hơn cho ra dáng người lớn,
/// có Animator (đứng/đi), cầm thư mật, gắn KD_LetterCourier. Dựng ở edit-time vì GLB
/// chỉ nạp được trong Editor. Idempotent.
/// Batch: -executeMethod KimDongCourierSetup.Setup
/// </summary>
public static class KimDongCourierSetup
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string LetterPath = "Assets/Models/Props/Thu.glb";

    // Cán bộ từ D:\Model\Model CanBO.zip
    private const string OfficerGlb =
        "Assets/Models/Characters/FromUser/CanBo/Meshy_AI_Vietnamese_Revolution_biped_Animation_Walking_withSkin.glb";
    private const string OfficerGlbLegacy =
        "Assets/Animations/RevolutionaryOfficer/Meshy_AI_Vietnamese_Revolution_biped_Animation_Walking_withSkin.glb";
    private const string ControllerPath = "Assets/Animations/RevolutionaryOfficer/Officer.controller";
    private const string AvatarPath = "Assets/Settings/Officer_Avatar.asset";
    private const string CourierName = "CanBo_GiaoLien";
    private const float AdultHeight = 1.78f;

    public static void Setup()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject old = GameObject.Find(CourierName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        var officer = AssetDatabase.LoadAssetAtPath<GameObject>(OfficerGlb)
                      ?? AssetDatabase.LoadAssetAtPath<GameObject>(OfficerGlbLegacy);
        if (officer == null)
        {
            Debug.LogWarning("[Courier] Khong thay model Officer tu D:\\Model — bo qua, runtime se dung capsule.");
            return;
        }

        // Spawn xa hơn một chút; điểm đứng chờ gần spawn (đi tới rồi đứng im).
        Vector3 spawn = FindPos("SPAWN_KimDong", new Vector3(6f, 0f, 1f));
        Vector3 wait = new Vector3(spawn.x + 2.2f, 0f, spawn.z + 1.5f);
        wait.y = GroundY(wait.x, wait.z);

        Vector3 start = new Vector3(spawn.x + 9f, 0f, spawn.z + 5f);
        start.y = GroundY(start.x, start.z);

        var root = new GameObject(CourierName);
        root.transform.position = start;
        Vector3 look = wait - start;
        look.y = 0f;
        if (look.sqrMagnitude > 0.01f)
        {
            root.transform.rotation = Quaternion.LookRotation(look);
        }

        GameObject model = BuildModel(root.transform);
        BuildCollider(root);
        Transform hand = FindHand(model != null ? model : root);
        GameObject letter = BuildLetter(root.transform, hand);

        var courier = root.AddComponent<KD_LetterCourier>();
        courier.Configure(letter);
        courier.SetWaitPoint(wait);
        root.AddComponent<KD_AlignModelFeet>();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("<color=#7CFC00>[Courier] Da dung can bo — di toi diem hen, dung cho E. DONE</color>");
    }

    private static GameObject BuildModel(Transform parent)
    {
        // Model cán bộ cách mạng thật (giữ texture gốc) + Animator điều khiển bằng "Speed".
        Animator anim = KimDongCharacterBuilder.Build(
            parent, "Model_CanBo", OfficerGlb, ControllerPath, AvatarPath, AdultHeight);
        return anim != null ? anim.gameObject : (parent.childCount > 0 ? parent.GetChild(0).gameObject : null);
    }

    // Tìm xương bàn tay (ưu tiên tay phải) trong rig để đặt thư vào tay.
    private static Transform FindHand(GameObject model)
    {
        if (model == null)
        {
            return null;
        }

        Transform rightHand = null;
        Transform anyHand = null;
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLowerInvariant();
            if (!n.Contains("hand"))
            {
                continue;
            }

            bool isRight = n.Contains("right") || n.Contains("_r") || n.Contains(".r") ||
                           n.Contains(" r") || n.EndsWith("r");
            if (isRight && rightHand == null)
            {
                rightHand = t;
            }

            if (anyHand == null)
            {
                anyHand = t;
            }
        }

        return rightHand != null ? rightHand : anyHand;
    }

    private static void BuildCollider(GameObject root)
    {
        // Trigger only — để KD_Interactor quét được, KHÔNG chặn CharacterController
        // (trước đây capsule đặc khiến người chơi kẹt đến khi bấm E cán bộ mới đi).
        var cap = root.AddComponent<CapsuleCollider>();
        cap.direction = 1;
        cap.height = 1.8f;
        cap.radius = 0.45f;
        cap.center = new Vector3(0f, 0.9f, 0f);
        cap.isTrigger = true;
    }

    private static GameObject BuildLetter(Transform parent, Transform hand)
    {
        var letterAsset = AssetDatabase.LoadAssetAtPath<GameObject>(LetterPath);
        if (letterAsset == null)
        {
            return null;
        }

        var letter = (GameObject)PrefabUtility.InstantiatePrefab(letterAsset, parent);
        letter.name = "ThuMat";

        foreach (var col in letter.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(col);
        }

        // Thu nhỏ về cỡ phong thư cầm tay (~0.14m).
        Bounds b = Bounds(letter);
        float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (maxDim > 0.0001f)
        {
            letter.transform.localScale *= 0.14f / maxDim;
        }

        if (hand != null)
        {
            // Đặt vào lòng bàn tay + bám theo xương tay (đi theo animation cầm thư).
            letter.transform.SetParent(hand, false);
            letter.transform.localPosition = Vector3.zero;
            letter.transform.localRotation = Quaternion.identity;

            // Nhích ra khỏi cổ tay một chút theo hướng người (đúng ra lòng bàn tay).
            Vector3 worldOffset = parent.forward * 0.06f + parent.up * 0.02f;
            letter.transform.position += worldOffset;
            letter.transform.rotation = parent.rotation * Quaternion.Euler(0f, 0f, 90f);
        }
        else
        {
            // Không tìm thấy xương tay -> đặt tạm ngang hông bên phải (không che mặt).
            letter.transform.position =
                parent.position + parent.forward * 0.2f + parent.right * 0.25f + Vector3.up * 0.95f;
            letter.transform.rotation = parent.rotation * Quaternion.Euler(0f, 0f, 90f);
        }

        return letter;
    }

    private static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.one * 0.3f);
        for (int i = 1; i < rs.Length; i++)
        {
            b.Encapsulate(rs[i].bounds);
        }

        return b;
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

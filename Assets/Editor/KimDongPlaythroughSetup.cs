using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Dựng "chơi thử" lên scene Level1_Realistic ĐANG CÓ (không gen lại map):
///  - Player_KimDong (capsule placeholder) + CharacterController + điều khiển WASD
///  - Camera third-person bám nhân vật
///  - Beacon waypoint tại các mốc tutorial + điểm rút (EXTRACTION) có trigger thắng màn
/// Menu: Kim Đồng / ▶▶ Dựng Chơi Thử (Player + Camera)
/// Batch: -executeMethod KimDongPlaythroughSetup.Setup
/// </summary>
public static class KimDongPlaythroughSetup
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string PlayerName = "Player_KimDong";
    private const string RigRootName = "=== PLAYTHROUGH RIG ===";
    private const string CharFolder = "Assets/Models/Characters/KimDong";
    private const string ControllerPath = "Assets/Settings/KimDong_Locomotion.controller";
    private const string AvatarPath = "Assets/Settings/KimDong_Avatar.asset";
    private const float ModelRawHeight = 2.02f;
    private const float TargetHeight = 1.7f;

    [MenuItem("Kim Đồng/▶▶ Dựng Chơi Thử (Player + Camera)", priority = 2)]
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

        // Xóa rig cũ (idempotent — chạy lại không nhân đôi).
        GameObject oldRig = GameObject.Find(RigRootName);
        if (oldRig != null)
        {
            Object.DestroyImmediate(oldRig);
        }

        var rig = new GameObject(RigRootName);

        Vector3 spawn = FindMarker("SPAWN_KimDong", new Vector3(6f, 0f, 1f));
        Vector3 extraction = FindMarker("EXTRACTION_BiaRung", new Vector3(104f, 0f, 0f));

        GameObject player = BuildPlayer(rig.transform, spawn);
        SetupCamera(player.transform);
        BuildExtraction(rig.transform, extraction);
        BuildWaypoints(rig.transform);
        BuildStreamer(rig.transform);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("<color=#7CFC00>[Playthrough] DONE — da dung Player + Camera + Extraction. Nhan Play de di thu.</color>");
    }

    private static Vector3 FindMarker(string name, Vector3 fallback)
    {
        GameObject go = GameObject.Find(name);
        Vector3 p = go != null ? go.transform.position : fallback;
        p.y = SampleGroundY(p.x, p.z);
        return p;
    }

    private static float SampleGroundY(float x, float z)
    {
        Terrain t = Terrain.activeTerrain;
        if (t != null)
        {
            return t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y;
        }

        return 0f;
    }

    private static GameObject BuildPlayer(Transform parent, Vector3 spawn)
    {
        var player = new GameObject(PlayerName);
        player.transform.SetParent(parent, true);
        player.transform.position = spawn + Vector3.up * 0.1f;
        player.tag = "Player";

        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.7f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0f, 0.85f, 0f); // = height/2 -> đáy capsule = chân (y=0)
        cc.slopeLimit = 55f;
        cc.stepOffset = 0.4f;

        player.AddComponent<KD_PlayerController>();

        if (!BuildKimDongVisual(player.transform))
        {
            BuildCapsuleFallback(player.transform);
        }

        return player;
    }

    // Thay capsule bằng model Kim Đồng thật (skinned) + Animator (Idle/Walk/Run/Crouch).
    private static bool BuildKimDongVisual(Transform player)
    {
        var idle = AssetDatabase.LoadAssetAtPath<GameObject>($"{CharFolder}/KimDong_Idle.glb");
        if (idle == null)
        {
            Debug.LogWarning("[Playthrough] Không thấy KimDong_Idle.glb — dùng capsule tạm.");
            return false;
        }

        var model = (GameObject)PrefabUtility.InstantiatePrefab(idle);
        model.name = "Model_KimDong";
        model.transform.SetParent(player, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one * (TargetHeight / ModelRawHeight);

        // Canh chân model đúng gốc player để không lơ lửng / lún (world-space).
        var smr = model.GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr != null)
        {
            float worldFoot = smr.bounds.min.y;
            Vector3 wp = model.transform.position;
            wp.y += player.position.y - worldFoot;
            model.transform.position = wp;
        }

        // Clip là Generic (không avatar) -> tự dựng Generic Avatar từ bone gốc "Armature".
        Avatar av = AvatarBuilder.BuildGenericAvatar(model, "Armature");
        av.name = "KimDong_Avatar";
        if (AssetDatabase.LoadAssetAtPath<Avatar>(AvatarPath) != null)
        {
            AssetDatabase.DeleteAsset(AvatarPath);
        }

        AssetDatabase.CreateAsset(av, AvatarPath);

        Animator animator = model.GetComponent<Animator>() ?? model.GetComponentInChildren<Animator>();
        if (animator == null)
        {
            animator = model.AddComponent<Animator>();
        }

        animator.avatar = av;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.runtimeAnimatorController = BuildLocomotionController();
        return true;
    }

    private static AnimationClip LoadClip(string file)
    {
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath($"{CharFolder}/{file}.glb"))
        {
            if (o is AnimationClip c)
            {
                return c;
            }
        }

        return null;
    }

    private static RuntimeAnimatorController BuildLocomotionController()
    {
        AnimationClip idle = LoadClip("KimDong_Idle");
        AnimationClip walk = LoadClip("KimDong_Walk");
        AnimationClip run = LoadClip("KimDong_Run");
        AnimationClip crouch = LoadClip("KimDong_CrouchWalk");

        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
        {
            AssetDatabase.DeleteAsset(ControllerPath);
        }

        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("Crouch", AnimatorControllerParameterType.Bool);

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

        BlendTree tree;
        AnimatorState loco = ctrl.CreateBlendTreeInController("Locomotion", out tree);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        if (idle != null)
        {
            tree.AddChild(idle, 0f);
        }

        if (walk != null)
        {
            tree.AddChild(walk, 0.5f);
        }

        if (run != null)
        {
            tree.AddChild(run, 1f);
        }

        AnimatorState crouchState = sm.AddState("CrouchWalk");
        crouchState.motion = crouch;
        sm.defaultState = loco;

        AnimatorStateTransition toCrouch = loco.AddTransition(crouchState);
        toCrouch.AddCondition(AnimatorConditionMode.If, 0f, "Crouch");
        toCrouch.hasExitTime = false;
        toCrouch.duration = 0.12f;

        AnimatorStateTransition toLoco = crouchState.AddTransition(loco);
        toLoco.AddCondition(AnimatorConditionMode.IfNot, 0f, "Crouch");
        toLoco.hasExitTime = false;
        toLoco.duration = 0.12f;

        AssetDatabase.SaveAssets();
        return ctrl;
    }

    private static void BuildCapsuleFallback(Transform player)
    {
        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body_Placeholder";
        body.transform.SetParent(player, false);
        body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
        body.transform.localScale = new Vector3(0.7f, 0.85f, 0.7f);
        Object.DestroyImmediate(body.GetComponent<Collider>());
        SetColor(body, new Color(0.24f, 0.36f, 0.62f), 0.15f);
    }

    private static void SetupCamera(Transform target)
    {
        GameObject camGo = GameObject.Find("OpenWorldCamera");
        if (camGo == null)
        {
            Camera main = Camera.main;
            camGo = main != null ? main.gameObject : new GameObject("OpenWorldCamera");
            if (camGo.GetComponent<Camera>() == null)
            {
                camGo.AddComponent<Camera>();
            }
        }

        var follow = camGo.GetComponent<KD_CameraFollow>();
        if (follow == null)
        {
            follow = camGo.AddComponent<KD_CameraFollow>();
        }

        follow.SetTarget(target);
    }

    private static void BuildExtraction(Transform parent, Vector3 pos)
    {
        var beacon = new GameObject("EXTRACTION_Zone");
        beacon.transform.SetParent(parent, true);
        beacon.transform.position = pos;

        var trigger = beacon.AddComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = 3f;
        trigger.center = new Vector3(0f, 1.5f, 0f);
        beacon.AddComponent<KD_ExtractionTrigger>();

        BuildBeaconVisual(beacon.transform, new Color(0.35f, 1f, 0.45f), height: 6f, radius: 0.5f);
    }

    private static void BuildStreamer(Transform parent)
    {
        var go = new GameObject("ChunkStreamer");
        go.transform.SetParent(parent, true);
        go.AddComponent<KD_ChunkStreamer>();
    }

    private static void BuildWaypoints(Transform parent)
    {
        string[] tut =
        {
            "QUEST_NhatThuMat", "TUT_NupBui", "TUT_NguyTrangTrau",
            "TUT_LoiSuoiXoaMui", "DANGER_TramGac",
        };

        var wpRoot = new GameObject("Waypoints").transform;
        wpRoot.SetParent(parent, true);

        foreach (string name in tut)
        {
            GameObject m = GameObject.Find(name);
            if (m == null)
            {
                continue;
            }

            Vector3 p = m.transform.position;
            p.y = SampleGroundY(p.x, p.z);

            var wp = new GameObject($"WP_{name}");
            wp.transform.SetParent(wpRoot, true);
            wp.transform.position = p;

            bool danger = name.StartsWith("DANGER");
            Color c = danger ? new Color(1f, 0.35f, 0.28f) : new Color(1f, 0.85f, 0.3f);
            BuildBeaconVisual(wp.transform, c, height: 3.5f, radius: 0.28f);
        }
    }

    private static void BuildBeaconVisual(Transform parent, Color color, float height, float radius)
    {
        var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pillar.name = "Beacon";
        pillar.transform.SetParent(parent, false);
        pillar.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
        pillar.transform.localScale = new Vector3(radius, height * 0.5f, radius);
        Object.DestroyImmediate(pillar.GetComponent<Collider>());
        SetColorEmissive(pillar, color);
    }

    private static void SetColor(GameObject go, Color c, float smoothness)
    {
        var r = go.GetComponent<MeshRenderer>();
        if (r == null)
        {
            return;
        }

        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(sh);
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness"))
        {
            m.SetFloat("_Smoothness", smoothness);
        }

        r.sharedMaterial = m;
    }

    private static void SetColorEmissive(GameObject go, Color c)
    {
        var r = go.GetComponent<MeshRenderer>();
        if (r == null)
        {
            return;
        }

        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(sh);
        m.SetColor("_BaseColor", c);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetColor("_EmissionColor", c * 2.2f);
        r.sharedMaterial = m;
    }
}

using System.IO;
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
/// Trigger: Temp/fix_player_courier.trigger
/// </summary>
public static class KimDongPlaythroughSetup
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string PlayerName = "Player_KimDong";
    private const string RigRootName = "=== PLAYTHROUGH RIG ===";
    private const string CharFolder = "Assets/Models/Characters/FromUser/KimDong";
    private const string CharFolderLegacy = "Assets/Models/Characters/KimDong";
    private const string ControllerPath = "Assets/Settings/KimDong_Locomotion.controller";
    private const string AvatarPath = "Assets/Settings/KimDong_Avatar.asset";
    // Kim Đồng là thiếu niên — thấp hơn cán bộ (~1.78m).
    private const float TargetHeight = 1.42f;

    private static readonly string FixTriggerPath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "fix_player_courier.trigger");

    private static bool _watching;

    [InitializeOnLoadMethod]
    private static void WatchFixTrigger()
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        EditorApplication.update += PollFixTrigger;
    }

    private static void PollFixTrigger()
    {
        if (!File.Exists(FixTriggerPath))
        {
            return;
        }

        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            EditorApplication.isPlaying = false;
            return;
        }

        try
        {
            File.Delete(FixTriggerPath);
        }
        catch
        {
            return;
        }

        EditorApplication.delayCall += FixPlayerAndCourier;
    }

    /// <summary>
    /// Sửa idle/chân player + dựng lại cán bộ đưa thư + gỡ lá thư map to.
    /// Batch: -executeMethod KimDongPlaythroughSetup.FixPlayerAndCourier
    /// </summary>
    public static void FixPlayerAndCourier()
    {
        KimDongMapComplete.Run();
        Setup();
        KimDongCourierSetup.Setup();
        Debug.Log("<color=#7CFC00>[Playthrough] FixPlayerAndCourier DONE — idle đứng + cán bộ đưa thư.</color>");
    }

    // Pack từ D:\Model\Model KIMDONG.zip
    // Mesh gốc lấy từ Walking (đứng bình thường). KHÔNG dùng Bar_Hang_Idle — pose treo xà
    // khiến nhân vật giơ tay + chân lơ lửng khi đứng im.
    private const string ModelGlb = "Meshy_AI_Nung_Ethnic_Attire_biped_Animation_Walking_withSkin.glb";
    private const string WalkGlb = "Meshy_AI_Nung_Ethnic_Attire_biped_Animation_Walking_withSkin.glb";
    private const string RunGlb = "Meshy_AI_Nung_Ethnic_Attire_biped_Animation_Running_withSkin.glb";
    private const string CrouchGlb = "Meshy_AI_Nung_Ethnic_Attire_biped_Animation_Cautious_Crouch_Walk_Forward_inplace_withSkin.glb";
    // Idle đứng: CÙNG pack FromUser (Walking đóng băng frame đầu) — tránh lệch rig
    // khi trộn KimDong_Idle.glb legacy → A-pose + chân lơ lửng.
    private const string IdleGlbLegacy = "KimDong_Idle.glb";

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
        // Đáy CharacterController = spawn.y (mặt đất) — không cộng thêm để tránh nổi.
        player.transform.position = spawn;
        player.tag = "Player";

        var cc = player.AddComponent<CharacterController>();
        cc.height = TargetHeight;
        cc.radius = 0.28f;
        cc.center = new Vector3(0f, TargetHeight * 0.5f, 0f);
        cc.skinWidth = 0.04f;
        cc.slopeLimit = 55f;
        cc.stepOffset = 0.35f;

        player.AddComponent<KD_PlayerController>();
        player.AddComponent<KimDong.Gameplay.KD_AlignModelFeet>();

        if (!BuildKimDongVisual(player.transform))
        {
            BuildCapsuleFallback(player.transform);
        }

        return player;
    }

    // Thay capsule bằng model Kim Đồng THẬT từ D:\Model (FromUser) + Animator.
    private static bool BuildKimDongVisual(Transform player)
    {
        string modelPath = ResolveCharGlb(ModelGlb, "KimDong_Walk.glb");
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (src == null)
        {
            Debug.LogWarning("[Playthrough] Không thấy model Kim Đồng từ D:\\Model — dùng capsule tạm.");
            return false;
        }

        var model = (GameObject)PrefabUtility.InstantiatePrefab(src);
        model.name = "Model_KimDong_FromUser";
        model.transform.SetParent(player, false);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;

        // Scale theo chiều cao mesh thật (không hardcode ModelRawHeight — tránh lệch chân).
        Bounds mb = CalcRendererBounds(model);
        float rawH = Mathf.Max(0.05f, mb.size.y);
        model.transform.localScale = Vector3.one * (TargetHeight / rawH);

        SnapModelFeetToPlayer(model, player);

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

        // Sau khi gắn controller, pose idle đổi bounds — snap chân lần nữa.
        SnapModelFeetToPlayer(model, player);

        // Ép mesh xuống thêm (Meshy walk thường có chân cao hơn pivot).
        model.transform.localPosition += Vector3.down * 0.12f;

        Debug.Log("[Playthrough] Player dùng model từ D:\\Model → " + modelPath);
        return true;
    }

    private static void SnapModelFeetToPlayer(GameObject model, Transform player)
    {
        Bounds b = CalcRendererBounds(model);
        Vector3 wp = model.transform.position;
        wp.y += player.position.y - b.min.y;
        model.transform.position = wp;
    }

    private static Bounds CalcRendererBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0)
        {
            return new Bounds(go.transform.position, Vector3.one);
        }

        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++)
        {
            b.Encapsulate(rs[i].bounds);
        }

        return b;
    }

    private static string ResolveCharGlb(string fromUserFile, string legacyFile)
    {
        string p1 = $"{CharFolder}/{fromUserFile}";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(p1) != null)
        {
            return p1;
        }

        string p2 = $"{CharFolderLegacy}/{legacyFile}";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(p2) != null)
        {
            return p2;
        }

        return p1;
    }

    private static AnimationClip LoadClip(string file)
    {
        // Ưu tiên pack FromUser (D:\Model), fallback tên cũ.
        string[] paths =
        {
            $"{CharFolder}/{file}",
            $"{CharFolderLegacy}/{file}.glb",
            $"{CharFolderLegacy}/{file}",
        };

        // Map tên ngắn -> file. Idle: cùng pack Walking (đóng băng ở controller).
        if (file == "KimDong_Idle" || file == "Idle")
        {
            paths = new[] { $"{CharFolder}/{WalkGlb}", $"{CharFolderLegacy}/{IdleGlbLegacy}" };
        }
        else if (file == "KimDong_Walk" || file == "Walk")
        {
            paths = new[] { $"{CharFolder}/{WalkGlb}", $"{CharFolderLegacy}/KimDong_Walk.glb" };
        }
        else if (file == "KimDong_Run" || file == "Run")
        {
            paths = new[] { $"{CharFolder}/{RunGlb}", $"{CharFolderLegacy}/KimDong_Run.glb" };
        }
        else if (file == "KimDong_CrouchWalk" || file == "Crouch")
        {
            paths = new[] { $"{CharFolder}/{CrouchGlb}", $"{CharFolderLegacy}/KimDong_CrouchWalk.glb" };
        }

        foreach (string path in paths)
        {
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (o is AnimationClip c && !c.name.StartsWith("__preview__"))
                {
                    return c;
                }
            }
        }

        return null;
    }

    private static RuntimeAnimatorController BuildLocomotionController()
    {
        // Idle = clip Walking cùng rig, phát tốc độ 0 (đóng băng frame đứng).
        AnimationClip walk = LoadClip("KimDong_Walk");
        AnimationClip run = LoadClip("KimDong_Run");
        AnimationClip crouch = LoadClip("KimDong_CrouchWalk");
        AnimationClip idle = walk;

        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
        {
            AssetDatabase.DeleteAsset(ControllerPath);
        }

        var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ctrl.AddParameter("Crouch", AnimatorControllerParameterType.Bool);

        AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

        AnimatorState idleState = sm.AddState("Idle");
        idleState.motion = idle;
        idleState.speed = 0f; // đứng im, không A-pose
        sm.defaultState = idleState;

        BlendTree tree;
        AnimatorState loco = ctrl.CreateBlendTreeInController("Locomotion", out tree);
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        if (walk != null)
        {
            tree.AddChild(walk, 0.35f);
        }

        if (run != null)
        {
            tree.AddChild(run, 1f);
        }

        AnimatorState crouchState = sm.AddState("CrouchWalk");
        crouchState.motion = crouch;

        AnimatorStateTransition idleToLoco = idleState.AddTransition(loco);
        idleToLoco.AddCondition(AnimatorConditionMode.Greater, 0.08f, "Speed");
        idleToLoco.hasExitTime = false;
        idleToLoco.duration = 0.12f;

        AnimatorStateTransition locoToIdle = loco.AddTransition(idleState);
        locoToIdle.AddCondition(AnimatorConditionMode.Less, 0.08f, "Speed");
        locoToIdle.hasExitTime = false;
        locoToIdle.duration = 0.12f;

        AnimatorStateTransition toCrouch = loco.AddTransition(crouchState);
        toCrouch.AddCondition(AnimatorConditionMode.If, 0f, "Crouch");
        toCrouch.hasExitTime = false;
        toCrouch.duration = 0.12f;

        AnimatorStateTransition idleToCrouch = idleState.AddTransition(crouchState);
        idleToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "Crouch");
        idleToCrouch.hasExitTime = false;
        idleToCrouch.duration = 0.12f;

        AnimatorStateTransition toLoco = crouchState.AddTransition(loco);
        toLoco.AddCondition(AnimatorConditionMode.IfNot, 0f, "Crouch");
        toLoco.AddCondition(AnimatorConditionMode.Greater, 0.08f, "Speed");
        toLoco.hasExitTime = false;
        toLoco.duration = 0.12f;

        AnimatorStateTransition crouchToIdle = crouchState.AddTransition(idleState);
        crouchToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Crouch");
        crouchToIdle.AddCondition(AnimatorConditionMode.Less, 0.08f, "Speed");
        crouchToIdle.hasExitTime = false;
        crouchToIdle.duration = 0.12f;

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
            // Không gắn beacon QUEST thư — Cán bộ đưa thư; tránh cuộn thư bay trên nhà.
            "TUT_NupBui", "TUT_NguyTrangTrau",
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

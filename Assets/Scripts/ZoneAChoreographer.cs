using System;
using System.Collections;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Zone A (Village) — precise layout + tutorial: KD walks to CB, Thu pickup starts the quest.
/// Map coordinates: X ∈ [0, 150], Z ∈ [-30, 30]. World X = mapX − 75.
/// Attach to <c>ZoneA_Village</c> under <c>--- LEVEL 1 ENVIRONMENT ---</c>.
/// </summary>
[DisallowMultipleComponent]
public sealed class ZoneAChoreographer : MonoBehaviour
{
    private const string EnvironmentRootName = "--- LEVEL 1 ENVIRONMENT ---";
    private const string ZoneRootName = "ZoneA_Village";
    private const float MapOriginOffsetX = -75f;
    private const float RaycastHeight = 400f;
    private const float RaycastDistance = 800f;

    [Header("Scene references (auto-bound if empty)")]
    [SerializeField] private Transform strawHut;
    [SerializeField] private Transform henHouse;
    [SerializeField] private Transform[] oldStiltHouses = new Transform[3];
    [SerializeField] private Transform playerKd;
    [SerializeField] private Transform canBo;
    [SerializeField] private Transform secretLetter;

    [Header("Layout")]
    [SerializeField] private bool applyLayoutOnStart = true;
    [SerializeField] private float structureYawMainHut = 20f;
    [SerializeField] private float structureYawHenHouse = -10f;
    [SerializeField] private float[] structureYawHomes = { -40f, 55f, 130f };
    [SerializeField] private float characterFootOffset = 0f;

    [Header("Tutorial — walk to Can Bo")]
    [SerializeField] private bool walkToCanBoOnStart = true;
    [SerializeField] private float walkSpeed = 2.5f;
    [SerializeField] private float stopDistance = 1.25f;
    [SerializeField] private float turnSpeed = 540f;

    [Header("Quest — secret letter")]
    [SerializeField] private Vector3 letterTriggerSize = new Vector3(1.1f, 0.45f, 1.1f);
    [SerializeField] private float letterPickupRadius = 2.5f;
    [SerializeField] private string playerTag = "Player";

    public event Action QuestStarted;

    public bool QuestActive { get; private set; }
    public bool LetterPickedUp { get; private set; }

    private Coroutine _walkRoutine;

    private void Awake()
    {
        AutoBindReferences();
    }

    private void Start()
    {
        if (applyLayoutOnStart)
        {
            ApplyZoneLayout();
        }

        SetupQuestTrigger();

        if (walkToCanBoOnStart && playerKd != null && canBo != null)
        {
            _walkRoutine = StartCoroutine(WalkPlayerToCanBo());
        }
    }

    private void OnDisable()
    {
        if (_walkRoutine != null)
        {
            StopCoroutine(_walkRoutine);
            _walkRoutine = null;
        }
    }

    private void Update()
    {
        TryProximityLetterPickup();
    }

    public void EvaluateLetterPickup()
    {
        TryProximityLetterPickup();
    }

    private void TryProximityLetterPickup()
    {
        if (LetterPickedUp || playerKd == null || secretLetter == null)
        {
            return;
        }

        float dist = Vector3.Distance(playerKd.position, secretLetter.position);
        if (dist <= letterPickupRadius)
        {
            NotifyLetterPickedUp();
        }
    }

    /// <summary>Apply exact Zone A map positions and snap to ground.</summary>
    [ContextMenu("Apply Zone A Layout")]
    public void ApplyZoneLayout()
    {
        AutoBindReferences();

        Transform zoneRoot = transform;

        PlaceStructure(strawHut, zoneRoot, 8f, 2f, structureYawMainHut);
        PlaceStructure(henHouse, zoneRoot, 14f, 8f, structureYawHenHouse);

        float yaw0 = structureYawHomes.Length > 0 ? structureYawHomes[0] : -40f;
        float yaw1 = structureYawHomes.Length > 1 ? structureYawHomes[1] : 55f;
        float yaw2 = structureYawHomes.Length > 2 ? structureYawHomes[2] : 130f;

        PlaceStructure(oldStiltHouses.Length > 0 ? oldStiltHouses[0] : null, zoneRoot, 18f, -8f, yaw0);
        PlaceStructure(oldStiltHouses.Length > 1 ? oldStiltHouses[1] : null, zoneRoot, 22f, 10f, yaw1);
        PlaceStructure(oldStiltHouses.Length > 2 ? oldStiltHouses[2] : null, zoneRoot, 26f, -12f, yaw2);

        PlaceCharacter(playerKd, zoneRoot, 8f, 0f, 180f);
        PlaceCharacter(secretLetter, zoneRoot, 7f, 3f, 0f);
        PlaceCharacter(canBo, zoneRoot, 6.25f, 3f, 110f);

        EnsurePlayerTag();
        EnsurePlayerPhysics(playerKd);
        SetupQuestTrigger();

#if UNITY_EDITOR
        EditorUtility.SetDirty(gameObject);
        if (!Application.isPlaying)
        {
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
#endif

        Debug.Log("[ZoneAChoreographer] Zone A village layout applied.");
    }

    private void AutoBindReferences()
    {
        Transform zone = ResolveZoneRoot();

        strawHut ??= FindDeepChild(zone, "Main_Straw_Hut")
                    ?? FindDeepChild(zone, "Straw_Hut_");

        henHouse ??= FindDeepChild(zone, "Hen_House")
                     ?? FindDeepChild(zone, "Thatched_Hen_House");

        if (oldStiltHouses[0] == null)
        {
            oldStiltHouses[0] = FindDeepChild(zone, "HomeOld_01") ?? FindDeepChild(zone, "Home");
        }

        if (oldStiltHouses[1] == null)
        {
            oldStiltHouses[1] = FindDeepChild(zone, "HomeOld_02");
        }

        if (oldStiltHouses[2] == null)
        {
            oldStiltHouses[2] = FindDeepChild(zone, "HomeOld_03");
        }

        playerKd ??= FindDeepChild(zone, "KD_AtDoor")
                     ?? FindDeepChild(zone, "KD");

        canBo ??= FindDeepChild(zone, "CB_Inside")
                  ?? FindDeepChild(zone, "CB");

        secretLetter ??= FindDeepChild(zone, "Thu_Inside")
                        ?? FindDeepChild(zone, "Thu");
    }

    private Transform ResolveZoneRoot()
    {
        if (gameObject.name == ZoneRootName)
        {
            return transform;
        }

        Transform zone = transform.Find(ZoneRootName);
        if (zone != null)
        {
            return zone;
        }

        GameObject env = GameObject.Find(EnvironmentRootName);
        if (env != null)
        {
            zone = env.transform.Find(ZoneRootName);
            if (zone != null)
            {
                return zone;
            }
        }

        return transform;
    }

    private static Transform FindDeepChild(Transform root, string objectName)
    {
        if (root == null || string.IsNullOrEmpty(objectName))
        {
            return null;
        }

        if (root.name == objectName)
        {
            return root;
        }

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindDeepChild(root.GetChild(i), objectName);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private void PlaceStructure(Transform target, Transform zoneRoot, float mapX, float mapZ, float yaw)
    {
        if (target == null)
        {
            return;
        }

        target.SetParent(zoneRoot, true);
        Vector3 world = MapToWorld(mapX, mapZ, snapStructure: true);
        target.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
    }

    private void PlaceCharacter(Transform target, Transform zoneRoot, float mapX, float mapZ, float yaw)
    {
        if (target == null)
        {
            return;
        }

        target.SetParent(zoneRoot, true);
        Vector3 world = MapToWorld(mapX, mapZ, snapStructure: true);
        world.y += characterFootOffset;
        target.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
    }

    private static Vector3 MapToWorld(float mapX, float mapZ, bool snapStructure)
    {
        Vector3 probe = new Vector3(MapOriginOffsetX + mapX, RaycastHeight, mapZ);
        if (Physics.Raycast(probe, Vector3.down, out RaycastHit hit, RaycastDistance))
        {
            return hit.point;
        }

        float height = ZoneAHeightFallback(mapX, mapZ);
        return new Vector3(MapOriginOffsetX + mapX, height, mapZ);
    }

    /// <summary>Zone A/B are flat at Y = 0 in the level height field.</summary>
    private static float ZoneAHeightFallback(float mapX, float mapZ)
    {
        if (mapX <= 50f)
        {
            return 0f;
        }

        return 0f;
    }

    private void EnsurePlayerTag()
    {
        if (playerKd == null || string.IsNullOrEmpty(playerTag))
        {
            return;
        }

        if (!playerKd.CompareTag(playerTag))
        {
            try
            {
                playerKd.tag = playerTag;
            }
            catch (UnityException)
            {
                Debug.LogWarning($"[ZoneAChoreographer] Tag \"{playerTag}\" is not defined in Tag Manager. Add it or change playerTag.");
            }
        }
    }

    private static void EnsurePlayerPhysics(Transform player)
    {
        if (player == null)
        {
            return;
        }

        CapsuleCollider capsule = player.GetComponent<CapsuleCollider>();
        if (capsule == null)
        {
            capsule = player.gameObject.AddComponent<CapsuleCollider>();
            capsule.height = 1.75f;
            capsule.radius = 0.32f;
            capsule.center = new Vector3(0f, 0.88f, 0f);
        }

        Rigidbody body = player.GetComponent<Rigidbody>();
        if (body == null)
        {
            body = player.gameObject.AddComponent<Rigidbody>();
        }

        body.isKinematic = true;
        body.useGravity = false;
        body.constraints = RigidbodyConstraints.FreezeRotation;
    }

    private void SetupQuestTrigger()
    {
        if (secretLetter == null)
        {
            return;
        }

        SecretLetterPickup pickup = secretLetter.GetComponent<SecretLetterPickup>();
        if (pickup == null)
        {
            pickup = secretLetter.gameObject.AddComponent<SecretLetterPickup>();
        }

        pickup.Initialize(this, playerKd, playerTag, letterTriggerSize);
    }

    private IEnumerator WalkPlayerToCanBo()
    {
        yield return MovePlayerTo(canBo.position, stopDistance);
        Debug.Log("[ZoneAChoreographer] KD reached Can Bo.");

        if (secretLetter == null)
        {
            Debug.LogWarning("[ZoneAChoreographer] secretLetter reference missing — cannot walk to Thu.");
        }
        else if (!LetterPickedUp)
        {
            yield return MovePlayerTo(secretLetter.position, 0.65f);
            EvaluateLetterPickup();

            if (!LetterPickedUp)
            {
                NotifyLetterPickedUp();
            }
        }

        _walkRoutine = null;
    }

    private IEnumerator MovePlayerTo(Vector3 targetPosition, float arriveDistance)
    {
        Vector3 target = targetPosition;
        target.y = playerKd.position.y;

        while (Vector3.Distance(
                   new Vector3(playerKd.position.x, 0f, playerKd.position.z),
                   new Vector3(target.x, 0f, target.z)) > arriveDistance)
        {
            Vector3 flatDir = target - playerKd.position;
            flatDir.y = 0f;

            if (flatDir.sqrMagnitude > 0.0001f)
            {
                Quaternion look = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
                playerKd.rotation = Quaternion.RotateTowards(playerKd.rotation, look, turnSpeed * Time.deltaTime);

                Vector3 step = flatDir.normalized * (walkSpeed * Time.deltaTime);
                Rigidbody body = playerKd.GetComponent<Rigidbody>();
                if (body != null)
                {
                    body.MovePosition(body.position + step);
                }
                else
                {
                    playerKd.position += step;
                }
            }

            yield return null;
        }
    }

    internal void NotifyLetterPickedUp()
    {
        if (LetterPickedUp)
        {
            return;
        }

        LetterPickedUp = true;
        QuestActive = true;

        const string message = "Quest Started: Secret letter picked up! Deliver it to the cave in Zone E.";
        Debug.Log(message);

        QuestStarted?.Invoke();
    }

#if UNITY_EDITOR
    [MenuItem("Kim Đồng/Zone A/Apply Tutorial Layout")]
    private static void ApplyLayoutFromMenu()
    {
        ZoneAChoreographer choreographer = FindOrCreateChoreographer();
        if (choreographer == null)
        {
            return;
        }

        Undo.RegisterFullObjectHierarchyUndo(choreographer.gameObject, "Apply Zone A Layout");
        choreographer.ApplyZoneLayout();
    }

    [MenuItem("Kim Đồng/Zone A/Add Choreographer To Zone A")]
    private static void AddChoreographerFromMenu()
    {
        FindOrCreateChoreographer();
    }

    private static ZoneAChoreographer FindOrCreateChoreographer()
    {
        GameObject env = GameObject.Find(EnvironmentRootName);
        if (env == null)
        {
            EditorUtility.DisplayDialog("Zone A", $"Không tìm thấy \"{EnvironmentRootName}\" trong scene.", "OK");
            return null;
        }

        Transform zone = env.transform.Find(ZoneRootName);
        if (zone == null)
        {
            EditorUtility.DisplayDialog("Zone A", $"Không tìm thấy \"{ZoneRootName}\".", "OK");
            return null;
        }

        ZoneAChoreographer existing = zone.GetComponent<ZoneAChoreographer>();
        if (existing != null)
        {
            Selection.activeGameObject = zone.gameObject;
            return existing;
        }

        ZoneAChoreographer added = Undo.AddComponent<ZoneAChoreographer>(zone.gameObject);
        Selection.activeGameObject = zone.gameObject;
        return added;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.85f, 0.35f, 0.85f);
        DrawMapGizmo(8f, 2f);
        DrawMapGizmo(14f, 8f);
        DrawMapGizmo(18f, -8f);
        DrawMapGizmo(22f, 10f);
        DrawMapGizmo(26f, -12f);
        DrawMapGizmo(8f, 0f);
        DrawMapGizmo(6.4f, 3f);
        DrawMapGizmo(7.8f, 2.6f);

        if (secretLetter != null)
        {
            Gizmos.color = new Color(1f, 0.85f, 0.1f, 0.35f);
            Gizmos.matrix = Matrix4x4.TRS(secretLetter.position, secretLetter.rotation, Vector3.one);
            Gizmos.DrawCube(Vector3.zero, letterTriggerSize);
            Gizmos.matrix = Matrix4x4.identity;
        }
    }

    private static void DrawMapGizmo(float mapX, float mapZ)
    {
        Vector3 p = MapToWorld(mapX, mapZ, snapStructure: false);
        Gizmos.DrawWireSphere(p + Vector3.up * 0.25f, 0.45f);
    }
#endif
}

/// <summary>Trigger on the secret letter — starts the Zone A → Zone E delivery quest.</summary>
[DisallowMultipleComponent]
public sealed class SecretLetterPickup : MonoBehaviour
{
    private ZoneAChoreographer _choreographer;
    private Transform _player;
    private string _playerTag;

    public void Initialize(ZoneAChoreographer choreographer, Transform player, string playerTag, Vector3 triggerSize)
    {
        _choreographer = choreographer;
        _player = player;
        _playerTag = playerTag;

        BoxCollider box = GetComponent<BoxCollider>();
        if (box == null)
        {
            box = gameObject.AddComponent<BoxCollider>();
        }

        box.isTrigger = true;
        box.size = triggerSize;
        box.center = Vector3.zero;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_choreographer == null || _choreographer.LetterPickedUp)
        {
            return;
        }

        if (!IsPlayer(other))
        {
            return;
        }

        _choreographer.NotifyLetterPickedUp();
    }

    private bool IsPlayer(Collider other)
    {
        if (_player != null && (other.transform == _player || other.transform.IsChildOf(_player)))
        {
            return true;
        }

        return !string.IsNullOrEmpty(_playerTag) && other.CompareTag(_playerTag);
    }
}

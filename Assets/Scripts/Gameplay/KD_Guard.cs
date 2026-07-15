using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Lính gác stealth: nón nhìn + LOS + nghe → meter →
    /// Idle → Patrol → Suspicious → Investigate → Searching → Alert (CHASE) → Catching → Returning.
    /// Alert chỉ truy đuổi. Bắt thật chỉ khi Catching: gần ≤ catchDistance, góc trước, delay grab.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_Guard : MonoBehaviour
    {
        [Header("Nón nhìn")]
        [SerializeField] private float viewAngle = 100f;
        [SerializeField] private float viewDistance = 18f;
        [SerializeField] private float eyeHeight = 0.7f;

        [Header("Nghe")]
        [SerializeField] private float hearingMultiplier = 1f;

        [Header("Đồng hồ phát hiện")]
        [SerializeField] private float detectSpeedNear = 1.6f;
        [SerializeField] private float detectSpeedFar = 0.5f;
        [SerializeField] private float decaySpeed = 0.4f;

        [Header("Di chuyển")]
        [SerializeField] private float patrolSpeed = 1.9f;
        [SerializeField] private float chaseSpeed = 4.6f;
        [SerializeField] private float turnSpeed = 280f;
        [SerializeField] private float waypointWait = 1.5f;
        [SerializeField] private float arriveDistance = 0.6f;
        [SerializeField] private float agentStoppingDistance = 0.65f;

        [Header("Nghi ngờ / Lục soát")]
        [SerializeField] private float suspicionDuration = 1.15f;
        [SerializeField] private float searchDuration = 4f;
        [SerializeField] private float suspiciousSpeedMul = 0.72f;
        [SerializeField] private float investigateMeterThreshold = 0.22f;

        [Header("Bắt người chơi (cận chiến)")]
        [Tooltip("Khoảng cách 3D tới transform Player (Kim Đồng) — không dùng bounds trâu.")]
        [SerializeField] private float catchDistance = 1.35f;
        [Tooltip("Lệch cao tối đa — chặn bắt xuyên không từ tháp.")]
        [SerializeField] private float catchMaxHeightDelta = 1.15f;
        [Tooltip("Góc tối đa giữa forward lính và hướng tới player (độ).")]
        [SerializeField] private float catchFrontAngle = 60f;
        [Tooltip("Thời gian tối thiểu Alert chase trước khi Catching.")]
        [SerializeField] private float minAlertChaseTime = 0.9f;
        [Tooltip("Delay grab trước BeginMeleeCapture — phải còn trong tầm lúc commit.")]
        [SerializeField] private float catchCommitDelay = 0.3f;
        [SerializeField] private string grabTriggerName = "Grab";

        [Header("Ngó nghiêng (quét trái–phải)")]
        [SerializeField] private float lookSweepAngle = 70f;
        [SerializeField] private float lookSweepSpeed = 1.1f;
        private float _baseYaw;

        [Header("Tự cấu hình (khi đặt sẵn model trong scene)")]
        [SerializeField] private string patrolRouteName = "";
        [SerializeField] private bool tintBody = true;

        private Animator _anim;
        private NavMeshAgent _agent;
        private KD_PlayerController _playerController;
        private Coroutine _catchRoutine;
        private bool _grabHasParam;
        private int _grabTriggerHash;
        private Vector3 _prevPos;
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private float _alertChaseTimer;
        private float _destRepathTimer;
        private bool _useNavMesh;
        private float _alertStartDist;
        private bool _pursuingPlayer;
        private Vector3 _chaseTarget;
        private bool _hasVisibleSoldierMesh;

        private readonly List<Vector3> _patrol = new List<Vector3>();
        private int _patrolIndex;
        private float _waitTimer;

        private Transform _player;
        private KD_PlayerStatus _playerStatus;
        private Renderer _bodyRenderer;
        private MaterialPropertyBlock _mpb;

        private Vector3 _lastKnownPos;
        private float _searchTimer;
        private float _suspicionTimer;
        private Vector3 _homePos;

        public AlertState State { get; private set; } = AlertState.Patrol;
        public float DetectionMeter { get; private set; }
        public float CatchDistance => catchDistance;

        /// <summary>Có mesh lính thật (Skinned/Mesh) đang render — ghost capsule = false.</summary>
        public bool HasVisibleSoldierMesh => _hasVisibleSoldierMesh;

        /// <summary>Đang trong Catching (đã khóa grab).</summary>
        public bool IsInCatchRange => State == AlertState.Catching;

        private static readonly Color IdleColor = new Color(0.35f, 0.6f, 0.9f);
        private static readonly Color SuspiciousColor = new Color(1f, 0.85f, 0.3f);
        private static readonly Color AlertColor = new Color(1f, 0.3f, 0.25f);

        public void Configure(IEnumerable<Vector3> patrolPoints, Renderer bodyRenderer)
        {
            _patrol.Clear();
            if (patrolPoints != null)
            {
                _patrol.AddRange(patrolPoints);
            }

            _bodyRenderer = bodyRenderer;
            _mpb = new MaterialPropertyBlock();
        }

        private void Start()
        {
            _homePos = transform.position;
            _prevPos = transform.position;
            _baseYaw = transform.eulerAngles.y;

            if (_mpb == null)
            {
                _mpb = new MaterialPropertyBlock();
            }

            if (_bodyRenderer == null)
            {
                _bodyRenderer = GetComponentInChildren<SkinnedMeshRenderer>();
                if (_bodyRenderer == null)
                {
                    _bodyRenderer = GetComponentInChildren<Renderer>();
                }
            }

            CacheVisibleSoldierMesh();
            // Ghost agent (chỉ CapsuleCollider, không mesh) — KHÔNG đuổi / bắt.
            if (!_hasVisibleSoldierMesh)
            {
                enabled = false;
                var agentEarly = GetComponent<NavMeshAgent>() ?? GetComponentInChildren<NavMeshAgent>();
                if (agentEarly != null)
                {
                    agentEarly.enabled = false;
                }

                Debug.LogWarning(
                    $"[KD_Guard] Ghost disabled (no visible soldier mesh): {name} @ {transform.position}");
                return;
            }

            if (_anim == null)
            {
                _anim = GetComponentInChildren<Animator>();
            }

            EnsureAgent();
            CacheGrabTrigger();

            if (_patrol.Count == 0 && !string.IsNullOrEmpty(patrolRouteName))
            {
                LoadPatrolFromRoute(patrolRouteName);
            }

            var go = GameObject.FindWithTag("Player");
            if (go != null)
            {
                // Luôn bám transform gốc Player_KimDong — KHÔNG buffalo / prop gần đó.
                _playerController = go.GetComponent<KD_PlayerController>();
                if (_playerController == null)
                {
                    _playerController = go.GetComponentInParent<KD_PlayerController>();
                }

                _player = _playerController != null ? _playerController.transform : go.transform;
                _playerStatus = _player.GetComponent<KD_PlayerStatus>()
                                ?? go.GetComponent<KD_PlayerStatus>();
            }

            KD_GameManager.Instance?.RegisterGuard(this);
            State = _patrol.Count > 0 ? AlertState.Patrol : AlertState.Idle;
        }

        /// <summary>
        /// Cần SkinnedMeshRenderer hoặc MeshRenderer enabled (không phải Capsule prim-only).
        /// Prefab bootstrap capsule có MeshRenderer trên root — nhưng scene ghost thường không có render nào.
        /// </summary>
        private void CacheVisibleSoldierMesh()
        {
            _hasVisibleSoldierMesh = false;
            var skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skins.Length; i++)
            {
                if (skins[i] != null && skins[i].enabled && skins[i].sharedMesh != null)
                {
                    _hasVisibleSoldierMesh = true;
                    return;
                }
            }

            var meshes = GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < meshes.Length; i++)
            {
                var mr = meshes[i];
                if (mr == null || !mr.enabled)
                {
                    continue;
                }

                // Bỏ qua “Facing” cube / marker nhỏ — cần mesh đủ lớn kiểu người.
                var filter = mr.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                {
                    // Unity built-in Capsule = 10208, Cube = 10202 — cho phép nếu có scale người
                    // nhưng ghost scene thường không có Renderer. Prefab bootstrap capsule: cho phép.
                    _hasVisibleSoldierMesh = true;
                    return;
                }
            }
        }

        private void EnsureAgent()
        {
            _agent = GetComponent<NavMeshAgent>();
            if (_agent == null)
            {
                _agent = GetComponentInChildren<NavMeshAgent>();
            }

            if (_agent == null)
            {
                _agent = gameObject.AddComponent<NavMeshAgent>();
            }

            _agent.radius = 0.34f;
            _agent.height = 1.8f;
            _agent.acceleration = 14f;
            _agent.angularSpeed = turnSpeed;
            _agent.stoppingDistance = agentStoppingDistance;
            _agent.autoBraking = true;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

            // Scene có thể chưa bake NavMesh — chỉ dùng agent khi đứng trên mesh.
            _useNavMesh = _agent.isOnNavMesh;
            if (!_useNavMesh)
            {
                _agent.enabled = false;
            }
        }

        private void CacheGrabTrigger()
        {
            _grabHasParam = false;
            _grabTriggerHash = 0;
            if (_anim == null || _anim.runtimeAnimatorController == null || string.IsNullOrEmpty(grabTriggerName))
            {
                return;
            }

            _grabTriggerHash = Animator.StringToHash(grabTriggerName);
            try
            {
                foreach (AnimatorControllerParameter p in _anim.parameters)
                {
                    if (p.type == AnimatorControllerParameterType.Trigger && p.nameHash == _grabTriggerHash)
                    {
                        _grabHasParam = true;
                        return;
                    }
                }
            }
            catch (System.Exception)
            {
                _grabHasParam = false;
            }
        }

        private void LoadPatrolFromRoute(string routeName)
        {
            GameObject route = GameObject.Find(routeName);
            if (route == null)
            {
                return;
            }

            foreach (Transform child in route.transform)
            {
                Vector3 p = child.position;
                p.y = SampleGroundY(p.x, p.z);
                _patrol.Add(p);
            }
        }

        private void OnDestroy()
        {
            KD_GameManager.Instance?.UnregisterGuard(this);
        }

        public void ResetToPatrol()
        {
            if (_catchRoutine != null)
            {
                StopCoroutine(_catchRoutine);
                _catchRoutine = null;
            }

            LockPlayerMovement(false);
            DetectionMeter = 0f;
            _alertChaseTimer = 0f;
            State = _patrol.Count > 0 ? AlertState.Patrol : AlertState.Idle;
            _searchTimer = 0f;
            ResumeMovement();
        }

        private void Update()
        {
            if (_player == null)
            {
                return;
            }

            if (State == AlertState.Catching)
            {
                FaceTowards(_player.position);
                ApplyColor();
                DriveAnimator();
                return;
            }

            // Nếu đã bị bắt bởi lính khác — dừng truy đuổi, giữ nguyên vị trí.
            if (KD_GameManager.Instance != null && KD_GameManager.Instance.IsCaught)
            {
                StopMovement();
                ApplyColor();
                DriveAnimator();
                return;
            }

            bool canSee = CanSeePlayer(out float seenDist);
            bool canHear = CanHearPlayer();

            UpdateDetectionMeter(canSee, seenDist);
            UpdateStateMachine(canSee, canHear);
            ApplyColor();
            DriveAnimator();
        }

        private void DriveAnimator()
        {
            if (_anim == null || State == AlertState.Catching)
            {
                return;
            }

            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            float speed = (transform.position - _prevPos).magnitude / dt;
            _prevPos = transform.position;

            float p = speed > chaseSpeed * 0.6f ? 1f : (speed > 0.15f ? 0.5f : 0f);
            _anim.SetFloat(SpeedHash, p);
        }

        // =============================================================
        // CẢM NHẬN
        // =============================================================

        private bool CanSeePlayer(out float distance)
        {
            distance = 0f;

            // Nấp bụi + ngồi thấp = khuất hẳn. Cải trang KHÔNG tàng hình — chỉ làm chậm meter.
            if (_playerStatus != null && _playerStatus.InBush && _playerStatus.IsCrouching)
            {
                return false;
            }

            Vector3 eye = transform.position + Vector3.up * eyeHeight;
            Vector3 target = _player.position + Vector3.up * 1.0f;
            Vector3 to = target - eye;
            distance = to.magnitude;

            if (distance > viewDistance)
            {
                return false;
            }

            float angle = Vector3.Angle(transform.forward, new Vector3(to.x, 0f, to.z));
            if (angle > viewAngle * 0.5f)
            {
                return false;
            }

            if (Physics.Raycast(eye, to.normalized, out RaycastHit hit, viewDistance,
                    ~0, QueryTriggerInteraction.Ignore))
            {
                // Chỉ tính thấy khi raycast đụng đúng Player — KHÔNG tính buffalo/prop gần đó.
                bool isPlayer = hit.transform.CompareTag("Player") ||
                                hit.transform.GetComponentInParent<KD_PlayerController>() != null;
                if (!isPlayer)
                {
                    return false;
                }
            }

            return true;
        }

        private bool CanHearPlayer()
        {
            if (_playerStatus == null)
            {
                return false;
            }

            float noise = _playerStatus.GetNoiseRadius() * hearingMultiplier;
            if (noise <= 0.01f)
            {
                return false;
            }

            float dist = HorizontalDistance(transform.position, _player.position);
            return dist <= noise;
        }

        private void UpdateDetectionMeter(bool canSee, float seenDist)
        {
            if (canSee)
            {
                float t = Mathf.Clamp01(1f - seenDist / viewDistance);
                float rate = Mathf.Lerp(detectSpeedFar, detectSpeedNear, t);

                if (_playerStatus != null)
                {
                    if (_playerStatus.Disguised)
                    {
                        // Cải trang: rất chậm từ xa; chỉ lộ rõ khi sát (<3.5m).
                        // Không cho meter đầy từ xa (>8m) khi đang cải trang.
                        if (seenDist > 8f)
                        {
                            rate *= 0.05f;
                            DetectionMeter = Mathf.Min(0.85f, DetectionMeter + rate * Time.deltaTime);
                            _lastKnownPos = _player.position;
                            return;
                        }

                        rate *= seenDist < 3.5f ? 0.55f : 0.12f;
                    }

                    if (_playerStatus.IsCrouching)
                    {
                        rate *= 0.6f;
                    }
                }

                DetectionMeter = Mathf.Min(1f, DetectionMeter + rate * Time.deltaTime);
                _lastKnownPos = _player.position;
            }
            else
            {
                DetectionMeter = Mathf.Max(0f, DetectionMeter - decaySpeed * Time.deltaTime);
            }
        }

        // =============================================================
        // STATE MACHINE
        // =============================================================

        private void UpdateStateMachine(bool canSee, bool canHear)
        {
            if (State == AlertState.Catching)
            {
                return;
            }

            if (DetectionMeter >= 1f)
            {
                EnterAlert();
            }
            else if (State == AlertState.Alert && DetectionMeter < 0.6f)
            {
                State = AlertState.Searching;
                _searchTimer = searchDuration;
                _alertChaseTimer = 0f;
            }

            switch (State)
            {
                case AlertState.Idle:
                    LookAround();
                    if (canHear || DetectionMeter > 0.15f)
                    {
                        EnterSuspicious();
                    }

                    break;

                case AlertState.Patrol:
                    Patrol();
                    if (canHear || DetectionMeter > 0.15f)
                    {
                        EnterSuspicious();
                    }

                    break;

                case AlertState.Suspicious:
                    if (canHear || canSee || DetectionMeter > 0.15f)
                    {
                        _lastKnownPos = _player.position;
                    }

                    FaceTowards(_lastKnownPos);
                    _suspicionTimer -= Time.deltaTime;

                    if (_suspicionTimer <= suspicionDuration - 0.35f)
                    {
                        MoveTowards(_lastKnownPos, patrolSpeed * 0.85f);
                    }

                    if (DetectionMeter > investigateMeterThreshold || _suspicionTimer <= 0f)
                    {
                        State = AlertState.Investigate;
                    }
                    else if (DetectionMeter <= 0.05f && !canHear && !canSee)
                    {
                        State = AlertState.Returning;
                    }

                    break;

                case AlertState.Investigate:
                    if (canHear || canSee || DetectionMeter > 0.2f)
                    {
                        _lastKnownPos = _player.position;
                    }

                    float investigateSpeed = Mathf.Max(patrolSpeed * 1.15f, chaseSpeed * suspiciousSpeedMul);
                    if (MoveTowards(_lastKnownPos, investigateSpeed))
                    {
                        State = AlertState.Searching;
                        _searchTimer = searchDuration;
                    }

                    break;

                case AlertState.Searching:
                    if (canHear || canSee)
                    {
                        _lastKnownPos = _player.position;
                        State = AlertState.Investigate;
                        break;
                    }

                    _searchTimer -= Time.deltaTime;
                    LookAround();
                    if (_searchTimer <= 0f)
                    {
                        State = AlertState.Returning;
                    }

                    break;

                case AlertState.Alert:
                    // Truy đuổi model Kim Đồng mỗi frame — KHÔNG BeginMeleeCapture ở đây.
                    _alertChaseTimer += Time.deltaTime;
                    PursuePlayerBody();

                    if (_alertChaseTimer >= minAlertChaseTime && CanEnterCatch())
                    {
                        EnterCatching();
                    }

                    break;

                case AlertState.Returning:
                    if (canHear || DetectionMeter > 0.15f)
                    {
                        EnterSuspicious();
                        break;
                    }

                    Vector3 back = _patrol.Count > 0 ? _patrol[_patrolIndex] : _homePos;
                    if (MoveTowards(back, patrolSpeed))
                    {
                        State = _patrol.Count > 0 ? AlertState.Patrol : AlertState.Idle;
                    }

                    break;
            }
        }

        // Alias: Unity Editor đôi khi còn buffer cũ gọi ChasePlayerModel.
        private void ChasePlayerModel() => PursuePlayerBody();

        private void EnterAlert()
        {
            if (State == AlertState.Alert || State == AlertState.Catching)
            {
                return;
            }

            State = AlertState.Alert;
            _alertChaseTimer = 0f;
            _pursuingPlayer = false;
            _alertStartDist = _player != null
                ? Vector3.Distance(transform.position, GetPlayerCatchPoint())
                : 999f;
            ResumeMovement();
            PursuePlayerBody();
        }

        /// <summary>Catch point = Player root (Kim Dong), never buffalo bounds.</summary>
        private Vector3 GetPlayerCatchPoint()
        {
            return _player != null ? _player.position : Vector3.zero;
        }

        /// <summary>Every Alert frame: chase player model (NavMesh SetDestination or terrain slide).</summary>
        private void PursuePlayerBody()
        {
            if (_player == null)
            {
                _pursuingPlayer = false;
                return;
            }

            _chaseTarget = GetPlayerCatchPoint();
            _lastKnownPos = _chaseTarget;
            _pursuingPlayer = true;

            if (TryAgentChase(_chaseTarget, chaseSpeed))
            {
                FaceTowards(_chaseTarget);
                return;
            }

            MoveTowards(_chaseTarget, chaseSpeed);
            FaceTowards(_chaseTarget);
        }

        /// <summary>SetDestination(player) mỗi frame khi agent đứng trên NavMesh.</summary>
        private bool TryAgentChase(Vector3 target, float speed)
        {
            if (_agent == null)
            {
                return false;
            }

            if (!_agent.enabled)
            {
                _agent.enabled = true;
            }

            if (!_agent.isOnNavMesh)
            {
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                {
                    _agent.Warp(hit.position);
                }
                else
                {
                    _useNavMesh = false;
                    _agent.enabled = false;
                    return false;
                }
            }

            _useNavMesh = true;
            _agent.isStopped = false;
            _agent.speed = speed;
            _agent.stoppingDistance = agentStoppingDistance;
            _agent.SetDestination(target);
            return true;
        }

        /// <summary>
        /// Bắt cận chiến CHỈ khi: có mesh lính visible + Alert + đang truy đuổi +
        /// dist 3D tới player ≤ catchDistance + lệch cao hợp lệ + player phía trước.
        /// Không bắt từ tầm nhìn / meter / buffalo / ghost capsule.
        /// </summary>
        private bool CanEnterCatch()
        {
            if (State != AlertState.Alert || _player == null || !_pursuingPlayer)
            {
                return false;
            }

            if (!HasLiveVisibleSoldier())
            {
                return false;
            }

            if (KD_GameManager.Instance != null && KD_GameManager.Instance.IsCaught)
            {
                return false;
            }

            // Phải thực sự đang pursuite (agent hoặc fallback vừa set đích = player).
            if (!IsActivelyPursuingPlayer())
            {
                return false;
            }

            Vector3 playerPos = GetPlayerCatchPoint();
            float dist3 = Vector3.Distance(transform.position, playerPos);
            if (dist3 > catchDistance)
            {
                return false;
            }

            float dy = Mathf.Abs(transform.position.y - playerPos.y);
            if (dy > catchMaxHeightDelta)
            {
                return false; // tháp / nhảy cao = bắt xuyên không
            }

            Vector3 toPlayer = playerPos - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.0001f)
            {
                return true;
            }

            float angle = Vector3.Angle(transform.forward, toPlayer);
            return angle <= catchFrontAngle;
        }

        /// <summary>Mesh còn enabled / active — chặn bắt khi model tắt giữa chừng.</summary>
        private bool HasLiveVisibleSoldier()
        {
            if (!_hasVisibleSoldierMesh)
            {
                return false;
            }

            var skins = GetComponentsInChildren<SkinnedMeshRenderer>(false);
            for (int i = 0; i < skins.Length; i++)
            {
                if (skins[i] != null && skins[i].enabled && skins[i].gameObject.activeInHierarchy)
                {
                    return true;
                }
            }

            var meshes = GetComponentsInChildren<MeshRenderer>(false);
            for (int i = 0; i < meshes.Length; i++)
            {
                if (meshes[i] != null && meshes[i].enabled && meshes[i].gameObject.activeInHierarchy)
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsActivelyPursuingPlayer()
        {
            if (_player == null || State != AlertState.Alert)
            {
                return false;
            }

            Vector3 playerPos = GetPlayerCatchPoint();

            // Đích chase gần vị trí player hiện tại.
            if (HorizontalDistance(_chaseTarget, playerPos) > 1.5f)
            {
                return false;
            }

            if (_useNavMesh && _agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                if (_agent.isStopped)
                {
                    return false;
                }

                // Destination agent phải hướng tới player.
                if (HorizontalDistance(_agent.destination, playerPos) > 2.0f)
                {
                    return false;
                }
            }

            // Đã chase đủ lâu, hoặc đã rút ngắn khoảng cách rõ (đuổi kịp).
            float nowDist = Vector3.Distance(transform.position, playerPos);
            bool closedGap = nowDist < _alertStartDist - 0.4f || nowDist <= catchDistance;
            return _alertChaseTimer >= minAlertChaseTime && closedGap;
        }

        private void EnterCatching()
        {
            if (State == AlertState.Catching)
            {
                return;
            }

            State = AlertState.Catching;
            StopMovement();
            LockPlayerMovement(true);
            TryTriggerGrab();

            if (_catchRoutine != null)
            {
                StopCoroutine(_catchRoutine);
            }

            _catchRoutine = StartCoroutine(CommitCatchAfterDelay());
        }

        private IEnumerator CommitCatchAfterDelay()
        {
            yield return new WaitForSeconds(catchCommitDelay);

            _catchRoutine = null;

            // Re-validate: còn mesh visible + sát model Kim Đồng mới BeginMeleeCapture.
            if (!StillInCatchCommitRange() || !HasLiveVisibleSoldier())
            {
                AbortCatchResumeAlert();
                yield break;
            }

            if (KD_GameManager.Instance != null && KD_GameManager.Instance.IsCaught)
            {
                yield break;
            }

            float dist = Vector3.Distance(transform.position, GetPlayerCatchPoint());
            Debug.Log($"[KD_Guard] Capture commit by '{name}' dist={dist:F2}m pos={transform.position}");
            KD_GameManager.Instance?.BeginMeleeCapture(this);
        }

        private bool StillInCatchCommitRange()
        {
            if (_player == null)
            {
                return false;
            }

            Vector3 playerPos = GetPlayerCatchPoint();
            float dist3 = Vector3.Distance(transform.position, playerPos);
            if (dist3 > catchDistance * 1.2f)
            {
                return false;
            }

            float dy = Mathf.Abs(transform.position.y - playerPos.y);
            return dy <= catchMaxHeightDelta * 1.2f;
        }

        private void AbortCatchResumeAlert()
        {
            LockPlayerMovement(false);
            State = AlertState.Alert;
            _alertChaseTimer = minAlertChaseTime * 0.5f;
            _alertStartDist = Vector3.Distance(transform.position, GetPlayerCatchPoint());
            ResumeMovement();
            PursuePlayerBody();
        }

        private void StopMovement()
        {
            if (_agent != null && _agent.enabled)
            {
                _agent.isStopped = true;
                if (_agent.isOnNavMesh)
                {
                    _agent.ResetPath();
                }

                _agent.velocity = Vector3.zero;
            }
        }

        private void ResumeMovement()
        {
            if (_agent == null)
            {
                return;
            }

            // Thử bật lại nếu đã có NavMesh (bake muộn / warp xuống đất).
            if (!_agent.enabled)
            {
                _agent.enabled = true;
            }

            _useNavMesh = _agent.enabled && _agent.isOnNavMesh;
            if (_useNavMesh)
            {
                _agent.isStopped = false;
                _agent.stoppingDistance = agentStoppingDistance;
            }
            else if (_agent.enabled)
            {
                _agent.enabled = false;
            }
        }

        private void LockPlayerMovement(bool locked)
        {
            if (_playerController == null && _player != null)
            {
                _playerController = _player.GetComponent<KD_PlayerController>();
            }

            if (_playerController != null)
            {
                _playerController.SetCapturedLock(locked);
            }
        }

        private void TryTriggerGrab()
        {
            if (_anim == null || !_grabHasParam)
            {
                return;
            }

            try
            {
                _anim.SetTrigger(_grabTriggerHash);
            }
            catch (System.Exception)
            {
                // Parameter / controller có thể thiếu — gameplay vẫn bắt nếu còn trong tầm.
            }
        }

        private void EnterSuspicious()
        {
            _lastKnownPos = _player.position;
            _suspicionTimer = suspicionDuration;
            State = AlertState.Suspicious;
            ResumeMovement();
        }

        // =============================================================
        // DI CHUYỂN
        // =============================================================

        private void Patrol()
        {
            if (_patrol.Count == 0)
            {
                return;
            }

            if (_waitTimer > 0f)
            {
                _waitTimer -= Time.deltaTime;
                return;
            }

            if (MoveTowards(_patrol[_patrolIndex], patrolSpeed))
            {
                _patrolIndex = (_patrolIndex + 1) % _patrol.Count;
                _waitTimer = waypointWait;
            }
        }

        /// <summary>
        /// Di chuyển tới điểm. Ưu tiên NavMeshAgent (SetDestination thường xuyên);
        /// nếu không có NavMesh thì trượt bám terrain.
        /// </summary>
        private bool MoveTowards(Vector3 target, float speed)
        {
            if (_useNavMesh && _agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                _agent.speed = speed;
                _agent.stoppingDistance = agentStoppingDistance;

                _destRepathTimer -= Time.deltaTime;
                if (_destRepathTimer <= 0f || (_agent.destination - target).sqrMagnitude > 0.35f * 0.35f)
                {
                    _destRepathTimer = 0.12f;
                    _agent.SetDestination(target);
                }

                if (!_agent.pathPending && _agent.remainingDistance <= arriveDistance &&
                    _agent.remainingDistance > 0f)
                {
                    return true;
                }

                return HorizontalDistance(transform.position, target) <= arriveDistance;
            }

            // Fallback: không NavMesh — trượt trên terrain (vẫn thấy rõ chase).
            Vector3 pos = transform.position;
            Vector3 flatTarget = new Vector3(target.x, pos.y, target.z);
            float dist = HorizontalDistance(pos, target);

            if (dist <= arriveDistance)
            {
                return true;
            }

            Vector3 next = Vector3.MoveTowards(pos, flatTarget, speed * Time.deltaTime);
            next.y = SampleGroundY(next.x, next.z);
            transform.position = next;

            FaceTowards(flatTarget);
            return false;
        }

        private void FaceTowards(Vector3 target)
        {
            Vector3 dir = target - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f)
            {
                return;
            }

            Quaternion want = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);
        }

        private void LookAround()
        {
            float yaw = _baseYaw + Mathf.Sin(Time.time * lookSweepSpeed) * lookSweepAngle;
            Quaternion want = Quaternion.Euler(0f, yaw, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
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

        // =============================================================
        // HIỂN THỊ
        // =============================================================

        private void ApplyColor()
        {
            if (!tintBody || _bodyRenderer == null || _mpb == null)
            {
                return;
            }

            Color c;
            switch (State)
            {
                case AlertState.Alert:
                case AlertState.Catching:
                    c = AlertColor;
                    break;
                case AlertState.Suspicious:
                case AlertState.Investigate:
                case AlertState.Searching:
                    c = SuspiciousColor;
                    break;
                default:
                    c = IdleColor;
                    break;
            }

            _bodyRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor("_BaseColor", c);
            _mpb.SetColor("_Color", c);
            _bodyRenderer.SetPropertyBlock(_mpb);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.9f, 0.3f, 0.4f);
            Vector3 eye = transform.position + Vector3.up * eyeHeight;
            Vector3 left = Quaternion.Euler(0f, -viewAngle * 0.5f, 0f) * transform.forward;
            Vector3 right = Quaternion.Euler(0f, viewAngle * 0.5f, 0f) * transform.forward;
            Gizmos.DrawLine(eye, eye + left * viewDistance);
            Gizmos.DrawLine(eye, eye + right * viewDistance);

            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.35f);
            Gizmos.DrawWireSphere(transform.position, catchDistance);
        }
    }
}




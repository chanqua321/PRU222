using System.Collections.Generic;
using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Lính gác stealth modular: nón nhìn (góc + tầm) + line-of-sight, hệ thống nghe theo
    /// tiếng động người chơi, đồng hồ phát hiện, và state machine
    /// Idle → Patrol → Suspicious → Searching → Alert → Returning.
    /// Di chuyển đơn giản bám terrain (không cần NavMesh) — dễ nâng cấp sau này.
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
        [SerializeField] private float detectSpeedNear = 1.6f;  // đầy/giây khi rất gần
        [SerializeField] private float detectSpeedFar = 0.5f;   // đầy/giây ở rìa tầm nhìn
        [SerializeField] private float decaySpeed = 0.4f;       // giảm/giây khi mất dấu

        [Header("Di chuyển")]
        [SerializeField] private float patrolSpeed = 1.9f;
        [SerializeField] private float chaseSpeed = 4.6f;
        [SerializeField] private float turnSpeed = 280f;
        [SerializeField] private float waypointWait = 1.5f;
        [SerializeField] private float arriveDistance = 0.6f;

        [Header("Nghi ngờ / Lục soát")]
        [SerializeField] private float suspicionDuration = 2.5f;  // đứng nghi ngờ trước khi đi kiểm tra
        [SerializeField] private float searchDuration = 4f;
        [SerializeField] private float suspiciousSpeedMul = 0.55f; // chậm lại khi nghi ngờ

        [Header("Ngó nghiêng (quét trái–phải)")]
        [SerializeField] private float lookSweepAngle = 70f;
        [SerializeField] private float lookSweepSpeed = 1.1f;
        private float _baseYaw;

        [Header("Tự cấu hình (khi đặt sẵn model trong scene)")]
        [Tooltip("Tên GameObject chứa các điểm tuần tra (con). Bỏ trống = lính đứng canh.")]
        [SerializeField] private string patrolRouteName = "";

        [Tooltip("Tô màu thân theo trạng thái cảnh giác. TẮT với model có texture thật (lính Pháp).")]
        [SerializeField] private bool tintBody = true;

        private Animator _anim;
        private Vector3 _prevPos;
        private static readonly int SpeedHash = Animator.StringToHash("Speed");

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

            // Tự cấu hình khi được đặt sẵn trong scene (model thật) mà không gọi Configure().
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

            if (_anim == null)
            {
                _anim = GetComponentInChildren<Animator>();
            }

            if (_patrol.Count == 0 && !string.IsNullOrEmpty(patrolRouteName))
            {
                LoadPatrolFromRoute(patrolRouteName);
            }

            var go = GameObject.FindWithTag("Player");
            if (go != null)
            {
                _player = go.transform;
                _playerStatus = go.GetComponent<KD_PlayerStatus>();
            }

            KD_GameManager.Instance?.RegisterGuard(this);
            State = _patrol.Count > 0 ? AlertState.Patrol : AlertState.Idle;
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
            DetectionMeter = 0f;
            State = _patrol.Count > 0 ? AlertState.Patrol : AlertState.Idle;
            _searchTimer = 0f;
        }

        private void Update()
        {
            if (_player == null)
            {
                return;
            }

            bool canSee = CanSeePlayer(out float seenDist);
            bool canHear = CanHearPlayer();

            UpdateDetectionMeter(canSee, seenDist);
            UpdateStateMachine(canSee, canHear);
            ApplyColor();
            DriveAnimator();
        }

        // Điều khiển animation đi/đứng theo tốc độ di chuyển thực tế.
        private void DriveAnimator()
        {
            if (_anim == null)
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

            // Nấp bụi + ngồi thấp = khuất hẳn tầm nhìn. (Cải trang KHÔNG tàng hình —
            // chỉ làm chậm phát hiện; xử lý ở UpdateDetectionMeter để rất gần vẫn lộ.)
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

            // Line-of-sight: vật cản (nhà, đá, thân cây) chắn tầm nhìn.
            if (Physics.Raycast(eye, to.normalized, out RaycastHit hit, viewDistance,
                    ~0, QueryTriggerInteraction.Ignore))
            {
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

            float dist = Vector3.Distance(transform.position, _player.position);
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
                    // Cải trang chăn trâu: giảm mạnh nghi ngờ, NHƯNG ở rất gần vẫn bị lộ.
                    if (_playerStatus.Disguised)
                    {
                        rate *= seenDist < 3.5f ? 0.55f : 0.15f;
                    }

                    // Ngồi thấp / đi chậm khó bị thấy hơn.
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
            if (DetectionMeter >= 1f)
            {
                State = AlertState.Alert;
            }
            else if (State == AlertState.Alert && DetectionMeter < 0.6f)
            {
                State = AlertState.Searching;
                _searchTimer = searchDuration;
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
                    // Chậm lại, quay mặt về nguồn động tĩnh, ngó nghiêng.
                    if (canHear || DetectionMeter > 0.15f)
                    {
                        _lastKnownPos = _player.position;
                    }

                    FaceTowards(_lastKnownPos);
                    _suspicionTimer -= Time.deltaTime;

                    if (DetectionMeter > 0.4f || _suspicionTimer <= 0f)
                    {
                        State = AlertState.Investigate; // đi kiểm tra vị trí nghi ngờ
                    }
                    else if (DetectionMeter <= 0.05f && !canHear)
                    {
                        State = AlertState.Returning;
                    }

                    break;

                case AlertState.Investigate:
                    if (canHear || canSee)
                    {
                        _lastKnownPos = _player.position;
                    }

                    if (MoveTowards(_lastKnownPos, chaseSpeed * suspiciousSpeedMul + 0.6f))
                    {
                        State = AlertState.Searching;
                        _searchTimer = searchDuration;
                    }

                    break;

                case AlertState.Searching:
                    if (canHear)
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
                    _lastKnownPos = canSee ? _player.position : _lastKnownPos;
                    MoveTowards(_lastKnownPos, chaseSpeed);
                    FaceTowards(_player.position);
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

        private void EnterSuspicious()
        {
            _lastKnownPos = _player.position;
            _suspicionTimer = suspicionDuration;
            State = AlertState.Suspicious;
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

        /// <summary>Di chuyển tới điểm (bám terrain). Trả về true khi đã tới nơi.</summary>
        private bool MoveTowards(Vector3 target, float speed)
        {
            Vector3 pos = transform.position;
            Vector3 flatTarget = new Vector3(target.x, pos.y, target.z);
            float dist = Vector3.Distance(new Vector3(pos.x, 0f, pos.z), new Vector3(target.x, 0f, target.z));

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

        // Quét trái–phải quanh hướng gốc (ngó qua lại canh chừng), không xoay tròn.
        private void LookAround()
        {
            float yaw = _baseYaw + Mathf.Sin(Time.time * lookSweepSpeed) * lookSweepAngle;
            Quaternion want = Quaternion.Euler(0f, yaw, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);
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
        }
    }
}

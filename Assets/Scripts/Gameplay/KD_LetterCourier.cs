using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Cán bộ: đi tới ĐIỂM HẸN cố định → đứng im chờ → bấm E nhận thư → quay lưng đi biến mất.
    /// Không đuổi theo người chơi.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_LetterCourier : MonoBehaviour, IInteractable
    {
        private enum Phase { IntroDelay, WalkingToPoint, Waiting, Leaving, Done }

        [SerializeField] private float introDelay = 0.6f;
        [SerializeField] private float arriveDistance = 0.45f;
        [SerializeField] private float walkSpeed = 2.8f;
        [SerializeField] private float turnSpeed = 360f;
        [SerializeField] private string completeObjectiveId = "collect_letter";
        [SerializeField] private GameObject letterObject;

        [Header("Điểm đứng chờ (world) — trống = dùng vị trí lúc Start")]
        [SerializeField] private Vector3 waitPoint;
        [SerializeField] private bool hasWaitPoint;

        [Header("Rời đi sau E")]
        [SerializeField] private float departDistance = 14f;
        [SerializeField] private float fadeDuration = 0.65f;

        private Transform _player;
        private Phase _phase = Phase.IntroDelay;
        private Animator _anim;
        private static readonly int SpeedHash = Animator.StringToHash("Speed");

        private float _phaseTimer;
        private Vector3 _departTarget;
        private Vector3 _departStart;
        private bool _fading;
        private float _fadeT;
        private Vector3 _baseScale;
        private bool _hintShown;

        public void Configure(GameObject letter) => letterObject = letter;

        public void SetWaitPoint(Vector3 worldPoint)
        {
            waitPoint = worldPoint;
            hasWaitPoint = true;
        }

        public string Prompt => "Nhận thư mật";
        public bool CanInteract => _phase == Phase.Waiting;
        public Vector3 Position => transform.position;

        private void Start()
        {
            _baseScale = transform.localScale;
            _anim = GetComponentInChildren<Animator>();
            var go = GameObject.FindWithTag("Player");
            if (go != null)
            {
                _player = go.transform;
            }

            if (!hasWaitPoint)
            {
                waitPoint = transform.position;
                hasWaitPoint = true;
            }

            waitPoint.y = GroundY(waitPoint.x, waitPoint.z);
            _phase = Phase.IntroDelay;
            _phaseTimer = 0f;
        }

        private void SetWalking(bool walking)
        {
            if (_anim != null)
            {
                _anim.SetFloat(SpeedHash, walking ? 0.5f : 0f);
            }
        }

        private void Update()
        {
            if (_player == null)
            {
                var go = GameObject.FindWithTag("Player");
                if (go != null)
                {
                    _player = go.transform;
                }
            }

            switch (_phase)
            {
                case Phase.IntroDelay:
                    _phaseTimer += Time.deltaTime;
                    if (_phaseTimer >= introDelay)
                    {
                        _phase = Phase.WalkingToPoint;
                        if (!_hintShown)
                        {
                            _hintShown = true;
                            KD_GameManager.Instance?.ShowHint(
                                "Cán bộ giao liên đang tới điểm hẹn...", 3f);
                        }
                    }

                    break;

                case Phase.WalkingToPoint:
                    MoveTowards(waitPoint, walkSpeed);
                    if (Planar(transform.position, waitPoint) <= arriveDistance)
                    {
                        Vector3 p = waitPoint;
                        p.y = GroundY(p.x, p.z);
                        transform.position = p;
                        _phase = Phase.Waiting;
                        SetWalking(false);
                        KD_GameManager.Instance?.ShowHint("Nhấn [E] để nhận thư mật", 4f);
                    }

                    break;

                case Phase.Waiting:
                    // Đứng im tại điểm hẹn — chỉ xoay mặt nhìn người chơi, KHÔNG đi thêm.
                    SetWalking(false);
                    if (_player != null)
                    {
                        FaceTowards(_player.position);
                    }

                    break;

                case Phase.Leaving:
                    if (!_fading)
                    {
                        MoveTowards(_departTarget, walkSpeed);
                        if (Planar(transform.position, _departStart) >= departDistance - 0.5f ||
                            Planar(transform.position, _departTarget) <= 0.6f)
                        {
                            _fading = true;
                        }
                    }

                    break;
            }

            if (_fading)
            {
                _fadeT += Time.deltaTime;
                float k = Mathf.Clamp01(_fadeT / Mathf.Max(0.01f, fadeDuration));
                transform.localScale = _baseScale * (1f - k);
                if (k >= 1f)
                {
                    _phase = Phase.Done;
                    gameObject.SetActive(false);
                }
            }

            SetWalking(_phase == Phase.WalkingToPoint || (_phase == Phase.Leaving && !_fading));
        }

        public void Interact(GameObject player)
        {
            if (_phase != Phase.Waiting)
            {
                return;
            }

            _phase = Phase.Leaving;

            foreach (var col in GetComponentsInChildren<Collider>())
            {
                col.enabled = false;
            }

            // Quay lưng lại người chơi rồi đi xa.
            Vector3 away = transform.position - player.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
            {
                away = -transform.forward;
            }

            away.Normalize();
            transform.rotation = Quaternion.LookRotation(away);
            _departStart = transform.position;
            _departTarget = transform.position + away * departDistance;

            if (letterObject != null)
            {
                letterObject.SetActive(false);
            }

            var gm = KD_GameManager.Instance;
            if (gm != null)
            {
                gm.CompleteObjective(completeObjectiveId);
                gm.ShowHint("Đã nhận thư mật! Men theo đường mòn, đưa tài liệu tới bìa rừng.", 5f);
                gm.SetInteractionPrompt(null);
            }
        }

        private void MoveTowards(Vector3 target, float speed)
        {
            Vector3 pos = transform.position;
            Vector3 flat = new Vector3(target.x, pos.y, target.z);
            Vector3 next = Vector3.MoveTowards(pos, flat, speed * Time.deltaTime);
            next.y = GroundY(next.x, next.z);
            transform.position = next;
            FaceTowards(flat);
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

        private static float Planar(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private static float GroundY(float x, float z)
        {
            Terrain t = Terrain.activeTerrain;
            return t != null ? t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y : 0f;
        }
    }
}

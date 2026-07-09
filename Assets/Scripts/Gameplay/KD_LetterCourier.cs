using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Cán bộ giao liên: đứng chờ, thấy Kim Đồng lại gần thì ĐI TỚI trao thư mật tận tay.
    /// Khi tới nơi -> hiện prompt [E] Nhận thư. Nhận xong -> hoàn thành nhiệm vụ, cán bộ
    /// gật đầu rồi quay về. Dùng lại IInteractable + KD_Interactor sẵn có.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_LetterCourier : MonoBehaviour, IInteractable
    {
        private enum Phase { Waiting, Approaching, Arrived, Delivered, Leaving }

        [SerializeField] private float activateRange = 12f;
        [SerializeField] private float arriveDistance = 1.8f;
        [SerializeField] private float walkSpeed = 2.6f;
        [SerializeField] private float turnSpeed = 360f;
        [SerializeField] private string completeObjectiveId = "collect_letter";

        [SerializeField] private GameObject letterObject;

        [Header("Rời đi sau khi trao thư")]
        [SerializeField] private float departDistance = 16f; // đi xa bằng này rồi biến mất
        [SerializeField] private float fadeDuration = 0.7f;

        private Transform _player;
        private Vector3 _home;
        private Phase _phase = Phase.Waiting;
        private Animator _anim;
        private static readonly int SpeedHash = Animator.StringToHash("Speed");

        private Vector3 _departTarget;
        private Vector3 _departStart;
        private bool _fading;
        private float _fadeT;
        private Vector3 _baseScale;

        public void Configure(GameObject letter)
        {
            letterObject = letter;
        }

        public string Prompt => "Nhận thư mật";
        public bool CanInteract => _phase == Phase.Arrived;
        public Vector3 Position => transform.position;

        private void Start()
        {
            _home = transform.position;
            _baseScale = transform.localScale;
            _anim = GetComponentInChildren<Animator>();
            var go = GameObject.FindWithTag("Player");
            if (go != null)
            {
                _player = go.transform;
            }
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
                return;
            }

            float dist = Planar(transform.position, _player.position);

            switch (_phase)
            {
                case Phase.Waiting:
                    FaceTowards(_player.position);
                    if (dist < activateRange)
                    {
                        _phase = Phase.Approaching;
                        KD_GameManager.Instance?.ShowHint("Một cán bộ giao liên đang tới trao thư mật...", 3.5f);
                    }

                    break;

                case Phase.Approaching:
                    if (dist <= arriveDistance)
                    {
                        _phase = Phase.Arrived;
                    }
                    else
                    {
                        MoveTowards(_player.position, walkSpeed);
                    }

                    FaceTowards(_player.position);
                    break;

                case Phase.Arrived:
                    FaceTowards(_player.position);
                    if (dist > arriveDistance * 2.4f)
                    {
                        _phase = Phase.Approaching; // người chơi bỏ đi -> đuổi theo tiếp
                    }

                    break;

                case Phase.Leaving:
                    // Quay lưng lại, đi xa dần rồi biến mất (mờ dần cho mượt).
                    if (_fading)
                    {
                        break;
                    }

                    MoveTowards(_departTarget, walkSpeed);
                    if (Planar(transform.position, _departStart) >= departDistance - 0.5f ||
                        Planar(transform.position, _departTarget) <= 0.6f)
                    {
                        _fading = true;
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
                    _phase = Phase.Delivered;
                    gameObject.SetActive(false);
                }
            }

            SetWalking(_phase == Phase.Approaching || (_phase == Phase.Leaving && !_fading));
        }

        public void Interact(GameObject player)
        {
            if (_phase != Phase.Arrived)
            {
                return;
            }

            _phase = Phase.Leaving;

            // Hướng rời đi = quay LƯNG lại người chơi (đi ra xa dần).
            Vector3 away = transform.position - player.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f)
            {
                away = -transform.forward;
            }

            away.Normalize();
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

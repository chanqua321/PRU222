using UnityEngine;

/// <summary>
/// Điều khiển Kim Đồng: di chuyển theo hướng camera (WASD / phím mũi tên),
/// trọng lực + bám đất bằng CharacterController, xoay mặt theo hướng đi.
/// Chạy/đi bằng Left Shift. Đây là player prototype — có thể thay model sau.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class KD_PlayerController : MonoBehaviour
{
    [Header("Tốc độ")]
    [SerializeField] private float walkSpeed = 3.2f;
    [SerializeField] private float runSpeed = 6.0f;
    [SerializeField] private float turnSmooth = 0.12f;

    [Header("Vật lý")]
    [SerializeField] private float gravity = -18f;
    [SerializeField] private float stickToGround = -2f;

    [Header("Ẩn nấp (ngồi thấp)")]
    [SerializeField] private float crouchSpeed = 1.15f;

    [Header("Camera tham chiếu (tự tìm nếu trống)")]
    [SerializeField] private Transform cameraRef;

    [Header("Animation (tự tìm nếu trống)")]
    [SerializeField] private Animator animator;

    private CharacterController _cc;
    private float _turnVel;
    private float _vy;
    private float _animSpeed;
    private bool _movementLocked;

    /// <summary>Đang bị khóa di chuyển (bị bắt / grab).</summary>
    public bool IsMovementLocked => _movementLocked;

    /// <summary>Đang ngồi thấp (ẩn nấp) hay không.</summary>
    public bool IsCrouching { get; private set; }

    /// <summary>Đang chạy nhanh (Shift) hay không.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Đang di chuyển (có input WASD) hay không.</summary>
    public bool IsMoving { get; private set; }

    /// <summary>Tốc độ ngang hiện tại (m/s) — dùng cho hệ thống nghe của AI.</summary>
    public float PlanarSpeed { get; private set; }

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int CrouchHash = Animator.StringToHash("Crouch");

    private void Awake()
    {
        _cc = GetComponent<CharacterController>();
        if (cameraRef == null && Camera.main != null)
        {
            cameraRef = Camera.main.transform;
        }

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }
    }

    /// <summary>Khóa/mở di chuyển khi lính grab / capture.</summary>
    public void LockMovement(bool locked)
    {
        _movementLocked = locked;
        if (locked)
        {
            IsCrouching = false;
            IsRunning = false;
            IsMoving = false;
            PlanarSpeed = 0f;
            _vy = 0f;
            if (animator != null)
            {
                animator.SetFloat(SpeedHash, 0f);
            }
        }
    }

    /// <summary>Alias cho capture flow.</summary>
    public void SetCapturedLock(bool locked) => LockMovement(locked);

    private void Update()
    {
        // Hội thoại (KD_Dialogue) khóa di chuyển — kèm timeScale=0.
        if (KimDong.Gameplay.KD_GameManager.Instance != null &&
            KimDong.Gameplay.KD_GameManager.Instance.DialogueActive)
        {
            IsCrouching = false;
            IsRunning = false;
            IsMoving = false;
            PlanarSpeed = 0f;
            if (animator != null)
            {
                animator.SetFloat(SpeedHash, 0f);
            }

            return;
        }

        if (_movementLocked)
        {
            IsCrouching = false;
            IsRunning = false;
            IsMoving = false;
            PlanarSpeed = 0f;
            if (animator != null)
            {
                animator.SetFloat(SpeedHash, 0f);
            }

            return;
        }

        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");
        Vector3 input = new Vector3(h, 0f, v);
        bool crouching = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C);
        bool running = Input.GetKey(KeyCode.LeftShift) && !crouching;

        float speed = crouching ? crouchSpeed : (running ? runSpeed : walkSpeed);

        IsCrouching = crouching;
        IsRunning = running && input.sqrMagnitude > 0.01f;
        IsMoving = input.sqrMagnitude > 0.01f;
        PlanarSpeed = IsMoving ? speed : 0f;

        Vector3 move = Vector3.zero;
        float moveMag = 0f;
        if (input.sqrMagnitude > 0.01f)
        {
            // Hướng đi theo camera (chỉ lấy trục ngang).
            float camYaw = cameraRef != null ? cameraRef.eulerAngles.y : 0f;
            float targetAngle = Mathf.Atan2(input.x, input.z) * Mathf.Rad2Deg + camYaw;
            float angle = Mathf.SmoothDampAngle(
                transform.eulerAngles.y, targetAngle, ref _turnVel, turnSmooth);
            transform.rotation = Quaternion.Euler(0f, angle, 0f);

            Vector3 dir = Quaternion.Euler(0f, targetAngle, 0f) * Vector3.forward;
            move = dir.normalized * speed;
            moveMag = crouching ? 0.5f : (running ? 1f : 0.5f);
        }

        // Trọng lực + bám đất.
        if (_cc.isGrounded && _vy < 0f)
        {
            _vy = stickToGround;
        }

        _vy += gravity * Time.deltaTime;
        move.y = _vy;

        _cc.Move(move * Time.deltaTime);

        // Bám Terrain sau Move — tránh đi trên không vì collider ẩn / skinWidth.
        StickToTerrain();

        // Cập nhật animation.
        if (animator != null)
        {
            _animSpeed = Mathf.MoveTowards(_animSpeed, moveMag, Time.deltaTime * 4f);
            animator.SetFloat(SpeedHash, _animSpeed);
            animator.SetBool(CrouchHash, crouching);
        }
    }

    private void StickToTerrain()
    {
        Terrain t = Terrain.activeTerrain;
        if (t == null || _cc == null)
        {
            return;
        }

        float ground = t.SampleHeight(transform.position) + t.transform.position.y;
        float bottom = transform.position.y + _cc.center.y - _cc.height * 0.5f;
        float gap = bottom - ground;

        // Chỉ kéo xuống khi đang nổi (không đẩy xuyên đất khi leo dốc).
        if (gap > 0.02f && gap < 3f && _vy <= 0.1f)
        {
            Vector3 p = transform.position;
            p.y -= gap - 0.01f;
            _cc.enabled = false;
            transform.position = p;
            _cc.enabled = true;
            _vy = stickToGround;
        }
    }
}

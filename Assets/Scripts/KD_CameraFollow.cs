using UnityEngine;

/// <summary>
/// Camera third-person bám Kim Đồng — playtest đơn giản:
/// chuột xoay quanh nhân vật khi cursor bị khóa (tự khóa lúc Play),
/// Esc mở/khóa chuột, click trái để khóa lại. WASD vẫn do PlayerController.
/// </summary>
public class KD_CameraFollow : MonoBehaviour
{
    [Header("Mục tiêu")]
    [SerializeField] private Transform target;

    [Header("Khung nhìn")]
    [SerializeField] private Vector3 offset = new Vector3(0f, 4.2f, -6.5f);
    [SerializeField] private float followSmooth = 0.08f;
    [SerializeField] private float lookHeight = 1.4f;

    [Header("Xoay chuột")]
    [SerializeField] private float orbitSpeed = 4.5f;
    [SerializeField] private float pitchSpeed = 2.8f;
    [SerializeField] private float pitchMin = -15f;
    [SerializeField] private float pitchMax = 55f;

    private Vector3 _vel;
    private float _yaw;
    private float _pitch = 18f;
    private bool _locked = true;

    public void SetTarget(Transform t) => target = t;

    public void SetView(Vector3 newOffset, float newLookHeight)
    {
        offset = newOffset;
        lookHeight = newLookHeight;
    }

    private void Start()
    {
        _yaw = transform.eulerAngles.y;
        LockCursor(true);
    }

    private void OnDisable()
    {
        LockCursor(false);
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            return;
        }

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            LockCursor(!_locked);
        }

        if (Input.GetMouseButtonDown(0) && !_locked)
        {
            LockCursor(true);
        }

        if (_locked || Input.GetMouseButton(1))
        {
            _yaw += Input.GetAxis("Mouse X") * orbitSpeed;
            _pitch -= Input.GetAxis("Mouse Y") * pitchSpeed;
            _pitch = Mathf.Clamp(_pitch, pitchMin, pitchMax);
        }

        Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
        Vector3 desired = target.position + rot * offset;
        transform.position = Vector3.SmoothDamp(transform.position, desired, ref _vel, followSmooth);

        Vector3 lookAt = target.position + Vector3.up * lookHeight;
        transform.rotation = Quaternion.LookRotation(lookAt - transform.position);
    }

    private void LockCursor(bool locked)
    {
        _locked = locked;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}

using UnityEngine;

/// <summary>
/// Camera góc nhìn thứ nhất (mắt nhân vật) giống đời thật: chuột xoay nhìn (yaw/pitch),
/// đặt ở tầm mắt. Không tự di chuyển — KD_PlayerController vẫn lo WASD (đi theo hướng nhìn
/// vì controller đọc yaw của camera này). Chuột khóa giữa màn hình, ESC để mở/khóa.
/// </summary>
public class KD_FirstPersonCamera : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private float eyeHeight = 1.62f;
    [SerializeField] private float crouchEyeHeight = 1.02f;
    [SerializeField] private float crouchLerp = 8f;
    [SerializeField] private float sensitivity = 2.4f;
    [SerializeField] private float pitchMin = -75f;
    [SerializeField] private float pitchMax = 80f;
    [SerializeField] private float forwardOffset = 0.12f;

    private float _yaw;
    private float _pitch;
    private float _currentEye;
    private bool _locked = true;
    private KD_PlayerController _controller;

    // Rung nhẹ khi bị phát hiện (additive, tự tắt dần).
    private float _shakeMag;
    private float _shakeTime;
    private float _shakeDur;

    /// <summary>Kích hoạt rung camera (biên độ mét, thời lượng giây).</summary>
    public void AddShake(float magnitude, float duration)
    {
        _shakeMag = Mathf.Max(_shakeMag, magnitude);
        _shakeDur = Mathf.Max(_shakeDur, duration);
        _shakeTime = _shakeDur;
    }

    public void SetTarget(Transform t)
    {
        target = t;
        _controller = t != null ? t.GetComponent<KD_PlayerController>() : null;
    }

    private void Start()
    {
        Vector3 e = transform.eulerAngles;
        _yaw = e.y;
        _pitch = 0f;
        _currentEye = eyeHeight;
        if (_controller == null && target != null)
        {
            _controller = target.GetComponent<KD_PlayerController>();
        }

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

        if (_locked)
        {
            _yaw += Input.GetAxis("Mouse X") * sensitivity;
            _pitch -= Input.GetAxis("Mouse Y") * sensitivity;
            _pitch = Mathf.Clamp(_pitch, pitchMin, pitchMax);
        }

        // Ngồi thấp -> hạ tầm mắt xuống cho cảm giác ẩn nấp thật.
        bool crouching = _controller != null && _controller.IsCrouching;
        float targetEye = crouching ? crouchEyeHeight : eyeHeight;
        _currentEye = Mathf.Lerp(_currentEye, targetEye, Time.deltaTime * crouchLerp);

        transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        transform.position = target.position + Vector3.up * _currentEye + transform.forward * forwardOffset;

        // Áp rung (sau khi đã đặt vị trí/hướng gốc) — nhỏ, tắt dần, không phá điều khiển.
        if (_shakeTime > 0f)
        {
            _shakeTime -= Time.deltaTime;
            float k = _shakeDur > 0f ? Mathf.Clamp01(_shakeTime / _shakeDur) : 0f;
            float amp = _shakeMag * k;
            transform.position += transform.right * (Mathf.PerlinNoise(Time.time * 30f, 0f) - 0.5f) * 2f * amp
                + transform.up * (Mathf.PerlinNoise(0f, Time.time * 30f) - 0.5f) * 2f * amp;
            transform.rotation *= Quaternion.Euler(0f, 0f, (Mathf.PerlinNoise(Time.time * 25f, 5f) - 0.5f) * 6f * k);
            if (_shakeTime <= 0f)
            {
                _shakeMag = 0f;
            }
        }
    }

    private void LockCursor(bool value)
    {
        _locked = value;
        Cursor.lockState = value ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !value;
    }
}

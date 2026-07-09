using UnityEngine;

/// <summary>
/// Camera third-person bám theo Kim Đồng: giữ offset, mượt vị trí, luôn nhìn nhân vật.
/// Chuột phải + di chuột để xoay quanh nhân vật (tùy chọn).
/// </summary>
public class KD_CameraFollow : MonoBehaviour
{
    [Header("Mục tiêu")]
    [SerializeField] private Transform target;

    [Header("Khung nhìn")]
    [SerializeField] private Vector3 offset = new Vector3(0f, 6.5f, -8.5f);
    [SerializeField] private float followSmooth = 0.12f;
    [SerializeField] private float lookHeight = 1.6f;

    [Header("Xoay (giữ chuột phải)")]
    [SerializeField] private bool allowOrbit = true;
    [SerializeField] private float orbitSpeed = 3.2f;

    private Vector3 _vel;
    private float _yaw;

    public void SetTarget(Transform t) => target = t;

    /// <summary>Đổi khung nhìn lúc runtime (vd: chuyển sang góc nhìn trên đầu).</summary>
    public void SetView(Vector3 newOffset, float newLookHeight)
    {
        offset = newOffset;
        lookHeight = newLookHeight;
    }

    private void Start()
    {
        _yaw = transform.eulerAngles.y;
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            return;
        }

        if (allowOrbit && Input.GetMouseButton(1))
        {
            _yaw += Input.GetAxis("Mouse X") * orbitSpeed;
        }

        Quaternion rot = Quaternion.Euler(0f, _yaw, 0f);
        Vector3 desired = target.position + rot * offset;
        transform.position = Vector3.SmoothDamp(transform.position, desired, ref _vel, followSmooth);

        Vector3 lookAt = target.position + Vector3.up * lookHeight;
        transform.rotation = Quaternion.LookRotation(lookAt - transform.position);
    }
}

using UnityEngine;

/// <summary>
/// Hiệu ứng nước suối stylized: trôi UV + nhấp nhô nhẹ + lấp lánh.
/// Gắn lên mặt phẳng nước (Stream_Water). Chạy cả Edit lẫn Play Mode.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Renderer))]
public class KD_WaterFlow : MonoBehaviour
{
    [Tooltip("Tốc độ trôi UV (dòng chảy).")]
    public Vector2 flowSpeed = new Vector2(0.03f, 0.10f);

    [Tooltip("Biên độ nhấp nhô mặt nước (m).")]
    public float bobAmplitude = 0.035f;

    [Tooltip("Tần số nhấp nhô.")]
    public float bobSpeed = 0.7f;

    private Renderer _renderer;
    private Vector3 _basePosition;

    private void OnEnable()
    {
        _renderer = GetComponent<Renderer>();
        _basePosition = transform.localPosition;
    }

    private void Update()
    {
        float t = Application.isPlaying ? Time.time : Time.realtimeSinceStartup;

        if (_renderer != null && _renderer.sharedMaterial != null)
        {
            Vector2 offset = flowSpeed * t;
            // Dùng instance material chỉ khi Play để không ghi đè asset gốc lúc edit.
            Material target = Application.isPlaying ? _renderer.material : _renderer.sharedMaterial;
            target.SetTextureOffset("_BaseMap", offset);
        }

        transform.localPosition = _basePosition + Vector3.up * (Mathf.Sin(t * bobSpeed) * bobAmplitude);
    }
}

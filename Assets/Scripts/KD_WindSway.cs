using UnityEngine;

/// <summary>
/// Dao động nhẹ theo gió cho cây cỏ / foliage (open-world AAA).
/// </summary>
[ExecuteAlways]
public class KD_WindSway : MonoBehaviour
{
    public float swayAmount = 0.08f;
    public float swaySpeed = 0.55f;
    public float phaseOffset;

    private Vector3 _baseEuler;
    private float _seed;

    private void OnEnable()
    {
        _baseEuler = transform.localEulerAngles;
        _seed = phaseOffset + transform.position.x * 0.17f + transform.position.z * 0.23f;
    }

    private void Update()
    {
        float t = Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
        float s = Mathf.Sin(t * swaySpeed + _seed) * swayAmount;
        float s2 = Mathf.Cos(t * swaySpeed * 0.7f + _seed) * swayAmount * 0.5f;
        transform.localRotation = Quaternion.Euler(_baseEuler.x + s2 * 8f, _baseEuler.y, _baseEuler.z + s * 12f);
    }
}

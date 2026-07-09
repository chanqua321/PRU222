using UnityEngine;

namespace KimDong
{
    /// <summary>
    /// Cờ đánh dấu cây đã qua KimDongForestPolish. Lưu scale/góc GỐC để biến dạng
    /// idempotent (chạy lại không cộng dồn).
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_ForestVaried : MonoBehaviour
    {
        public Vector3 BaseScale = Vector3.one;
        public float BaseYaw;
    }
}

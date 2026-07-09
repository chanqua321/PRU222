using UnityEngine;

/// <summary>
/// Điểm rút quân (EXTRACTION_BiaRung). Khi Kim Đồng chạm vùng này -> thắng màn.
/// Hiện log + đổi màu beacon; sau này nối vào UI thắng/thua.
/// </summary>
[RequireComponent(typeof(SphereCollider))]
public class KD_ExtractionTrigger : MonoBehaviour
{
    [SerializeField] private float radius = 3f;
    [SerializeField] private string playerName = "Player_KimDong";

    public bool Reached { get; private set; }

    private void Reset()
    {
        var sc = GetComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = radius;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (Reached)
        {
            return;
        }

        if (other.gameObject.name == playerName || other.CompareTag("Player"))
        {
            Reached = true;
            Debug.Log("<color=#7CFC00>[KIM ĐỒNG] ĐÃ TỚI ĐIỂM RÚT — HOÀN THÀNH MÀN!</color>");
            var gm = KimDong.Gameplay.KD_GameManager.Instance;
            if (gm != null)
            {
                gm.CompleteObjective("reach_extraction");
                gm.ShowHint("HOÀN THÀNH NHIỆM VỤ — Đã đưa thư tới bìa rừng an toàn!", 8f);
            }
        }
    }
}

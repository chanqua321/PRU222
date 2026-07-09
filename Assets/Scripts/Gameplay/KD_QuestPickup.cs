using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// QUEST_NhatThuMat: nhặt thư mật để bắt đầu nhiệm vụ chính. Tương tác bằng phím E.
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    public class KD_QuestPickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private string prompt = "Nhặt thư mật";
        [SerializeField] private string completeObjectiveId = "collect_letter";
        [SerializeField] private string startHint = "Đã nhận thư mật! Đưa tài liệu tới bìa rừng an toàn.";
        [SerializeField] private GameObject visual;

        private bool _collected;

        public string Prompt => prompt;
        public bool CanInteract => !_collected;
        public Vector3 Position => transform.position;

        private void Reset()
        {
            var sc = GetComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 1.6f;
        }

        private void Awake()
        {
            var sc = GetComponent<SphereCollider>();
            sc.isTrigger = true;
        }

        /// <summary>Gán vật thể hiển thị (cuộn thư) để ẩn đi khi nhặt xong.</summary>
        public void SetVisual(GameObject v)
        {
            visual = v;
        }

        public void Interact(GameObject player)
        {
            if (_collected)
            {
                return;
            }

            _collected = true;
            if (visual != null)
            {
                visual.SetActive(false);
            }

            var gm = KD_GameManager.Instance;
            if (gm != null)
            {
                gm.CompleteObjective(completeObjectiveId);
                gm.ShowHint(startHint, 4.5f);
                gm.SetInteractionPrompt(null);
            }
        }
    }
}

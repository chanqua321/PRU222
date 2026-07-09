using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// TUT_NguyTrangTrau: cơ chế cải trang thành NGƯỜI CHĂN TRÂU. Bấm E để BẬT/TẮT cải trang.
    /// Khi cải trang -> KD_PlayerStatus.Disguised = true (địch coi như dân thường chăn trâu).
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    public class KD_CowDisguise : MonoBehaviour, IInteractable
    {
        [SerializeField] private string completeObjectiveId = "learn_disguise";
        [SerializeField] private GameObject disguiseVisual;

        private bool _learned;

        public string Prompt
        {
            get
            {
                var ps = FindPlayer();
                return (ps != null && ps.Disguised) ? "Thôi cải trang chăn trâu" : "Cải trang thành người chăn trâu";
            }
        }

        public bool CanInteract => true;
        public Vector3 Position => transform.position;

        private void Reset()
        {
            var sc = GetComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 2f;
        }

        private void Awake()
        {
            var sc = GetComponent<SphereCollider>();
            sc.isTrigger = true;
        }

        public void Interact(GameObject player)
        {
            var ps = player.GetComponent<KD_PlayerStatus>();
            if (ps == null)
            {
                return;
            }

            ps.Disguised = !ps.Disguised;

            if (disguiseVisual != null)
            {
                disguiseVisual.SetActive(ps.Disguised);
            }

            var gm = KD_GameManager.Instance;
            if (gm != null)
            {
                gm.ShowHint(ps.Disguised
                    ? "Đã cải trang thành người chăn trâu — dắt trâu đi chậm, địch khó nhận ra."
                    : "Đã thôi cải trang chăn trâu.", 3.5f);

                if (!_learned)
                {
                    _learned = true;
                    if (!string.IsNullOrEmpty(completeObjectiveId))
                    {
                        gm.CompleteObjective(completeObjectiveId);
                    }
                }
            }
        }

        private KD_PlayerStatus FindPlayer()
        {
            var go = GameObject.FindWithTag("Player");
            return go != null ? go.GetComponent<KD_PlayerStatus>() : null;
        }
    }
}

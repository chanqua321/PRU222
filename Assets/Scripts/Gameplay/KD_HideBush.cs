using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// TUT_NupBui: dạy nấp bụi. Khi người chơi ở trong vùng VÀ ngồi thấp -> ẩn khỏi
    /// tầm nhìn địch (KD_PlayerStatus.InBush). Nấp thành công lần đầu -> xong nhiệm vụ.
    /// </summary>
    public class KD_HideBush : KD_PlayerZoneBase
    {
        public string completeObjectiveId = "";
        [SerializeField] private string enterHint = "Bụi rậm — Giữ CTRL để NGỒI THẤP và ẩn mình.";
        [SerializeField] private string successHint = "Tốt! Địch không thấy bạn khi nấp trong bụi.";

        private bool _inside;
        private bool _hintShown;
        private bool _completed;

        protected override void OnPlayerEnter()
        {
            _inside = true;
            if (!_hintShown)
            {
                _hintShown = true;
                KD_GameManager.Instance?.ShowHint(enterHint, 4f);
            }
        }

        protected override void OnPlayerExit()
        {
            _inside = false;
            if (PlayerStatus != null)
            {
                PlayerStatus.InBush = false;
            }
        }

        private void Update()
        {
            if (!_inside || PlayerStatus == null)
            {
                return;
            }

            PlayerStatus.InBush = true;

            if (!_completed && PlayerStatus.IsVisuallyHidden)
            {
                _completed = true;
                KD_GameManager.Instance?.ShowHint(successHint, 3.5f);
                if (!string.IsNullOrEmpty(completeObjectiveId))
                {
                    KD_GameManager.Instance?.CompleteObjective(completeObjectiveId);
                }
            }
        }
    }
}

using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Vùng tutorial tổng quát: khi người chơi bước vào lần đầu -> hiện gợi ý và (tuỳ chọn)
    /// hoàn thành 1 nhiệm vụ. Dùng cho các cột mốc chỉ cần "đi tới là học".
    /// </summary>
    public class KD_TutorialTrigger : KD_PlayerZoneBase
    {
        [TextArea] public string hint = "";
        public float hintDuration = 4f;
        public string completeObjectiveId = "";
        public bool completeOnEnter = true;

        private bool _fired;

        protected override void OnPlayerEnter()
        {
            if (_fired)
            {
                return;
            }

            _fired = true;

            if (!string.IsNullOrEmpty(hint))
            {
                KD_GameManager.Instance?.ShowHint(hint, hintDuration);
            }

            if (completeOnEnter && !string.IsNullOrEmpty(completeObjectiveId))
            {
                KD_GameManager.Instance?.CompleteObjective(completeObjectiveId);
            }
        }
    }
}

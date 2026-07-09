using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// TUT_LoiSuoiXoaMui: lội suối để xóa mùi. Khi người chơi vào vùng suối ->
    /// ScentRemoved = true (giảm tiếng động/bị chó đánh hơi) + hoàn thành nhiệm vụ.
    /// </summary>
    public class KD_ScentZone : KD_PlayerZoneBase
    {
        public string completeObjectiveId = "";
        [SerializeField] private string hint = "Lội qua suối để XÓA MÙI — chó nghiệp vụ khó lần theo.";

        private bool _fired;

        protected override void OnPlayerEnter()
        {
            if (PlayerStatus != null)
            {
                PlayerStatus.ScentRemoved = true;
            }

            if (_fired)
            {
                return;
            }

            _fired = true;
            KD_GameManager.Instance?.ShowHint(hint, 4f);
            if (!string.IsNullOrEmpty(completeObjectiveId))
            {
                KD_GameManager.Instance?.CompleteObjective(completeObjectiveId);
            }
        }
    }
}

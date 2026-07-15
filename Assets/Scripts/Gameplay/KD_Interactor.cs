using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Gắn trên Player. Mỗi frame quét các IInteractable trong bán kính, chọn cái gần
    /// nhất & hợp lệ, đẩy prompt lên HUD, và gọi Interact() khi bấm E.
    /// Dùng OverlapSphere nên không cần collider vật lý trên player.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_Interactor : MonoBehaviour
    {
        [SerializeField] private float interactRange = 2.4f;
        [SerializeField] private KeyCode interactKey = KeyCode.E;

        private readonly Collider[] _hits = new Collider[16];
        private IInteractable _current;

        /// <summary>Mục tiêu tương tác đang chọn (null nếu không có).</summary>
        public IInteractable Current => _current;

        private void Update()
        {
            if (KD_GameManager.Instance != null && KD_GameManager.Instance.DialogueActive)
            {
                _current = null;
                KD_GameManager.Instance.SetInteractionPrompt(null);
                return;
            }

            _current = FindBest();

            if (_current != null)
            {
                KD_GameManager.Instance?.SetInteractionPrompt(_current.Prompt);

                if (Input.GetKeyDown(interactKey))
                {
                    _current.Interact(gameObject);
                }
            }
            else
            {
                KD_GameManager.Instance?.SetInteractionPrompt(null);
            }
        }

        private IInteractable FindBest()
        {
            int count = Physics.OverlapSphereNonAlloc(
                transform.position, interactRange, _hits, ~0, QueryTriggerInteraction.Collide);

            IInteractable best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                var candidate = _hits[i].GetComponentInParent<IInteractable>();
                if (candidate == null || !candidate.CanInteract)
                {
                    continue;
                }

                float d = (candidate.Position - transform.position).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = candidate;
                }
            }

            return best;
        }
    }
}

using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Lớp nền cho mọi vùng kích hoạt theo người chơi. Tự đảm bảo có trigger collider,
    /// lọc đúng Player và gọi OnPlayerEnter/OnPlayerExit cho lớp con.
    /// </summary>
    [RequireComponent(typeof(SphereCollider))]
    public abstract class KD_PlayerZoneBase : MonoBehaviour
    {
        [SerializeField] protected float radius = 3f;

        protected KD_PlayerStatus PlayerStatus;

        protected virtual void Reset()
        {
            var sc = GetComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = radius;
        }

        protected virtual void Awake()
        {
            var sc = GetComponent<SphereCollider>();
            sc.isTrigger = true;
            if (sc.radius <= 0.01f)
            {
                sc.radius = radius;
            }
        }

        private static bool IsPlayer(Collider other)
        {
            return other.CompareTag("Player") || other.GetComponentInParent<KD_PlayerController>() != null;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsPlayer(other))
            {
                return;
            }

            if (PlayerStatus == null)
            {
                PlayerStatus = other.GetComponentInParent<KD_PlayerStatus>();
            }

            OnPlayerEnter();
        }

        private void OnTriggerExit(Collider other)
        {
            if (!IsPlayer(other))
            {
                return;
            }

            OnPlayerExit();
        }

        protected abstract void OnPlayerEnter();

        protected virtual void OnPlayerExit()
        {
        }
    }
}

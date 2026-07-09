using System;
using System.Collections.Generic;
using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Trạng thái ẩn nấp / ngụy trang của Kim Đồng, dùng chung cho AI (nhìn/nghe),
    /// HUD và các cơ chế tutorial. Gắn trên Player_KimDong.
    /// Đọc dữ liệu chuyển động từ KD_PlayerController để tính "độ ồn".
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_PlayerStatus : MonoBehaviour
    {
        [Header("Ẩn nấp / ngụy trang")]
        [Tooltip("Đang nấp trong bụi (set bởi KD_HideBush khi ngồi thấp trong vùng).")]
        public bool InBush;

        [Tooltip("Đang ngụy trang thành trâu (bật bởi KD_CowDisguise).")]
        public bool Disguised;

        [Tooltip("Đã lội suối xóa mùi (giảm bị chó/nghe phát hiện).")]
        public bool ScentRemoved;

        [Header("Bán kính gây tiếng động (m)")]
        [SerializeField] private float crouchNoise = 1.5f;
        [SerializeField] private float walkNoise = 6f;
        [SerializeField] private float runNoise = 13f;

        [Header("Nấp bụi tự động (đứng gần BẤT KỲ bụi nào + ngồi thấp)")]
        [Tooltip("Khoảng cách tính là 'đang trong bụi' quanh mỗi khóm bụi.")]
        [SerializeField] private float bushHideRadius = 2.6f;
        [SerializeField] private string hideObjectiveId = "learn_hide";

        private KD_PlayerController _controller;

        private Vector3[] _bushXZ;
        private float _bushR2;
        private bool _hideHintShown;
        private bool _hideCompleted;
        private float _scanTimer;
        private bool _nearBush;

        /// <summary>Đang ngồi thấp.</summary>
        public bool IsCrouching => _controller != null && _controller.IsCrouching;

        /// <summary>
        /// Ẩn hoàn toàn với tầm nhìn địch: nấp bụi + ngồi thấp, hoặc đang ngụy trang trâu.
        /// </summary>
        public bool IsVisuallyHidden => (InBush && IsCrouching) || Disguised;

        private void Awake()
        {
            _controller = GetComponent<KD_PlayerController>();
            _bushR2 = bushHideRadius * bushHideRadius;
        }

        private void Start()
        {
            GatherBushes();
        }

        // Gom vị trí MỌI khóm bụi trong vùng chơi để nấp ở đâu cũng tính.
        private void GatherBushes()
        {
            var list = new List<Vector3>();
            var all = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
            foreach (var t in all)
            {
                string n = t.name;
                bool isBush =
                    n.StartsWith("BR", StringComparison.OrdinalIgnoreCase) ||
                    n.IndexOf("Bush", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Bui", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isBush)
                {
                    continue;
                }

                if (t.GetComponentInChildren<Renderer>() == null)
                {
                    continue;
                }

                Vector3 p = t.position;
                if (p.x < -3f || p.x > 113f || p.z < -31f || p.z > 31f)
                {
                    continue; // bỏ bụi ngoài vùng chơi (viền/nền xa)
                }

                list.Add(p);
            }

            // Luôn thêm điểm mốc tutorial để chắc chắn có chỗ nấp hợp lệ.
            GameObject marker = GameObject.Find("TUT_NupBui");
            if (marker != null)
            {
                list.Add(marker.transform.position);
            }

            _bushXZ = list.ToArray();
        }

        private void Update()
        {
            UpdateBushHiding();
        }

        private void UpdateBushHiding()
        {
            if (_bushXZ == null || _bushXZ.Length == 0)
            {
                return;
            }

            // Quét nhẹ ~5 lần/giây (di chuyển chậm nên đủ mượt).
            _scanTimer -= Time.deltaTime;
            if (_scanTimer <= 0f)
            {
                _scanTimer = 0.2f;
                _nearBush = IsNearAnyBush();
            }

            InBush = _nearBush;

            var gm = KD_GameManager.Instance;
            if (gm == null)
            {
                return;
            }

            if (_nearBush && !_hideHintShown && !IsCrouching)
            {
                _hideHintShown = true;
                gm.ShowHint("Bụi rậm — giữ CTRL để NGỒI THẤP và ẩn mình.", 3.5f);
            }

            if (_nearBush && IsCrouching && !_hideCompleted)
            {
                _hideCompleted = true;
                gm.ShowHint("Tốt! Địch không thấy bạn khi nấp trong bụi.", 3.5f);
                if (!string.IsNullOrEmpty(hideObjectiveId))
                {
                    gm.CompleteObjective(hideObjectiveId);
                }
            }
        }

        private bool IsNearAnyBush()
        {
            Vector3 p = transform.position;
            for (int i = 0; i < _bushXZ.Length; i++)
            {
                float dx = _bushXZ[i].x - p.x;
                float dz = _bushXZ[i].z - p.z;
                if (dx * dx + dz * dz <= _bushR2)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Bán kính tiếng động hiện tại (m). Ngồi thấp rất êm, chạy rất ồn.
        /// Lội suối xóa mùi giảm thêm tiếng động (ướt, đi chậm).
        /// </summary>
        public float GetNoiseRadius()
        {
            if (_controller == null || !_controller.IsMoving)
            {
                return 0f;
            }

            float noise;
            if (_controller.IsCrouching)
            {
                noise = crouchNoise;
            }
            else if (_controller.IsRunning)
            {
                noise = runNoise;
            }
            else
            {
                noise = walkNoise;
            }

            if (ScentRemoved)
            {
                noise *= 0.7f;
            }

            return noise;
        }
    }
}

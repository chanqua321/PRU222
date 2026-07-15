using System.Collections.Generic;
using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Bộ điều phối gameplay trung tâm (singleton): danh sách nhiệm vụ, prompt tương tác,
    /// gợi ý tutorial, và tổng hợp trạng thái bị phát hiện từ mọi lính gác.
    /// HUD đọc trạng thái từ đây (pull model) nên coupling rất thấp, dễ mở rộng.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_GameManager : MonoBehaviour
    {
        public static KD_GameManager Instance { get; private set; }

        public class Objective
        {
            public string Id;
            public string Text;
            public bool Completed;
        }

        private readonly List<Objective> _objectives = new List<Objective>();
        private readonly List<KD_Guard> _guards = new List<KD_Guard>();

        // ---- Trạng thái HUD đọc ----
        public string InteractionPrompt { get; private set; }
        public string HintText { get; private set; }
        public DetectionState Detection { get; private set; } = DetectionState.Hidden;
        public float DetectionMeter { get; private set; }
        public bool MissionComplete { get; private set; }

        /// <summary>Đang trong hội thoại (KD_Dialogue) — khóa tương tác E.</summary>
        public bool DialogueActive { get; private set; }

        public void SetDialogueActive(bool active) => DialogueActive = active;

        [Header("Ẩn nấp")]
        public Transform Player;
        public Transform Spawn;

        [SerializeField] private float caughtRespawnDelay = 1.6f;

        private float _hintTimer;
        private float _caughtTimer = -1f;
        private float _chaseHintCooldown;

        // ---- Checkpoint ----
        private Vector3 _checkpoint;
        private bool _hasCheckpoint;

        // ---- Theo dõi chuyển trạng thái (bắn cue âm thanh/hiệu ứng đúng 1 lần) ----
        private DetectionState _prevDetection = DetectionState.Hidden;
        private bool _successCuePlayed;

        /// <summary>Đang trong pha "bị phát hiện" (đếm ngược trước khi respawn) — HUD/hiệu ứng đọc.</summary>
        public bool IsCaught => _caughtTimer >= 0f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (_hintTimer > 0f)
            {
                _hintTimer -= Time.deltaTime;
                if (_hintTimer <= 0f)
                {
                    HintText = null;
                }
            }

            UpdateDetection();
            UpdateCaught();
        }

        // =============================================================
        // NHIỆM VỤ
        // =============================================================

        public void RegisterObjective(string id, string text)
        {
            if (FindObjective(id) != null)
            {
                return;
            }

            _objectives.Add(new Objective { Id = id, Text = text, Completed = false });
        }

        public void CompleteObjective(string id)
        {
            Objective o = FindObjective(id);
            if (o == null || o.Completed)
            {
                return;
            }

            o.Completed = true;
            Debug.Log($"<color=#7CFC00>[NHIỆM VỤ] Hoàn thành: {o.Text}</color>");

            if (id == "collect_letter")
            {
                HideLetterWorldMarkers();
            }

            // Checkpoint nhẹ sau mỗi mốc lớn: nhận thư, nấp bụi, cải trang, lội suối, trước trạm gác...
            if (Player != null)
            {
                SetCheckpoint(Player.position);
            }

            if (AllObjectivesDone())
            {
                MissionComplete = true;
                ShowHint("HOÀN THÀNH NHIỆM VỤ!", 6f);
                if (!_successCuePlayed)
                {
                    _successCuePlayed = true;
                    KD_AudioManager.Instance?.PlaySuccess();
                }
            }
        }

        /// <summary>Ẩn cuộn thư / beacon quest thư trên map sau khi đã nhận từ cán bộ.</summary>
        public static void HideLetterWorldMarkers()
        {
            string[] names =
            {
                "WP_QUEST_NhatThuMat", "QUEST_NhatThuMat", "Scroll_Vietnam",
                "Landmark_Scroll", "Village_Landmark", "Thu",
            };
            foreach (string n in names)
            {
                GameObject go = GameObject.Find(n);
                if (go != null)
                {
                    go.SetActive(false);
                }
            }

            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (t == null)
                {
                    continue;
                }

                string n = t.name;
                if (n.IndexOf("Scroll", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    n != "ThuMat")
                {
                    continue;
                }

                // Giữ thư trên tay cán bộ (sẽ tắt riêng khi Deliver).
                if (t.GetComponentInParent<KD_LetterCourier>() != null)
                {
                    continue;
                }

                t.gameObject.SetActive(false);
            }
        }

        // =============================================================
        // CHECKPOINT
        // =============================================================

        /// <summary>Đặt điểm hồi sinh mới (giữ nguyên tiến độ nhiệm vụ đã hoàn thành).</summary>
        public void SetCheckpoint(Vector3 worldPos)
        {
            _checkpoint = worldPos;
            _hasCheckpoint = true;
        }

        public bool IsObjectiveComplete(string id)
        {
            Objective o = FindObjective(id);
            return o != null && o.Completed;
        }

        /// <summary>Nhiệm vụ hiện tại = mục chưa hoàn thành đầu tiên.</summary>
        public string CurrentObjectiveText
        {
            get
            {
                foreach (Objective o in _objectives)
                {
                    if (!o.Completed)
                    {
                        return o.Text;
                    }
                }

                return "Tất cả nhiệm vụ đã xong";
            }
        }

        /// <summary>Id nhiệm vụ hiện tại (mục chưa hoàn thành đầu tiên) — cho hệ thống chỉ đường.</summary>
        public string CurrentObjectiveId
        {
            get
            {
                foreach (Objective o in _objectives)
                {
                    if (!o.Completed)
                    {
                        return o.Id;
                    }
                }

                return null;
            }
        }

        public int CompletedCount
        {
            get
            {
                int n = 0;
                foreach (Objective o in _objectives)
                {
                    if (o.Completed)
                    {
                        n++;
                    }
                }

                return n;
            }
        }

        public int TotalObjectives => _objectives.Count;

        private Objective FindObjective(string id)
        {
            foreach (Objective o in _objectives)
            {
                if (o.Id == id)
                {
                    return o;
                }
            }

            return null;
        }

        private bool AllObjectivesDone()
        {
            if (_objectives.Count == 0)
            {
                return false;
            }

            foreach (Objective o in _objectives)
            {
                if (!o.Completed)
                {
                    return false;
                }
            }

            return true;
        }

        // =============================================================
        // PROMPT + GỢI Ý
        // =============================================================

        public void SetInteractionPrompt(string text)
        {
            InteractionPrompt = text;
        }

        public void ShowHint(string text, float duration = 4f)
        {
            HintText = text;
            _hintTimer = duration;
        }

        // =============================================================
        // PHÁT HIỆN (tổng hợp từ lính gác)
        // =============================================================

        public void RegisterGuard(KD_Guard guard)
        {
            if (!_guards.Contains(guard))
            {
                _guards.Add(guard);
            }
        }

        public void UnregisterGuard(KD_Guard guard)
        {
            _guards.Remove(guard);
        }

        private void UpdateDetection()
        {
            float max = 0f;
            bool anyAlert = false;

            for (int i = _guards.Count - 1; i >= 0; i--)
            {
                if (_guards[i] == null)
                {
                    _guards.RemoveAt(i);
                    continue;
                }

                max = Mathf.Max(max, _guards[i].DetectionMeter);
                if (_guards[i].State == AlertState.Alert || _guards[i].State == AlertState.Catching)
                {
                    anyAlert = true;
                }
            }

            DetectionMeter = max;

            // Đang trong pha bị BẮT: luôn hiện Detected — không để HUD nhảy về ẨN khi hint còn vàng.
            if (_caughtTimer >= 0f)
            {
                Detection = DetectionState.Detected;
            }
            else if (anyAlert || max >= 0.999f)
            {
                Detection = DetectionState.Detected;
            }
            else if (max > 0.15f)
            {
                Detection = DetectionState.Suspicious;
            }
            else
            {
                Detection = DetectionState.Hidden;
            }

            // Bắn cue âm thanh đúng 1 lần khi ĐỔI trạng thái (nghi ngờ / phát hiện).
            if (Detection != _prevDetection)
            {
                if (Detection == DetectionState.Suspicious && _prevDetection == DetectionState.Hidden)
                {
                    KD_AudioManager.Instance?.PlaySuspicion();
                }
                else if (Detection == DetectionState.Detected && _caughtTimer < 0f)
                {
                    KD_AudioManager.Instance?.PlayAlert();
                }

                _prevDetection = Detection;
            }
        }

        private void UpdateCaught()
        {
            if (MissionComplete)
            {
                return;
            }

            if (_chaseHintCooldown > 0f)
            {
                _chaseHintCooldown -= Time.deltaTime;
            }

            // Alert = CHASE only. Hint truy đuổi — tuyệt đối không BeginMeleeCapture ở đây.
            if (Detection == DetectionState.Detected && _caughtTimer < 0f && _chaseHintCooldown <= 0f &&
                !AnyGuardCatching())
            {
                _chaseHintCooldown = 3.2f;
                ShowHint("BỊ PHÁT HIỆN — đang bị truy đuổi… Chạy hoặc nấp bụi!", 2.8f);
            }

            if (_caughtTimer >= 0f)
            {
                _caughtTimer -= Time.deltaTime;
                if (_caughtTimer <= 0f)
                {
                    _caughtTimer = -1f;
                    RespawnPlayer();
                }
            }
        }

        private bool AnyGuardCatching()
        {
            for (int i = 0; i < _guards.Count; i++)
            {
                if (_guards[i] != null && _guards[i].State == AlertState.Catching)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Entry point capture từ KD_Guard (sau Catching + grab delay + re-validate tầm).
        /// Chỉ gọi khi lính visible đã đuổi kịp cận chiến — không gọi từ Alert/meter đầy.
        /// </summary>
        public void BeginMeleeCapture(KD_Guard capturer = null)
        {
            if (MissionComplete || _caughtTimer >= 0f)
            {
                return;
            }

            // Phải còn ít nhất một lính đang Catching + có mesh visible.
            if (!TryGetCapturingVisibleGuard(out KD_Guard who, capturer))
            {
                return;
            }

            float dist = Player != null
                ? Vector3.Distance(who.transform.position, Player.position)
                : -1f;
            Debug.Log($"[Capture] BỊ BẮT bởi '{who.name}' dist={dist:F2}m (visible mesh OK)");

            _caughtTimer = caughtRespawnDelay;
            Detection = DetectionState.Detected;
            ShowHint("BỊ BẮT! Lính đã đuổi kịp — ẩn nấp lại...", caughtRespawnDelay);
        }

        private bool TryGetCapturingVisibleGuard(out KD_Guard who, KD_Guard preferred)
        {
            who = null;
            if (preferred != null &&
                preferred.State == AlertState.Catching &&
                preferred.HasVisibleSoldierMesh &&
                preferred.isActiveAndEnabled)
            {
                who = preferred;
                return true;
            }

            for (int i = 0; i < _guards.Count; i++)
            {
                KD_Guard g = _guards[i];
                if (g == null || !g.isActiveAndEnabled)
                {
                    continue;
                }

                if (g.State == AlertState.Catching && g.HasVisibleSoldierMesh)
                {
                    who = g;
                    return true;
                }
            }

            return false;
        }

        private void RespawnPlayer()
        {
            // Xóa hint "BỊ BẮT" ngay khi respawn — tránh ẨN + chữ vàng còn sót.
            HintText = null;
            _hintTimer = 0f;
            _chaseHintCooldown = 0f;

            if (Player != null)
            {
                var pc = Player.GetComponent<KD_PlayerController>();
                if (pc != null)
                {
                    pc.SetCapturedLock(false);
                }

                Vector3 target = _hasCheckpoint
                    ? _checkpoint
                    : (Spawn != null ? Spawn.position : Player.position);

                var cc = Player.GetComponent<CharacterController>();
                if (cc != null)
                {
                    cc.enabled = false;
                }

                Player.position = target;

                if (cc != null)
                {
                    cc.enabled = true;
                }
            }

            foreach (KD_Guard g in _guards)
            {
                if (g != null)
                {
                    g.ResetToPatrol();
                }
            }

            Detection = DetectionState.Hidden;
            DetectionMeter = 0f;
            _prevDetection = DetectionState.Hidden;
        }
    }
}

using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace KimDong.Gameplay
{
    /// <summary>
    /// HUD gameplay tối giản nhưng chỉn chu, dựng hoàn toàn bằng code (không phụ thuộc
    /// scene/prefab). Đọc trạng thái từ KD_GameManager + KD_PlayerStatus mỗi frame.
    /// Gồm: nhiệm vụ + tiến độ, gợi ý tutorial, prompt tương tác, chỉ báo ngồi thấp,
    /// và trạng thái bị phát hiện (Ẩn / Nghi ngờ / Bị phát hiện) kèm thanh đo.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_GameHUD : MonoBehaviour
    {
        private enum OverlayPhase
        {
            None,
            Intro,
            Video
        }

        private Font _font;
        private KD_PlayerStatus _player;

        private Text _objectiveText;
        private Text _progressText;
        private Text _hintText;
        private Text _promptText;
        private GameObject _promptBox;
        private Text _crouchText;
        private Text _detectionText;
        private Image _detectionFill;
        private Image _detectedFlash;
        private GameObject _detectedBanner;
        private Text _detectedBannerText;
        private GameObject _guidePanel;
        private RectTransform _guideRt;
        private bool _guideVisible = true;
        private GameObject _introPanel;
        private bool _introVisible;
        private OverlayPhase _overlayPhase = OverlayPhase.None;
        private bool _mediaPlayedThisSession;
        private GameObject _videoPanel;
        private RawImage _videoRaw;
        private VideoPlayer _videoPlayer;
        private RenderTexture _videoRT;
        private bool _videoEnded;

        private GameObject _winPanel;

        private Canvas _canvas;
        private RectTransform _navRoot;
        private Image _navDot;
        private Text _navArrow;
        private Text _navDist;
        private Text _navName;
        private readonly Dictionary<string, Transform> _navTargets = new Dictionary<string, Transform>();

        private static readonly Color Safe = new Color(0.55f, 0.9f, 0.55f);
        private static readonly Color Suspicious = new Color(1f, 0.85f, 0.35f);
        private static readonly Color Danger = new Color(1f, 0.4f, 0.35f);

        private void Start()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null)
            {
                _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }

            BuildUI();

            // Mở màn hình hướng dẫn toàn diện ngay khi vào game (dừng để đọc).
            ShowIntro(true);
        }

        private void OnDisable()
        {
            // Tránh kẹt game ở trạng thái dừng nếu HUD bị hủy lúc đang mở overlay.
            if (_overlayPhase != OverlayPhase.None || _introVisible)
            {
                Time.timeScale = 1f;
            }

            StopVideoPlayback();
        }

        private void OnDestroy()
        {
            StopVideoPlayback();
            if (_videoRT != null)
            {
                _videoRT.Release();
                Destroy(_videoRT);
                _videoRT = null;
            }
        }

        private void Update()
        {
            // Overlay intro (poster nền) / video: khóa gameplay cho đến khi hoàn tất chuỗi.
            if (_overlayPhase != OverlayPhase.None)
            {
                HandleOverlayInput();
                return;
            }

            var gm = KD_GameManager.Instance;
            if (gm == null)
            {
                return;
            }

            // F1: mở lại hướng dẫn đầy đủ bất cứ lúc nào (không bắt buộc xem lại poster/video).
            if (Input.GetKeyDown(KeyCode.F1) && _introPanel != null)
            {
                ShowIntro(true);
                return;
            }

            if (Input.GetKeyDown(KeyCode.H) && _guidePanel != null)
            {
                _guideVisible = !_guideVisible;
                _guidePanel.SetActive(_guideVisible);
            }

            if (_player == null)
            {
                var go = GameObject.FindWithTag("Player");
                if (go != null)
                {
                    _player = go.GetComponent<KD_PlayerStatus>();
                }
            }

            _objectiveText.text = gm.CurrentObjectiveText;
            _progressText.text = $"Tiến độ: {gm.CompletedCount}/{Mathf.Max(1, gm.TotalObjectives)}";

            _hintText.text = gm.HintText ?? string.Empty;

            bool hasPrompt = !string.IsNullOrEmpty(gm.InteractionPrompt);
            _promptBox.SetActive(hasPrompt);
            if (hasPrompt)
            {
                _promptText.text = $"[E]  {gm.InteractionPrompt}";
            }

            bool crouch = _player != null && _player.IsCrouching;
            bool hidden = _player != null && _player.IsVisuallyHidden;
            _crouchText.gameObject.SetActive(crouch || hidden);
            if (_player != null)
            {
                if (_player.Disguised)
                {
                    _crouchText.text = "CẢI TRANG CHĂN TRÂU";
                }
                else if (hidden)
                {
                    _crouchText.text = "ĐANG ẨN NÁP";
                }
                else
                {
                    _crouchText.text = "NGỒI THẤP";
                }
            }

            // IsCaught = đã bị bắt cận chiến — tách khỏi "BỊ PHÁT HIỆN" (đang bị đuổi).
            if (gm.IsCaught)
            {
                _detectionText.text = "BỊ BẮT";
                _detectionText.color = Danger;
                _detectionFill.color = Danger;
            }
            else
            {
                switch (gm.Detection)
                {
                    case DetectionState.Hidden:
                        _detectionText.text = "ẨN";
                        _detectionText.color = Safe;
                        _detectionFill.color = Safe;
                        break;
                    case DetectionState.Suspicious:
                        _detectionText.text = "NGHI NGỜ";
                        _detectionText.color = Suspicious;
                        _detectionFill.color = Suspicious;
                        break;
                    default:
                        _detectionText.text = "BỊ PHÁT HIỆN";
                        _detectionText.color = Danger;
                        _detectionFill.color = Danger;
                        break;
                }
            }

            _detectionFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(gm.DetectionMeter), 1f);

            UpdateDetectionFeedback(gm);
            UpdateNavigation(gm);

            if (_winPanel != null && gm.MissionComplete)
            {
                if (!_winPanel.activeSelf)
                {
                    _winPanel.SetActive(true);
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }

                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    Application.Quit();
                }
            }
        }

        // Nháy đỏ + biểu ngữ khi bị phát hiện; nhịp đập thanh đo khi nghi ngờ/phát hiện.
        private void UpdateDetectionFeedback(KD_GameManager gm)
        {
            bool caught = gm.IsCaught;

            if (_detectedBanner != null && _detectedBanner.activeSelf != caught)
            {
                _detectedBanner.SetActive(caught);
            }

            if (_detectedFlash != null)
            {
                float targetA = caught ? (0.28f + 0.16f * Mathf.Sin(Time.unscaledTime * 12f)) : 0f;
                Color c = _detectedFlash.color;
                c.a = Mathf.Lerp(c.a, targetA, Time.unscaledDeltaTime * 10f);
                _detectedFlash.color = c;
            }

            if (_detectedBannerText != null)
            {
                if (caught)
                {
                    _detectedBannerText.text = "BỊ BẮT!";
                    float s = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 10f);
                    _detectedBannerText.rectTransform.localScale = new Vector3(s, s, 1f);
                }
                else if (gm.Detection == DetectionState.Detected)
                {
                    // Chase overlay — chỉ hiện banner khi caught; chữ dự phòng nếu reuse.
                    _detectedBannerText.text = "BỊ PHÁT HIỆN — ĐANG BỊ TRUY ĐUỔI";
                }
            }

            // Nhịp đập chữ trạng thái khi có nguy cơ.
            if (_detectionText != null)
            {
                float pulse = caught || gm.Detection == DetectionState.Detected
                    ? 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 10f)
                    : (gm.Detection == DetectionState.Suspicious
                        ? 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 6f)
                        : 1f);
                _detectionText.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
            }
        }

        // =============================================================
        // CHỈ ĐƯỜNG (GG Maps style)
        // =============================================================

        private void UpdateNavigation(KD_GameManager gm)
        {
            if (_navRoot == null)
            {
                return;
            }

            Camera cam = Camera.main;
            Transform target = ResolveNavTarget(gm.CurrentObjectiveId);

            if (cam == null || target == null || gm.MissionComplete)
            {
                _navRoot.gameObject.SetActive(false);
                return;
            }

            _navRoot.gameObject.SetActive(true);

            Vector3 world = target.position + Vector3.up * 1.4f;
            Vector3 sp = cam.WorldToScreenPoint(world);
            bool behind = sp.z < 0f;

            float w = Screen.width;
            float h = Screen.height;
            Vector2 center = new Vector2(w, h) * 0.5f;
            Vector2 scr = new Vector2(sp.x, sp.y);

            Vector2 dir = scr - center;
            if (behind)
            {
                dir = -dir; // sau lưng: lật hướng để mũi tên chỉ đúng
            }

            bool onScreen = !behind && sp.x >= 0f && sp.x <= w && sp.y >= 0f && sp.y <= h;

            Vector2 posPx;
            if (onScreen)
            {
                posPx = scr;
            }
            else
            {
                // Kẹp ra rìa màn hình theo hướng tới mục tiêu.
                if (dir.sqrMagnitude < 0.0001f)
                {
                    dir = Vector2.up;
                }

                dir.Normalize();
                float margin = 90f;
                float halfW = w * 0.5f - margin;
                float halfH = h * 0.5f - margin;
                float scale = Mathf.Min(
                    halfW / Mathf.Max(Mathf.Abs(dir.x), 0.0001f),
                    halfH / Mathf.Max(Mathf.Abs(dir.y), 0.0001f));
                posPx = center + dir * scale;
            }

            // Tránh đè lên bảng hướng dẫn góc dưới-phải.
            posPx = ClampNavAwayFromGuide(posPx, w, h);

            float cf = _canvas != null ? Mathf.Max(_canvas.scaleFactor, 0.0001f) : 1f;
            _navRoot.anchoredPosition = posPx / cf;

            // Mũi tên: hiện khi mục tiêu ngoài màn hình, xoay theo hướng.
            _navArrow.gameObject.SetActive(!onScreen);
            if (!onScreen)
            {
                float ang = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                _navArrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, ang);
            }

            float dist = Vector3.Distance(cam.transform.position, target.position);
            _navDist.text = $"{dist:0} m";
            _navName.text = NavName(gm.CurrentObjectiveId);
        }

        private Vector2 ClampNavAwayFromGuide(Vector2 posPx, float screenW, float screenH)
        {
            if (_guidePanel == null || !_guidePanel.activeInHierarchy || _guideRt == null || _canvas == null)
            {
                return posPx;
            }

            float cf = Mathf.Max(_canvas.scaleFactor, 0.0001f);
            // Guide neo góc dưới-phải; ước lượng vùng cấm theo kích thước panel + đệm.
            float guideW = (_guideRt.sizeDelta.x + 40f) * cf;
            float guideH = (_guideRt.sizeDelta.y + 40f) * cf;
            float left = screenW - guideW;
            float bottom = 16f * cf;

            if (posPx.x >= left && posPx.y <= bottom + guideH)
            {
                // Đẩy sang trái vùng guide (ưu tiên giữ khoảng cách tới mục tiêu).
                posPx.x = left - 24f * cf;
            }

            return posPx;
        }

        private Transform ResolveNavTarget(string objectiveId)
        {
            if (string.IsNullOrEmpty(objectiveId))
            {
                return null;
            }

            if (_navTargets.TryGetValue(objectiveId, out Transform cached) && cached != null)
            {
                return cached;
            }

            string name = objectiveId switch
            {
                "collect_letter" => "CanBo_GiaoLien",
                "learn_hide" => "TUT_NupBui",
                "learn_disguise" => "Trau",
                "remove_scent" => "TUT_LoiSuoiXoaMui",
                "reach_extraction" => "EXTRACTION_BiaRung",
                _ => null,
            };

            if (name == null)
            {
                return null;
            }

            GameObject go = GameObject.Find(name);
            Transform t = go != null ? go.transform : null;
            if (t != null)
            {
                _navTargets[objectiveId] = t;
            }

            return t;
        }

        private static string NavName(string objectiveId)
        {
            switch (objectiveId)
            {
                case "collect_letter": return "Cán bộ giao liên";
                case "learn_hide": return "Bụi rậm để nấp";
                case "learn_disguise": return "Con trâu (cải trang)";
                case "remove_scent": return "Con suối (xóa mùi)";
                case "reach_extraction": return "Bìa rừng (điểm rút)";
                default: return "Mục tiêu";
            }
        }

        // =============================================================
        // DỰNG UI
        // =============================================================

        private void BuildUI()
        {
            var canvasGo = new GameObject("HUD_Canvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            _canvas = canvas;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            RectTransform root = canvas.GetComponent<RectTransform>();

            // --- Nhiệm vụ (trên-trái) ---
            GameObject objPanel = Panel(root, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -24f), new Vector2(430f, 96f), new Color(0f, 0f, 0f, 0.45f));
            RectTransform objRt = objPanel.GetComponent<RectTransform>();
            Label(objRt, "NHIỆM VỤ", 18, TextAnchor.UpperLeft, new Color(1f, 0.85f, 0.4f),
                new Vector2(12f, -8f), new Vector2(-12f, -8f));
            _objectiveText = Label(objRt, "", 22, TextAnchor.UpperLeft, Color.white,
                new Vector2(12f, -34f), new Vector2(-12f, -34f));
            _progressText = Label(objRt, "", 15, TextAnchor.LowerLeft, new Color(0.8f, 0.85f, 0.85f),
                new Vector2(12f, 8f), new Vector2(-12f, 8f));

            // --- Trạng thái phát hiện (trên-phải) ---
            GameObject detPanel = Panel(root, new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -24f), new Vector2(260f, 70f), new Color(0f, 0f, 0f, 0.45f));
            detPanel.GetComponent<RectTransform>().pivot = new Vector2(1f, 1f);
            RectTransform detRt = detPanel.GetComponent<RectTransform>();
            _detectionText = Label(detRt, "ẨN", 24, TextAnchor.UpperCenter, Safe,
                new Vector2(8f, -6f), new Vector2(-8f, -6f));

            GameObject barBg = new GameObject("DetBarBg");
            barBg.transform.SetParent(detRt, false);
            var barBgImg = barBg.AddComponent<Image>();
            barBgImg.color = new Color(1f, 1f, 1f, 0.15f);
            RectTransform barBgRt = barBg.GetComponent<RectTransform>();
            barBgRt.anchorMin = new Vector2(0f, 0f);
            barBgRt.anchorMax = new Vector2(1f, 0f);
            barBgRt.pivot = new Vector2(0.5f, 0f);
            barBgRt.offsetMin = new Vector2(10f, 10f);
            barBgRt.offsetMax = new Vector2(-10f, 22f);

            GameObject barFill = new GameObject("DetBarFill");
            barFill.transform.SetParent(barBg.transform, false);
            _detectionFill = barFill.AddComponent<Image>();
            _detectionFill.color = Safe;
            RectTransform fillRt = barFill.GetComponent<RectTransform>();
            fillRt.anchorMin = new Vector2(0f, 0f);
            fillRt.anchorMax = new Vector2(0f, 1f);
            fillRt.pivot = new Vector2(0f, 0.5f);
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;

            // --- Gợi ý tutorial (giữa-trên) ---
            _hintText = Label(root, "", 30, TextAnchor.MiddleCenter, new Color(1f, 0.95f, 0.7f),
                Vector2.zero, Vector2.zero);
            RectTransform hintRt = _hintText.rectTransform;
            hintRt.anchorMin = new Vector2(0.5f, 1f);
            hintRt.anchorMax = new Vector2(0.5f, 1f);
            hintRt.pivot = new Vector2(0.5f, 1f);
            hintRt.sizeDelta = new Vector2(1100f, 120f);
            hintRt.anchoredPosition = new Vector2(0f, -140f);
            AddShadow(_hintText.gameObject);

            // --- Prompt tương tác (dưới-giữa) ---
            _promptBox = Panel(root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 150f), new Vector2(360f, 56f), new Color(0f, 0f, 0f, 0.6f));
            _promptBox.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 0f);
            _promptText = Label(_promptBox.GetComponent<RectTransform>(), "[E]", 22,
                TextAnchor.MiddleCenter, Color.white, new Vector2(10f, 0f), new Vector2(-10f, 0f));
            _promptBox.SetActive(false);

            // --- Chỉ báo ngồi thấp / ẩn nấp (dưới-trái) ---
            _crouchText = Label(root, "NGỒI THẤP", 20, TextAnchor.LowerLeft, new Color(0.6f, 0.9f, 1f),
                Vector2.zero, Vector2.zero);
            RectTransform crRt = _crouchText.rectTransform;
            crRt.anchorMin = new Vector2(0f, 0f);
            crRt.anchorMax = new Vector2(0f, 0f);
            crRt.pivot = new Vector2(0f, 0f);
            crRt.sizeDelta = new Vector2(320f, 40f);
            crRt.anchoredPosition = new Vector2(24f, 24f);
            AddShadow(_crouchText.gameObject);
            _crouchText.gameObject.SetActive(false);

            BuildGuide(root);
            BuildNavigation(root);
            BuildDetectedOverlay(root);
            BuildWinScreen(root);
            BuildIntro(root);
            BuildVideo(root);
        }

        // Lớp phủ khi BỊ PHÁT HIỆN: nháy đỏ toàn màn + biểu ngữ lớn.
        private void BuildDetectedOverlay(RectTransform root)
        {
            var flashGo = new GameObject("DetectedFlash");
            flashGo.transform.SetParent(root, false);
            _detectedFlash = flashGo.AddComponent<Image>();
            _detectedFlash.color = new Color(0.75f, 0.05f, 0.03f, 0f);
            _detectedFlash.raycastTarget = false;
            RectTransform frt = flashGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;

            _detectedBanner = new GameObject("DetectedBanner");
            _detectedBanner.transform.SetParent(root, false);
            RectTransform brt = _detectedBanner.AddComponent<RectTransform>();
            brt.anchorMin = new Vector2(0.5f, 0.72f);
            brt.anchorMax = new Vector2(0.5f, 0.72f);
            brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(900f, 120f);
            _detectedBannerText = Label(brt, "BỊ PHÁT HIỆN!", 64, TextAnchor.MiddleCenter,
                new Color(1f, 0.3f, 0.25f), Vector2.zero, Vector2.zero);
            AddShadow(_detectedBannerText.gameObject);
            _detectedBanner.SetActive(false);
        }

        private void BuildWinScreen(RectTransform root)
        {
            _winPanel = new GameObject("WinOverlay");
            _winPanel.transform.SetParent(root, false);
            var bg = _winPanel.AddComponent<Image>();
            bg.color = new Color(0.02f, 0.04f, 0.03f, 0.92f);
            RectTransform rt = _winPanel.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Text title = Label(rt, "HOÀN THÀNH NHIỆM VỤ!", 56, TextAnchor.MiddleCenter,
                new Color(1f, 0.88f, 0.42f), new Vector2(40f, 120f), new Vector2(-40f, 260f));
            AddShadow(title.gameObject);

            Label(rt, "Kim Đồng đã đưa thư mật an toàn tới bìa rừng.\nBước chân thầm lặng — hoàn thành xuất sắc!",
                24, TextAnchor.MiddleCenter, new Color(0.9f, 0.94f, 0.95f),
                new Vector2(40f, -40f), new Vector2(-40f, 120f));

            Label(rt, "Nhấn [Esc] để thoát.", 20, TextAnchor.MiddleCenter, new Color(0.8f, 0.85f, 0.85f),
                new Vector2(40f, -160f), new Vector2(-40f, -60f));

            _winPanel.SetActive(false);
        }

        // Chỉ đường kiểu Google Maps: điểm mốc + mũi tên hướng + khoảng cách tới mục tiêu.
        private void BuildNavigation(RectTransform root)
        {
            _navRoot = new GameObject("NavPointer").AddComponent<RectTransform>();
            _navRoot.SetParent(root, false);
            _navRoot.anchorMin = Vector2.zero;
            _navRoot.anchorMax = Vector2.zero;
            _navRoot.pivot = new Vector2(0.5f, 0.5f);
            _navRoot.sizeDelta = new Vector2(60f, 60f);

            // Mũi tên hướng (ẩn khi mục tiêu ở trong màn hình).
            _navArrow = Label(_navRoot, "➤", 46, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.3f),
                Vector2.zero, Vector2.zero);
            AddShadow(_navArrow.gameObject);

            // Vòng mốc.
            var dotGo = new GameObject("NavDot");
            dotGo.transform.SetParent(_navRoot, false);
            _navDot = dotGo.AddComponent<Image>();
            _navDot.color = new Color(1f, 0.85f, 0.3f, 0.95f);
            RectTransform dotRt = dotGo.GetComponent<RectTransform>();
            dotRt.sizeDelta = new Vector2(26f, 26f);
            dotRt.anchoredPosition = Vector2.zero;

            _navName = FixedLabel(_navRoot, "", 15, TextAnchor.MiddleCenter, new Color(1f, 0.95f, 0.8f),
                new Vector2(0f, 42f), new Vector2(220f, 28f));
            AddShadow(_navName.gameObject);
            _navName.horizontalOverflow = HorizontalWrapMode.Wrap;
            _navName.verticalOverflow = VerticalWrapMode.Overflow;
            _navName.lineSpacing = 1.15f;

            _navDist = FixedLabel(_navRoot, "", 17, TextAnchor.MiddleCenter, Color.white,
                new Vector2(0f, -36f), new Vector2(120f, 26f));
            AddShadow(_navDist.gameObject);
        }

        private void ShowIntro(bool show)
        {
            if (show)
            {
                StopVideoPlayback();
                if (_videoPanel != null)
                {
                    _videoPanel.SetActive(false);
                }

                _overlayPhase = OverlayPhase.Intro;
                _introVisible = true;
                if (_introPanel != null)
                {
                    _introPanel.SetActive(true);
                }

                if (_guidePanel != null)
                {
                    _guidePanel.SetActive(false);
                }

                Time.timeScale = 0f;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

            // Đóng intro: lần đầu → video demo; F1 sau đó → vào game luôn.
            // Poster đã là nền intro — không còn bước Next riêng chỉ để hiện poster.
            _introVisible = false;
            if (_introPanel != null)
            {
                _introPanel.SetActive(false);
            }

            if (!_mediaPlayedThisSession)
            {
                ShowVideo();
                return;
            }

            EnterGameplay();
        }

        private void HandleOverlayInput()
        {
            bool advance = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) ||
                           Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Escape);

            switch (_overlayPhase)
            {
                case OverlayPhase.Intro:
                    if (advance)
                    {
                        ShowIntro(false);
                    }
                    break;

                case OverlayPhase.Video:
                    if (advance || _videoEnded)
                    {
                        FinishMediaSequence();
                    }
                    break;
            }
        }

        private void ShowVideo()
        {
            _overlayPhase = OverlayPhase.Video;
            _videoEnded = false;

            if (_videoPanel != null)
            {
                _videoPanel.SetActive(true);
            }

            if (_guidePanel != null)
            {
                _guidePanel.SetActive(false);
            }

            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            StartVideoPlayback();
        }

        private void FinishMediaSequence()
        {
            _mediaPlayedThisSession = true;
            StopVideoPlayback();
            if (_videoPanel != null)
            {
                _videoPanel.SetActive(false);
            }

            EnterGameplay();
        }

        private void EnterGameplay()
        {
            _overlayPhase = OverlayPhase.None;
            _introVisible = false;
            if (_introPanel != null)
            {
                _introPanel.SetActive(false);
            }

            if (_guidePanel != null)
            {
                _guidePanel.SetActive(_guideVisible);
            }

            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            // Nhạc nền chỉ phát khi vào gameplay (sau intro/video), không đè lên SFX.
            KD_BGM.Instance?.StartMusic();
        }

        private void StartVideoPlayback()
        {
            if (_videoPlayer == null)
            {
                _videoEnded = true;
                return;
            }

            string url = DemoVideoUrl();
            if (string.IsNullOrEmpty(url) || !File.Exists(Path.Combine(Application.streamingAssetsPath, "Demo", "Demo.mp4")))
            {
                Debug.LogWarning("[KD_GameHUD] Không tìm thấy Demo.mp4 trong StreamingAssets/Demo — bỏ qua video.");
                _videoEnded = true;
                return;
            }

            _videoPlayer.url = url;
            _videoPlayer.Prepare();
            _videoPlayer.prepareCompleted -= OnVideoPrepared;
            _videoPlayer.prepareCompleted += OnVideoPrepared;
            _videoPlayer.loopPointReached -= OnVideoLoopPoint;
            _videoPlayer.loopPointReached += OnVideoLoopPoint;
        }

        private void OnVideoPrepared(VideoPlayer source)
        {
            if (_overlayPhase != OverlayPhase.Video)
            {
                return;
            }

            source.Play();
        }

        private void OnVideoLoopPoint(VideoPlayer source)
        {
            _videoEnded = true;
        }

        private void StopVideoPlayback()
        {
            if (_videoPlayer == null)
            {
                return;
            }

            _videoPlayer.prepareCompleted -= OnVideoPrepared;
            _videoPlayer.loopPointReached -= OnVideoLoopPoint;
            if (_videoPlayer.isPlaying)
            {
                _videoPlayer.Stop();
            }
        }

        private static string DemoVideoUrl()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Demo", "Demo.mp4");
            return "file:///" + path.Replace('\\', '/');
        }

        private static string DemoPosterPath()
        {
            return Path.Combine(Application.streamingAssetsPath, "Demo", "Poster.png");
        }

        private Texture2D LoadPosterTexture()
        {
            string path = DemoPosterPath();
            if (!File.Exists(path))
            {
                Debug.LogWarning("[KD_GameHUD] Không tìm thấy Poster.png trong StreamingAssets/Demo.");
                return null;
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes))
                {
                    Destroy(tex);
                    return null;
                }

                return tex;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[KD_GameHUD] Lỗi tải poster: " + ex.Message);
                return null;
            }
        }

        private void BuildVideo(RectTransform root)
        {
            _videoPanel = new GameObject("VideoOverlay");
            _videoPanel.transform.SetParent(root, false);
            var bg = _videoPanel.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 1f);
            RectTransform panel = _videoPanel.GetComponent<RectTransform>();
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.one;
            panel.offsetMin = Vector2.zero;
            panel.offsetMax = Vector2.zero;

            var rawGo = new GameObject("VideoRaw");
            rawGo.transform.SetParent(_videoPanel.transform, false);
            _videoRaw = rawGo.AddComponent<RawImage>();
            _videoRaw.color = Color.white;
            RectTransform rawRt = rawGo.GetComponent<RectTransform>();
            rawRt.anchorMin = Vector2.zero;
            rawRt.anchorMax = Vector2.one;
            rawRt.offsetMin = Vector2.zero;
            rawRt.offsetMax = Vector2.zero;

            _videoRT = new RenderTexture(1920, 1080, 0);
            _videoRT.Create();
            _videoRaw.texture = _videoRT;

            _videoPlayer = _videoPanel.AddComponent<VideoPlayer>();
            _videoPlayer.playOnAwake = false;
            _videoPlayer.isLooping = false;
            _videoPlayer.skipOnDrop = true;
            _videoPlayer.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            _videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            _videoPlayer.targetTexture = _videoRT;
            _videoPlayer.audioOutputMode = VideoAudioOutputMode.Direct;

            Text footer = IntroText(panel, "▶  Nhấn  [CÁCH]  /  [ENTER]  để bỏ qua hoặc tiếp tục", 22,
                TextAnchor.MiddleCenter, new Color(1f, 0.92f, 0.55f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 24f), new Vector2(-80f, 44f), wrap: false);
            AddShadow(footer.gameObject);

            _videoPanel.SetActive(false);
        }

        private void BuildIntro(RectTransform root)
        {
            _introPanel = new GameObject("IntroOverlay");
            _introPanel.transform.SetParent(root, false);
            RectTransform panel = _introPanel.AddComponent<RectTransform>();
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.one;
            panel.offsetMin = Vector2.zero;
            panel.offsetMax = Vector2.zero;

            // Poster làm nền full-screen ngay từ màn intro (không cần Next riêng).
            var bgGo = new GameObject("PosterBg");
            bgGo.transform.SetParent(_introPanel.transform, false);
            var bgImg = bgGo.AddComponent<Image>();
            bgImg.color = Color.white;
            bgImg.preserveAspect = false;
            RectTransform bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            Texture2D tex = LoadPosterTexture();
            if (tex != null)
            {
                bgImg.sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                    new Vector2(0.5f, 0.5f), 100f);
                bgImg.type = Image.Type.Simple;
            }
            else
            {
                bgImg.color = new Color(0.03f, 0.04f, 0.06f, 1f);
            }

            // Lớp tối để chữ đọc được trên poster.
            var dimGo = new GameObject("Dim");
            dimGo.transform.SetParent(_introPanel.transform, false);
            var dim = dimGo.AddComponent<Image>();
            dim.color = new Color(0.02f, 0.03f, 0.05f, 0.72f);
            dim.raycastTarget = true;
            RectTransform dimRt = dimGo.GetComponent<RectTransform>();
            dimRt.anchorMin = Vector2.zero;
            dimRt.anchorMax = Vector2.one;
            dimRt.offsetMin = Vector2.zero;
            dimRt.offsetMax = Vector2.zero;

            // Tiêu đề (trên cùng, giữa).
            Text title = IntroText(panel, "KIM ĐỒNG — BƯỚC CHÂN THẦM LẶNG", 34, TextAnchor.UpperCenter,
                new Color(1f, 0.86f, 0.42f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -22f), new Vector2(-100f, 48f), wrap: false);
            title.lineSpacing = 1.35f;
            AddShadow(title.gameObject);

            // Phụ đề nhiệm vụ.
            Text subtitle = IntroText(panel,
                "Nhiệm vụ: nhận thư mật từ cán bộ giao liên và bí mật đưa tới bìa rừng — đừng để lính phát hiện.",
                17, TextAnchor.UpperCenter, new Color(0.88f, 0.92f, 0.96f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -78f), new Vector2(-240f, 52f), wrap: true);
            subtitle.lineSpacing = 1.3f;

            // Cột trái: điều khiển.
            string controls =
                "<b>ĐIỀU KHIỂN</b>\n\n" +
                "W A S D  —  Di chuyển\n" +
                "Chuột  —  Xoay nhìn (góc nhìn thứ nhất)\n" +
                "Shift (giữ)  —  Chạy nhanh (ồn hơn, dễ bị nghe)\n" +
                "Ctrl / C (giữ)  —  Ngồi thấp, đi chậm để ẩn nấp\n" +
                "E  —  Tương tác (nhận thư, cải trang chăn trâu…)\n" +
                "Esc  —  Khóa / mở chuột\n" +
                "H  —  Ẩn / hiện bảng nhắc bên phải\n" +
                "F1  —  Mở lại hướng dẫn này\n\n" +
                "<b>THANH PHÁT HIỆN (góc trên phải)</b>\n\n" +
                "<color=#8CE68C>Xanh</color> = An toàn\n" +
                "<color=#FFD95A>Vàng</color> = Bị nghi ngờ, lính đang dò\n" +
                "<color=#FF6659>Đỏ</color> = Bị phát hiện → quay lại chốt gần nhất";
            Text leftCol = IntroText(panel, controls, 16, TextAnchor.UpperLeft, new Color(0.93f, 0.95f, 0.97f),
                new Vector2(0f, 0f), new Vector2(0.48f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(12f, -30f), new Vector2(-48f, -280f), wrap: true);
            leftCol.lineSpacing = 1.28f;

            // Cột phải: lộ trình + mẹo.
            string route =
                "<b>LỘ TRÌNH — 6 BƯỚC</b>\n\n" +
                "1. Gặp <color=#FFD95A>CÁN BỘ GIAO LIÊN</color> gần điểm xuất phát → bấm E nhận thư mật.\n" +
                "2. Men theo đường mòn, vào <color=#8CE68C>BỤI RẬM</color>, giữ Ctrl để ẩn mình khi lính nhìn tới.\n" +
                "3. Tới chỗ <color=#FFD95A>CON TRÂU</color> → bấm E để CẢI TRANG THÀNH NGƯỜI CHĂN TRÂU.\n" +
                "4. <color=#7FD3FF>LỘI QUA SUỐI</color> để XÓA MÙI (tránh bị đánh hơi).\n" +
                "5. Luồn qua <color=#FF6659>TRẠM GÁC</color>: tránh vùng nón nhìn của lính, đi vòng phía sau, ngồi thấp khi cần.\n" +
                "6. Chạy tới <color=#8CE68C>BÌA RỪNG</color> (điểm rút) → HOÀN THÀNH.\n\n" +
                "<b>MẸO ẨN NÁP</b>\n\n" +
                "• Ngồi thấp + đi chậm = ít tiếng động. Chạy = ồn.\n" +
                "• Nấp bụi rậm & ngụy trang giúp tụt thanh phát hiện.\n" +
                "• Luôn bám dòng NHIỆM VỤ (góc trên trái) để biết việc tiếp theo.";
            Text rightCol = IntroText(panel, route, 16, TextAnchor.UpperLeft, new Color(0.93f, 0.95f, 0.97f),
                new Vector2(0.52f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(-12f, -30f), new Vector2(-48f, -280f), wrap: true);
            rightCol.lineSpacing = 1.28f;

            // Chân: nhắc bắt đầu.
            Text footer = IntroText(panel, "▶  Nhấn  [CÁCH]  hoặc  [ENTER]  để xem demo / bắt đầu", 24,
                TextAnchor.MiddleCenter, new Color(1f, 0.92f, 0.55f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 28f), new Vector2(-80f, 46f), wrap: false);
            AddShadow(footer.gameObject);

            _introPanel.SetActive(false);
        }

        // Label cho màn hướng dẫn: đặt neo/pivot/kích thước tường minh + tùy chọn xuống dòng.
        private Text IntroText(RectTransform parent, string text, int size, TextAnchor anchor, Color color,
            Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta, bool wrap)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.alignment = anchor;
            t.color = color;
            t.supportRichText = true;
            t.resizeTextForBestFit = false;
            t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 1.25f;
            RectTransform rt = t.rectTransform;
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return t;
        }

        private void BuildGuide(RectTransform root)
        {
            // Góc dưới-phải — tránh vùng giữa/phải nơi marker nav thường hiện.
            _guidePanel = Panel(root, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-16f, 72f), new Vector2(340f, 380f), new Color(0f, 0f, 0f, 0.58f));
            _guideRt = _guidePanel.GetComponent<RectTransform>();
            _guideRt.pivot = new Vector2(1f, 0f);
            _guideRt.anchoredPosition = new Vector2(-16f, 72f);

            Text guideTitle = FixedLabel(_guideRt, "HƯỚNG DẪN  (H: ẩn/hiện · F1: đầy đủ)", 15,
                TextAnchor.UpperLeft, new Color(1f, 0.85f, 0.4f),
                new Vector2(0f, -18f), new Vector2(312f, 28f));
            guideTitle.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            guideTitle.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            guideTitle.rectTransform.pivot = new Vector2(0.5f, 1f);
            guideTitle.rectTransform.anchoredPosition = new Vector2(0f, -12f);
            guideTitle.rectTransform.sizeDelta = new Vector2(312f, 28f);
            guideTitle.lineSpacing = 1.2f;

            string body =
                "ĐIỀU KHIỂN\n" +
                "• W A S D — Di chuyển\n" +
                "• Chuột — Nhìn quanh\n" +
                "• Shift — Chạy nhanh\n" +
                "• Ctrl / C — Ngồi thấp (ẩn nấp)\n" +
                "• E — Tương tác (nhận thư, cải trang)\n" +
                "• Esc — Chuột · F1 — Hướng dẫn đầy đủ\n\n" +
                "CÁC BƯỚC HOÀN THÀNH\n" +
                "1. Gặp cán bộ giao liên, bấm E nhận thư.\n" +
                "2. Vào bụi rậm, giữ Ctrl để ẩn mình.\n" +
                "3. Tới chỗ trâu, bấm E cải trang chăn trâu.\n" +
                "4. Lội qua suối để xóa mùi.\n" +
                "5. Luồn qua trạm gác — tránh nón nhìn.\n" +
                "6. Chạy tới bìa rừng — HOÀN THÀNH.";

            Text guideBody = FixedLabel(_guideRt, body, 14, TextAnchor.UpperLeft,
                new Color(0.92f, 0.94f, 0.95f), new Vector2(0f, -40f), new Vector2(312f, 330f));
            guideBody.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            guideBody.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            guideBody.rectTransform.pivot = new Vector2(0.5f, 1f);
            guideBody.rectTransform.anchoredPosition = new Vector2(0f, -44f);
            guideBody.rectTransform.sizeDelta = new Vector2(312f, 320f);
            guideBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            guideBody.verticalOverflow = VerticalWrapMode.Truncate;
            guideBody.lineSpacing = 1.22f;
            guideBody.resizeTextForBestFit = false;
        }

        private Text FixedLabel(RectTransform parent, string text, int size, TextAnchor anchor,
            Color color, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.alignment = anchor;
            t.color = color;
            t.supportRichText = true;
            t.resizeTextForBestFit = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 1.2f;
            RectTransform rt = t.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return t;
        }

        private GameObject Panel(RectTransform parent, Vector2 aMin, Vector2 aMax,
            Vector2 anchoredPos, Vector2 size, Color color)
        {
            var go = new GameObject("Panel");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.pivot = new Vector2(aMin.x, aMax.y);
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;
            return go;
        }

        private Text Label(RectTransform parent, string text, int size, TextAnchor anchor,
            Color color, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.alignment = anchor;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.lineSpacing = 1.15f;
            t.resizeTextForBestFit = false;
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return t;
        }

        private static void AddShadow(GameObject go)
        {
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.7f);
            sh.effectDistance = new Vector2(2f, -2f);
        }
    }
}

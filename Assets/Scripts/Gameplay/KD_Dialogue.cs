using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Hội thoại nhẹ (2 nhân vật): panel UI dựng bằng code, Space/Enter/click sang câu tiếp,
    /// gọi callback khi hết thoại. Dùng timeScale=0 để tạm dừng gameplay.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_Dialogue : MonoBehaviour
    {
        public struct Line
        {
            public string Speaker;
            public string Text;

            public Line(string speaker, string text)
            {
                Speaker = speaker;
                Text = text;
            }
        }

        public static KD_Dialogue Instance { get; private set; }

        public bool IsActive { get; private set; }

        private Font _font;
        private GameObject _root;
        private Text _speakerText;
        private Text _bodyText;
        private Text _hintText;
        private readonly List<Line> _lines = new List<Line>();
        private int _index;
        private Action _onComplete;
        private float _prevTimeScale = 1f;
        private bool _advanceArmed;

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

            if (IsActive)
            {
                Time.timeScale = _prevTimeScale > 0.01f ? _prevTimeScale : 1f;
                if (KD_GameManager.Instance != null)
                {
                    KD_GameManager.Instance.SetDialogueActive(false);
                }
            }
        }

        /// <summary>Chạy hội thoại; nếu instance chưa có thì tự tạo.</summary>
        public static void Play(IList<Line> lines, Action onComplete = null)
        {
            if (lines == null || lines.Count == 0)
            {
                onComplete?.Invoke();
                return;
            }

            EnsureInstance().Begin(lines, onComplete);
        }

        public static KD_Dialogue EnsureInstance()
        {
            if (Instance != null)
            {
                return Instance;
            }

            var go = new GameObject("KD_Dialogue");
            return go.AddComponent<KD_Dialogue>();
        }

        private void Begin(IList<Line> lines, Action onComplete)
        {
            if (IsActive)
            {
                return;
            }

            EnsureUi();
            _lines.Clear();
            _lines.AddRange(lines);
            _index = 0;
            _onComplete = onComplete;
            IsActive = true;
            _advanceArmed = false;

            _prevTimeScale = Time.timeScale;
            if (_prevTimeScale < 0.01f)
            {
                _prevTimeScale = 1f;
            }

            Time.timeScale = 0f;
            KD_GameManager.Instance?.SetDialogueActive(true);
            KD_GameManager.Instance?.SetInteractionPrompt(null);

            _root.SetActive(true);
            ShowCurrent();
        }

        private void Update()
        {
            if (!IsActive)
            {
                return;
            }

            // Chờ 1 frame để không “nuốt” phím E vừa bấm mở thoại.
            if (!_advanceArmed)
            {
                _advanceArmed = true;
                return;
            }

            bool advance =
                Input.GetKeyDown(KeyCode.Space) ||
                Input.GetKeyDown(KeyCode.Return) ||
                Input.GetKeyDown(KeyCode.KeypadEnter) ||
                Input.GetMouseButtonDown(0);

            if (!advance)
            {
                return;
            }

            _index++;
            if (_index >= _lines.Count)
            {
                End();
            }
            else
            {
                ShowCurrent();
            }
        }

        private void ShowCurrent()
        {
            Line line = _lines[_index];
            _speakerText.text = line.Speaker;
            _bodyText.text = line.Text;
            bool last = _index >= _lines.Count - 1;
            _hintText.text = last
                ? "[Space / Enter / Click]  Kết thúc"
                : "[Space / Enter / Click]  Tiếp tục";
        }

        private void End()
        {
            IsActive = false;
            if (_root != null)
            {
                _root.SetActive(false);
            }

            Time.timeScale = _prevTimeScale > 0.01f ? _prevTimeScale : 1f;
            KD_GameManager.Instance?.SetDialogueActive(false);

            Action cb = _onComplete;
            _onComplete = null;
            _lines.Clear();
            cb?.Invoke();
        }

        private void EnsureUi()
        {
            if (_root != null)
            {
                return;
            }

            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null)
            {
                _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }

            var canvasGo = new GameObject("Dialogue_Canvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 80;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            canvasGo.AddComponent<GraphicRaycaster>();

            _root = new GameObject("DialoguePanel");
            _root.transform.SetParent(canvasGo.transform, false);
            var dim = _root.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.45f);
            var rootRt = _root.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            var box = new GameObject("Box");
            box.transform.SetParent(_root.transform, false);
            var boxImg = box.AddComponent<Image>();
            boxImg.color = new Color(0.08f, 0.1f, 0.09f, 0.92f);
            var boxRt = box.GetComponent<RectTransform>();
            boxRt.anchorMin = new Vector2(0.5f, 0f);
            boxRt.anchorMax = new Vector2(0.5f, 0f);
            boxRt.pivot = new Vector2(0.5f, 0f);
            boxRt.sizeDelta = new Vector2(920f, 210f);
            boxRt.anchoredPosition = new Vector2(0f, 48f);

            _speakerText = MakeLabel(box.transform, "Speaker", 26, TextAnchor.UpperLeft,
                new Color(1f, 0.85f, 0.4f), new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -16f), new Vector2(0f, 36f), 24f);
            _bodyText = MakeLabel(box.transform, "…", 22, TextAnchor.UpperLeft,
                new Color(0.95f, 0.96f, 0.94f), new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -58f), new Vector2(0f, 110f), 24f);
            _bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            _hintText = MakeLabel(box.transform, "", 16, TextAnchor.LowerRight,
                new Color(0.75f, 0.78f, 0.72f), new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(0f, 28f), 24f);

            _root.SetActive(false);
        }

        private Text MakeLabel(Transform parent, string text, int size, TextAnchor anchor,
            Color color, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 anchoredPos,
            Vector2 sizeDelta, float sidePad)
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
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(sizeDelta.x, sizeDelta.y);
            if (Mathf.Approximately(aMin.x, 0f) && Mathf.Approximately(aMax.x, 1f))
            {
                rt.offsetMin = new Vector2(sidePad, rt.offsetMin.y);
                rt.offsetMax = new Vector2(-sidePad, rt.offsetMax.y);
            }

            return t;
        }
    }
}

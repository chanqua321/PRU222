using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Quản lý âm thanh cue stealth (2D): nghi ngờ, báo động, phát hiện, hoàn thành.
    /// Clip sinh thủ tục (procedural) nên KHÔNG cần asset ngoài, luôn chạy được trên mọi máy.
    /// Singleton tự khởi tạo, tái sử dụng một AudioSource — nhẹ, không cấp phát mỗi frame.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_AudioManager : MonoBehaviour
    {
        public static KD_AudioManager Instance { get; private set; }

        private AudioSource _src;
        private AudioClip _suspicion;
        private AudioClip _alert;
        private AudioClip _detected;
        private AudioClip _success;

        private const int SampleRate = 44100;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null)
            {
                return;
            }

            var go = new GameObject("KD_AudioManager");
            go.AddComponent<KD_AudioManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.spatialBlend = 0f; // 2D
            _src.ignoreListenerPause = true;

            BuildClips();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void PlaySuspicion() => Play(_suspicion, 0.45f);

        public void PlayAlert() => Play(_alert, 0.7f);

        public void PlayDetected() => Play(_detected, 0.7f);

        public void PlaySuccess() => Play(_success, 0.6f);

        private void Play(AudioClip clip, float volume)
        {
            if (clip != null && _src != null)
            {
                _src.PlayOneShot(clip, volume);
            }
        }

        // =============================================================
        // SINH CLIP THỦ TỤC
        // =============================================================

        private void BuildClips()
        {
            // Nghi ngờ: một nốt "hử?" đi lên nhẹ nhàng.
            _suspicion = Sweep("KD_Suspicion", 320f, 470f, 0.20f, 0.6f);

            // Báo động: hai nốt cao gắt liền nhau (còi).
            _alert = TwoTone("KD_Alert", 760f, 1020f, 0.11f, 0.13f);

            // Bị phát hiện: nốt trầm rơi xuống ("toi rồi").
            _detected = Sweep("KD_Detected", 300f, 120f, 0.55f, 0.9f);

            // Hoàn thành: giai điệu 3 nốt đi lên vui.
            _success = Arpeggio("KD_Success", new[] { 523f, 659f, 784f }, 0.16f);
        }

        // Nốt quét tần số (sine) với bao hình mềm.
        private static AudioClip Sweep(string name, float f0, float f1, float dur, float sharp)
        {
            int n = Mathf.CeilToInt(SampleRate * dur);
            var data = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float freq = Mathf.Lerp(f0, f1, t);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float env = Mathf.Pow(1f - t, sharp) * Mathf.Min(1f, t * 12f);
                data[i] = Mathf.Sin(phase) * env * 0.8f;
            }

            return ToClip(name, data);
        }

        // Hai nốt gắt nối tiếp (còi báo động).
        private static AudioClip TwoTone(string name, float fa, float fb, float da, float db)
        {
            int na = Mathf.CeilToInt(SampleRate * da);
            int nb = Mathf.CeilToInt(SampleRate * db);
            var data = new float[na + nb];
            float phase = 0f;
            for (int i = 0; i < na; i++)
            {
                float t = (float)i / na;
                phase += 2f * Mathf.PI * fa / SampleRate;
                float env = Mathf.Min(1f, (1f - t) * 6f) * Mathf.Min(1f, t * 20f);
                data[i] = Squareish(phase) * env * 0.7f;
            }

            phase = 0f;
            for (int i = 0; i < nb; i++)
            {
                float t = (float)i / nb;
                phase += 2f * Mathf.PI * fb / SampleRate;
                float env = Mathf.Pow(1f - t, 1.2f) * Mathf.Min(1f, t * 20f);
                data[na + i] = Squareish(phase) * env * 0.7f;
            }

            return ToClip(name, data);
        }

        // Chuỗi 3 nốt đi lên (hoàn thành).
        private static AudioClip Arpeggio(string name, float[] freqs, float noteDur)
        {
            int per = Mathf.CeilToInt(SampleRate * noteDur);
            var data = new float[per * freqs.Length];
            for (int k = 0; k < freqs.Length; k++)
            {
                float phase = 0f;
                for (int i = 0; i < per; i++)
                {
                    float t = (float)i / per;
                    phase += 2f * Mathf.PI * freqs[k] / SampleRate;
                    float env = Mathf.Pow(1f - t, 1.5f) * Mathf.Min(1f, t * 16f);
                    data[k * per + i] = Mathf.Sin(phase) * env * 0.7f;
                }
            }

            return ToClip(name, data);
        }

        // Sóng "gần vuông" cho tiếng còi sắc mà không quá chói.
        private static float Squareish(float phase)
        {
            float s = Mathf.Sin(phase);
            return Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.5f);
        }

        private static AudioClip ToClip(string name, float[] data)
        {
            AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

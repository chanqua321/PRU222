using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Nhạc nền gameplay (loop 2D). AudioSource riêng — không đụng SFX của KD_AudioManager.
    /// Clip: Resources/Audio/BGM/MUSIC_MainTheme_VietnamHeroic
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_BGM : MonoBehaviour
    {
        public static KD_BGM Instance { get; private set; }

        private const string ClipResourcePath = "Audio/BGM/MUSIC_MainTheme_VietnamHeroic";
        private const float DefaultVolume = 0.32f;

        private AudioSource _src;
        private bool _started;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Instance != null)
            {
                return;
            }

            var go = new GameObject("KD_BGM");
            go.AddComponent<KD_BGM>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.loop = true;
            _src.spatialBlend = 0f;
            _src.volume = DefaultVolume;
            _src.priority = 64;
            _src.ignoreListenerPause = false;

            AudioClip clip = Resources.Load<AudioClip>(ClipResourcePath);
            if (clip == null)
            {
                Debug.LogWarning($"[KD_BGM] Không tìm thấy clip Resources/{ClipResourcePath}");
                return;
            }

            _src.clip = clip;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Bắt đầu nhạc nền sau intro/poster/video (EnterGameplay).</summary>
        public void StartMusic()
        {
            if (_src == null || _src.clip == null)
            {
                return;
            }

            if (_started && _src.isPlaying)
            {
                return;
            }

            _started = true;
            if (!_src.isPlaying)
            {
                _src.Play();
            }
        }

        public void StopMusic()
        {
            if (_src != null && _src.isPlaying)
            {
                _src.Stop();
            }

            _started = false;
        }

        public void SetVolume(float volume)
        {
            if (_src != null)
            {
                _src.volume = Mathf.Clamp01(volume);
            }
        }
    }
}

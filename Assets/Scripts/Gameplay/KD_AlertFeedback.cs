using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Phản hồi hình ảnh khi bị nghi ngờ / phát hiện: đậm vignette, rung camera nhẹ,
    /// và "giật" FOV một nhịp. Đọc trạng thái từ KD_GameManager (pull model) nên không
    /// ràng buộc chặt. Tự khởi tạo, tự tìm Volume post-processing + camera.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_AlertFeedback : MonoBehaviour
    {
        private Vignette _vignette;
        private float _vignetteBase = 0.28f;

        private Camera _cam;
        private KD_FirstPersonCamera _fpCam;
        private float _fovBase;
        private float _fovKick;

        private bool _wasCaught;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            var go = new GameObject("KD_AlertFeedback");
            go.AddComponent<KD_AlertFeedback>();
        }

        private void Start()
        {
            FindVignette();
            _cam = Camera.main;
            if (_cam != null)
            {
                _fovBase = _cam.fieldOfView;
                _fpCam = _cam.GetComponent<KD_FirstPersonCamera>();
            }
        }

        private void FindVignette()
        {
            var volumes = FindObjectsByType<Volume>(FindObjectsSortMode.None);
            foreach (Volume v in volumes)
            {
                if (v.profile != null && v.profile.TryGet(out Vignette vig))
                {
                    _vignette = vig;
                    if (vig.intensity.overrideState)
                    {
                        _vignetteBase = vig.intensity.value;
                    }
                    else
                    {
                        vig.intensity.overrideState = true;
                    }

                    vig.color.overrideState = true;
                    break;
                }
            }
        }

        private void Update()
        {
            var gm = KD_GameManager.Instance;
            if (gm == null)
            {
                return;
            }

            bool caught = gm.IsCaught;
            bool chasing = !caught && gm.Detection == DetectionState.Detected;

            // Cue mạnh khi BỊ BẮT (cận chiến), nhẹ hơn khi bắt đầu bị truy đuổi.
            if (caught && !_wasCaught)
            {
                _fovKick = 6f;
                _fpCam?.AddShake(0.16f, 0.6f);
                KD_AudioManager.Instance?.PlayDetected();
            }

            _wasCaught = caught;

            UpdateVignette(gm, caught, chasing);
            UpdateFov();
        }

        private void UpdateVignette(KD_GameManager gm, bool caught, bool chasing)
        {
            if (_vignette == null)
            {
                return;
            }

            float target;
            Color col;
            if (caught)
            {
                // Nhấp nháy đỏ khi BỊ BẮT thật.
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 12f);
                target = Mathf.Lerp(0.42f, 0.6f, pulse);
                col = new Color(0.7f, 0.05f, 0.03f);
            }
            else if (chasing)
            {
                target = _vignetteBase + 0.2f;
                col = new Color(0.55f, 0.12f, 0.05f);
            }
            else if (gm.Detection == DetectionState.Suspicious)
            {
                target = _vignetteBase + 0.12f;
                col = new Color(0.35f, 0.28f, 0.05f);
            }
            else
            {
                target = _vignetteBase;
                col = Color.black;
            }

            _vignette.intensity.value = Mathf.Lerp(_vignette.intensity.value, target, Time.unscaledDeltaTime * 8f);
            _vignette.color.value = Color.Lerp(_vignette.color.value, col, Time.unscaledDeltaTime * 8f);
        }

        private void UpdateFov()
        {
            if (_cam == null || _fovBase <= 0f)
            {
                return;
            }

            _fovKick = Mathf.Lerp(_fovKick, 0f, Time.deltaTime * 6f);
            _cam.fieldOfView = _fovBase + _fovKick;
        }
    }
}

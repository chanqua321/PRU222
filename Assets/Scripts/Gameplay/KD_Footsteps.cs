using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Tiếng bước chân biến đổi theo mặt đất (cỏ / đất / đá) lấy từ splatmap terrain.
    /// Clip sinh thủ tục (lọc nhiễu) nên không cần asset. Nhịp bước theo quãng đường đi,
    /// âm lượng theo trạng thái: ngồi thấp rất êm, chạy to hơn.
    /// Bỏ qua vùng suối (KD_WaterWade lo tiếng lội nước).
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_Footsteps : MonoBehaviour
    {
        [SerializeField] private float walkStride = 1.7f;
        [SerializeField] private float runStride = 2.4f;
        [SerializeField] private float crouchStride = 1.3f;

        [Header("Vùng suối cần bỏ qua (để KD_WaterWade lo tiếng nước)")]
        [SerializeField] private float streamX = 58f;
        [SerializeField] private float streamHalfWidth = 4.5f;

        private KD_PlayerController _controller;
        private CharacterController _cc;
        private Terrain _terrain;
        private TerrainData _tData;

        private AudioSource _src;
        private AudioClip _grass;
        private AudioClip _dirt;
        private AudioClip _rock;

        private Vector3 _lastStepPos;
        private const int SampleRate = 44100;

        private void Start()
        {
            _controller = GetComponent<KD_PlayerController>();
            _cc = GetComponent<CharacterController>();
            _terrain = Terrain.activeTerrain;
            _tData = _terrain != null ? _terrain.terrainData : null;
            _lastStepPos = transform.position;

            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.spatialBlend = 0.4f;
            _src.minDistance = 2f;
            _src.maxDistance = 25f;

            _grass = NoiseStep("KD_StepGrass", 0.09f, 0.25f, 0.7f);
            _dirt = NoiseStep("KD_StepDirt", 0.10f, 0.5f, 0.5f);
            _rock = NoiseStep("KD_StepRock", 0.07f, 0.9f, 0.35f);
        }

        private void Update()
        {
            if (_controller == null || !_controller.IsMoving)
            {
                _lastStepPos = transform.position;
                return;
            }

            // Không phát khi đang bay/nhảy (chân chưa chạm đất) — tránh "bước trên không".
            if (_cc != null && !_cc.isGrounded)
            {
                return;
            }

            float stride = _controller.IsCrouching ? crouchStride
                : (_controller.IsRunning ? runStride : walkStride);

            Vector3 p = transform.position;
            float dx = p.x - _lastStepPos.x;
            float dz = p.z - _lastStepPos.z;
            if (dx * dx + dz * dz < stride * stride)
            {
                return;
            }

            _lastStepPos = p;

            if (Mathf.Abs(p.x - streamX) <= streamHalfWidth)
            {
                return; // trong suối -> để KD_WaterWade phát tiếng lội nước
            }

            AudioClip clip = PickSurfaceClip(p);
            float vol = _controller.IsCrouching ? 0.22f : (_controller.IsRunning ? 0.6f : 0.4f);
            _src.pitch = Random.Range(0.92f, 1.08f);
            _src.PlayOneShot(clip, vol);
        }

        private AudioClip PickSurfaceClip(Vector3 worldPos)
        {
            if (_tData == null || _tData.terrainLayers == null || _tData.terrainLayers.Length == 0)
            {
                return _dirt;
            }

            Vector3 local = worldPos - _terrain.transform.position;
            int mx = Mathf.Clamp(
                Mathf.RoundToInt(local.x / _tData.size.x * (_tData.alphamapWidth - 1)),
                0, _tData.alphamapWidth - 1);
            int mz = Mathf.Clamp(
                Mathf.RoundToInt(local.z / _tData.size.z * (_tData.alphamapHeight - 1)),
                0, _tData.alphamapHeight - 1);

            float[,,] maps = _tData.GetAlphamaps(mx, mz, 1, 1);
            int best = 0;
            float bestW = -1f;
            int layers = maps.GetLength(2);
            for (int l = 0; l < layers; l++)
            {
                if (maps[0, 0, l] > bestW)
                {
                    bestW = maps[0, 0, l];
                    best = l;
                }
            }

            string layerName = best < _tData.terrainLayers.Length && _tData.terrainLayers[best] != null
                ? _tData.terrainLayers[best].name.ToLowerInvariant()
                : "";

            if (layerName.Contains("rock") || layerName.Contains("stone") ||
                layerName.Contains("da") || layerName.Contains("cliff") || layerName.Contains("path") ||
                layerName.Contains("duong"))
            {
                return _rock;
            }

            if (layerName.Contains("grass") || layerName.Contains("co") || layerName.Contains("moss") ||
                layerName.Contains("meadow"))
            {
                return _grass;
            }

            return _dirt; // đất/bùn mặc định
        }

        // Bước chân = một cú "bụp" nhiễu lọc, độ sáng thay đổi theo mặt đất.
        private static AudioClip NoiseStep(string name, float dur, float brightness, float decay)
        {
            int n = Mathf.CeilToInt(SampleRate * dur);
            var data = new float[n];
            float prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float white = Random.Range(-1f, 1f);
                // Lọc thông thấp đơn giản: brightness cao -> giữ nhiều tần số cao (đá/sỏi).
                prev = Mathf.Lerp(prev, white, brightness);
                float env = Mathf.Pow(1f - t, 1f + decay * 6f);
                data[i] = prev * env * 0.9f;
            }

            AudioClip clip = AudioClip.Create(name, n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

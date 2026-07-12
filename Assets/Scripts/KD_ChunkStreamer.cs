using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Streaming theo khoảng cách: chỉ bật renderer vật thể GẦN người chơi, ẩn cái ở xa
/// (đằng nào cũng bị sương/fog che) -> giảm tri/draw-call mỗi frame, chống lag.
/// Đi tới đâu, vật thể vùng đó "hiện dần" (fade-in bằng scale grow) cho mượt mắt.
///
/// KHÔNG cull: terrain, núi xa, rừng nền backdrop, nước, đèn, VFX (để chân trời không trống).
/// Tự cài khi bấm Play (RuntimeInitializeOnLoadMethod) — không cần đặt sẵn / không cần menu.
/// </summary>
public class KD_ChunkStreamer : MonoBehaviour
{
    [Header("Mục tiêu")]
    [SerializeField] private Transform player;
    [SerializeField] private string playerName = "Player_KimDong";

    [Header("Bán kính streaming (m)")]
    [SerializeField] private float showRadius = 48f;   // trong vòng này: hiện
    [SerializeField] private float hideRadius = 62f;    // ngoài vòng này: ẩn (đệm chống nhấp nháy)

    [Header("Fade-in / Fade-out")]
    [SerializeField] private bool useFade = true;
    [SerializeField] private float fadeDuration = 0.45f; // giây
    [SerializeField] private float startScale = 0.55f;   // scale lúc bắt đầu hiện

    [Header("Nhịp quét khoảng cách")]
    [SerializeField] private float interval = 0.5f;

    [Header("Gom renderer từ các nhóm này (dưới root map)")]
    [SerializeField]
    private string[] cullGroups =
    {
        "Zone1_LangNaMa", "Zone2_DuongMonAnNap", "Zone3_DongCoNguyTrang",
        "Zone4_ConSuoiCauGo", "Zone5_TramGacDich", "Bien_RungVaVachDa",
        "AAA_WorldDressing", "ThamThucVat_Foliage", "ChiTiet_NenRung", "Landmark",
        "Polish_Detail",
    };

    private Renderer[] _rends = System.Array.Empty<Renderer>();
    private Transform[] _tf = System.Array.Empty<Transform>();
    private Vector3[] _pos = System.Array.Empty<Vector3>();
    private Vector3[] _baseScale = System.Array.Empty<Vector3>();
    private float[] _fade = System.Array.Empty<float>();      // 0 = ẩn hẳn, 1 = hiện đủ
    private byte[] _target = System.Array.Empty<byte>();     // đích mong muốn: 0 hoặc 1
    private readonly List<int> _fading = new List<int>();
    private float _timer;
    private bool _running;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        // PlayerProximityStreamer replaces this for Level1_Realistic (~40m band).
        if (FindFirstObjectByType<PlayerProximityStreamer>() != null)
        {
            return;
        }

        if (FindFirstObjectByType<KD_ChunkStreamer>() != null)
        {
            return;
        }

        var go = new GameObject("ChunkStreamer (auto)");
        go.AddComponent<KD_ChunkStreamer>();
    }

    private void OnEnable()
    {
        _running = true;
        _timer = 0f;
        if (Application.isPlaying && (_rends == null || _rends.Length == 0))
        {
            if (player == null)
            {
                GameObject p = GameObject.Find(playerName);
                if (p != null)
                {
                    player = p.transform;
                }
            }

            Collect();
            InitVisibility();
        }
    }

    private void OnDisable()
    {
        _running = false;
        _fading.Clear();
#if UNITY_EDITOR
        // Exiting Play Mode: Unity restores edit-mode snapshot — skip heavy re-enable.
        if (Application.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            ReleaseCaches();
            return;
        }
#endif
        // Mid-play disable: keep caches for cheap re-enable.
    }

    private void ReleaseCaches()
    {
        _rends = System.Array.Empty<Renderer>();
        _tf = System.Array.Empty<Transform>();
        _pos = System.Array.Empty<Vector3>();
        _baseScale = System.Array.Empty<Vector3>();
        _fade = System.Array.Empty<float>();
        _target = System.Array.Empty<byte>();
        _fading.Clear();
    }

    private void Start()
    {
        if (player == null)
        {
            GameObject p = GameObject.Find(playerName);
            if (p != null)
            {
                player = p.transform;
            }
        }

        Collect();
        InitVisibility();
    }

    private void Collect()
    {
        var rends = new List<Renderer>();
        foreach (string g in cullGroups)
        {
            GameObject grp = GameObject.Find(g);
            if (grp == null)
            {
                continue;
            }

            foreach (var r in grp.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer)
                {
                    continue;
                }

                // Renderer nào do LODGroup quản lý thì để LODGroup + Occlusion Culling lo,
                // streamer KHÔNG động vào (tránh tranh chấp bật/tắt renderer).
                if (r.GetComponentInParent<LODGroup>() != null)
                {
                    continue;
                }

                rends.Add(r);
            }
        }

        int n = rends.Count;
        _rends = rends.ToArray();
        _tf = new Transform[n];
        _pos = new Vector3[n];
        _baseScale = new Vector3[n];
        _fade = new float[n];
        _target = new byte[n];

        for (int i = 0; i < n; i++)
        {
            _tf[i] = _rends[i].transform;
            _pos[i] = _rends[i].bounds.center;
            _baseScale[i] = _tf[i].localScale;
        }
    }

    private void InitVisibility()
    {
        if (_rends == null || _rends.Length == 0)
        {
            return;
        }

        Vector3 pp = player != null ? player.position : transform.position;
        float showSq = showRadius * showRadius;

        for (int i = 0; i < _rends.Length; i++)
        {
            Vector3 d = _pos[i] - pp;
            d.y = 0f;
            bool show = d.sqrMagnitude <= showSq;

            _target[i] = (byte)(show ? 1 : 0);
            _fade[i] = show ? 1f : 0f;
            _rends[i].enabled = show;

            if (show)
            {
                _tf[i].localScale = _baseScale[i];
            }
        }
    }

    private void Update()
    {
        if (!_running || player == null || _rends == null || _rends.Length == 0)
        {
            return;
        }

        _timer += Time.deltaTime;
        if (_timer >= interval)
        {
            _timer = 0f;
            ScanDistance();
        }

        if (useFade)
        {
            StepFades();
        }
    }

    private void ScanDistance()
    {
        Vector3 pp = player.position;
        float showSq = showRadius * showRadius;
        float hideSq = hideRadius * hideRadius;

        for (int i = 0; i < _rends.Length; i++)
        {
            if (_rends[i] == null)
            {
                continue;
            }

            Vector3 d = _pos[i] - pp;
            d.y = 0f;
            float sq = d.sqrMagnitude;

            byte want = _target[i];
            if (sq <= showSq)
            {
                want = 1;
            }
            else if (sq >= hideSq)
            {
                want = 0;
            }

            if (want == _target[i])
            {
                continue;
            }

            _target[i] = want;

            if (!useFade)
            {
                _fade[i] = want;
                _rends[i].enabled = want == 1;
                _tf[i].localScale = _baseScale[i];
                continue;
            }

            if (want == 1)
            {
                _rends[i].enabled = true;
            }

            if (!_fading.Contains(i))
            {
                _fading.Add(i);
            }
        }
    }

    private void StepFades()
    {
        if (_fading.Count == 0)
        {
            return;
        }

        float step = Time.deltaTime / Mathf.Max(0.01f, fadeDuration);

        for (int k = _fading.Count - 1; k >= 0; k--)
        {
            int i = _fading[k];
            if (_rends[i] == null)
            {
                _fading.RemoveAt(k);
                continue;
            }

            float goal = _target[i];
            _fade[i] = Mathf.MoveTowards(_fade[i], goal, step);

            float e = Mathf.SmoothStep(0f, 1f, _fade[i]);
            _tf[i].localScale = _baseScale[i] * Mathf.Lerp(startScale, 1f, e);

            if (Mathf.Approximately(_fade[i], goal))
            {
                if (goal <= 0f)
                {
                    _rends[i].enabled = false;
                    _tf[i].localScale = _baseScale[i];
                }

                _fading.RemoveAt(k);
            }
        }
    }
}

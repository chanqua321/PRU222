using UnityEngine;

/// <summary>
/// Hiệu ứng lội suối: khi người chơi đi trong dải nước (quanh mặt phẳng Stream_Water),
/// bắn tia nước / gợn nhỏ ở chân + phát tiếng bì bõm. Tự dựng ParticleSystem + AudioSource
/// và clip tiếng nước procedural lúc runtime (không cần asset ngoài). Chỉ là hiệu ứng —
/// KHÔNG đụng cơ chế xóa mùi / trigger.
/// Gắn lên Stream_Water.
/// </summary>
public class KD_WaterWade : MonoBehaviour
{
    [SerializeField] private float streamX = 58f;
    [SerializeField] private float halfWidth = 3.8f;
    [SerializeField] private float vertTolerance = 1.3f;
    [SerializeField] private string playerName = "Player_KimDong";

    private Transform _player;
    private float _waterY;
    private Vector3 _prevPlayerPos;
    private float _stepTimer;
    private ParticleSystem _splash;
    private AudioSource _audio;
    private AudioClip _stepClip;

    private void Start()
    {
        _waterY = transform.position.y;

        GameObject p = GameObject.FindWithTag("Player") ?? GameObject.Find(playerName);
        if (p != null)
        {
            _player = p.transform;
            _prevPlayerPos = _player.position;
        }

        BuildSplash();
        BuildAudio();
    }

    private void BuildSplash()
    {
        var go = new GameObject("WadeSplash");
        go.transform.SetParent(transform, false);
        _splash = go.AddComponent<ParticleSystem>();
        _splash.Stop();

        var main = _splash.main;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = 0.5f;
        main.startSpeed = 1.7f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.09f);
        main.gravityModifier = 1.1f;
        main.startColor = new Color(0.85f, 0.92f, 0.98f, 0.85f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;

        var emission = _splash.emission;
        emission.enabled = false; // chỉ bắn theo bước (Emit thủ công)

        var shape = _splash.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = 0.18f;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null)
        {
            sh = Shader.Find("Sprites/Default");
        }

        var mat = new Material(sh);
        mat.color = new Color(0.9f, 0.95f, 1f, 0.9f);
        renderer.material = mat;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
    }

    private void BuildAudio()
    {
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.spatialBlend = 1f;
        _audio.minDistance = 3f;
        _audio.maxDistance = 22f;
        _audio.volume = 0.5f;
        _stepClip = MakeSplashClip();
    }

    private static AudioClip MakeSplashClip()
    {
        const int sr = 44100;
        const float dur = 0.22f;
        int n = (int)(sr * dur);
        var data = new float[n];
        var rnd = new System.Random();
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n;
            float env = Mathf.Exp(-t * 16f) * (1f - t);
            data[i] = (float)(rnd.NextDouble() * 2.0 - 1.0) * env * 0.6f;
        }

        // Lọc thô (trung bình trượt) cho tiếng "bõm" đục thay vì nhiễu chói.
        for (int i = 2; i < n; i++)
        {
            data[i] = (data[i] + data[i - 1] + data[i - 2]) / 3f;
        }

        var clip = AudioClip.Create("WaterStep", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void Update()
    {
        if (_player == null)
        {
            var p = GameObject.FindWithTag("Player") ?? GameObject.Find(playerName);
            if (p == null)
            {
                return;
            }

            _player = p.transform;
            _prevPlayerPos = _player.position;
        }

        Vector3 pos = _player.position;
        float speed = (pos - _prevPlayerPos).magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
        _prevPlayerPos = pos;

        bool inStream = Mathf.Abs(pos.x - streamX) <= halfWidth &&
                        Mathf.Abs(pos.y - _waterY) <= vertTolerance;

        if (!inStream || speed < 0.6f)
        {
            _stepTimer = 0f;
            return;
        }

        _stepTimer -= Time.deltaTime;
        if (_stepTimer <= 0f)
        {
            EmitStep(pos, speed);
            _stepTimer = Mathf.Clamp(0.5f - speed * 0.05f, 0.22f, 0.5f);
        }
    }

    private void EmitStep(Vector3 playerPos, float speed)
    {
        if (_splash != null)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = new Vector3(playerPos.x, _waterY + 0.03f, playerPos.z),
            };
            _splash.Emit(ep, Mathf.Clamp(4 + (int)(speed * 2f), 4, 14));
        }

        if (_audio != null && _stepClip != null)
        {
            _audio.pitch = Random.Range(0.9f, 1.2f);
            _audio.PlayOneShot(_stepClip, Mathf.Clamp01(0.35f + speed * 0.05f));
        }
    }
}

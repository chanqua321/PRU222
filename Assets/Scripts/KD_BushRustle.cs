using UnityEngine;

/// <summary>
/// Hiệu ứng "xào xạc" nhẹ khi người chơi BƯỚC VÀO / RA khỏi khóm bụi nấp:
/// tạm thời tăng biên độ + tốc độ đung đưa của các KD_WindSway con trong khóm rồi tắt dần.
/// Không ảnh hưởng cơ chế ẩn nấp (chỉ là hiệu ứng hình ảnh).
/// </summary>
public class KD_BushRustle : MonoBehaviour
{
    [SerializeField] private float radius = 3f;
    [SerializeField] private float rustleAmount = 0.30f;
    [SerializeField] private float rustleSpeed = 6f;
    [SerializeField] private float decay = 2.2f;
    [SerializeField] private string playerName = "Player_KimDong";

    private Transform _player;
    private KD_WindSway[] _sways;
    private float[] _baseAmount;
    private float[] _baseSpeed;
    private bool _inside;
    private float _pulse;

    private void Start()
    {
        GameObject p = GameObject.FindWithTag("Player") ?? GameObject.Find(playerName);
        if (p != null)
        {
            _player = p.transform;
        }

        _sways = GetComponentsInChildren<KD_WindSway>(true);
        _baseAmount = new float[_sways.Length];
        _baseSpeed = new float[_sways.Length];
        for (int i = 0; i < _sways.Length; i++)
        {
            _baseAmount[i] = _sways[i].swayAmount;
            _baseSpeed[i] = _sways[i].swaySpeed;
        }
    }

    private void Update()
    {
        if (_player == null || _sways == null || _sways.Length == 0)
        {
            return;
        }

        float dx = _player.position.x - transform.position.x;
        float dz = _player.position.z - transform.position.z;
        bool now = dx * dx + dz * dz <= radius * radius;
        if (now != _inside)
        {
            _inside = now;
            _pulse = 1f; // vào hoặc ra đều xào xạc
        }

        if (_pulse <= 0f)
        {
            return;
        }

        _pulse = Mathf.Max(0f, _pulse - Time.deltaTime * decay);
        for (int i = 0; i < _sways.Length; i++)
        {
            if (_sways[i] == null)
            {
                continue;
            }

            _sways[i].swayAmount = _baseAmount[i] + rustleAmount * _pulse;
            _sways[i].swaySpeed = _baseSpeed[i] + rustleSpeed * _pulse;
        }
    }
}

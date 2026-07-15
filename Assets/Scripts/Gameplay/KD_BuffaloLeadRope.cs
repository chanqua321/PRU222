using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Dây dắt trâu: LineRenderer từ tay/eo Kim Đồng tới mũi/đầu trâu khi đang cải trang chăn trâu.
    /// Ẩn khi chưa cải trang hoặc buffalo inactive.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_BuffaloLeadRope : MonoBehaviour
    {
        [SerializeField] private int segments = 8;
        [SerializeField] private float sag = 0.45f;
        [SerializeField] private float ropeWidth = 0.035f;
        [SerializeField] private Vector3 playerHandOffset = new Vector3(0.22f, 0.95f, 0.28f);
        [SerializeField] private Vector3 buffaloNoseLocal = new Vector3(0f, 1.15f, 0.95f);

        private LineRenderer _line;
        private Transform _player;
        private KD_PlayerStatus _status;
        private Renderer _buffaloRenderer;
        private bool _noseCached;
        private Vector3 _noseLocal;

        private void Awake()
        {
            EnsureLine();
        }

        private void Start()
        {
            CachePlayer();
            _buffaloRenderer = GetComponentInChildren<Renderer>();
            CacheNoseLocal();
            SetVisible(false);
        }

        private void LateUpdate()
        {
            if (_player == null || _status == null)
            {
                CachePlayer();
            }

            bool herding = _status != null && _status.Disguised && isActiveAndEnabled && gameObject.activeInHierarchy;
            SetVisible(herding);
            if (!herding)
            {
                return;
            }

            Vector3 hand = _player.TransformPoint(playerHandOffset);
            Vector3 nose = transform.TransformPoint(_noseLocal);
            UpdateCurve(hand, nose);
        }

        private void CachePlayer()
        {
            GameObject p = GameObject.FindWithTag("Player") ?? GameObject.Find("Player_KimDong");
            if (p == null)
            {
                return;
            }

            _player = p.transform;
            _status = p.GetComponent<KD_PlayerStatus>();
        }

        private void CacheNoseLocal()
        {
            if (_noseCached)
            {
                return;
            }

            if (_buffaloRenderer != null)
            {
                Bounds b = _buffaloRenderer.bounds;
                Vector3 worldNose = b.center
                    + transform.forward * (b.extents.z * 0.9f)
                    + Vector3.up * (b.extents.y * 0.35f);
                _noseLocal = transform.InverseTransformPoint(worldNose);
            }
            else
            {
                _noseLocal = buffaloNoseLocal;
            }

            _noseCached = true;
        }

        private void EnsureLine()
        {
            if (_line != null)
            {
                return;
            }

            var go = new GameObject("LeadRope");
            go.transform.SetParent(transform, false);
            _line = go.AddComponent<LineRenderer>();
            _line.positionCount = Mathf.Max(3, segments + 1);
            _line.startWidth = ropeWidth;
            _line.endWidth = ropeWidth * 0.85f;
            _line.numCapVertices = 4;
            _line.numCornerVertices = 2;
            _line.useWorldSpace = true;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.material = CreateRopeMaterial();
            _line.startColor = new Color(0.42f, 0.26f, 0.12f, 1f);
            _line.endColor = new Color(0.35f, 0.2f, 0.08f, 1f);
        }

        private static Material CreateRopeMaterial()
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Color");
            }

            if (shader == null)
            {
                shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended Premultiply");
            }

            var mat = new Material(shader);
            mat.color = new Color(0.4f, 0.24f, 0.1f, 1f);
            return mat;
        }

        private void UpdateCurve(Vector3 a, Vector3 b)
        {
            int n = _line.positionCount;
            Vector3 mid = (a + b) * 0.5f;
            mid.y -= sag;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                // Quadratic Bezier: (1-t)^2 A + 2(1-t)t Mid + t^2 B
                float u = 1f - t;
                Vector3 p = (u * u * a) + (2f * u * t * mid) + (t * t * b);
                _line.SetPosition(i, p);
            }
        }

        private void SetVisible(bool visible)
        {
            if (_line != null)
            {
                _line.enabled = visible;
            }
        }
    }
}

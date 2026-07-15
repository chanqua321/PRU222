using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// "Dắt trâu": khi Kim Đồng đã cải trang thành người chăn trâu, con trâu đi theo
    /// người chơi ở một khoảng cách nhất định (đứng gặm cỏ khi chưa cải trang).
    /// Trâu bám đất theo terrain, xoay mặt theo hướng đi, có nhịp lắc nhẹ giả bước.
    /// </summary>
    public class KD_BuffaloFollower : MonoBehaviour
    {
        [SerializeField] private float followDistance = 3.5f;
        [SerializeField] private float speed = 2.4f;
        [SerializeField] private float turnSpeed = 160f;
        [SerializeField] private float stopBuffer = 0.4f;

        private Transform _player;
        private KD_PlayerStatus _status;
        private Terrain _terrain;
        private float _pivotToFeet;
        private float _bobTimer;
        private Renderer _renderer;

        private void Start()
        {
            GameObject p = GameObject.FindWithTag("Player") ?? GameObject.Find("Player_KimDong");
            if (p != null)
            {
                _player = p.transform;
                _status = p.GetComponent<KD_PlayerStatus>();
            }

            _terrain = Terrain.activeTerrain;
            _renderer = GetComponentInChildren<Renderer>();
            CachePivotToFeet();
            SnapToGround(0f);
        }

        private void Update()
        {
            if (_player == null || _status == null || !_status.Disguised)
            {
                // Idle: keep feet planted (fixes float if scene pivot was wrong).
                SnapToGround(0f);
                return;
            }

            Vector3 to = _player.position - transform.position;
            to.y = 0f;
            float dist = to.magnitude;

            bool walking = false;
            if (dist > followDistance + stopBuffer)
            {
                Vector3 dir = to / Mathf.Max(dist, 0.0001f);
                Vector3 goal = _player.position - dir * followDistance;
                Vector3 next = Vector3.MoveTowards(
                    transform.position,
                    new Vector3(goal.x, transform.position.y, goal.z),
                    speed * Time.deltaTime);

                walking = (next - transform.position).sqrMagnitude > 1e-6f;
                transform.position = next;

                Quaternion look = Quaternion.LookRotation(dir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, look, turnSpeed * Time.deltaTime);
            }

            float bob = 0f;
            if (walking)
            {
                _bobTimer += Time.deltaTime * 6f;
                bob = Mathf.Abs(Mathf.Sin(_bobTimer)) * 0.06f;
            }

            SnapToGround(bob);
        }

        private void CachePivotToFeet()
        {
            if (_renderer == null)
            {
                _renderer = GetComponentInChildren<Renderer>();
            }

            if (_renderer != null)
            {
                _pivotToFeet = transform.position.y - _renderer.bounds.min.y;
            }
            else
            {
                _pivotToFeet = 0f;
            }
        }

        private void SnapToGround(float bob)
        {
            if (_renderer == null)
            {
                CachePivotToFeet();
            }

            float ground = GroundY(transform.position.x, transform.position.z);
            // Keep pivot-to-feet offset so bounds.min.y sits on terrain (+ optional walk bob).
            Vector3 pos = transform.position;
            pos.y = ground + _pivotToFeet + bob;
            transform.position = pos;
        }

        private float GroundY(float x, float z)
        {
            if (_terrain != null)
            {
                return _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y;
            }

            return 0f;
        }
    }
}

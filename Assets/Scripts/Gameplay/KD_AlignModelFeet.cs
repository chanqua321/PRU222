using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Bám chân xuống Terrain thật (không dựa collider ẩn). Canh mesh theo xương chân /
    /// bounds, đồng thời kéo CharacterController xuống đúng mặt đất.
    /// </summary>
    [DisallowMultipleComponent]
    public class KD_AlignModelFeet : MonoBehaviour
    {
        [SerializeField] private Transform model;
        [SerializeField] private float footClearance = -0.02f; // chân hơi cắm vào đất — hết nổi
        [SerializeField] private float maxSnap = 2.5f;

        private CharacterController _cc;
        private SkinnedMeshRenderer _smr;
        private Transform[] _footBones;

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            ResolveModel();
            CacheFeet();
        }

        private void ResolveModel()
        {
            if (model != null)
            {
                return;
            }

            for (int i = 0; i < transform.childCount; i++)
            {
                Transform c = transform.GetChild(i);
                if (c.GetComponentInChildren<SkinnedMeshRenderer>() != null ||
                    c.GetComponentInChildren<Animator>() != null)
                {
                    model = c;
                    break;
                }
            }

            if (model == null && transform.childCount > 0)
            {
                model = transform.GetChild(0);
            }
        }

        private void CacheFeet()
        {
            if (model == null)
            {
                return;
            }

            _smr = model.GetComponentInChildren<SkinnedMeshRenderer>();
            if (_smr != null)
            {
                _smr.updateWhenOffscreen = true;
            }

            var feet = new System.Collections.Generic.List<Transform>(4);
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (n.Contains("foot") || n.Contains("toe") || n.Contains("ankle"))
                {
                    feet.Add(t);
                }
            }

            _footBones = feet.Count > 0 ? feet.ToArray() : null;
        }

        private void LateUpdate()
        {
            if (_cc == null)
            {
                return;
            }

            float ground = GroundY(transform.position.x, transform.position.z);
            float ccBottom = transform.position.y + _cc.center.y - _cc.height * 0.5f;
            float gap = ccBottom - ground;

            // Kéo cả nhân vật xuống nếu đang lơ lửng trên Terrain (collider ẩn / spawn lệch).
            if (gap > 0.03f && gap < maxSnap)
            {
                Vector3 p = transform.position;
                float targetY = ground - _cc.center.y + _cc.height * 0.5f;
                _cc.enabled = false;
                p.y = targetY;
                transform.position = p;
                _cc.enabled = true;
                ccBottom = ground;
            }

            if (model == null)
            {
                ResolveModel();
                CacheFeet();
                if (model == null)
                {
                    return;
                }
            }

            float footY = MeasureFootY();
            float want = ground + footClearance;
            float delta = want - footY;
            if (Mathf.Abs(delta) > 0.0005f && Mathf.Abs(delta) < maxSnap)
            {
                model.position += Vector3.up * delta;
            }
        }

        private float MeasureFootY()
        {
            float minY = float.PositiveInfinity;
            if (_footBones != null)
            {
                for (int i = 0; i < _footBones.Length; i++)
                {
                    if (_footBones[i] != null)
                    {
                        minY = Mathf.Min(minY, _footBones[i].position.y);
                    }
                }
            }

            if (!float.IsPositiveInfinity(minY))
            {
                // Xương chân thường ở mắt cá — trừ thêm ~3cm tới lòng bàn chân.
                return minY - 0.03f;
            }

            if (_smr != null)
            {
                return _smr.bounds.min.y;
            }

            var rs = model.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0)
            {
                return transform.position.y;
            }

            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++)
            {
                b.Encapsulate(rs[i].bounds);
            }

            return b.min.y;
        }

        private static float GroundY(float x, float z)
        {
            Terrain t = Terrain.activeTerrain;
            if (t != null)
            {
                return t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y;
            }

            if (Physics.Raycast(new Vector3(x, 500f, z), Vector3.down, out RaycastHit hit, 1000f))
            {
                return hit.point.y;
            }

            return 0f;
        }
    }
}

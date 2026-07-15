using System.Collections.Generic;
using UnityEngine;

namespace KimDong.Gameplay
{
    /// <summary>
    /// Tự động lắp toàn bộ hệ thống gameplay lúc runtime (giống KD_ChunkStreamer) nên
    /// KHÔNG cần chỉnh scene thủ công và không phá kiến trúc sẵn có:
    ///  - Tạo GameManager + HUD.
    ///  - Gắn PlayerStatus + Interactor lên Player.
    ///  - Biến các marker (QUEST/TUT/DANGER) thành vùng tương tác đúng chức năng.
    ///  - Đăng ký chuỗi nhiệm vụ.
    ///  - Sinh lính gác tuần tra theo PatrolRoute_Outpost.
    /// </summary>
    public static class KD_GameplayBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (KD_GameManager.Instance != null)
            {
                return;
            }

            var root = new GameObject("=== KIM DONG GAMEPLAY ===");
            var gm = root.AddComponent<KD_GameManager>();
            root.AddComponent<KD_GameHUD>();

            GameObject player = GameObject.FindWithTag("Player") ?? GameObject.Find("Player_KimDong");
            if (player != null)
            {
                if (player.GetComponent<KD_PlayerStatus>() == null)
                {
                    player.AddComponent<KD_PlayerStatus>();
                }

                if (player.GetComponent<KD_Interactor>() == null)
                {
                    player.AddComponent<KD_Interactor>();
                }

                if (player.GetComponent<KD_Footsteps>() == null)
                {
                    player.AddComponent<KD_Footsteps>();
                }

                gm.Player = player.transform;
            }

            RegisterObjectives(gm);
            WireMarkers();
            SetupBuffalo();
            SpawnGuards();

            gm.Spawn = MakeSpawnPoint(player);

            // Checkpoint khởi đầu tại điểm xuất phát (respawn về đây trước khi có mốc mới).
            if (player != null)
            {
                gm.SetCheckpoint(player.transform.position);
            }
            SetupPlaytestCamera(player);
            EnsureSingleAudioListener();
            gm.ShowHint("Làng Nà Mạ — nhận thư từ cán bộ, rồi men đường mòn vào rừng tới bìa rừng.", 5.5f);
        }

        /// <summary>
        /// Playtest đơn giản: camera third-person, THẤY nhân vật, chuột xoay nhìn
        /// (khóa chuột tự động; Esc mở/khóa; click Game view để khóa lại).
        /// </summary>
        private static void SetupPlaytestCamera(GameObject player)
        {
            GameObject camGo = GameObject.Find("OpenWorldCamera") ??
                               (Camera.main != null ? Camera.main.gameObject : null);
            if (camGo == null)
            {
                return;
            }

            // Tắt FP (ẩn thân) — playtest cần nhìn thấy nhân vật.
            var fp = camGo.GetComponent<KD_FirstPersonCamera>();
            if (fp != null)
            {
                fp.enabled = false;
            }

            var follow = camGo.GetComponent<KD_CameraFollow>();
            if (follow == null)
            {
                follow = camGo.AddComponent<KD_CameraFollow>();
            }

            follow.enabled = true;
            if (player != null)
            {
                follow.SetTarget(player.transform);

                // Hiện lại mesh nhân vật nếu từng bị ẩn vì FP.
                foreach (var r in player.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is SpriteRenderer)
                    {
                        continue;
                    }

                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    r.enabled = true;
                }
            }

            if (camGo.GetComponent<AudioListener>() == null)
            {
                camGo.AddComponent<AudioListener>();
            }

            var cam = camGo.GetComponent<Camera>();
            if (cam != null)
            {
                cam.tag = "MainCamera";
            }
        }

        private static void EnsureSingleAudioListener()
        {
            var listeners = Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            AudioListener keep = null;
            if (Camera.main != null)
            {
                keep = Camera.main.GetComponent<AudioListener>();
            }

            if (keep == null && listeners.Length > 0)
            {
                keep = listeners[0];
            }

            foreach (var al in listeners)
            {
                if (al != keep)
                {
                    Object.Destroy(al);
                }
            }
        }

        // Giữ API cũ nếu chỗ khác gọi — chuyển sang playtest TP.
        private static void SetupFirstPersonCamera(GameObject player) => SetupPlaytestCamera(player);

        private static void RegisterObjectives(KD_GameManager gm)
        {
            gm.RegisterObjective("collect_letter", "Nhận thư mật từ cán bộ giao liên");
            gm.RegisterObjective("learn_hide", "Nấp vào bụi rậm để ẩn mình");
            gm.RegisterObjective("learn_disguise", "Cải trang thành người chăn trâu");
            gm.RegisterObjective("remove_scent", "Lội qua suối để xóa mùi");
            gm.RegisterObjective("reach_extraction", "Rút lui tới bìa rừng an toàn");
        }

        private static void WireMarkers()
        {
            SetupQuestLetter();

            // Nấp bụi: KD_PlayerStatus tự phát hiện đứng gần BẤT KỲ bụi nào + ngồi thấp
            // (nấp ở đâu cũng nhảy task), không còn phụ thuộc 1 mốc TUT_NupBui đơn lẻ.

            // TUT ngụy trang trâu (tương tác E).
            SetupInteractableMarker<KD_CowDisguise>("TUT_NguyTrangTrau", 0.2f, addBadge: true,
                badgeColor: new Color(0.7f, 0.5f, 0.35f));

            // TUT lội suối xóa mùi.
            var scent = SetupZoneMarker<KD_ScentZone>("TUT_LoiSuoiXoaMui", 4f);
            if (scent != null)
            {
                scent.completeObjectiveId = "remove_scent";
            }

            // DANGER: cảnh báo trạm gác.
            var danger = SetupZoneMarker<KD_TutorialTrigger>("DANGER_TramGac", 8f);
            if (danger != null)
            {
                danger.hint = "TRẠM GÁC! Địch có nón nhìn — nấp bụi, ngụy trang hoặc vòng tránh.";
                danger.hintDuration = 5f;
                danger.completeObjectiveId = "";
            }

            SetupExtraction();
        }

        // Điểm rút ở bìa rừng: chạm vùng -> hoàn thành màn (bảo đảm luôn hoạt động).
        private static void SetupExtraction()
        {
            GameObject marker = GameObject.Find("EXTRACTION_BiaRung");
            if (marker == null)
            {
                return;
            }

            SnapToGround(marker.transform);

            var sc = marker.GetComponent<SphereCollider>();
            if (sc == null)
            {
                sc = marker.AddComponent<SphereCollider>();
            }

            sc.isTrigger = true;
            sc.radius = 4f;
            sc.center = new Vector3(0f, 1.2f, 0f);

            if (marker.GetComponent<KD_ExtractionTrigger>() == null)
            {
                marker.AddComponent<KD_ExtractionTrigger>();
            }
        }

        // QUEST: một cán bộ giao liên đứng gần điểm xuất phát, thấy Kim Đồng thì đi tới
        // trao thư mật tận tay (rõ ràng, có "hồn" hơn nhặt cuộn thư bé dưới đất).
        private static void SetupQuestLetter()
        {
            // Ưu tiên cán bộ model 3D thật đã dựng sẵn trong scene (KimDongCourierSetup).
            if (GameObject.Find("CanBo_GiaoLien") != null)
            {
                return;
            }

            GameObject spawn = GameObject.Find("SPAWN_KimDong");
            Vector3 basePos = spawn != null ? spawn.transform.position : new Vector3(13f, 0f, 0f);

            // Cán bộ đứng chờ phía trước, trong tầm nhìn khi mới vào game.
            Vector3 pos = new Vector3(basePos.x + 4f, 0f, basePos.z + 3f);
            pos.y = SampleGroundY(pos.x, pos.z);

            GameObject courier = BuildCourier(pos);

            // Thư mật: cầm trên tay cán bộ (dùng lại prop Thu, thu nhỏ).
            GameObject letter = GameObject.Find("Thu");
            if (letter != null)
            {
                foreach (var col in letter.GetComponentsInChildren<Collider>(true))
                {
                    Object.Destroy(col);
                }

                letter.transform.SetParent(courier.transform, true);
                FitLetterToHand(letter, courier.transform);
            }

            var comp = courier.AddComponent<KD_LetterCourier>();
            comp.Configure(letter);
        }

        private static GameObject BuildCourier(Vector3 pos)
        {
            var root = new GameObject("CanBo_GiaoLien");
            root.transform.position = pos;

            // Thân (áo nâu/chàm cán bộ).
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(0.72f, 0.82f, 0.72f);
            body.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            TintLit(body.GetComponent<Renderer>(), new Color(0.30f, 0.34f, 0.40f));
            // Giữ collider của body để KD_Interactor phát hiện được (là IInteractable).

            // Đầu.
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(root.transform, false);
            head.transform.localScale = Vector3.one * 0.34f;
            head.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            Object.Destroy(head.GetComponent<Collider>());
            TintLit(head.GetComponent<Renderer>(), new Color(0.80f, 0.66f, 0.52f));

            // Nón (mũ cối/ nón lá cách điệu).
            var hat = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            hat.name = "Hat";
            hat.transform.SetParent(root.transform, false);
            hat.transform.localScale = new Vector3(0.5f, 0.08f, 0.5f);
            hat.transform.localPosition = new Vector3(0f, 1.8f, 0f);
            Object.Destroy(hat.GetComponent<Collider>());
            TintLit(hat.GetComponent<Renderer>(), new Color(0.45f, 0.36f, 0.22f));

            return root;
        }

        private static void FitLetterToHand(GameObject letter, Transform courier)
        {
            if (!TryRendererBounds(letter, out Bounds b))
            {
                letter.transform.position = courier.position + courier.forward * 0.4f + Vector3.up * 1.1f;
                return;
            }

            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (maxDim > 0.0001f)
            {
                letter.transform.localScale *= 0.35f / maxDim;
            }

            letter.transform.position = courier.position + courier.forward * 0.42f + Vector3.up * 1.15f;
            letter.transform.rotation = courier.rotation;
        }

        private static bool TryRendererBounds(GameObject go, out Bounds bounds)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                bounds = default;
                return false;
            }

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return true;
        }

        // Gỡ prop khỏi cha (thừa hưởng scale), ép về kích thước thật, đặt đáy chạm đất.
        private static void NormalizeProp(GameObject go, float targetSize, Vector3 worldPos)
        {
            go.transform.SetParent(null, true);

            foreach (var col in go.GetComponentsInChildren<Collider>(true))
            {
                Object.Destroy(col);
            }

            if (!TryGetRendererBounds(go, out Bounds b))
            {
                go.transform.position = worldPos;
                return;
            }

            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (maxDim > 0.0001f)
            {
                float factor = targetSize / maxDim;
                go.transform.localScale *= factor;
            }

            go.transform.position = worldPos;
            if (TryGetRendererBounds(go, out Bounds b2))
            {
                float lift = worldPos.y - b2.min.y + 0.03f;
                go.transform.position += Vector3.up * lift;
            }
        }

        private static bool TryGetRendererBounds(GameObject go, out Bounds bounds)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                bounds = default;
                return false;
            }

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return true;
        }

        private static T SetupZoneMarker<T>(string markerName, float radius) where T : KD_PlayerZoneBase
        {
            GameObject marker = GameObject.Find(markerName);
            if (marker == null)
            {
                return null;
            }

            SnapToGround(marker.transform);

            var sc = marker.GetComponent<SphereCollider>();
            if (sc == null)
            {
                sc = marker.AddComponent<SphereCollider>();
            }

            sc.isTrigger = true;
            sc.radius = radius;
            sc.center = new Vector3(0f, 1f, 0f);

            T comp = marker.GetComponent<T>();
            if (comp == null)
            {
                comp = marker.AddComponent<T>();
            }

            return comp;
        }

        private static void SetupInteractableMarker<T>(string markerName, float extraLift,
            bool addBadge, Color badgeColor) where T : MonoBehaviour
        {
            GameObject marker = GameObject.Find(markerName);
            if (marker == null)
            {
                return;
            }

            SnapToGround(marker.transform);

            var sc = marker.GetComponent<SphereCollider>();
            if (sc == null)
            {
                sc = marker.AddComponent<SphereCollider>();
            }

            sc.isTrigger = true;
            sc.radius = 2f;
            sc.center = new Vector3(0f, 1f, 0f);

            if (marker.GetComponent<T>() == null)
            {
                marker.AddComponent<T>();
            }

            if (addBadge)
            {
                AddBadge(marker.transform, badgeColor, extraLift);
            }
        }

        private static void AddBadge(Transform parent, Color color, float lift)
        {
            var badge = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            badge.name = "InteractBadge";
            badge.transform.SetParent(parent, false);
            badge.transform.localPosition = new Vector3(0f, 1.4f + lift, 0f);
            badge.transform.localScale = Vector3.one * 0.45f;

            var col = badge.GetComponent<Collider>();
            if (col != null)
            {
                Object.Destroy(col);
            }

            TintEmissive(badge.GetComponent<Renderer>(), color);
        }

        // "Dắt trâu": trâu đi theo khi đã cải trang chăn trâu.
        private static void SetupBuffalo()
        {
            GameObject trau = GameObject.Find("Trau");
            if (trau == null)
            {
                return;
            }

            if (trau.GetComponent<KD_BuffaloFollower>() == null)
            {
                trau.AddComponent<KD_BuffaloFollower>();
            }
        }

        // =============================================================
        // LÍNH GÁC
        // =============================================================

        private static void SpawnGuards()
        {
            // Scene đã có lính (Guards_Real hoặc bất kỳ KD_Guard) → KHÔNG spawn capsule thêm.
            var existing = Object.FindObjectsByType<KD_Guard>(FindObjectsInactive.Include);
            if (existing != null && existing.Length > 0)
            {
                return;
            }

            if (GameObject.Find("Guards_Real") != null)
            {
                return;
            }

            List<Vector3> patrol = GetPatrolPoints();

            GameObject dangerMarker = GameObject.Find("DANGER_TramGac");
            Vector3 outpost = dangerMarker != null ? dangerMarker.transform.position : new Vector3(85f, 0f, 0f);

            var guardsRoot = new GameObject("Guards").transform;

            // Lính tuần tra theo lộ trình.
            if (patrol.Count > 0)
            {
                CreateGuard("Guard_Patrol", patrol[0], patrol, guardsRoot);
            }

            // Lính đứng canh cửa trạm.
            Vector3 sentryPos = new Vector3(outpost.x - 4f, 0f, outpost.z);
            CreateGuard("Guard_Sentry", sentryPos, null, guardsRoot);
        }

        private static List<Vector3> GetPatrolPoints()
        {
            var pts = new List<Vector3>();
            GameObject route = GameObject.Find("PatrolRoute_Outpost");
            if (route != null)
            {
                foreach (Transform child in route.transform)
                {
                    Vector3 p = child.position;
                    p.y = SampleGroundY(p.x, p.z);
                    pts.Add(p);
                }
            }

            return pts;
        }

        private static void CreateGuard(string name, Vector3 pos, List<Vector3> patrol, Transform parent)
        {
            var guard = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            guard.name = name;
            guard.transform.SetParent(parent, true);
            guard.transform.localScale = new Vector3(0.85f, 0.95f, 0.85f);

            pos.y = SampleGroundY(pos.x, pos.z) + 0.95f;
            guard.transform.position = pos;

            var renderer = guard.GetComponent<Renderer>();
            TintLit(renderer, new Color(0.35f, 0.6f, 0.9f));

            // "Mũi" chỉ hướng nhìn cho dễ quan sát.
            var nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "Facing";
            nose.transform.SetParent(guard.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0.35f, 0.55f);
            nose.transform.localScale = new Vector3(0.25f, 0.25f, 0.3f);
            Object.Destroy(nose.GetComponent<Collider>());
            TintLit(nose.GetComponent<Renderer>(), new Color(0.15f, 0.15f, 0.18f));

            var ai = guard.AddComponent<KD_Guard>();
            ai.Configure(patrol, renderer);
        }

        // =============================================================
        // TIỆN ÍCH
        // =============================================================

        private static Transform MakeSpawnPoint(GameObject player)
        {
            GameObject spawnMarker = GameObject.Find("SPAWN_KimDong");
            if (spawnMarker != null)
            {
                SnapToGround(spawnMarker.transform);
                return spawnMarker.transform;
            }

            var go = new GameObject("SpawnPoint");
            go.transform.position = player != null ? player.transform.position : Vector3.zero;
            return go.transform;
        }

        private static void SnapToGround(Transform t)
        {
            Vector3 p = t.position;
            p.y = SampleGroundY(p.x, p.z);
            t.position = p;
        }

        private static float SampleGroundY(float x, float z)
        {
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null)
            {
                return terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
            }

            return 0f;
        }

        private static void TintLit(Renderer r, Color c)
        {
            if (r == null)
            {
                return;
            }

            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh);
            m.SetColor("_BaseColor", c);
            m.enableInstancing = true;
            r.sharedMaterial = m;
        }

        private static void TintEmissive(Renderer r, Color c)
        {
            if (r == null)
            {
                return;
            }

            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh);
            m.SetColor("_BaseColor", c);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", c * 2.5f);
            r.sharedMaterial = m;
        }
    }
}

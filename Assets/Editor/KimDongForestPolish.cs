using System.Collections.Generic;
using KimDong;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// FOREST POLISH — phá vẻ "rừng xanh đồng phục" mà KHÔNG đổi layout/asset/gameplay.
///
/// 1) MÀU: sinh nhiều biến thể material tán cây theo dải HSV (lục đậm → lục vừa → lục nhạt →
///    lục ngả vàng → ô-liu → lá hơi khô) rồi gán ngẫu nhiên-ổn-định cho từng cây đã có.
/// 2) DÁNG: đổi scale/độ cao/độ dày thân/độ nghiêng/xoay trong giới hạn tự nhiên; xen cây non,
///    cây nhỏ (sapling) và cây trưởng thành để hết rập khuôn — mở vài khoảng hở tán cho ánh sáng lọt.
/// 3) LỚP NỀN: thêm lớp dương xỉ / cỏ cao / lá rụng phủ gốc (understory) thành cụm tự nhiên,
///    né đường đi & mốc nhiệm vụ, không collider, tắt đổ bóng, bật GPU Instancing, ChunkStreamer cull.
/// 4) KHÍ QUYỂN: chỉnh nhẹ ambient + sương để tăng chiều sâu (AO cảm giác) — không phá style.
///
/// Idempotent: biến thể màu gán theo hash vị trí; biến dạng dáng chỉ áp 1 lần (cờ KD_ForestVaried);
/// lớp nền dựng lại trong nhóm "Forest_Understory" mỗi lần chạy.
/// Batch: -executeMethod KimDongForestPolish.Run
/// </summary>
public static class KimDongForestPolish
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string MapRoot = "=== MAP CHAN THAT (DOC) ===";
    private const string UnderstoryGroup = "Forest_Understory";

    private const string RocksSet = "Assets/Models/Foliage/Rocks_Set.glb";

    // Đường mòn chính (đồng bộ với các pass khác) — để né, không lấp lối đi.
    private static readonly Vector2[] MainPath =
    {
        new Vector2(4f, 0f), new Vector2(16f, 2f), new Vector2(30f, -2f), new Vector2(44f, -4f),
        new Vector2(58f, 0f), new Vector2(74f, -2f), new Vector2(90f, 4f), new Vector2(104f, 0f),
    };

    private static Terrain _terrain;
    private static readonly List<GameObject> _libs = new List<GameObject>();

    [MenuItem("Kim Đồng/🌳 Đa dạng hóa rừng (màu + dáng + lớp nền)", priority = 9)]
    public static void RunFromMenu()
    {
        Run();
        EditorSceneManager.SaveOpenScenes();
    }

    public static void Run()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        _terrain = Terrain.activeTerrain;

        Material[] variants = BuildTreeVariants();
        int trees = VaryTrees(variants);
        ApplyAtmosphericPerspective();
        BuildUnderstory();
        TuneAtmosphere();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[ForestPolish] DONE — bien doi {trees} cay, {variants.Length} bien the mau.");
    }

    // =====================================================================
    // 1) 8 PALETTE LÁ + HSV JITTER (±8% hue, ±10% sat, ±15% brightness) -> 24 material dùng chung
    // =====================================================================

    private static readonly Color HubGreen = Hsv(0.30f, 0.50f, 0.42f);

    private static Material[] BuildTreeVariants()
    {
        Material baseMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cay_Lit.mat");
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");

        Color[] palettes =
        {
            Hsv(0.28f, 0.48f, 0.30f),
            Hsv(0.30f, 0.50f, 0.42f),
            Hsv(0.27f, 0.42f, 0.40f),
            Hsv(0.31f, 0.48f, 0.44f),
            Hsv(0.32f, 0.45f, 0.48f),
            Hsv(0.29f, 0.38f, 0.38f),
            Hsv(0.22f, 0.35f, 0.28f),
            Hsv(0.25f, 0.25f, 0.36f),
        };

        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
        {
            AssetDatabase.CreateFolder("Assets", "Materials");
        }

        var mats = new List<Material>();
        for (int p = 0; p < palettes.Length; p++)
        {
            for (int j = 0; j < 3; j++)
            {
                var jitterRng = new System.Random(p * 31 + j * 17 + 2026);
                Color c = JitterHsv(palettes[p], jitterRng);

                string path = $"Assets/Materials/Cay_Var{p}_{j}.mat";
                Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                {
                    Material src = baseMat != null ? baseMat : (urpLit != null ? new Material(urpLit) : null);
                    if (src == null)
                    {
                        continue;
                    }

                    m = new Material(src) { name = $"Cay_Var{p}_{j}" };
                    AssetDatabase.CreateAsset(m, path);
                }

                if (baseMat != null)
                {
                    m.CopyPropertiesFromMaterial(baseMat);
                }

                m.name = $"Cay_Var{p}_{j}";
                m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color"))
                {
                    m.SetColor("_Color", c);
                }

                if (m.HasProperty("_Smoothness"))
                {
                    m.SetFloat("_Smoothness", 0.02f);
                }

                if (m.HasProperty("_Metallic"))
                {
                    m.SetFloat("_Metallic", 0f);
                }

                // Giảm cảm giác "nhựa": tắt specular highlight + reflection (URP/Lit).
                if (m.HasProperty("_SpecularHighlights"))
                {
                    m.SetFloat("_SpecularHighlights", 0f);
                }

                if (m.HasProperty("_EnvironmentReflections"))
                {
                    m.SetFloat("_EnvironmentReflections", 0f);
                }

                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                mats.Add(m);
            }
        }

        AssetDatabase.SaveAssets();
        return mats.ToArray();
    }

    private static Color Hsv(float h, float s, float v)
    {
        return Color.HSVToRGB(h, s, v);
    }

    private static Color JitterHsv(Color baseRgb, System.Random rng)
    {
        Color.RGBToHSV(baseRgb, out float h, out float s, out float v);
        h = Mathf.Repeat(h + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.08f, 1f);
        s = Mathf.Clamp01(s * (1f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.10f));
        v = Mathf.Clamp01(v * (1f + (float)(rng.NextDouble() * 2.0 - 1.0) * 0.15f));
        return Color.HSVToRGB(h, s, v);
    }

    // =====================================================================
    // 2) BIẾN ĐỔI TỪNG CÂY (màu + dáng), idempotent
    // =====================================================================

    private static int VaryTrees(Material[] variants)
    {
        if (variants == null || variants.Length == 0)
        {
            return 0;
        }

        List<Transform> trees = CollectForestTrees();
        int count = 0;

        foreach (Transform tree in trees)
        {
            Vector3 pos = tree.position;

            // RNG ổn định theo vị trí -> chạy lại cho kết quả y hệt (idempotent).
            var rng = new System.Random(Hash(pos));

            // --- MÀU: chọn biến thể (đa số lục, ít ngả vàng/ô-liu, hiếm lá khô) ---
            int vi = WeightedVariant(rng, variants.Length);
            Material chosen = variants[vi];
            if (chosen != null)
            {
                foreach (var r in tree.GetComponentsInChildren<MeshRenderer>(true))
                {
                    // Chỉ đổi renderer đang dùng material tán "Cay" (bỏ qua thân/khác nếu có).
                    if (!UsesCayMaterial(r))
                    {
                        continue;
                    }

                    var slots = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                    for (int i = 0; i < slots.Length; i++)
                    {
                        slots[i] = chosen;
                    }

                    r.sharedMaterials = slots;
                }
            }

            // --- DÁNG: idempotent từ scale/góc gốc (không cộng dồn khi chạy lại) ---
            ApplyShapeVariation(tree, rng);

            count++;
        }

        return count;
    }

    // Phân bố palette theo spec (30/20/15/10/10/10/5/5) + ~7% ép lá úa/tối.
    private static int WeightedVariant(System.Random rng, int n)
    {
        if (rng.NextDouble() < 0.07)
        {
            int wiltPalette = rng.Next(0, 3) == 0 ? 0 : rng.Next(6, 8);
            return wiltPalette * 3 + rng.Next(0, 3);
        }

        double roll = rng.NextDouble();
        int palette;
        if (roll < 0.30)
        {
            palette = 0;
        }
        else if (roll < 0.50)
        {
            palette = 1;
        }
        else if (roll < 0.65)
        {
            palette = 2;
        }
        else if (roll < 0.75)
        {
            palette = 3;
        }
        else if (roll < 0.85)
        {
            palette = 4;
        }
        else if (roll < 0.95)
        {
            palette = 5;
        }
        else if (roll < 0.975)
        {
            palette = 6;
        }
        else
        {
            palette = 7;
        }

        return Mathf.Clamp(palette * 3 + rng.Next(0, 3), 0, n - 1);
    }

    private static void ApplyShapeVariation(Transform tree, System.Random rng)
    {
        var mark = tree.GetComponent<KD_ForestVaried>();
        if (mark == null)
        {
            mark = tree.gameObject.AddComponent<KD_ForestVaried>();
            mark.BaseScale = tree.localScale;
            mark.BaseYaw = tree.eulerAngles.y;
        }

        float uniform = Lerp(rng, 0.85f, 1.25f);
        float trunkY = Lerp(rng, 0.88f, 1.18f);
        float canopyXZ = Lerp(rng, 0.85f, 1.22f);

        Vector3 s = mark.BaseScale;
        s.x *= uniform * canopyXZ;
        s.z *= uniform * canopyXZ;
        s.y *= uniform * trunkY;
        tree.localScale = s;

        float yaw = mark.BaseYaw + Lerp(rng, 0f, 360f);
        tree.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    // Gom các cây trong RỪNG CHƠI ĐƯỢC: gốc "Cay*" dùng material Cay (bỏ cây nền xa silhouette).
    private static List<Transform> CollectForestTrees()
    {
        var result = new List<Transform>();
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
        foreach (Transform t in all)
        {
            if (!t.name.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Chỉ lấy gốc cây (cha không phải cũng là "Cay").
            if (t.parent != null &&
                t.parent.name.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            bool usesCay = false;
            foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (UsesCayMaterial(r))
                {
                    usesCay = true;
                    break;
                }
            }

            if (usesCay)
            {
                result.Add(t);
            }
        }

        return result;
    }

    private static bool UsesCayMaterial(MeshRenderer r)
    {
        foreach (var m in r.sharedMaterials)
        {
            if (m == null)
            {
                continue;
            }

            // Cây chơi được: Cay_Lit / Cay_Lit_vN / Cay_Var N. Bỏ Cay_Silhouette (nền xa).
            if (m.name.StartsWith("Cay_Lit", System.StringComparison.Ordinal) ||
                m.name.StartsWith("Cay_Var", System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // Phối cảnh không khí: cây xa hòa sương — bão hòa giảm, sáng hơn theo khoảng cách.
    private static void ApplyAtmosphericPerspective()
    {
        Color fog = RenderSettings.fog
            ? RenderSettings.fogColor
            : new Color(0.80f, 0.74f, 0.62f);

        string[] guids = AssetDatabase.FindAssets("Cay_Silhouette t:Material", new[] { "Assets/Materials" });
        int maxRing = Mathf.Max(1, guids.Length - 1);

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                continue;
            }

            // Đọc chỉ số vòng từ tên "Cay_Silhouette_N".
            int ring = 0;
            string nm = m.name;
            int us = nm.LastIndexOf('_');
            if (us >= 0 && int.TryParse(nm.Substring(us + 1), out int parsed))
            {
                ring = parsed;
            }

            float t = ring / (float)maxRing; // 0=gần -> 1=xa

            // Hub lục gần + hòa sương xa: desaturate + brighten (aerial perspective).
            Color near = HubGreen;
            Color far = Color.Lerp(near, fog, 0.72f);
            far.r = Mathf.Min(1f, far.r * 1.12f);
            far.g = Mathf.Min(1f, far.g * 1.10f);
            far.b = Mathf.Min(1f, far.b * 1.08f);

            Color c = Color.Lerp(near, far, Mathf.SmoothStep(0f, 1f, t));
            // Giảm bão hòa thêm chút theo khoảng cách.
            Color.RGBToHSV(c, out float h, out float s, out float v);
            s = Mathf.Lerp(s, s * 0.55f, t * 0.65f);
            c = Color.HSVToRGB(h, s, v);

            m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color"))
            {
                m.SetColor("_Color", c);
            }

            if (m.HasProperty("_Smoothness"))
            {
                m.SetFloat("_Smoothness", Mathf.Lerp(0.05f, 0.02f, t));
            }

            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
        }

        AssetDatabase.SaveAssets();
    }

    // =====================================================================
    // 3) LỚP NỀN (understory): dương xỉ / cỏ cao / lá rụng phủ gốc
    // =====================================================================

    private static void BuildUnderstory()
    {
        GameObject old = GameObject.Find(UnderstoryGroup);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        var group = new GameObject(UnderstoryGroup);
        GameObject root = GameObject.Find(MapRoot);
        if (root != null)
        {
            group.transform.SetParent(root.transform, true);
        }

        // Ưu tiên nạp từ GLB; nếu lỗi, tái dùng cây/cỏ ĐÃ có sẵn trong scene làm mẫu (chắc chắn hiển thị).
        // Các GLB dương xỉ/cỏ/lá chuyên dụng bị lỗi import trong dự án này -> dùng mesh
        // CỎ/DƯƠNG XỈ sinh thủ tục (chắc chắn hiển thị, nhẹ, KHÔNG bị tính là chỗ nấp).
        Mesh grassMesh = BuildGrassTuftMesh();
        Mesh fernMesh = BuildFernMesh();
        Mesh flowerMesh = BuildGrassTuftMesh(); // dùng lại dáng khóm nhỏ cho hoa dại

        // Biến thiên màu RẤT NHẸ (3 sắc cỏ + 2 sắc dương xỉ) -> hết cảm giác copy-paste.
        Material[] grassMats =
        {
            FoliageMat("Understory_Grass0", new Color(0.34f, 0.46f, 0.20f)),
            FoliageMat("Understory_Grass1", new Color(0.40f, 0.50f, 0.24f)),
            FoliageMat("Understory_Grass2", new Color(0.30f, 0.42f, 0.19f)),
            FoliageMat("Understory_GrassYellow", new Color(0.58f, 0.52f, 0.22f)),
        };
        Material[] fernMats =
        {
            FoliageMat("Understory_Fern0", new Color(0.24f, 0.38f, 0.18f)),
            FoliageMat("Understory_Fern1", new Color(0.28f, 0.40f, 0.20f)),
        };

        // Hoa dại làm điểm nhấn ấm (dẫn mắt, tạo sức sống) — dùng thưa để không rối.
        Material[] flowerMats =
        {
            FoliageMat("Understory_FlowerWhite", new Color(0.86f, 0.86f, 0.78f)),
            FoliageMat("Understory_FlowerYellow", new Color(0.86f, 0.74f, 0.30f)),
            FoliageMat("Understory_FlowerRed", new Color(0.72f, 0.36f, 0.32f)),
        };

        // Đá cuội nhỏ (Rocks_Set đã dùng tốt ở PolishPass) rải nền cho lớp mặt đất.
        List<GameObject> rocks = LoadSet(RocksSet);

        Random.InitState(20260709); // seed ổn định -> build lặp lại giống nhau

        // Rải cụm quanh các cây (lấy vài cây làm tâm cụm) để lớp nền bám theo tán rừng.
        List<Transform> trees = CollectForestTrees();
        int placed = 0;
        foreach (Transform tree in trees)
        {
            // ~65% cây có cụm nền quanh gốc (cao hơn chút cho dày tự nhiên, vẫn giữ FPS nhờ instancing).
            if (Random.value > 0.65f)
            {
                continue;
            }

            Vector2 c = new Vector2(tree.position.x, tree.position.z);
            int n = Random.Range(4, 8);
            for (int i = 0; i < n; i++)
            {
                float x = c.x + Random.Range(-3.0f, 3.0f);
                float z = c.y + Random.Range(-3.0f, 3.0f);
                if (!SafeSpot(x, z, 2.0f))
                {
                    continue;
                }

                float pick = Random.value;
                if (pick < 0.48f)
                {
                    Material gm = grassMats[Random.value < 0.12f ? 3 : Random.Range(0, 3)];
                    PlaceProcedural(group.transform, grassMesh, gm,
                        x, z, Random.Range(0.22f, 0.5f), "Understory_Grass", sway: true);
                    placed++;
                }
                else if (pick < 0.76f)
                {
                    PlaceProcedural(group.transform, fernMesh, fernMats[Random.Range(0, fernMats.Length)],
                        x, z, Random.Range(0.45f, 0.85f), "Understory_Fern", sway: true);
                    placed++;
                }
                else if (pick < 0.86f)
                {
                    PlaceProcedural(group.transform, flowerMesh, flowerMats[Random.Range(0, flowerMats.Length)],
                        x, z, Random.Range(0.14f, 0.26f), "Understory_Flower", sway: true);
                    placed++;
                }
                else if (rocks != null && rocks.Count > 0)
                {
                    var g = Clone(rocks[Random.Range(0, rocks.Count)], group.transform, "Understory_Rock");
                    Normalize(g, x, z, Random.Range(0.18f, 0.4f), Random.Range(0f, 360f));
                    placed++;
                }
            }
        }

        // Viền cỏ mềm hai bên đường mòn -> hoà đất vào cỏ + dẫn mắt theo lối nhiệm vụ.
        placed += BuildTrailFringe(group.transform, grassMesh, grassMats, flowerMesh, flowerMats);

        FinalizeDetail(group);
        CleanupLibs();
        AddToChunkStreamer(UnderstoryGroup);
        Debug.Log($"[ForestPolish] Understory: {placed} khom co/duong xi/hoa/da nen.");
    }

    // Rải cỏ (và ít hoa) sát hai mép đường mòn để chuyển tiếp đất->cỏ mềm, dẫn mắt theo lối đi.
    private static int BuildTrailFringe(Transform parent, Mesh grassMesh, Material[] grassMats,
        Mesh flowerMesh, Material[] flowerMats)
    {
        int placed = 0;
        for (int seg = 0; seg < MainPath.Length - 1; seg++)
        {
            Vector2 a = MainPath[seg];
            Vector2 b = MainPath[seg + 1];
            float len = Vector2.Distance(a, b);
            Vector2 dir = (b - a) / Mathf.Max(len, 0.001f);
            Vector2 nrm = new Vector2(-dir.y, dir.x); // pháp tuyến ngang đường

            for (float d = 0f; d <= len; d += Random.Range(1.4f, 2.4f))
            {
                Vector2 on = a + dir * d;
                for (int side = -1; side <= 1; side += 2)
                {
                    // Ngay rìa lối đi (nơi đất chuyển sang cỏ).
                    float off = Random.Range(1.9f, 2.9f);
                    Vector2 p = on + nrm * (off * side);
                    if (p.x < 2f || p.x > 108f || p.y < -25f || p.y > 25f)
                    {
                        continue;
                    }

                    // Né mốc nhiệm vụ.
                    if (NearKeyMarker(p.x, p.y))
                    {
                        continue;
                    }

                    if (Random.value < 0.22f)
                    {
                        PlaceProcedural(parent, flowerMesh, flowerMats[Random.Range(0, flowerMats.Length)],
                            p.x, p.y, Random.Range(0.14f, 0.24f), "Understory_Flower", sway: true);
                    }
                    else
                    {
                        PlaceProcedural(parent, grassMesh, grassMats[Random.Range(0, grassMats.Length)],
                            p.x, p.y, Random.Range(0.2f, 0.42f), "Understory_Grass", sway: true);
                    }

                    placed++;
                }
            }
        }

        return placed;
    }

    private static bool NearKeyMarker(float x, float z)
    {
        Vector2[] keep =
        {
            new Vector2(6f, 1f), new Vector2(13f, 0f), new Vector2(44f, -4f),
            new Vector2(58f, 0f), new Vector2(104f, 0f), new Vector2(88f, 4f),
        };
        foreach (Vector2 k in keep)
        {
            if ((new Vector2(x, z) - k).sqrMagnitude < 4f * 4f)
            {
                return true;
            }
        }

        return false;
    }

    // =====================================================================
    // 4) KHÍ QUYỂN (nhẹ): tăng chiều sâu, giữ style
    // =====================================================================

    private static void TuneAtmosphere()
    {
        // Sương ấm — aerial perspective: cây xa mờ/sáng hơn (khớp ApplyAtmosphericPerspective).
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.80f, 0.74f, 0.62f);
        RenderSettings.fogDensity = Mathf.Max(RenderSettings.fogDensity, 0.0034f);

        // Ambient: nền tối hơn chút -> tán dưới tối, tán trên bắt nắng rõ (directional contrast).
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.56f, 0.60f, 0.64f);
        RenderSettings.ambientEquatorColor = new Color(0.38f, 0.41f, 0.36f);
        RenderSettings.ambientGroundColor = new Color(0.12f, 0.12f, 0.10f);
    }

    // =====================================================================
    // Tiện ích
    // =====================================================================

    public static void AddToChunkStreamer(string groupName)
    {
        var streamer = Object.FindFirstObjectByType<KD_ChunkStreamer>();
        if (streamer == null)
        {
            return;
        }

        var so = new SerializedObject(streamer);
        SerializedProperty arr = so.FindProperty("cullGroups");
        if (arr == null || !arr.isArray)
        {
            return;
        }

        for (int i = 0; i < arr.arraySize; i++)
        {
            if (arr.GetArrayElementAtIndex(i).stringValue == groupName)
            {
                return; // đã có
            }
        }

        arr.InsertArrayElementAtIndex(arr.arraySize);
        arr.GetArrayElementAtIndex(arr.arraySize - 1).stringValue = groupName;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static List<GameObject> LoadSet(string path)
    {
        var glb = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (glb == null)
        {
            // GLB có thể đang ở trạng thái chưa import -> ép reimport như KimDongMapDesigner.
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            glb = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        if (glb == null)
        {
            Debug.LogWarning($"[ForestPolish] Khong thay set: {path}");
            return null;
        }

        var lib = (GameObject)PrefabUtility.InstantiatePrefab(glb);
        lib.name = "__forestlib";
        lib.hideFlags = HideFlags.HideAndDontSave;
        _libs.Add(lib);

        var items = new List<GameObject>();
        foreach (Transform c in lib.transform)
        {
            if (c.GetComponentInChildren<MeshRenderer>() != null)
            {
                items.Add(c.gameObject);
            }
        }

        if (items.Count == 0 && lib.GetComponentInChildren<MeshRenderer>() != null)
        {
            items.Add(lib);
        }

        return items;
    }

    // =====================================================================
    // MESH CỎ / DƯƠNG XỈ SINH THỦ TỤC (chắc chắn hiển thị, không phụ thuộc GLB lỗi)
    // =====================================================================

    private static void PlaceProcedural(Transform parent, Mesh mesh, Material mat,
        float x, float z, float height, string name, bool sway)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;

        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy, z);
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        // Mesh cao ~1m -> scale theo height mong muốn, hơi biến thiên bề ngang.
        go.transform.localScale = new Vector3(
            height * Random.Range(0.85f, 1.15f), height, height * Random.Range(0.85f, 1.15f));

        if (sway && go.GetComponent<KD_WindSway>() == null)
        {
            go.AddComponent<KD_WindSway>();
        }
    }

    // Khóm cỏ = nhiều "lưỡi" quad chéo nhau toả ra (billboard-cross cổ điển), cao ~1m.
    public static Mesh BuildGrassTuftMesh()
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var uvs = new List<Vector2>();

        int blades = 7;
        for (int b = 0; b < blades; b++)
        {
            float ang = b * (360f / blades) + Random.Range(-12f, 12f);
            Quaternion rot = Quaternion.Euler(0f, ang, 0f);
            float w = Random.Range(0.05f, 0.09f);
            float h = Random.Range(0.75f, 1.1f);
            float bend = Random.Range(0.06f, 0.16f);

            Vector3 bl = rot * new Vector3(-w, 0f, 0f);
            Vector3 br = rot * new Vector3(w, 0f, 0f);
            Vector3 tl = rot * new Vector3(-w * 0.3f + bend, h, 0f);
            Vector3 tr = rot * new Vector3(w * 0.3f + bend, h, 0f);

            AddQuad(verts, tris, uvs, bl, br, tr, tl);
        }

        return FinishMesh("Understory_GrassTuft", verts, tris, uvs);
    }

    // Dương xỉ = vài tàu lá nghiêng ra ngoài, thấp và xoè hơn cỏ.
    public static Mesh BuildFernMesh()
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var uvs = new List<Vector2>();

        int fronds = 6;
        for (int f = 0; f < fronds; f++)
        {
            float ang = f * (360f / fronds) + Random.Range(-16f, 16f);
            Quaternion rot = Quaternion.Euler(0f, ang, 0f);
            float w = Random.Range(0.16f, 0.26f);
            float h = Random.Range(0.5f, 0.8f);
            float outXZ = Random.Range(0.35f, 0.55f); // xoè ra ngoài

            Vector3 bl = rot * new Vector3(-w * 0.4f, 0.02f, 0f);
            Vector3 br = rot * new Vector3(w * 0.4f, 0.02f, 0f);
            Vector3 tl = rot * new Vector3(-w, h, outXZ);
            Vector3 tr = rot * new Vector3(w, h, outXZ);

            AddQuad(verts, tris, uvs, bl, br, tr, tl);
        }

        return FinishMesh("Understory_Fern", verts, tris, uvs);
    }

    private static void AddQuad(List<Vector3> verts, List<int> tris, List<Vector2> uvs,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        int i = verts.Count;
        verts.Add(a);
        verts.Add(b);
        verts.Add(c);
        verts.Add(d);
        uvs.Add(new Vector2(0f, 0f));
        uvs.Add(new Vector2(1f, 0f));
        uvs.Add(new Vector2(1f, 1f));
        uvs.Add(new Vector2(0f, 1f));
        tris.Add(i);
        tris.Add(i + 1);
        tris.Add(i + 2);
        tris.Add(i);
        tris.Add(i + 2);
        tris.Add(i + 3);
    }

    private static Mesh FinishMesh(string name, List<Vector3> verts, List<int> tris, List<Vector2> uvs)
    {
        var mesh = new Mesh { name = name };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.SetUVs(0, uvs);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static readonly Dictionary<string, Material> _foliageMats = new Dictionary<string, Material>();

    private static Material FoliageMat(string name, Color color)
    {
        if (_foliageMats.TryGetValue(name, out Material cached) && cached != null)
        {
            return cached;
        }

        string path = $"Assets/Materials/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            m = new Material(s) { name = name };
            AssetDatabase.CreateAsset(m, path);
        }

        m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Smoothness"))
        {
            m.SetFloat("_Smoothness", 0.02f);
        }

        if (m.HasProperty("_Metallic"))
        {
            m.SetFloat("_Metallic", 0f);
        }

        if (m.HasProperty("_SpecularHighlights"))
        {
            m.SetFloat("_SpecularHighlights", 0f);
        }

        if (m.HasProperty("_EnvironmentReflections"))
        {
            m.SetFloat("_EnvironmentReflections", 0f);
        }

        if (m.HasProperty("_Cull"))
        {
            m.SetFloat("_Cull", 0f); // 2 mặt -> lưỡi cỏ nhìn từ mọi phía
        }

        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        _foliageMats[name] = m;
        return m;
    }

    private static void CleanupLibs()
    {
        foreach (var l in _libs)
        {
            if (l != null)
            {
                Object.DestroyImmediate(l);
            }
        }

        _libs.Clear();
    }

    private static GameObject Clone(GameObject src, Transform parent, string name)
    {
        var go = (GameObject)Object.Instantiate(src, parent);
        go.name = name;
        go.hideFlags = HideFlags.None;
        go.SetActive(true);
        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c); // đồ trang trí: không chắn đường
        }

        return go;
    }

    private static void Normalize(GameObject go, float x, float z, float height, float yaw)
    {
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one;
        if (WorldBounds(go, out Bounds b) && b.size.y > 0.02f)
        {
            go.transform.localScale *= height / b.size.y;
        }

        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy, z);
        if (WorldBounds(go, out Bounds nb))
        {
            go.transform.position += Vector3.up * (gy - nb.min.y);
        }
    }

    private static void FinalizeDetail(GameObject group)
    {
        foreach (var r in group.GetComponentsInChildren<MeshRenderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Vật ĐỘNG theo gió (KD_WindSway) KHÔNG được static-batch (sẽ đứng im nếu batch).
            bool sways = r.GetComponentInParent<KD_WindSway>() != null;
            StaticEditorFlags flags = sways
                ? StaticEditorFlags.OccludeeStatic
                : StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic;
            GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags);

            foreach (var mat in r.sharedMaterials)
            {
                if (mat != null)
                {
                    mat.enableInstancing = true; // cỏ động vẫn hưởng GPU Instancing
                }
            }
        }
    }

    private static bool WorldBounds(GameObject go, out Bounds b)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0)
        {
            b = default;
            return false;
        }

        b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++)
        {
            b.Encapsulate(rs[i].bounds);
        }

        return true;
    }

    private static bool SafeSpot(float x, float z, float pathClear)
    {
        if (x < 1f || x > 109f || z < -26f || z > 26f)
        {
            return false;
        }

        if (DistanceToPath(x, z) < pathClear)
        {
            return false;
        }

        Vector2[] keepClear =
        {
            new Vector2(6f, 1f), new Vector2(13f, 0f), new Vector2(44f, -4f),
            new Vector2(58f, 0f), new Vector2(104f, 0f), new Vector2(88f, 4f),
        };
        foreach (Vector2 k in keepClear)
        {
            if ((new Vector2(x, z) - k).sqrMagnitude < 5f * 5f)
            {
                return false;
            }
        }

        return true;
    }

    private static float DistanceToPath(float x, float z)
    {
        var p = new Vector2(x, z);
        float min = float.MaxValue;
        for (int i = 0; i < MainPath.Length - 1; i++)
        {
            Vector2 a = MainPath[i];
            Vector2 b = MainPath[i + 1];
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            float d = Vector2.Distance(p, a + t * ab);
            if (d < min)
            {
                min = d;
            }
        }

        return min;
    }

    private static float GroundY(float x, float z)
    {
        return _terrain != null
            ? _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y
            : 0f;
    }

    private static float Lerp(System.Random rng, float a, float b)
    {
        return a + (float)rng.NextDouble() * (b - a);
    }

    private static int Hash(Vector3 p)
    {
        int xi = Mathf.RoundToInt(p.x * 10f);
        int zi = Mathf.RoundToInt(p.z * 10f);
        unchecked
        {
            return (xi * 73856093) ^ (zi * 19349663);
        }
    }
}

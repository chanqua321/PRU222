using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// STYLIZE TERRAIN — chỉ đổi HÌNH ẢNH mặt đất cho ăn khớp phong cách low-poly hand-painted
/// (giống Firewatch / The First Tree). KHÔNG đụng: độ cao, va chạm, vị trí vật, mốc nhiệm vụ,
/// prefab, AI, navigation. Chỉ thay texture layer + vẽ lại splatmap (cùng độ phân giải).
///
/// - Sinh texture SƠN TAY dạng tileable (cỏ mềm, đất ấm, sỏi ven suối) — không dùng ảnh thực.
/// - 4 lớp (1 pass, nhẹ cho PC tầm trung): Cỏ sáng · Cỏ đậm · Đất · Sỏi.
/// - Biến thiên màu vĩ mô (lục sáng / ô-liu / lục đậm / nâu) để hết mảng xanh phẳng lì.
/// - Đường mòn hoà vào cỏ bằng mép chuyển mượt; ven suối là sỏi.
/// - Tô ĐẤT/BÓNG RÂM đậm hơn dưới tán cây lớn & bụi (giả bóng); vệt đất mòn quanh đá & làng.
/// - Bảng màu ấm, hơi trầm, không rực; giữ tiling đều, hạn chế lặp lộ liễu.
///
/// Idempotent: vẽ lại từ đầu theo path + vị trí vật + noise mỗi lần chạy.
/// Batch: -executeMethod KimDongTerrainStylize.Run
/// </summary>
public static class KimDongTerrainStylize
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string TexFolder = "Assets/Textures/Terrain/Stylized";
    private const string LayerFolder = "Assets/Settings/TerrainLayers";

    private const float MapMinX = 0f;
    private const float MapMaxX = 110f;
    private const float MapMinZ = -28f;
    private const float MapMaxZ = 28f;
    private const float Width = MapMaxX - MapMinX;  // 110
    private const float Depth = MapMaxZ - MapMinZ;  // 56

    // Đường mòn quanh co (đồng bộ KimDongEnvCompose).
    private static readonly Vector2[] MainPath =
    {
        new Vector2(6f, 1f), new Vector2(10f, -1.5f), new Vector2(15f, 2.5f),
        new Vector2(22f, -1f), new Vector2(30f, 2f), new Vector2(38f, -3f),
        new Vector2(46f, -1f), new Vector2(54f, 2f), new Vector2(62f, -2f),
        new Vector2(72f, 1f), new Vector2(82f, -2f), new Vector2(92f, 3f),
        new Vector2(104f, 0f),
    };

    // Bảng màu ấm-trầm (không rực).
    private static readonly Color CGrassLight = new Color(0.45f, 0.53f, 0.31f);
    private static readonly Color CGrassOlive = new Color(0.52f, 0.53f, 0.30f);
    private static readonly Color CGrassDark = new Color(0.29f, 0.38f, 0.23f);
    private static readonly Color CDirt = new Color(0.46f, 0.36f, 0.25f);
    private static readonly Color CDirtDark = new Color(0.34f, 0.26f, 0.17f);
    private static readonly Color CPebble = new Color(0.53f, 0.51f, 0.46f);
    private static readonly Color CPebbleDark = new Color(0.38f, 0.37f, 0.34f);

    [MenuItem("Kim Đồng/🎨 Sơn lại mặt đất (stylized)", priority = 7)]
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

        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[TerrainStylize] Khong tim thay Terrain trong scene.");
            return;
        }

        TerrainData td = terrain.terrainData;

        // 1) Texture sơn tay + 2) TerrainLayer phẳng (không normal, nhám thấp).
        TerrainLayer[] layers = BuildLayers();
        td.terrainLayers = layers;

        // 3) Vẽ lại splatmap (KHÔNG đụng heightmap).
        PaintSplatmap(td, terrain);

        // 4) Vật liệu terrain: giữ URP Terrain/Lit nhưng tắt bóng mượt cho vẻ hand-painted.
        TuneTerrainMaterial(terrain);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[TerrainStylize] DONE — da son lai mat dat stylized (4 lop, giu nguyen height/collider).");
    }

    // =====================================================================
    // LỚP + TEXTURE
    // =====================================================================

    private static TerrainLayer[] BuildLayers()
    {
        if (!AssetDatabase.IsValidFolder(TexFolder))
        {
            Directory.CreateDirectory(Path.GetFullPath(Path.Combine(Application.dataPath, "Textures/Terrain/Stylized")));
            AssetDatabase.Refresh();
        }

        Texture2D texGrassLight = MakeGrassTex("Stylized_GrassLight", CGrassLight, CGrassOlive, CGrassDark);
        Texture2D texGrassDark = MakeGrassTex("Stylized_GrassDark", CGrassDark, CGrassOlive, CGrassDark * 0.8f);
        Texture2D texDirt = MakeGroundTex("Stylized_Dirt", CDirt, CDirtDark, speck: 0.35f);
        Texture2D texPebble = MakeGroundTex("Stylized_Pebble", CPebble, CPebbleDark, speck: 0.7f);

        // Tile lớn cho cỏ (mềm, ít lặp), nhỏ hơn cho đất/sỏi.
        TerrainLayer grassLight = MakeLayer("Stylized_GrassLight", texGrassLight, 15f);
        TerrainLayer grassDark = MakeLayer("Stylized_GrassDark", texGrassDark, 13f);
        TerrainLayer dirt = MakeLayer("Stylized_Dirt", texDirt, 8f);
        TerrainLayer pebble = MakeLayer("Stylized_Pebble", texPebble, 5f);

        return new[] { grassLight, grassDark, dirt, pebble };
    }

    private static TerrainLayer MakeLayer(string name, Texture2D tex, float tile)
    {
        if (!AssetDatabase.IsValidFolder(LayerFolder))
        {
            AssetDatabase.CreateFolder("Assets/Settings", "TerrainLayers");
        }

        string path = $"{LayerFolder}/{name}.terrainlayer";
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, path);
        }

        layer.diffuseTexture = tex;
        layer.normalMapTexture = null;              // phẳng -> vẻ hand-painted, không "thực"
        layer.tileSize = new Vector2(tile, tile);
        layer.tileOffset = new Vector2(Random.value * tile, Random.value * tile);
        layer.smoothness = 0f;                      // không bóng loáng
        layer.metallic = 0f;
        layer.specular = new Color(0.05f, 0.05f, 0.05f);
        EditorUtility.SetDirty(layer);
        return layer;
    }

    // Cỏ sơn tay: nền + biến thiên lục (sáng/ô-liu/đậm) tần số thấp cho mềm mại.
    private static Texture2D MakeGrassTex(string name, Color baseC, Color oliveC, Color darkC)
    {
        const int N = 256;
        var px = new Color[N * N];
        float o1 = Random.value * 10f;
        float o2 = Random.value * 10f;

        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N;
                float v = y / (float)N;

                float macro = Fbm(u, v, 3f, o1);        // mảng sáng/tối lớn
                float mid = Fbm(u, v, 7f, o2);          // biến thiên vừa
                float fine = TileNoise(u * 24f, v * 24f, 24f, 24f); // hạt mịn nhẹ

                // Trộn lục: macro cao -> ngả ô-liu sáng; thấp -> lục đậm.
                Color c = Color.Lerp(darkC, baseC, Mathf.SmoothStep(0f, 1f, macro));
                c = Color.Lerp(c, oliveC, Mathf.SmoothStep(0.55f, 1f, mid) * 0.5f);

                // Sáng-tối nhẹ theo hạt mịn (nét cọ).
                float bright = Mathf.Lerp(0.9f, 1.08f, fine);
                c *= bright;

                // Vài đốm rêu đậm (worn) rải rác.
                float moss = Fbm(u, v, 5f, o1 + 3.3f);
                if (moss < 0.32f)
                {
                    c = Color.Lerp(c, darkC * 0.85f, (0.32f - moss) * 2.2f);
                }

                px[y * N + x] = Muted(c);
            }
        }

        return SaveTex(name, N, px);
    }

    // Đất/sỏi sơn tay: nền ấm + đốm (speck) cho cảm giác hạt to.
    private static Texture2D MakeGroundTex(string name, Color baseC, Color darkC, float speck)
    {
        const int N = 256;
        var px = new Color[N * N];
        float o1 = Random.value * 10f;
        float o2 = Random.value * 10f;

        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N;
                float v = y / (float)N;

                float macro = Fbm(u, v, 4f, o1);
                float grain = TileNoise(u * 18f, v * 18f, 18f, 18f);

                Color c = Color.Lerp(darkC, baseC, Mathf.SmoothStep(0.15f, 0.9f, macro));

                // Đốm sáng/tối (sỏi/cục đất).
                float sp = TileNoise(u * 30f, v * 30f, 30f, 30f);
                if (sp > 1f - speck * 0.25f)
                {
                    c = Color.Lerp(c, baseC * 1.15f, 0.6f);
                }
                else if (sp < speck * 0.18f)
                {
                    c = Color.Lerp(c, darkC * 0.8f, 0.6f);
                }

                c *= Mathf.Lerp(0.92f, 1.06f, grain);
                px[y * N + x] = Muted(c);
            }
        }

        return SaveTex(name, N, px);
    }

    // Giảm bão hoà nhẹ + giữ ấm -> palette trầm, không rực.
    private static Color Muted(Color c)
    {
        Color.RGBToHSV(c, out float h, out float s, out float val);
        s = Mathf.Clamp01(s * 0.82f);            // bớt rực
        Color outc = Color.HSVToRGB(h, s, Mathf.Clamp01(val));
        outc.r = Mathf.Clamp01(outc.r * 1.02f);  // ấm nhẹ
        outc.a = 1f;
        return outc;
    }

    private static Texture2D SaveTex(string name, int n, Color[] px)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true);
        tex.SetPixels(px);
        tex.Apply();

        string path = $"{TexFolder}/{name}.png";
        File.WriteAllBytes(Path.GetFullPath(Path.Combine(Application.dataPath, $"Textures/Terrain/Stylized/{name}.png")),
            tex.EncodeToPNG());
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);

        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (imp != null)
        {
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.sRGBTexture = true;
            imp.mipmapEnabled = true;
            imp.textureCompression = TextureImporterCompression.Compressed;
            imp.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // =====================================================================
    // SPLATMAP (giữ heightmap)
    // =====================================================================

    private static void PaintSplatmap(TerrainData td, Terrain terrain)
    {
        int aRes = td.alphamapResolution;
        // 4 kênh: 0=CoSang 1=CoDam 2=Dat 3=Soi
        var a = new float[aRes, aRes, 4];

        for (int y = 0; y < aRes; y++)
        {
            float wz = MapMinZ + (y / (float)(aRes - 1)) * Depth;
            for (int x = 0; x < aRes; x++)
            {
                float wx = MapMinX + (x / (float)(aRes - 1)) * Width;

                // Biến thiên cỏ vĩ mô 2 tần số (mảng lớn + đốm vừa) -> hết phẳng lì, chuyển mượt.
                float nMacro = Mathf.PerlinNoise(wx * 0.035f + 3f, wz * 0.035f + 7f);   // mảng lớn
                float nMid = Mathf.PerlinNoise(wx * 0.11f + 11f, wz * 0.11f + 2f);      // đốm vừa
                float nA = Mathf.Clamp01(nMacro * 0.72f + nMid * 0.28f);
                float lightW = Mathf.Lerp(0.28f, 1f, nA);                                // dải rộng hơn
                float darkW = Mathf.Lerp(0.12f, 0.85f, 1f - nA) * Mathf.Lerp(0.65f, 1.15f, nMid);

                // Đường mòn -> đất, mép chuyển MƯỢT (rộng) hoà vào cỏ.
                float distPath = DistanceToPath(wx, wz);
                float edge = Mathf.PerlinNoise(wx * 0.35f, wz * 0.35f) * 0.7f; // mép răng cưa tự nhiên
                float dirtW = Mathf.Clamp01(1f - Mathf.InverseLerp(1.6f + edge, 4.8f + edge, distPath));

                // Ven suối X=58 -> sỏi.
                float distStream = Mathf.Abs(wx - 58f);
                float pebbleW = Mathf.Clamp01(1f - Mathf.InverseLerp(2.0f, 5.2f, distStream));

                float grassScale = Mathf.Max(0f, 1f - dirtW - pebbleW);
                a[y, x, 0] = lightW * grassScale;
                a[y, x, 1] = darkW * grassScale;
                a[y, x, 2] = dirtW;
                a[y, x, 3] = pebbleW;
            }
        }

        // Bóng râm dưới cây/bụi + vệt đất mòn quanh đá/làng (stamp mềm).
        StampSceneEffects(a, aRes);

        // Chuẩn hoá.
        for (int y = 0; y < aRes; y++)
        {
            for (int x = 0; x < aRes; x++)
            {
                float s = a[y, x, 0] + a[y, x, 1] + a[y, x, 2] + a[y, x, 3] + 1e-5f;
                a[y, x, 0] /= s;
                a[y, x, 1] /= s;
                a[y, x, 2] /= s;
                a[y, x, 3] /= s;
            }
        }

        td.SetAlphamaps(0, 0, a);
    }

    private static void StampSceneEffects(float[,,] a, int aRes)
    {
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
        foreach (Transform t in all)
        {
            string n = t.name;
            Vector3 p = t.position;
            if (p.x < MapMinX - 2f || p.x > MapMaxX + 2f || p.z < MapMinZ - 2f || p.z > MapMaxZ + 2f)
            {
                continue;
            }

            bool isTree = n.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase) &&
                          !(t.parent != null && t.parent.name.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase));
            bool isBush = n.IndexOf("BR", System.StringComparison.OrdinalIgnoreCase) == 0 ||
                          n.IndexOf("Bush", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                          n.IndexOf("Bui", System.StringComparison.OrdinalIgnoreCase) >= 0;
            bool isRock = n == "Da" || n.StartsWith("Da ", System.StringComparison.Ordinal) ||
                          n.StartsWith("Da(", System.StringComparison.Ordinal);
            bool isVillage = n == "Home" || n.IndexOf("Hut", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                             n.IndexOf("Hen", System.StringComparison.OrdinalIgnoreCase) >= 0;

            if (isTree)
            {
                float r = CanopyRadius(t);
                // Bóng tán ngoài (cỏ đậm).
                Stamp(a, aRes, p.x, p.z, r, channel: 1, weight: 1.05f, fromChannel: 0);
                // Bóng gốc thân (AO giả) — vòng nhỏ, đậm hơn.
                Stamp(a, aRes, p.x, p.z, Mathf.Max(1.1f, r * 0.32f), channel: 1, weight: 1.25f, fromChannel: 0);
                // Vệt đất tối sát gốc.
                Stamp(a, aRes, p.x, p.z, Mathf.Max(0.8f, r * 0.18f), channel: 2, weight: 0.45f, fromChannel: 0);
            }
            else if (isBush)
            {
                Stamp(a, aRes, p.x, p.z, 1.8f, channel: 1, weight: 0.7f, fromChannel: 0);
            }
            else if (isRock)
            {
                Stamp(a, aRes, p.x, p.z, 1.6f, channel: 2, weight: 0.6f, fromChannel: 0); // đất mòn
            }
            else if (isVillage)
            {
                Stamp(a, aRes, p.x, p.z, 4.0f, channel: 2, weight: 0.55f, fromChannel: 0);
            }
        }
    }

    // Bán kính bóng tán = nửa bề ngang tán cây thật (clamp cho hợp lý), fallback 3m.
    private static float CanopyRadius(Transform tree)
    {
        var rs = tree.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0)
        {
            return 3f;
        }

        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++)
        {
            b.Encapsulate(rs[i].bounds);
        }

        float r = Mathf.Max(b.extents.x, b.extents.z) * 0.8f;
        return Mathf.Clamp(r, 2.2f, 6f);
    }

    // Cộng mềm 'weight' vào 'channel' trong bán kính (m), rút bớt từ 'fromChannel'.
    private static void Stamp(float[,,] a, int aRes, float wx, float wz, float radiusM,
        int channel, float weight, int fromChannel)
    {
        float cx = (wx - MapMinX) / Width * (aRes - 1);
        float cz = (wz - MapMinZ) / Depth * (aRes - 1);
        float rX = radiusM / Width * (aRes - 1);
        float rZ = radiusM / Depth * (aRes - 1);
        int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - rX));
        int x1 = Mathf.Min(aRes - 1, Mathf.CeilToInt(cx + rX));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(cz - rZ));
        int z1 = Mathf.Min(aRes - 1, Mathf.CeilToInt(cz + rZ));

        for (int y = z0; y <= z1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                float dx = (x - cx) / Mathf.Max(rX, 0.001f);
                float dz = (y - cz) / Mathf.Max(rZ, 0.001f);
                float d2 = dx * dx + dz * dz;
                if (d2 > 1f)
                {
                    continue;
                }

                float fall = Mathf.SmoothStep(1f, 0f, Mathf.Sqrt(d2)); // 1 ở tâm -> 0 ở rìa
                float add = weight * fall;
                float take = Mathf.Min(a[y, x, fromChannel], add);
                a[y, x, fromChannel] -= take;
                a[y, x, channel] += add;
            }
        }
    }

    private static void TuneTerrainMaterial(Terrain terrain)
    {
        terrain.heightmapPixelError = Mathf.Max(terrain.heightmapPixelError, 3f);
        Material m = terrain.materialTemplate;
        if (m != null && m.HasProperty("_Smoothness"))
        {
            m.SetFloat("_Smoothness", 0f);
            EditorUtility.SetDirty(m);
        }
    }

    // =====================================================================
    // Noise tileable + tiện ích
    // =====================================================================

    private static float Fbm(float u, float v, float baseFreq, float offset)
    {
        float sum = 0f;
        float amp = 0.5f;
        float freq = baseFreq;
        for (int o = 0; o < 3; o++)
        {
            sum += TileNoise(u * freq + offset, v * freq + offset, freq, freq) * amp;
            freq *= 2f;
            amp *= 0.5f;
        }

        return Mathf.Clamp01(sum);
    }

    // Perlin nối liền (seamless) theo chu kỳ px,py.
    private static float TileNoise(float x, float y, float px, float py)
    {
        px = Mathf.Max(1f, px);
        py = Mathf.Max(1f, py);
        float fx = Mathf.Repeat(x, px);
        float fy = Mathf.Repeat(y, py);
        float v =
            Mathf.PerlinNoise(fx, fy) * (px - fx) * (py - fy) +
            Mathf.PerlinNoise(fx - px, fy) * fx * (py - fy) +
            Mathf.PerlinNoise(fx, fy - py) * (px - fx) * fy +
            Mathf.PerlinNoise(fx - px, fy - py) * fx * fy;
        return v / (px * py);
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
}

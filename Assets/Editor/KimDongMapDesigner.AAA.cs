using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// AAA open-world extensions: sculpted terrain, sunset, lake, mountains, dense dressing.
/// </summary>
public static partial class KimDongMapDesigner
{
    private static Terrain _activeTerrain;

    // =====================================================================
    // TERRAIN AAA — heightmap · 5 lớp PBR · erosion tự nhiên
    // =====================================================================

    private static void BuildTerrainAAA()
    {
        float width = MapMaxX - MapMinX;
        float depth = MapMaxZ - MapMinZ;

        var td = new TerrainData
        {
            heightmapResolution = 513,
            baseMapResolution = 2048,
            alphamapResolution = 1024,
        };
        td.SetDetailResolution(1024, 16);
        td.size = new Vector3(width, TerrainMaxHeight, depth);

        int hr = td.heightmapResolution;
        float[,] heights = new float[hr, hr];
        float lakeX = 22f;
        float lakeZ = 14f;

        for (int y = 0; y < hr; y++)
        {
            float nz = y / (float)(hr - 1);
            float wz = MapMinZ + nz * depth;
            for (int x = 0; x < hr; x++)
            {
                float nx = x / (float)(hr - 1);
                float wx = MapMinX + nx * width;
                heights[y, x] = ComputeHeightNormalized(wx, wz, lakeX, lakeZ);
            }
        }

        td.SetHeights(0, 0, heights);

        EnsureFolder(TerrainLayersFolder);
        var grass = MakeTerrainLayer("Layer_GrassMoss", TexGrassAlbedo, TexGrassNormal, 8f);
        var dirt = MakeTerrainLayer("Layer_DryDirt", TexDirtAlbedo, TexDirtNormal, 6f);
        var rock = MakeTerrainLayer("Layer_Rock", TexCobbleAlbedo, TexCobbleNormal, 4f);
        var mud = MakeTerrainLayer("Layer_Mud", TexDirtAlbedo, TexDirtNormal, 3.5f);
        var sand = MakeTerrainLayer("Layer_Sand", TexCobbleAlbedo, TexCobbleNormal, 10f);
        td.terrainLayers = new[] { grass, dirt, rock, mud, sand };

        int layers = td.terrainLayers.Length;
        int aRes = td.alphamapResolution;
        float[,,] alpha = new float[aRes, aRes, layers];

        for (int y = 0; y < aRes; y++)
        {
            float wz = MapMinZ + (y / (float)(aRes - 1)) * depth;
            for (int x = 0; x < aRes; x++)
            {
                float wx = MapMinX + (x / (float)(aRes - 1)) * width;
                int hx = Mathf.Clamp(Mathf.RoundToInt(x / (float)(aRes - 1) * (hr - 1)), 0, hr - 1);
                int hy = Mathf.Clamp(Mathf.RoundToInt(y / (float)(aRes - 1) * (hr - 1)), 0, hr - 1);
                float h = heights[hy, hx] * TerrainMaxHeight;
                float slope = SampleSlope(heights, hr, hx, hy, width, depth);
                float distPath = DistanceToPath(wx, wz);
                float distStream = Mathf.Abs(wx - 58f);
                float distLake = Vector2.Distance(new Vector2(wx, wz), new Vector2(lakeX, lakeZ));

                float grassW = Mathf.Clamp01(1.2f - slope * 2.2f);
                float dirtW = Mathf.Clamp01(1f - Mathf.InverseLerp(1.5f, 5f, distPath));
                float rockW = Mathf.Clamp01(Mathf.InverseLerp(0.22f, 0.42f, slope));
                float mudW = Mathf.Clamp01(1f - Mathf.InverseLerp(2f, 7f, distStream)) * 0.5f;
                mudW += Mathf.Clamp01(1f - distLake / 5f) * 0.35f;
                float sandW = Mathf.Clamp01(1f - Mathf.InverseLerp(1.5f, 4f, distStream)) * 0.4f;
                sandW += Mathf.Clamp01(1f - distLake / 3.5f) * 0.5f;

                float n = Mathf.PerlinNoise(wx * 0.31f + 17f, wz * 0.29f) * 0.2f;
                grassW = Mathf.Clamp01(grassW + n - 0.1f);
                dirtW = Mathf.Clamp01(dirtW + n * 0.5f);

                float sum = grassW + dirtW + rockW + mudW + sandW + 1e-4f;
                alpha[y, x, 0] = grassW / sum;
                alpha[y, x, 1] = dirtW / sum;
                alpha[y, x, 2] = rockW / sum;
                alpha[y, x, 3] = mudW / sum;
                alpha[y, x, 4] = sandW / sum;
            }
        }

        td.SetAlphamaps(0, 0, alpha);

        if (AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath) != null)
        {
            AssetDatabase.DeleteAsset(TerrainDataPath);
        }

        AssetDatabase.CreateAsset(td, TerrainDataPath);

        GameObject terrainGo = Terrain.CreateTerrainGameObject(td);
        terrainGo.name = "Terrain_AAA";
        terrainGo.transform.position = new Vector3(MapMinX, 0f, MapMinZ);
        terrainGo.isStatic = true;

        _activeTerrain = terrainGo.GetComponent<Terrain>();
        if (_activeTerrain != null)
        {
            _activeTerrain.heightmapPixelError = 2f;
            _activeTerrain.drawInstanced = true;
            _activeTerrain.materialTemplate = EnsureUrpTerrainMaterial();
        }

        AssetDatabase.SaveAssets();
    }

    private static float ComputeHeightNormalized(float wx, float wz, float lakeX, float lakeZ)
    {
        // Đồi lăn nhẹ (biên độ thấp để không chôn camera / không tạo hố tối).
        float h = 0.35f;
        h += (Mathf.PerlinNoise(wx * 0.03f, wz * 0.035f) - 0.5f) * 0.28f;
        h += (Mathf.PerlinNoise(wx * 0.09f + 40f, wz * 0.08f) - 0.5f) * 0.12f;
        // Micro-undulation: phá mặt phẳng "sân bóng", đất gợn sóng tự nhiên.
        h += (Mathf.PerlinNoise(wx * 0.22f + 90f, wz * 0.20f + 12f) - 0.5f) * 0.05f;

        // Vài gò thoải đặt LỆCH khỏi trục đường mòn (giữ path phẳng dễ đi).
        h += SoftHill(wx, wz, 30f, 20f, 12f) * 0.16f;   // gò bắc khu đồng cỏ
        h += SoftHill(wx, wz, 84f, -18f, 14f) * 0.18f;  // gò nam gần trạm gác
        h += SoftHill(wx, wz, 12f, -20f, 10f) * 0.12f;  // mô đất tây-nam

        // San phẳng nhẹ dọc đường mòn để không gồ ghề chỗ đi lại.
        float distPath = DistanceToPath(wx, wz);
        float pathFlat = Mathf.Clamp01(1f - distPath / 3.5f);
        h = Mathf.Lerp(h, 0.35f, pathFlat * 0.6f);

        // Thung lũng suối nông.
        float stream = Mathf.Abs(wx - 58f);
        h -= Mathf.Clamp01(1f - stream / 9f) * 0.10f;

        // Hồ nhỏ (lõm nhẹ).
        float lakeD = Vector2.Distance(new Vector2(wx, wz), new Vector2(lakeX, lakeZ));
        h -= Mathf.Clamp01(1f - lakeD / 6f) * 0.10f;

        // Gò cao dần ở biên (không dốc đứng).
        float edgeX = Mathf.Min(wx - MapMinX, MapMaxX - wx);
        float edgeZ = Mathf.Min(wz - MapMinZ, MapMaxZ - wz);
        float edge = Mathf.Min(edgeX, edgeZ);
        if (edge < 12f)
        {
            h += (1f - edge / 12f) * 0.22f;
        }

        return Mathf.Clamp01(h);
    }

    // Gò tròn thoải (Gaussian-ish) tại (cx,cz) bán kính r.
    private static float SoftHill(float wx, float wz, float cx, float cz, float r)
    {
        float d = Vector2.Distance(new Vector2(wx, wz), new Vector2(cx, cz));
        float t = Mathf.Clamp01(1f - d / r);
        return t * t * (3f - 2f * t); // smoothstep
    }

    private static float SampleHeightFromNormalized(
        float[,] heights, int hr, float wx, float wz, float width, float depth)
    {
        float nx = (wx - MapMinX) / width;
        float nz = (wz - MapMinZ) / depth;
        int ix = Mathf.Clamp(Mathf.RoundToInt(nx * (hr - 1)), 0, hr - 1);
        int iz = Mathf.Clamp(Mathf.RoundToInt(nz * (hr - 1)), 0, hr - 1);
        return heights[iz, ix] * TerrainMaxHeight;
    }

    private static float SampleSlope(float[,] heights, int hr, int x, int y, float width, float depth)
    {
        int x1 = Mathf.Clamp(x + 1, 0, hr - 1);
        int y1 = Mathf.Clamp(y + 1, 0, hr - 1);
        float h = heights[y, x];
        float dx = (heights[y, x1] - h) * TerrainMaxHeight / (width / hr);
        float dz = (heights[y1, x] - h) * TerrainMaxHeight / (depth / hr);
        return Mathf.Clamp01(Mathf.Sqrt(dx * dx + dz * dz) * 0.35f);
    }

    private static float SampleTerrainY(float x, float z)
    {
        if (_activeTerrain == null)
        {
            _activeTerrain = Object.FindFirstObjectByType<Terrain>();
        }

        if (_activeTerrain == null)
        {
            return 0f;
        }

        return _activeTerrain.SampleHeight(new Vector3(x, 0f, z));
    }

    // =====================================================================
    // HỒ NƯỚC + ĐỒ HOANG HÔN + CAMERA THIRD-PERSON
    // =====================================================================

    private static void BuildLake()
    {
        Material water = LoadOrCreateWaterMat();
        float lakeX = 22f;
        float lakeZ = 14f;
        float y = SampleTerrainY(lakeX, lakeZ) + 0.04f;

        GameObject lake = GameObject.CreatePrimitive(PrimitiveType.Plane);
        lake.name = "Lake_Small";
        DestroyCollider(lake);
        lake.transform.position = new Vector3(lakeX, y, lakeZ);
        lake.transform.localScale = new Vector3(1.4f, 1f, 1.1f);
        SetMat(lake, water);
        var flow = lake.AddComponent<KD_WaterFlow>();
        flow.flowSpeed = new Vector2(0.01f, 0.02f);
        flow.bobAmplitude = 0.02f;
    }

    private static void SetupSunsetLighting()
    {
        var lightGo = new GameObject("Sun_GoldenHour");
        Light sun = lightGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.15f;
        sun.color = new Color(1f, 0.85f, 0.66f);
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.88f;
        sun.shadowBias = 0.05f;
        sun.shadowNormalBias = 0.4f;
        lightGo.transform.rotation = Quaternion.Euler(34f, -50f, 0f);

        var fillGo = new GameObject("Fill_SkyAmbient");
        Light fill = fillGo.AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.intensity = 0.30f;
        fill.color = new Color(0.50f, 0.60f, 0.80f);
        fill.shadows = LightShadows.None;
        fillGo.transform.rotation = Quaternion.Euler(30f, 135f, 0f);

        // Rim / god-ray accent.
        var rimGo = new GameObject("Rim_GodRay");
        Light rim = rimGo.AddComponent<Light>();
        rim.type = LightType.Directional;
        rim.intensity = 0.45f;
        rim.color = new Color(1f, 0.85f, 0.55f);
        rim.shadows = LightShadows.None;
        rimGo.transform.rotation = Quaternion.Euler(18f, -30f, 0f);

        Material sky = CreateSunsetSkybox();
        if (sky != null)
        {
            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
        }

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.48f, 0.62f);
        RenderSettings.ambientEquatorColor = new Color(0.62f, 0.45f, 0.32f);
        RenderSettings.ambientGroundColor = new Color(0.18f, 0.14f, 0.10f);
        RenderSettings.reflectionIntensity = 0.85f;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.82f, 0.72f, 0.56f);
        RenderSettings.fogDensity = 0.0024f;

        DynamicGI.UpdateEnvironment();
    }

    private static Material CreateSunsetSkybox()
    {
        Shader sky = Shader.Find("Skybox/Procedural");
        if (sky == null)
        {
            return null;
        }

        const string path = "Assets/Materials/Sky_Sunset.mat";
        EnsureFolder("Assets/Materials");
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(sky) { name = "Sky_Sunset" };
            AssetDatabase.CreateAsset(m, path);
        }

        m.shader = sky;
        m.SetFloat("_SunSize", 0.065f);
        m.SetFloat("_SunSizeConvergence", 4f);
        m.SetFloat("_AtmosphereThickness", 1.35f);
        m.SetColor("_SkyTint", new Color(0.72f, 0.48f, 0.32f));
        m.SetColor("_GroundColor", new Color(0.28f, 0.20f, 0.14f));
        m.SetFloat("_Exposure", 1.15f);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Camera SetupOpenWorldCamera()
    {
        var camGo = new GameObject("OpenWorldCamera");
        Camera cam = camGo.AddComponent<Camera>();
        camGo.tag = "MainCamera";
        cam.orthographic = false;
        cam.fieldOfView = 55f;
        cam.nearClipPlane = 0.2f;
        cam.farClipPlane = 600f;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.allowHDR = true;
        cam.allowMSAA = true;

        // Third-person RPG: sau lưng, nhìn rộng cảnh quan.
        // Nhìn dọc đường mòn +X, đủ cao để thấy cảnh quan, không xuyên tán.
        camGo.transform.position = new Vector3(26f, 15f, -22f);
        camGo.transform.rotation = Quaternion.Euler(22f, 34f, 0f);
        return cam;
    }

    // =====================================================================
    // WORLD DRESSING — núi xa · vách đá · sương · gỗ mục · bờ suối
    // =====================================================================

    private static void BuildAAAWorldDressing(Transform zone)
    {
        // CHỈ dùng model SẠCH (không đế đất). Các diorama (Trees_Set, RockFormation,
        // RockyOutcrop, StumpsRocksBamboo, ForestBackdrop) có đế đất dày -> gây "đảo nổi",
        // nên KHÔNG dùng. Cây rừng đã có từ hệ Cay + FoliagePass.
        GameObject mud = LoadEnv("Mud_Puddles_Set");
        GameObject fog = LoadEnv("Fog_Mist_Cards_Set");
        GameObject cay = P("Cay");
        GameObject da = P("Da");

        Material fogMat = SolidMat("Env_Fog", new Color(0.98f, 0.86f, 0.66f, 0.28f), 0f);

        // Cây thêm rải thưa (dùng Cay sạch) — giữ khoảng trống cho tầm nhìn gameplay.
        for (int i = 0; i < 12; i++)
        {
            float x = Random.Range(MapMinX + 6f, MapMaxX - 6f);
            float z = Random.Range(MapMinZ + 5f, MapMaxZ - 5f);
            if (DistanceToPath(x, z) < 5f)
            {
                continue;
            }

            Place(cay, x, z, zone, scale: Random.Range(0.8f, 1.5f), randomYaw: true, collider: false);
        }

        // Đá lớn rải cụm (Da sạch), nép vào nhau kiểu bãi đá.
        for (int i = 0; i < 14; i++)
        {
            float cx = Random.Range(MapMinX + 6f, MapMaxX - 6f);
            float cz = Random.Range(MapMinZ + 4f, MapMaxZ - 4f);
            if (DistanceToPath(cx, cz) < 3f)
            {
                continue;
            }

            int cluster = Random.Range(1, 4);
            for (int j = 0; j < cluster; j++)
            {
                float ox = cx + Random.Range(-1.5f, 1.5f);
                float oz = cz + Random.Range(-1.5f, 1.5f);
                Place(da, ox, oz, zone, scale: Random.Range(0.35f, 0.9f), randomYaw: true, collider: false);
            }
        }

        // Vũng bùn ven suối (mud phẳng — ăn theo terrain).
        if (mud != null)
        {
            for (int i = 0; i < 10; i++)
            {
                float x = Random.Range(50f, 66f);
                float z = Random.Range(MapMinZ + 4f, MapMaxZ - 4f);
                PlaceModel(mud, null, x, z, 0.4f, zone);
            }
        }

        // Thẻ sương mờ tạo chiều sâu khí quyển (đặt cao, không đế).
        if (fog != null)
        {
            for (int i = 0; i < 6; i++)
            {
                float x = Random.Range(24f, 96f);
                float z = Random.Range(MapMinZ + 3f, MapMaxZ - 3f);
                var f = PlaceModel(fog, fogMat, x, z, Random.Range(3f, 5f), zone, randomYaw: true);
                if (f != null)
                {
                    f.transform.position += Vector3.up * Random.Range(1.5f, 3f);
                }
            }
        }
    }

    private static GameObject LoadEnv(string name) =>
        AssetDatabase.LoadAssetAtPath<GameObject>($"{EnvExtraFolder}/{name}.glb");

    // =====================================================================
    // NỀN XA — DÃY NÚI SILHOUETTE (mở rộng tầm nhìn, không đổi vùng chơi)
    // =====================================================================

    private static void BuildDistantMountains(Transform zone)
    {
        // Núi = mesh nón thấp-poly TỰ SINH (silhouette sạch), unlit + fog aerial haze.
        // Tránh dùng model đá xoắn (bị mặt trời chiếu trắng, lộ hình khối lạ).
        Material near = MountainMat("Mountain_Near", new Color(0.44f, 0.43f, 0.47f));
        Material far = MountainMat("Mountain_Far", new Color(0.56f, 0.52f, 0.52f));

        // Dãy phía Bắc (xa +Z) — layer chính nhìn thẳng từ camera.
        BuildRidge(near, zone, axis: 'x', line: MapMaxZ + 200f, from: MapMinX - 160f, to: MapMaxX + 160f,
            step: 55f, syMin: 85f, syMax: 135f);
        BuildRidge(far, zone, axis: 'x', line: MapMaxZ + 320f, from: MapMinX - 240f, to: MapMaxX + 240f,
            step: 70f, syMin: 120f, syMax: 185f);

        // Dãy phía Nam (xa -Z).
        BuildRidge(far, zone, axis: 'x', line: MapMinZ - 250f, from: MapMinX - 200f, to: MapMaxX + 200f,
            step: 65f, syMin: 100f, syMax: 160f);

        // Dãy phía Đông (xa +X) — đóng khung điểm tập kết cuối path.
        BuildRidge(near, zone, axis: 'z', line: MapMaxX + 210f, from: MapMinZ - 160f, to: MapMaxZ + 160f,
            step: 58f, syMin: 90f, syMax: 140f);

        // Dãy phía Tây (xa -X) — sau lưng làng.
        BuildRidge(far, zone, axis: 'z', line: MapMinX - 250f, from: MapMinZ - 160f, to: MapMaxZ + 160f,
            step: 68f, syMin: 100f, syMax: 160f);
    }

    private static void BuildRidge(
        Material mat, Transform zone, char axis, float line,
        float from, float to, float step, float syMin, float syMax)
    {
        for (float t = from; t <= to; t += Random.Range(step * 0.75f, step * 1.15f))
        {
            float sy = Random.Range(syMin, syMax);
            float sx = sy * Random.Range(0.7f, 1.2f);
            float sz = sy * Random.Range(0.7f, 1.2f);
            float jitter = Random.Range(-step * 0.4f, step * 0.4f);

            float x, z;
            if (axis == 'x')
            {
                x = t;
                z = line + jitter;
            }
            else
            {
                x = line + jitter;
                z = t;
            }

            PlaceMountain(x, z, sx, sy, sz, Random.Range(0f, 360f), mat, zone);
        }
    }

    private static void PlaceMountain(
        float x, float z, float sx, float sy, float sz, float yaw, Material mat, Transform zone)
    {
        var go = new GameObject("DistantMountain");
        go.transform.SetParent(zone, false);
        go.transform.position = new Vector3(x, -sy * 0.04f, z);
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = new Vector3(sx, sy, sz);

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = GetMountainMesh(Random.Range(0, 6));
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    // Material núi: Unlit (không bị highlight nắng làm trắng), fog vẫn phủ.
    private static Material MountainMat(string name, Color c)
    {
        Material m = FlowerMat(name, c); // FlowerMat = URP/Unlit
        if (m != null && m.HasProperty("_Cull"))
        {
            m.SetFloat("_Cull", 0f); // tránh mất mặt do winding
        }

        return m;
    }

    // Mesh nón thấp-poly có nhiễu để tạo dáng núi tự nhiên. Lưu asset để bền qua reload.
    private static Mesh GetMountainMesh(int variant)
    {
        string path = $"Assets/Models/Generated/Mountain_{variant}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            return existing;
        }

        EnsureFolder("Assets/Models/Generated");
        Mesh m = BuildConeMesh(seg: 7 + variant % 4, jitterR: 0.20f + 0.03f * variant, seed: 1000 + variant);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Mesh BuildConeMesh(int seg, float jitterR, int seed)
    {
        var rng = new System.Random(seed);
        var verts = new System.Collections.Generic.List<Vector3>();
        var tris = new System.Collections.Generic.List<int>();

        Vector3 apex = new Vector3(
            ((float)rng.NextDouble() - 0.5f) * 0.3f, 1f, ((float)rng.NextDouble() - 0.5f) * 0.3f);
        verts.Add(apex); // 0

        int ringStart = verts.Count;
        for (int i = 0; i < seg; i++)
        {
            float a = (i / (float)seg) * Mathf.PI * 2f;
            float rr = 1f + (float)(rng.NextDouble() - 0.5) * 2f * jitterR;
            float by = (float)rng.NextDouble() * 0.06f;
            verts.Add(new Vector3(Mathf.Cos(a) * rr, by, Mathf.Sin(a) * rr));
        }

        for (int i = 0; i < seg; i++)
        {
            int a0 = ringStart + i;
            int a1 = ringStart + (i + 1) % seg;
            tris.Add(0);
            tris.Add(a1);
            tris.Add(a0);
        }

        var mesh = new Mesh { name = $"ConeMountain_{seed}" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // =====================================================================
    // CHI TIẾT NỀN RỪNG — gỗ đổ · đá rêu · bụi · hoa dại (forest floor detail)
    // =====================================================================

    private static void BuildGroundDetailPass(Transform zone)
    {
        GameObject da = P("Da");
        GameObject fern = LoadFoliage("Ferns_Vines_Set");
        Material woodMat = SolidMat("Detail_Log", new Color(0.30f, 0.22f, 0.14f), 0.06f);
        Material mFern = SolidMat("Foliage_Fern", new Color(0.20f, 0.40f, 0.17f), 0.05f);

        Material[] flowerMats =
        {
            FlowerMat("Flower_White", new Color(0.95f, 0.95f, 0.90f)),
            FlowerMat("Flower_Yellow", new Color(0.98f, 0.85f, 0.28f)),
            FlowerMat("Flower_Pink", new Color(0.92f, 0.52f, 0.70f)),
            FlowerMat("Flower_Violet", new Color(0.62f, 0.46f, 0.86f)),
        };

        // Cụm chi tiết "detail island": gỗ mục + đá rêu + dương xỉ quây nhau.
        int made = 0, attempts = 0;
        while (made < 18 && attempts < 240)
        {
            attempts++;
            float x = Random.Range(MapMinX + 6f, MapMaxX - 6f);
            float z = Random.Range(MapMinZ + 5f, MapMaxZ - 5f);
            if (DistanceToPath(x, z) < 4f)
            {
                continue;
            }

            made++;

            if (Random.value < 0.6f)
            {
                CreateFallenLog(x, z, Random.Range(0f, 360f),
                    Random.Range(2.2f, 3.8f), Random.Range(0.18f, 0.30f), woodMat, zone);
            }

            int rc = Random.Range(2, 5);
            for (int i = 0; i < rc; i++)
            {
                Place(da, x + Random.Range(-1.6f, 1.6f), z + Random.Range(-1.6f, 1.6f), zone,
                    scale: Random.Range(0.2f, 0.5f), randomYaw: true, collider: false);
            }

            if (fern != null)
            {
                int fc = Random.Range(2, 4);
                for (int i = 0; i < fc; i++)
                {
                    PlaceFoliage(fern, mFern, x + Random.Range(-1.4f, 1.4f), z + Random.Range(-1.4f, 1.4f),
                        Random.Range(0.35f, 0.6f), zone);
                }
            }
        }

        // Vạt hoa dại ven đường / khoảng trống — điểm màu dẫn mắt (foreground pop).
        int flowers = 0, fatt = 0;
        while (flowers < 55 && fatt < 400)
        {
            fatt++;
            float x = Random.Range(MapMinX + 5f, MapMaxX - 5f);
            float z = Random.Range(MapMinZ + 4f, MapMaxZ - 4f);
            float dp = DistanceToPath(x, z);
            if (dp < 1.8f || dp > 9f)
            {
                continue;
            }

            flowers++;
            CreateFlower(x, z, flowerMats[Random.Range(0, flowerMats.Length)], zone);
        }
    }

    private static void CreateFallenLog(
        float x, float z, float yaw, float len, float rad, Material mat, Transform zone)
    {
        var log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        log.name = "FallenLog";
        DestroyCollider(log);
        log.transform.SetParent(zone, false);
        log.transform.position = new Vector3(x, SampleTerrainY(x, z) + rad * 0.7f, z);
        log.transform.rotation = Quaternion.Euler(Random.Range(-6f, 6f), yaw, 90f);
        log.transform.localScale = new Vector3(rad, len * 0.5f, rad);
        SetMat(log, mat);
    }

    private static void CreateFlower(float x, float z, Material mat, Transform zone)
    {
        float h = Random.Range(0.18f, 0.34f);
        var root = new GameObject("Flower");
        root.transform.SetParent(zone, false);
        root.transform.position = new Vector3(x, SampleTerrainY(x, z), z);
        root.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        for (int i = 0; i < 2; i++)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "Petal";
            DestroyCollider(q);
            q.transform.SetParent(root.transform, false);
            q.transform.localPosition = new Vector3(0f, h * 0.5f, 0f);
            q.transform.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
            q.transform.localScale = new Vector3(h * 0.8f, h, 1f);
            SetMat(q, mat);
        }
    }

    private static Material FlowerMat(string name, Color c)
    {
        string path = $"Assets/Materials/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null)
        {
            m.SetColor("_BaseColor", c);
            return m;
        }

        Shader sh = Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null)
        {
            return null;
        }

        EnsureFolder("Assets/Materials");
        m = new Material(sh) { name = name };
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_BaseColor") == false && m.HasProperty("_Color"))
        {
            m.SetColor("_Color", c);
        }

        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // =====================================================================
    // LANDMARK — cây cổ thụ + mô đá cairn (mốc định hướng, tích hợp tự nhiên)
    // =====================================================================

    private static void BuildLandmarks(Transform zone)
    {
        GameObject cay = P("Cay");
        GameObject da = P("Da");
        GameObject fern = LoadFoliage("Ferns_Vines_Set");
        Material mFern = SolidMat("Foliage_Fern", new Color(0.20f, 0.40f, 0.17f), 0.05f);
        Material woodMat = SolidMat("Detail_Log", new Color(0.30f, 0.22f, 0.14f), 0.06f);

        // (1) CÂY CỔ THỤ — điểm nhấn thị giác ở khoảng trống nam đường mòn.
        float hx = 40f, hz = -13f;
        Place(cay, hx, hz, zone, scale: 2.9f, randomYaw: true, collider: false);

        for (int i = 0; i < 7; i++)
        {
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float r = Random.Range(2.5f, 4.5f);
            Place(da, hx + Mathf.Cos(ang) * r, hz + Mathf.Sin(ang) * r, zone,
                scale: Random.Range(0.4f, 0.9f), randomYaw: true, collider: false);
        }

        if (fern != null)
        {
            for (int i = 0; i < 6; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float r = Random.Range(2f, 4f);
                PlaceFoliage(fern, mFern, hx + Mathf.Cos(ang) * r, hz + Mathf.Sin(ang) * r,
                    Random.Range(0.4f, 0.7f), zone);
            }
        }

        CreateFallenLog(hx + 3f, hz + 2.5f, 40f, 3.6f, 0.30f, woodMat, zone);

        // (2) MÔ ĐÁ — cụm đá tự nhiên cắm đất (mốc định hướng gần khúc cua trạm gác).
        BuildRockOutcrop(da, 74f, 9f, zone);
    }

    private static void BuildRockOutcrop(GameObject da, float cx, float cz, Transform zone)
    {
        if (da == null)
        {
            return;
        }

        Material rockMat = SolidMat("Landmark_Rock", new Color(0.42f, 0.40f, 0.36f), 0.06f);
        GameObject fern = LoadFoliage("Ferns_Vines_Set");
        Material mFern = SolidMat("Foliage_Fern", new Color(0.20f, 0.40f, 0.17f), 0.05f);

        // 1 tảng chủ đạo + vài tảng vừa nép quanh, KHÔNG xếp tháp -> đọc như gò đá.
        var big = Place(da, cx, cz, zone, scale: 1.6f, randomYaw: true, collider: false);
        RetintTree(big, rockMat);
        if (big != null)
        {
            big.transform.position += Vector3.down * 0.5f; // cắm chân xuống đất
        }

        for (int i = 0; i < 5; i++)
        {
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float r = Random.Range(1.6f, 3.4f);
            var rk = Place(da, cx + Mathf.Cos(ang) * r, cz + Mathf.Sin(ang) * r, zone,
                scale: Random.Range(0.5f, 1.0f), randomYaw: true, collider: false);
            RetintTree(rk, rockMat);
        }

        if (fern != null)
        {
            for (int i = 0; i < 5; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float r = Random.Range(2f, 3.6f);
                PlaceFoliage(fern, mFern, cx + Mathf.Cos(ang) * r, cz + Mathf.Sin(ang) * r,
                    Random.Range(0.4f, 0.7f), zone);
            }
        }
    }

    /// <summary>
    /// GLB Meshy (Trees_Set, ForestBackdrop, diorama...) thường kèm ĐẾ ĐẤT phẳng.
    /// Xóa các renderer phẳng-rộng nằm ở đáy để hết "đảo cát bay" + tấm cắt xuyên cây.
    /// </summary>
    public static void StripFlatPlates(GameObject inst)
    {
        if (inst == null)
        {
            return;
        }

        var renderers = inst.GetComponentsInChildren<MeshRenderer>();
        if (renderers.Length <= 1)
        {
            return; // model 1 mảnh — không đụng vào
        }

        Bounds whole = WorldBounds(inst);
        float lowBandTop = whole.min.y + whole.size.y * 0.28f;
        int removed = 0;

        foreach (var r in renderers)
        {
            Bounds rb = r.bounds;
            float footprint = rb.size.x * rb.size.z;
            float thickness = rb.size.y;
            bool flat = thickness < Mathf.Max(0.3f, Mathf.Max(rb.size.x, rb.size.z) * 0.12f);
            bool wide = footprint > 1.5f;
            bool nearBottom = rb.center.y <= lowBandTop;

            if (flat && wide && nearBottom && removed < renderers.Length - 1)
            {
                Object.DestroyImmediate(r.gameObject);
                removed++;
            }
        }
    }

    // =====================================================================
    // VFX — côn trùng + gió
    // =====================================================================

    private static void BuildInsectParticles(Transform parent)
    {
        var go = new GameObject("Ambient_Insects");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(40f, 2.5f, 0f);

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = 6f;
        main.startSpeed = 0.35f;
        main.startSize = 0.04f;
        main.startColor = new Color(0.9f, 0.95f, 0.7f, 0.35f);
        main.maxParticles = 80;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = ps.emission;
        emission.rateOverTime = 12f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(90f, 4f, 50f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.4f;
        noise.frequency = 0.6f;
    }

    private static void AttachWindToFoliage(GameObject root)
    {
        Transform foliage = root.transform.Find("ThamThucVat_Foliage");
        if (foliage == null)
        {
            return;
        }

        foreach (Transform child in foliage.GetComponentsInChildren<Transform>(true))
        {
            if (child.childCount == 0 && child.GetComponent<MeshRenderer>() != null)
            {
                if (child.GetComponent<KD_WindSway>() == null)
                {
                    var w = child.gameObject.AddComponent<KD_WindSway>();
                    w.phaseOffset = Random.Range(0f, 6.28f);
                }
            }
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.Contains("Cay") || t.name.Contains("Tree"))
            {
                if (t.GetComponent<KD_WindSway>() == null)
                {
                    var w = t.gameObject.AddComponent<KD_WindSway>();
                    w.swayAmount = 0.04f;
                    w.swaySpeed = 0.35f;
                }
            }
        }
    }
}

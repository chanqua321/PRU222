using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// KIM ĐỒNG — BƯỚC CHÂN THẦM LẶNG · Realistic Map Designer (Level 1 Tutorial)
/// Bám sát tài liệu khảo sát 3D: 11 asset · 5 zone · level-flow stealth.
/// Nâng cấp "chân thật" theo Section 3: rừng viền dày, bụi rậm rải nền,
/// vách đá biên bản đồ, đường mòn đất mòn, suối có mặt nước, sương sớm + nắng vàng.
///
/// Menu: Kim Đồng / ★★ Gen Map Chân Thật (Designer)
/// Scene xuất ra: Assets/Scenes/Level1_Realistic.unity  (KHÔNG đụng scene cũ)
/// </summary>
public static partial class KimDongMapDesigner
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string EnvExtraFolder = "Assets/Models/Environment_Extra";
    private const float TerrainMaxHeight = 7f;
    private const string PrefabFolder = "Assets/Prefabs/Level1";
    private const string RootName = "=== MAP CHAN THAT (DOC) ===";

    // Map footprint (mét). Tiến trình người chơi chạy dọc trục +X.
    private const float MapMinX = 0f;
    private const float MapMaxX = 110f;
    private const float MapMinZ = -28f;
    private const float MapMaxZ = 28f;

    private const string GroundDatPath = "Assets/Materials/Ground_Dat.mat";
    private const string GroundDatWarPath = "Assets/Materials/Ground_DatWar.mat";
    private const string GroundGrassPath = "Assets/Materials/Ground_Grass.mat";
    private const string WaterMatPath = "Assets/Materials/Water_Stream.mat";
    private const string SkyboxMatPath = "Assets/Materials/Sky_Morning.mat";
    private const string FoamMatPath = "Assets/Materials/Water_Foam.mat";
    private const string VolumeProfilePath = "Assets/Settings/KimDong_PostFX.asset";
    private const string UrpAssetPath = "Assets/Settings/KimDong_URP.asset";
    private const string ParticleMatPath = "Assets/Materials/Dust_Mote.mat";

    // Foliage models (đã copy vào project).
    private const string FoliageFolder = "Assets/Models/Foliage";

    // Terrain textures (đã copy vào project).
    private const string TexGrassAlbedo = "Assets/Textures/Terrain/grass_moss_albedo.png";
    private const string TexGrassNormal = "Assets/Textures/Terrain/grass_moss_normal.png";
    private const string TexDirtAlbedo = "Assets/Textures/Terrain/dry_soil_albedo.png";
    private const string TexDirtNormal = "Assets/Textures/Terrain/dry_soil_normal.png";
    private const string TexCobbleAlbedo = "Assets/Textures/Terrain/cobble_albedo.png";
    private const string TexCobbleNormal = "Assets/Textures/Terrain/cobble_normal.png";

    private const string TerrainDataPath = "Assets/Settings/Level1_TerrainData.asset";
    private const string TerrainLayersFolder = "Assets/Settings/TerrainLayers";

    // Props kể chuyện (đã copy vào project).
    private const string PropsFolder = "Assets/Models/Props_Extra";
    private const string StrawHutPath = "Assets/Models/Straw_Hut_.glb";
    private const string HenHousePath = "Assets/Models/Thatched_Hen_House.glb";

    /// <summary>Chỉ dựng bối cảnh — không đặt nhân vật/chó tuần tra (gắn sau).</summary>
    private const bool EnvironmentOnly = true;

    // Đường mòn chính (X,Z) — người chơi đi theo polyline này.
    private static readonly Vector2[] MainPath =
    {
        new Vector2(4f, 0f),    // cửa nhà sàn
        new Vector2(16f, 2f),
        new Vector2(30f, -2f),  // đường mòn ẩn nấp
        new Vector2(44f, -4f),  // đồng cỏ trâu
        new Vector2(58f, 0f),   // cầu / suối
        new Vector2(74f, -2f),
        new Vector2(90f, 4f),   // trạm gác địch
        new Vector2(104f, 0f),  // điểm tập kết
    };

    private static Dictionary<string, GameObject> _prefabs;

    [MenuItem("Kim Đồng/★★ Gen Map Chân Thật (Designer)", priority = 0)]
    public static void GenerateFromMenu()
    {
        if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Gen Map Chân Thật"))
        {
            return;
        }

        if (!EditorUtility.DisplayDialog(
                "Kim Đồng — Gen Map Chân Thật",
                "Tạo map Level 1 đầy đủ vào scene MỚI:\n" +
                "Assets/Scenes/Level1_Realistic.unity\n\n" +
                "• 11 asset theo đúng level-flow\n" +
                "• Rừng viền + bụi rậm rải + vách đá biên (chống trống)\n" +
                "• Đường mòn đất, suối có nước, sương sớm + nắng vàng\n" +
                "• Camera isometric\n\n" +
                "Scene cũ Level1_Tutorial.unity KHÔNG bị ảnh hưởng.",
                "Gen ngay",
                "Hủy"))
        {
            return;
        }

        Generate();
    }

    /// <summary>Entry cho batchmode: Unity -executeMethod KimDongMapDesigner.Generate</summary>
    public static void Generate()
    {
        Debug.Log("=== KimDongMapDesigner: START ===");

        EnsurePrefabsExist();
        _prefabs = LoadAllPrefabs();

        int missing = 0;
        foreach (var kv in _prefabs)
        {
            if (kv.Value == null)
            {
                Debug.LogError($"[MapDesigner] Thiếu prefab: {kv.Key}.prefab — chạy 'Kim Đồng/★ Setup A-Z' trước.");
                missing++;
            }
        }

        if (missing > 0)
        {
            Debug.LogError($"[MapDesigner] Hủy: thiếu {missing} prefab. Hãy chạy Setup A-Z để tạo prefab từ GLB.");
            return;
        }

        Random.InitState(20260629);

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        EnsureExternalImported();
        TuneUrpAsset();
        SetupSunsetLighting();
        Camera cam = SetupOpenWorldCamera();
        SetupPostProcessing(cam);
        BuildTerrainAAA();
        BuildStreamWater();
        BuildLake();

        GameObject root = new GameObject(RootName);

        BuildZone1_Village(CreateZone(root.transform, "Zone1_LangNaMa"));
        BuildZone2_StealthTrail(CreateZone(root.transform, "Zone2_DuongMonAnNap"));
        BuildZone3_Pasture(CreateZone(root.transform, "Zone3_DongCoNguyTrang"));
        BuildZone4_River(CreateZone(root.transform, "Zone4_ConSuoiCauGo"));
        BuildZone5_Outpost(CreateZone(root.transform, "Zone5_TramGacDich"));

        BuildPerimeterForestAndCliffs(CreateZone(root.transform, "Bien_RungVaVachDa"));
        BuildAAAWorldDressing(CreateZone(root.transform, "AAA_WorldDressing"));
        BuildDistantMountains(CreateZone(root.transform, "Nen_NuiXa"));
        BuildSettingProps(CreateZone(root.transform, "BoiCanh_Props"));
        FoliagePass(CreateZone(root.transform, "ThamThucVat_Foliage"));
        BuildGroundDetailPass(CreateZone(root.transform, "ChiTiet_NenRung"));
        BuildLandmarks(CreateZone(root.transform, "Landmark"));
        BuildGameplayMarkers(CreateZone(root.transform, "Gameplay_Markers"));
        BuildAtmosphereParticles(CreateZone(root.transform, "VFX_BuiNang"));
        BuildInsectParticles(CreateZone(root.transform, "VFX_ConTrung"));
        AttachWindToFoliage(root);

        Selection.activeGameObject = root;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        FrameSceneView();
        Debug.Log($"=== KimDongMapDesigner: DONE — đã lưu {ScenePath} ===");
    }

    /// <summary>Batch: render camera isometric ra PNG để xem trước. -executeMethod KimDongMapDesigner.Capture</summary>
    public static void Capture()
    {
        if (File.Exists(Path.Combine(Application.dataPath, "Scenes/Level1_Realistic.unity")))
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject camGo = GameObject.Find("OpenWorldCamera") ?? GameObject.Find("IsometricCamera");
        if (camGo == null)
        {
            Debug.LogError("[MapDesigner.Capture] Không thấy IsometricCamera.");
            return;
        }

        Camera cam = camGo.GetComponent<Camera>();
        string projectRoot = Directory.GetParent(Application.dataPath)!.FullName;

        CaptureShot(cam, new Vector3(16f, 16f, -26f), Quaternion.Euler(24f, 32f, 0f), 0f,
            Path.Combine(projectRoot, "map_preview_overview.png"), perspective: true, fov: 55f);
        CaptureShot(cam, new Vector3(10f, 8f, -12f), Quaternion.Euler(18f, 36f, 0f), 0f,
            Path.Combine(projectRoot, "map_preview_village.png"), perspective: true, fov: 50f);
        CaptureShot(cam, new Vector3(64f, 10f, -16f), Quaternion.Euler(16f, 40f, 0f), 0f,
            Path.Combine(projectRoot, "map_preview_river_outpost.png"), perspective: true, fov: 52f);

        Debug.Log("[MapDesigner.Capture] Đã xuất ảnh preview PNG ra thư mục project.");
    }

    private static void CaptureShot(
        Camera cam, Vector3 pos, Quaternion rot, float orthoSize, string outPath,
        bool perspective = false, float fov = 60f)
    {
        const int w = 1920;
        const int h = 1080;

        cam.orthographic = !perspective;
        if (perspective)
        {
            cam.fieldOfView = fov;
        }
        else
        {
            cam.orthographicSize = orthoSize;
        }

        cam.transform.SetPositionAndRotation(pos, rot);

        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
        RenderTexture prevTarget = cam.targetTexture;
        RenderTexture prevActive = RenderTexture.active;

        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();

        File.WriteAllBytes(outPath, tex.EncodeToPNG());

        cam.targetTexture = prevTarget;
        RenderTexture.active = prevActive;
        Object.DestroyImmediate(tex);
        rt.Release();
        Object.DestroyImmediate(rt);

        Debug.Log($"[MapDesigner.Capture] Saved: {outPath}");
    }

    // =====================================================================
    // PREFABS
    // =====================================================================

    private static void EnsurePrefabsExist()
    {
        // Nếu chưa có prefab, mượn bootstrap để tạo từ GLB.
        if (AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/Home.prefab") != null)
        {
            return;
        }

        Debug.Log("[MapDesigner] Chưa có prefab — gọi KimDongBootstrap.RunFullSetup() để tạo từ GLB...");
        KimDongBootstrap.RunFullSetup();
    }

    private static Dictionary<string, GameObject> LoadAllPrefabs()
    {
        string[] names =
        {
            "Home", "Thu", "Cay", "BR", "Trau", "Sao",
            "Cau", "Da", "ThapCanh", "ChoiCanh", "Dog",
        };

        var dict = new Dictionary<string, GameObject>();
        foreach (string n in names)
        {
            dict[n] = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/{n}.prefab");
        }

        return dict;
    }

    private static GameObject P(string key) => _prefabs[key];

    // =====================================================================
    // ZONE 1 — LÀNG NÀ MẠ (Vùng an toàn / Spawn)
    // =====================================================================

    private static void BuildZone1_Village(Transform zone)
    {
        // Nhà sàn — điểm xuất phát, cửa hướng ra đường mòn (+X).
        GameObject home = Place(P("Home"), 4f, 0f, 25f, zone);
        // Cuộn thư mật đặt trên hiên nhà (local theo Home).
        GameObject thu = (GameObject)PrefabUtility.InstantiatePrefab(P("Thu"), home.transform);
        thu.transform.localPosition = new Vector3(0.2f, 0.85f, 0.4f);
        thu.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);

        // Cây cổ thụ tạo bóng + che tầm nhìn quanh làng.
        Place(P("Cay"), 9f, 8f, zone);
        Place(P("Cay"), 14f, -9f, zone);
        Place(P("Cay"), 2f, -11f, zone);

        // Bụi rậm gần nhà (vùng nấp đầu game).
        ScatterAlongArc(zone, "BR", center: new Vector2(4f, 0f), rMin: 6f, rMax: 12f, count: 6, big: false);
    }

    // =====================================================================
    // ZONE 2 — ĐƯỜNG MÒN ẨN NẤP (dạy cúi/bò núp bụi)
    // =====================================================================

    private static void BuildZone2_StealthTrail(Transform zone)
    {
        // Bụi rậm dày 2 bên đường mòn — hành lang ẩn nấp lõi.
        BushesAlongPath(zone, fromIndex: 1, toIndex: 3, sideOffset: 3.5f, spacing: 3.5f);

        // Cây cổ thụ chắn tầm nhìn (line-of-sight breakers).
        Place(P("Cay"), 24f, 6f, zone);
        Place(P("Cay"), 28f, -8f, zone);
        Place(P("Cay"), 34f, 7f, zone);

        // Cụm đá nhỏ tạo điểm tì nấp.
        Place(P("Da"), 22f, -6f, zone, scale: 0.45f);
        Place(P("Da"), 32f, 4f, zone, scale: 0.4f);
    }

    // =====================================================================
    // ZONE 3 — ĐỒNG CỎ NGỤY TRANG (trâu + sáo)
    // =====================================================================

    private static void BuildZone3_Pasture(Transform zone)
    {
        // Trâu đứng gặm cỏ — kích hoạt ngụy trang chăn trâu.
        Place(P("Trau"), 44f, -4f, 12f, zone);
        // Sáo trúc đặt cạnh trâu (đạo cụ kỹ năng).
        Place(P("Sao"), 45.2f, -3.2f, 80f, zone);

        // Đồng cỏ tương đối thoáng nhưng viền bằng bụi để không trống.
        ScatterInRect(zone, "BR", 38f, 52f, 4f, 14f, count: 5, big: false, minSep: 3f);
        ScatterInRect(zone, "BR", 38f, 52f, -14f, -10f, count: 4, big: false, minSep: 3f);

        // 1 cây đơn lẻ làm mốc thị giác giữa đồng.
        Place(P("Cay"), 40f, 11f, zone);
    }

    // =====================================================================
    // ZONE 4 — CON SUỐI & CẦU GỖ (nút thắt địa hình)
    // =====================================================================

    private static void BuildZone4_River(Transform zone)
    {
        // Cầu tre/gỗ bắc qua suối (suối nằm dọc trục Z quanh X=58).
        Place(P("Cau"), 58f, 0f, 0f, zone);

        // Vách đá 2 bờ ép người chơi vào nút thắt.
        Place(P("Da"), 58f, 15f, zone, scale: 1.1f);
        Place(P("Da"), 58f, -15f, zone, scale: 1.1f);
        Place(P("Da"), 52f, 12f, zone, scale: 0.8f);
        Place(P("Da"), 64f, -12f, zone, scale: 0.8f);

        // Bụi rậm ven suối để nấp trước khi lội nước.
        ScatterInRect(zone, "BR", 50f, 56f, -8f, 8f, count: 4, big: false, minSep: 3f);
        ScatterInRect(zone, "BR", 60f, 66f, -8f, 8f, count: 4, big: false, minSep: 3f);
    }

    // =====================================================================
    // ZONE 5 — TRẠM GÁC ĐỊCH (choke point + chó săn)
    // =====================================================================

    private static void BuildZone5_Outpost(Transform zone)
    {
        // Trạm kiểm soát đồi đá (choke point chính).
        Place(P("ThapCanh"), 78f, -6f, 70f, zone);
        // Tháp canh cao có lính bắn tỉa.
        Place(P("ChoiCanh"), 92f, 8f, 250f, zone);
        if (!EnvironmentOnly)
        {
            Place(P("Dog"), 86f, 3f, 200f, zone);
        }

        // Đá phòng thủ + bụi nấp góc khuất chân tháp.
        Place(P("Da"), 88f, -8f, zone, scale: 0.7f);
        Place(P("Da"), 96f, 2f, zone, scale: 0.7f);
        ScatterInRect(zone, "BR", 82f, 100f, -10f, 10f, count: 6, big: false, minSep: 4f);
    }

    // =====================================================================
    // BIÊN BẢN ĐỒ — RỪNG DÀY + VÁCH ĐÁ (chống "asset đơn lẻ trên mặt phẳng")
    // =====================================================================

    private static void BuildPerimeterForestAndCliffs(Transform zone)
    {
        // Hàng cây viền 2 mép Z — thưa hơn, biến thiên scale mạnh để có tầng tán.
        for (float x = MapMinX + 4f; x <= MapMaxX - 4f; x += Random.Range(7f, 11f))
        {
            Place(P("Cay"), x, MapMaxZ - Random.Range(0f, 5f), zone, scale: Random.Range(0.8f, 1.4f));
            Place(P("Cay"), x, MapMinZ + Random.Range(0f, 5f), zone, scale: Random.Range(0.8f, 1.4f));
        }

        // Vách đá xếp sát biên — vách ngăn / giới hạn không gian chơi.
        for (float x = MapMinX; x <= MapMaxX; x += Random.Range(9f, 13f))
        {
            Place(P("Da"), x, MapMaxZ + 2f, zone, scale: Random.Range(1.0f, 1.6f));
            Place(P("Da"), x, MapMinZ - 2f, zone, scale: Random.Range(1.0f, 1.6f));
        }

        // Tường đá 2 đầu vào/ra (chặn X).
        for (float z = MapMinZ; z <= MapMaxZ; z += Random.Range(7f, 10f))
        {
            Place(P("Da"), MapMaxX + 1f, z, zone, scale: Random.Range(1.2f, 1.7f));
            Place(P("Da"), MapMinX - 1f, z, zone, scale: Random.Range(1.2f, 1.7f));
        }

        // Lớp bụi rậm nền rải rác toàn map (tránh nền trống), né đường mòn.
        int placed = 0;
        int attempts = 0;
        while (placed < 40 && attempts < 400)
        {
            attempts++;
            float x = Random.Range(MapMinX + 6f, MapMaxX - 6f);
            float z = Random.Range(MapMinZ + 5f, MapMaxZ - 5f);
            if (DistanceToPath(x, z) < 4.5f)
            {
                continue;
            }

            Place(P("BR"), x, z, zone, scale: Random.Range(0.7f, 1.1f), randomYaw: true, collider: false);
            placed++;
        }
    }

    // =====================================================================
    // GAMEPLAY MARKERS (spawn / quest / extraction / patrol)
    // =====================================================================

    private static void BuildGameplayMarkers(Transform zone)
    {
        CreateMarker(zone, "SPAWN_KimDong", new Vector3(6f, 0f, 1f));
        CreateMarker(zone, "QUEST_NhatThuMat", new Vector3(4f, 1f, 0.4f));
        CreateMarker(zone, "TUT_NupBui", new Vector3(26f, 0f, -2f));
        CreateMarker(zone, "TUT_NguyTrangTrau", new Vector3(44f, 0f, -4f));
        CreateMarker(zone, "TUT_LoiSuoiXoaMui", new Vector3(58f, 0f, 0f));
        CreateMarker(zone, "DANGER_TramGac", new Vector3(85f, 0f, 0f));
        CreateMarker(zone, "EXTRACTION_BiaRung", new Vector3(104f, 0f, 0f));

        // Điểm tuần tra mẫu cho lính (gắn AI sau).
        Transform patrol = CreateZone(zone, "PatrolRoute_Outpost");
        CreateMarker(patrol, "WP_1", new Vector3(80f, 0f, -8f));
        CreateMarker(patrol, "WP_2", new Vector3(92f, 0f, 8f));
        CreateMarker(patrol, "WP_3", new Vector3(98f, 0f, -4f));
    }

    private static void CreateMarker(Transform parent, string name, Vector3 pos)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
    }

    // =====================================================================
    // IMPORT ASSET NGOÀI (foliage GLB + texture terrain)
    // =====================================================================

    private static void EnsureExternalImported()
    {
        // Đảm bảo các texture/GLB đã copy được import + cấu hình đúng.
        string[] normals = { TexGrassNormal, TexDirtNormal, TexCobbleNormal };
        foreach (string n in normals)
        {
            if (!File.Exists(AbsPath(n)))
            {
                continue;
            }

            AssetDatabase.ImportAsset(n, ImportAssetOptions.ForceUpdate);
            var imp = AssetImporter.GetAtPath(n) as TextureImporter;
            if (imp != null && imp.textureType != TextureImporterType.NormalMap)
            {
                imp.textureType = TextureImporterType.NormalMap;
                imp.SaveAndReimport();
            }
        }

        string[] albedos = { TexGrassAlbedo, TexDirtAlbedo, TexCobbleAlbedo };
        foreach (string a in albedos)
        {
            if (File.Exists(AbsPath(a)))
            {
                AssetDatabase.ImportAsset(a, ImportAssetOptions.ForceUpdate);
            }
        }

        foreach (string folder in new[] { FoliageFolder, PropsFolder, EnvExtraFolder })
        {
            if (!Directory.Exists(AbsPath(folder)))
            {
                continue;
            }

            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
    }

    private static string AbsPath(string assetPath)
    {
        string rel = assetPath.StartsWith("Assets/") ? assetPath.Substring("Assets/".Length) : assetPath;
        return Path.GetFullPath(Path.Combine(Application.dataPath, rel));
    }

    // =====================================================================
    // TERRAIN 3 LỚP — đất nện · cỏ rêu · đá cuội ven suối
    // =====================================================================

    private static void BuildTerrain3Layer()
    {
        float width = MapMaxX - MapMinX;   // 110
        float depth = MapMaxZ - MapMinZ;   // 56

        var td = new TerrainData
        {
            heightmapResolution = 257,
            baseMapResolution = 1024,
            alphamapResolution = 512,
        };
        td.SetDetailResolution(512, 16);
        td.size = new Vector3(width, 4f, depth);

        // Mặt phẳng (giữ prop ở y=0); chỉ rãnh suối nông quanh X=58.
        int hr = td.heightmapResolution;
        float[,] heights = new float[hr, hr];
        for (int y = 0; y < hr; y++)
        {
            for (int x = 0; x < hr; x++)
            {
                heights[y, x] = 0f; // phẳng — suối làm bằng mặt nước nổi
            }
        }

        td.SetHeights(0, 0, heights);

        // 3 lớp chất liệu.
        EnsureFolder(TerrainLayersFolder);
        var grass = MakeTerrainLayer("Layer_GrassMoss", TexGrassAlbedo, TexGrassNormal, 9f);
        var dirt = MakeTerrainLayer("Layer_DryDirt", TexDirtAlbedo, TexDirtNormal, 7f);
        var cobble = MakeTerrainLayer("Layer_Cobble", TexCobbleAlbedo, TexCobbleNormal, 3.5f);
        td.terrainLayers = new[] { grass, dirt, cobble };

        // Splatmap: cỏ mặc định, đất theo đường mòn, đá cuội ven suối.
        int aRes = td.alphamapResolution;
        float[,,] alpha = new float[aRes, aRes, 3];
        for (int y = 0; y < aRes; y++)
        {
            float wz = MapMinZ + (y / (float)(aRes - 1)) * depth;
            for (int x = 0; x < aRes; x++)
            {
                float wx = MapMinX + (x / (float)(aRes - 1)) * width;

                float distPath = DistanceToPath(wx, wz);
                float dirtW = Mathf.Clamp01(1f - Mathf.InverseLerp(1.8f, 4.5f, distPath));

                float distStream = Mathf.Abs(wx - 58f);
                float cobbleW = Mathf.Clamp01(1f - Mathf.InverseLerp(2.0f, 5.0f, distStream));

                // chút nhiễu cho mép tự nhiên
                float n = Mathf.PerlinNoise(wx * 0.25f, wz * 0.25f) * 0.18f;
                dirtW = Mathf.Clamp01(dirtW + n - 0.09f);

                float grassW = Mathf.Max(0f, 1f - dirtW - cobbleW);
                float sum = grassW + dirtW + cobbleW + 1e-4f;

                alpha[y, x, 0] = grassW / sum;
                alpha[y, x, 1] = dirtW / sum;
                alpha[y, x, 2] = cobbleW / sum;
            }
        }

        td.SetAlphamaps(0, 0, alpha);

        // Lưu TerrainData thành asset để theo scene.
        if (AssetDatabase.LoadAssetAtPath<TerrainData>(TerrainDataPath) != null)
        {
            AssetDatabase.DeleteAsset(TerrainDataPath);
        }

        AssetDatabase.CreateAsset(td, TerrainDataPath);

        GameObject terrainGo = Terrain.CreateTerrainGameObject(td);
        terrainGo.name = "Terrain_3Layer";
        terrainGo.transform.position = new Vector3(MapMinX, 0f, MapMinZ);
        terrainGo.isStatic = true;

        Terrain terrain = terrainGo.GetComponent<Terrain>();
        if (terrain != null)
        {
            terrain.heightmapPixelError = 3f;
            terrain.materialTemplate = EnsureUrpTerrainMaterial();
        }

        AssetDatabase.SaveAssets();
    }

    private static TerrainLayer MakeTerrainLayer(string name, string albedoPath, string normalPath, float tile)
    {
        string layerPath = $"{TerrainLayersFolder}/{name}.terrainlayer";
        if (AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath) != null)
        {
            AssetDatabase.DeleteAsset(layerPath);
        }

        var layer = new TerrainLayer
        {
            diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath),
            normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath),
            tileSize = new Vector2(tile, tile),
            normalScale = 0.7f,
            smoothness = 0.05f,
            metallic = 0f,
        };

        AssetDatabase.CreateAsset(layer, layerPath);
        return layer;
    }

    private static Material EnsureUrpTerrainMaterial()
    {
        const string path = "Assets/Materials/Terrain_Lit.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null)
        {
            return m;
        }

        Shader ts = Shader.Find("Universal Render Pipeline/Terrain/Lit");
        if (ts == null)
        {
            return null;
        }

        EnsureFolder("Assets/Materials");
        m = new Material(ts) { name = "Terrain_Lit" };
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // =====================================================================
    // BỐI CẢNH — props kể chuyện & sức sống (làng · căn cứ · cầu · đèn · rừng nền)
    // =====================================================================

    private static void BuildSettingProps(Transform parent)
    {
        VillageHamlet(CreateZone(parent, "Lang_NaMa"));
        MilitaryOutpost(CreateZone(parent, "CanCu_LinhPhap"));
        BridgeDressing(CreateZone(parent, "Cau_Dressing"));
        TorchesAndLights(CreateZone(parent, "Den_Duoc"));
        DistantForest(CreateZone(parent, "Rung_Nen_Xa"));
    }

    // --- Làng Nà Mạ: nhà sàn phụ, chuồng gà, gà, vật dụng, hàng rào tre ---
    private static void VillageHamlet(Transform zone)
    {
        GameObject hut = LoadModel(StrawHutPath);
        GameObject hen = LoadModel(HenHousePath);
        GameObject chickens = LoadProp("Chickens_Set");
        GameObject vprops = LoadProp("Village_Props_Set");
        GameObject vhuts = LoadProp("Village_Huts_Set");
        GameObject fence = LoadProp("Fences_Bamboo_Wood");

        Material wood = SolidMat("Prop_Wood", new Color(0.42f, 0.30f, 0.17f), 0.08f);
        Material straw = SolidMat("Prop_Straw", new Color(0.62f, 0.50f, 0.28f), 0.05f);
        Material fowl = SolidMat("Prop_Fowl", new Color(0.82f, 0.78f, 0.70f), 0.06f);

        // Nhà sàn phụ tạo cụm xóm.
        PlaceModel(hut, null, 11f, 9f, 4.2f, zone, randomYaw: false, yaw: -40f, addCollider: true);
        PlaceModel(hut, null, 16f, -10f, 4.0f, zone, randomYaw: false, yaw: 130f, addCollider: true);
        PlaceModel(vhuts, straw, 2f, 11f, 3.2f, zone, addCollider: true);

        // Chuồng gà + đàn gà (chuồng gà thật chỉ ~1.3m, đặt chỗ thoáng không bị tán lá che).
        PlaceModel(hen, straw, 9f, -5f, 1.3f, zone, randomYaw: false, yaw: -10f, addCollider: true);
        PlaceModel(chickens, fowl, 9f, 4f, 0.45f, zone);
        PlaceModel(chickens, fowl, 12f, 7f, 0.45f, zone);

        // Vật dụng sinh hoạt (giỏ, vại, củi).
        PlaceModel(vprops, wood, 3.5f, 2.5f, 0.8f, zone);
        PlaceModel(vprops, wood, 7f, -2.5f, 0.8f, zone);
        PlaceModel(vprops, wood, 14f, 3f, 0.8f, zone);

        // Hàng rào tre quanh làng (chừa cổng phía đường mòn z≈0).
        FenceLine(fence, wood, 17f, 9f, 18f, 2.5f, 2.2f, 1.3f, zone);
        FenceLine(fence, wood, 18f, -2.5f, 17f, -10f, 2.2f, 1.3f, zone);
        FenceLine(fence, wood, 2f, 13f, 15f, 12.5f, 2.4f, 1.3f, zone);
    }

    // --- Căn cứ lính Pháp: bao cát/thùng, lều, rào chắn, quanh trạm gác ---
    private static void MilitaryOutpost(Transform zone)
    {
        GameObject camp = LoadProp("EnemyCamp_Props_Set");
        GameObject tents = LoadProp("EnemyCamp_Tents_Set");
        GameObject fence = LoadProp("Fences_Bamboo_Wood");

        Material military = SolidMat("Prop_Military", new Color(0.33f, 0.35f, 0.24f), 0.06f);
        Material canvas = SolidMat("Prop_Canvas", new Color(0.52f, 0.48f, 0.34f), 0.05f);
        Material wood = SolidMat("Prop_Wood", new Color(0.42f, 0.30f, 0.17f), 0.08f);

        // Bao cát + thùng đạn quanh trạm gác (ThapCanh ~78,-6) & tháp canh (ChoiCanh ~92,8).
        PlaceModel(camp, military, 75f, -3f, 0.9f, zone, addCollider: true);
        PlaceModel(camp, military, 80f, -9f, 0.9f, zone, addCollider: true);
        PlaceModel(camp, military, 89f, 5f, 0.9f, zone, addCollider: true);
        PlaceModel(camp, military, 95f, 11f, 0.9f, zone, addCollider: true);
        PlaceModel(camp, military, 85f, 1f, 0.8f, zone, addCollider: true);

        // Lều trại.
        PlaceModel(tents, canvas, 83f, -12f, 3.0f, zone, randomYaw: false, yaw: 20f, addCollider: true);
        PlaceModel(tents, canvas, 97f, 13f, 3.0f, zone, randomYaw: false, yaw: -30f, addCollider: true);

        // Rào chắn gỗ chặn tuyến (chừa khe lẻn qua góc khuất).
        FenceLine(fence, wood, 71f, -13f, 71f, -2f, 2.2f, 1.4f, zone);
        FenceLine(fence, wood, 71f, 3f, 71f, 13f, 2.2f, 1.4f, zone);
    }

    // --- Dựng cảnh quanh cầu/suối ---
    private static void BridgeDressing(Transform zone)
    {
        GameObject bprops = LoadProp("Bridge_WaterProps_Set");
        Material wood = SolidMat("Prop_Wood", new Color(0.42f, 0.30f, 0.17f), 0.08f);

        PlaceModel(bprops, wood, 55f, 4f, 1.0f, zone);
        PlaceModel(bprops, wood, 61f, -4f, 1.0f, zone);
    }

    // --- Đuốc/đèn + ánh sáng điểm tạo điểm nhấn ---
    private static void TorchesAndLights(Transform zone)
    {
        GameObject torch = LoadProp("Lights_Torches_Set");
        Material wood = SolidMat("Prop_TorchWood", new Color(0.30f, 0.22f, 0.13f), 0.1f);

        (float x, float z)[] spots =
        {
            (8f, 3f), (3f, -3f),                 // làng
            (74f, -2f), (82f, -9f), (90f, 9f), (96f, 2f), // căn cứ
            (54f, 3f), (62f, -3f),               // cầu
        };

        Material flameMat = EnsureFlameMat();
        foreach (var s in spots)
        {
            PlaceModel(torch, wood, s.x, s.z, 2.2f, zone, addCollider: false);
            AddTorchLight(zone, s.x, s.z, flameMat);
        }
    }

    private static void AddTorchLight(Transform zone, float x, float z, Material flameMat)
    {
        var go = new GameObject("TorchLight");
        go.transform.SetParent(zone, false);
        go.transform.position = new Vector3(x, 2.0f, z);

        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.6f, 0.25f);
        l.range = 9f;
        l.intensity = 6f;
        l.shadows = LightShadows.None;

        // Đốm lửa phát sáng.
        if (flameMat != null)
        {
            GameObject flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flame.name = "Flame";
            DestroyCollider(flame);
            flame.transform.SetParent(go.transform, false);
            flame.transform.localScale = Vector3.one * 0.18f;
            SetMat(flame, flameMat);
        }
    }

    private static Material EnsureFlameMat()
    {
        const string path = "Assets/Materials/Torch_Flame.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null)
        {
            return m;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            return null;
        }

        EnsureFolder("Assets/Materials");
        m = new Material(urpLit) { name = "Torch_Flame" };
        m.SetColor("_BaseColor", new Color(1f, 0.7f, 0.3f));
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetColor("_EmissionColor", new Color(1f, 0.55f, 0.18f) * 3.5f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // --- Rừng nền xa lấp chân trời (dùng prefab cây thật, không phải set lỗi) ---
    private static void DistantForest(Transform zone)
    {
        GameObject tree = P("Cay");

        // 2 lớp rừng nền lùi dần (thưa để nhẹ poly): càng xa càng to + tối dần.
        // Núi silhouette phía sau đã lo phần backdrop xa nhất.
        float[] ringOffset = { 8f, 24f };
        float[] ringScaleMin = { 1.3f, 1.9f };
        float[] ringScaleMax = { 1.7f, 2.6f };
        float[] ringStep = { 19f, 26f };
        float[] ringDark = { 0.8f, 0.5f }; // hệ số tối dần

        for (int ring = 0; ring < ringOffset.Length; ring++)
        {
            Material sil = GetForestSilhouetteMaterial(ring, ringDark[ring]);
            float offZ = MapMaxZ + ringOffset[ring];

            for (float x = MapMinX - offZ * 0.3f; x <= MapMaxX + offZ * 0.3f; x += Random.Range(ringStep[ring], ringStep[ring] + 5f))
            {
                RetintTree(Place(tree, x, offZ + Random.Range(0f, 6f), zone,
                    scale: Random.Range(ringScaleMin[ring], ringScaleMax[ring]), collider: false), sil);
                RetintTree(Place(tree, x, -offZ - Random.Range(0f, 6f), zone,
                    scale: Random.Range(ringScaleMin[ring], ringScaleMax[ring]), collider: false), sil);
            }

            float offX = MapMaxX + ringOffset[ring];
            for (float z = MapMinZ - offZ * 0.3f; z <= MapMaxZ + offZ * 0.3f; z += Random.Range(ringStep[ring], ringStep[ring] + 4f))
            {
                RetintTree(Place(tree, offX + Random.Range(0f, 4f), z, zone,
                    scale: Random.Range(ringScaleMin[ring], ringScaleMax[ring]), collider: false), sil);
                RetintTree(Place(tree, MapMinX - ringOffset[ring] - Random.Range(0f, 4f), z, zone,
                    scale: Random.Range(ringScaleMin[ring], ringScaleMax[ring]), collider: false), sil);
            }
        }
    }

    private static void RetintTree(GameObject tree, Material m)
    {
        if (tree == null || m == null)
        {
            return;
        }

        foreach (var r in tree.GetComponentsInChildren<MeshRenderer>())
        {
            var slots = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = m;
            }

            r.sharedMaterials = slots;
        }
    }

    private static readonly Dictionary<int, Material> _silCache = new Dictionary<int, Material>();

    // Material rừng nền: xanh trầm ngả lam theo độ xa (hòa vào fog hoàng hôn).
    private static Material GetForestSilhouetteMaterial(int ring, float dark)
    {
        if (_silCache.TryGetValue(ring, out var cached) && cached != null)
        {
            return cached;
        }

        Material baseMat = GetCayMaterial();
        if (baseMat == null)
        {
            return null;
        }

        string p = $"Assets/Materials/Cay_Silhouette_{ring}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null)
        {
            m = new Material(baseMat) { name = $"Cay_Silhouette_{ring}" };
            AssetDatabase.CreateAsset(m, p);
        }

        m.CopyPropertiesFromMaterial(baseMat);
        m.name = $"Cay_Silhouette_{ring}";
        // Ngả về lam-xám hoàng hôn + tối dần theo khoảng cách.
        Color c = Color.Lerp(new Color(0.40f, 0.46f, 0.30f), new Color(0.34f, 0.36f, 0.42f), 1f - dark);
        m.SetColor("_BaseColor", c * dark);
        if (m.HasProperty("_Smoothness"))
        {
            m.SetFloat("_Smoothness", 0.02f);
        }

        EditorUtility.SetDirty(m);
        _silCache[ring] = m;
        return m;
    }

    // --- Helpers chung cho props ---
    private static GameObject LoadModel(string assetPath) =>
        AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);

    private static GameObject LoadProp(string name) =>
        AssetDatabase.LoadAssetAtPath<GameObject>($"{PropsFolder}/{name}.glb");

    private static GameObject PlaceModel(
        GameObject model, Material tint, float x, float z, float targetH, Transform parent,
        bool randomYaw = true, float yaw = 0f, bool addCollider = false)
    {
        if (model == null)
        {
            return null;
        }

        float groundY = SampleTerrainY(x, z);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
        inst.transform.position = new Vector3(x, 0f, z);
        inst.transform.rotation = Quaternion.Euler(0f, randomYaw ? Random.Range(0f, 360f) : yaw, 0f);

        // Gỡ đế đất phẳng đi kèm GLB (chống "đảo cát bay" + tấm cắt cây).
        StripFlatPlates(inst);

        Bounds b = WorldBounds(inst);
        if (targetH > 0f && b.size.y > 0.001f)
        {
            inst.transform.localScale *= targetH / b.size.y;
        }

        b = WorldBounds(inst);
        inst.transform.position += new Vector3(0f, groundY - b.min.y, 0f);

        if (tint != null)
        {
            TintAll(inst, tint);
        }

        if (addCollider)
        {
            EnsureCollider(inst);
        }

        return inst;
    }

    private static void TintAll(GameObject inst, Material tint)
    {
        foreach (var r in inst.GetComponentsInChildren<MeshRenderer>())
        {
            int n = Mathf.Max(1, r.sharedMaterials.Length);
            var mats = new Material[n];
            for (int i = 0; i < n; i++)
            {
                mats[i] = tint;
            }

            r.sharedMaterials = mats;
        }
    }

    private static void FenceLine(
        GameObject model, Material tint, float ax, float az, float bx, float bz,
        float spacing, float targetH, Transform parent)
    {
        if (model == null)
        {
            return;
        }

        float dist = Vector2.Distance(new Vector2(ax, az), new Vector2(bx, bz));
        int steps = Mathf.Max(1, Mathf.RoundToInt(dist / spacing));
        float ang = Mathf.Atan2(bz - az, bx - ax) * Mathf.Rad2Deg;

        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            float x = Mathf.Lerp(ax, bx, t);
            float z = Mathf.Lerp(az, bz, t);
            PlaceModel(model, tint, x, z, targetH, parent, randomYaw: false, yaw: -ang);
        }
    }

    // =====================================================================
    // FOLIAGE — dương xỉ · cỏ cao · tre · lá rụng · đá nhỏ
    // =====================================================================

    private static void FoliagePass(Transform parent)
    {
        GameObject fern = LoadFoliage("Ferns_Vines_Set");
        GameObject grass = LoadFoliage("TallGrass_Set");
        GameObject bamboo = LoadFoliage("Bamboo_Set");
        GameObject leaves = LoadFoliage("Leaves_Debris_Ground_Set");
        GameObject rocks = LoadFoliage("Rocks_Set");

        Material mFern = SolidMat("Foliage_Fern", new Color(0.20f, 0.40f, 0.17f), 0.05f);
        Material mGrass = SolidMat("Foliage_Grass", new Color(0.42f, 0.56f, 0.22f), 0.06f);
        Material mBamboo = SolidMat("Foliage_Bamboo", new Color(0.46f, 0.55f, 0.30f), 0.10f);
        Material mLeaves = SolidMat("Foliage_Leaves", new Color(0.32f, 0.26f, 0.16f), 0.03f);
        Material mRock = SolidMat("Foliage_RockSmall", new Color(0.46f, 0.46f, 0.43f), 0.10f);

        Transform tFern = CreateZone(parent, "Ferns");
        Transform tGrass = CreateZone(parent, "TallGrass");
        Transform tBamboo = CreateZone(parent, "Bamboo");
        Transform tLeaves = CreateZone(parent, "LeavesDebris");
        Transform tRock = CreateZone(parent, "SmallRocks");

        // Dương xỉ quanh vách đá & gốc cây (né đường mòn).
        ScatterFoliage(fern, mFern, tFern, count: 90, targetH: 0.45f, minPathDist: 2.0f, nearForest: true);
        ScatterFoliage(grass, mGrass, tGrass, count: 180, targetH: 0.7f, minPathDist: 0.8f, nearForest: false);

        // Tre: cụm quanh suối & rìa rừng.
        for (int i = 0; i < 12; i++)
        {
            float x = Random.value < 0.5f ? Random.Range(48f, 56f) : Random.Range(60f, 68f);
            float z = Random.Range(MapMinZ + 4f, MapMaxZ - 4f);
            if (DistanceToPath(x, z) < 2.5f)
            {
                continue;
            }

            PlaceFoliage(bamboo, mBamboo, x, z, 3.6f, tBamboo);
        }

        // Lá rụng / mảnh vụn nền rừng — thấp sát đất, thưa, nâu trầm (không nổi cục cam).
        ScatterFoliage(leaves, mLeaves, tLeaves, count: 38, targetH: 0.08f, minPathDist: 0.5f, nearForest: true);

        // Đá nhỏ rải rác.
        ScatterFoliage(rocks, mRock, tRock, count: 55, targetH: 0.4f, minPathDist: 1.0f, nearForest: false);
    }

    private static void ScatterFoliage(
        GameObject model, Material tint, Transform parent,
        int count, float targetH, float minPathDist, bool nearForest)
    {
        if (model == null)
        {
            return;
        }

        int placed = 0;
        int attempts = 0;
        while (placed < count && attempts < count * 14)
        {
            attempts++;
            float x = Random.Range(MapMinX + 4f, MapMaxX - 4f);
            float z = Random.Range(MapMinZ + 3f, MapMaxZ - 3f);

            if (DistanceToPath(x, z) < minPathDist)
            {
                continue;
            }

            // nearForest: ưu tiên gần rìa (|z| lớn) cho dương xỉ/lá.
            if (nearForest && Mathf.Abs(z) < 10f && Random.value < 0.6f)
            {
                continue;
            }

            PlaceFoliage(model, tint, x, z, targetH * Random.Range(0.85f, 1.2f), parent);
            placed++;
        }
    }

    private static void PlaceFoliage(
        GameObject model, Material tint, float x, float z, float targetH, Transform parent)
    {
        if (model == null)
        {
            return;
        }

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
        float groundY = SampleTerrainY(x, z);
        inst.transform.position = new Vector3(x, 0f, z);
        inst.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        Bounds b = WorldBounds(inst);
        if (b.size.y > 0.001f)
        {
            float factor = targetH / b.size.y;
            inst.transform.localScale *= factor;
        }

        b = WorldBounds(inst);
        inst.transform.position += new Vector3(0f, groundY - b.min.y, 0f);

        if (tint != null)
        {
            foreach (var r in inst.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = new Material[r.sharedMaterials.Length == 0 ? 1 : r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++)
                {
                    mats[i] = tint;
                }

                r.sharedMaterials = mats;
            }
        }
    }

    private static GameObject LoadFoliage(string name)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>($"{FoliageFolder}/{name}.glb");
    }

    private static Bounds WorldBounds(GameObject root)
    {
        Renderer[] rs = root.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0)
        {
            return new Bounds(root.transform.position, Vector3.zero);
        }

        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++)
        {
            b.Encapsulate(rs[i].bounds);
        }

        return b;
    }

    private static Material SolidMat(string name, Color color, float smoothness)
    {
        string path = $"Assets/Materials/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null)
        {
            m.SetColor("_BaseColor", color);
            return m;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            return null;
        }

        EnsureFolder("Assets/Materials");
        m = new Material(urpLit) { name = name };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", 0f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // =====================================================================
    // ĐỊA HÌNH NỀN — mặt đất + đường mòn + suối
    // =====================================================================

    private static void BuildGround()
    {
        // Nền cỏ-rêu ẩm riêng (Ground_Grass gốc có thể bị tool khác ghi đè thành đất).
        Material grass = LoadOrCreateColorMat(
            "Assets/Materials/Ground_Forest.mat", "Ground_Forest", new Color(0.30f, 0.40f, 0.23f), 0.10f);
        Material datWar = AssetDatabase.LoadAssetAtPath<Material>(GroundDatWarPath);

        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground_Base";
        float cx = (MapMinX + MapMaxX) * 0.5f;
        float cz = (MapMinZ + MapMaxZ) * 0.5f;
        ground.transform.position = new Vector3(cx, 0f, cz);
        // Plane mặc định 10x10m → scale theo map (+ viền).
        ground.transform.localScale = new Vector3((MapMaxX - MapMinX + 12f) / 10f, 1f, (MapMaxZ - MapMinZ + 12f) / 10f);
        SetMat(ground, grass);

        // Lớp đất chiến sự quanh trạm gác (khu địch).
        if (datWar != null)
        {
            GameObject war = GameObject.CreatePrimitive(PrimitiveType.Plane);
            war.name = "Ground_Outpost_DatWar";
            DestroyCollider(war);
            war.transform.position = new Vector3(90f, 0.02f, 0f);
            war.transform.localScale = new Vector3(3.0f, 1f, 4.0f);
            SetMat(war, datWar);
        }
    }

    private static void BuildWornPath()
    {
        Material dat = AssetDatabase.LoadAssetAtPath<Material>(GroundDatPath);
        if (dat == null)
        {
            dat = LoadOrCreateColorMat(GroundDatPath, "Ground_Dat", new Color(0.45f, 0.35f, 0.24f), 0.08f);
        }

        var pathRoot = new GameObject("WornPath_DatMon");
        for (int i = 0; i < MainPath.Length - 1; i++)
        {
            Vector2 a = MainPath[i];
            Vector2 b = MainPath[i + 1];
            Vector2 mid = (a + b) * 0.5f;
            float len = Vector2.Distance(a, b) + 2f;
            float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;

            GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            seg.name = $"PathSeg_{i}";
            DestroyCollider(seg);
            seg.transform.SetParent(pathRoot.transform, false);
            seg.transform.position = new Vector3(mid.x, 0.03f, mid.y);
            seg.transform.rotation = Quaternion.Euler(90f, -ang, 0f);
            seg.transform.localScale = new Vector3(len, 3.2f, 1f);
            SetMat(seg, dat);
        }
    }

    private static void BuildStreamWater()
    {
        Material water = LoadOrCreateWaterMat();

        // Suối chạy dọc trục Z quanh cầu (X≈58), nổi nhẹ trên lớp đá cuội của terrain.
        GameObject stream = GameObject.CreatePrimitive(PrimitiveType.Plane);
        stream.name = "Stream_Water";
        DestroyCollider(stream);
        stream.transform.position = new Vector3(58f, SampleTerrainY(58f, 0f) + 0.06f, 0f);
        stream.transform.rotation = Quaternion.identity;
        stream.transform.localScale = new Vector3(0.7f, 1f, (MapMaxZ - MapMinZ) / 10f);
        SetMat(stream, water);
        stream.AddComponent<KD_WaterFlow>();

        // Viền bọt trắng phát sáng 2 bên dòng nước (foam line).
        Material foam = LoadOrCreateFoamMat();
        if (foam != null)
        {
            float halfW = 0.7f * 10f * 0.5f; // bề rộng nước / 2
            float zLen = MapMaxZ - MapMinZ;
            CreateFoamStrip("Foam_East", new Vector3(58f + halfW, 0.08f, 0f), zLen, foam);
            CreateFoamStrip("Foam_West", new Vector3(58f - halfW, 0.08f, 0f), zLen, foam);
        }
    }

    private static void CreateFoamStrip(string name, Vector3 pos, float length, Material foam)
    {
        GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Quad);
        strip.name = name;
        DestroyCollider(strip);
        strip.transform.position = pos;
        strip.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        strip.transform.localScale = new Vector3(0.6f, length, 1f);
        SetMat(strip, foam);
    }

    private static Material LoadOrCreateFoamMat()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(FoamMatPath);
        if (m != null)
        {
            return m;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            return null;
        }

        EnsureFolder("Assets/Materials");
        m = new Material(urpLit) { name = "Water_Foam" };
        m.SetColor("_BaseColor", new Color(0.95f, 0.98f, 1f, 0.85f));
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetColor("_EmissionColor", new Color(0.7f, 0.8f, 0.85f) * 0.6f);
        m.SetFloat("_Surface", 1f);
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(m, FoamMatPath);
        return m;
    }

    // =====================================================================
    // ÁNH SÁNG · SƯƠNG · CAMERA
    // =====================================================================

    private static void SetupLightingAndAtmosphere()
    {
        // Mặt trời nắng sớm — góc thấp, ấm, bóng mềm.
        var lightGo = new GameObject("Sun_MorningLight");
        Light light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.02f;
        light.color = new Color(1f, 0.96f, 0.9f);
        light.shadows = LightShadows.Soft;
        light.shadowStrength = 0.7f;
        lightGo.transform.rotation = Quaternion.Euler(32f, -42f, 0f);

        // Đèn phụ (fill) màu trời xanh nhạt để khử bóng đen kịt.
        var fillGo = new GameObject("Fill_SkyLight");
        Light fill = fillGo.AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.intensity = 0.35f;
        fill.color = new Color(0.6f, 0.72f, 0.9f);
        fill.shadows = LightShadows.None;
        fillGo.transform.rotation = Quaternion.Euler(40f, 150f, 0f);

        // Skybox procedural buổi sáng.
        Material sky = CreateMorningSkybox();
        if (sky != null)
        {
            RenderSettings.skybox = sky;
            RenderSettings.sun = light;
        }

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.66f, 0.76f, 0.86f);
        RenderSettings.ambientEquatorColor = new Color(0.54f, 0.57f, 0.46f);
        RenderSettings.ambientGroundColor = new Color(0.24f, 0.27f, 0.20f);
        RenderSettings.reflectionIntensity = 1f;

        // Sương sớm là là mặt đất (nhẹ để map vẫn nét).
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.84f, 0.88f, 0.92f);
        RenderSettings.fogDensity = 0.0025f;

        DynamicGI.UpdateEnvironment();
    }

    private static Material CreateMorningSkybox()
    {
        Shader sky = Shader.Find("Skybox/Procedural");
        if (sky == null)
        {
            return null;
        }

        EnsureFolder("Assets/Materials");
        Material m = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMatPath);
        if (m == null)
        {
            m = new Material(sky) { name = "Sky_Morning" };
            AssetDatabase.CreateAsset(m, SkyboxMatPath);
        }

        m.shader = sky;
        m.SetFloat("_SunSize", 0.045f);
        m.SetFloat("_SunSizeConvergence", 5f);
        m.SetFloat("_AtmosphereThickness", 0.9f);
        m.SetColor("_SkyTint", new Color(0.52f, 0.66f, 0.85f));
        m.SetColor("_GroundColor", new Color(0.36f, 0.38f, 0.34f));
        m.SetFloat("_Exposure", 1.0f);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Camera SetupIsometricCamera()
    {
        var camGo = new GameObject("IsometricCamera");
        Camera cam = camGo.AddComponent<Camera>();
        camGo.tag = "MainCamera";
        cam.orthographic = true;
        cam.orthographicSize = 30f;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 400f;
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.allowHDR = true;
        cam.allowMSAA = true;

        camGo.transform.position = new Vector3(55f, 48f, -36f);
        camGo.transform.rotation = Quaternion.Euler(42f, 45f, 0f);
        return cam;
    }

    private static void SetupPostProcessing(Camera cam)
    {
        if (cam != null)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
                data.dithering = true;
            }
        }

        VolumeProfile profile = CreatePostFxProfile();

        var volGo = new GameObject("Global Volume (PostFX)");
        Volume vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 1f;
        vol.sharedProfile = profile;
    }

    private static VolumeProfile CreatePostFxProfile()
    {
        EnsureFolder("Assets/Settings");

        // Tạo lại từ đầu cho sạch (tránh trùng override).
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath) != null)
        {
            AssetDatabase.DeleteAsset(VolumeProfilePath);
        }

        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, VolumeProfilePath);

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);

        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.26f);
        bloom.threshold.Override(1.15f);
        bloom.scatter.Override(0.6f);
        bloom.tint.Override(new Color(1f, 0.9f, 0.72f));

        var color = profile.Add<ColorAdjustments>(true);
        color.postExposure.Override(0.05f);
        color.contrast.Override(20f);
        color.saturation.Override(-6f);
        color.colorFilter.Override(new Color(1f, 0.96f, 0.88f));

        var wb = profile.Add<WhiteBalance>(true);
        wb.temperature.Override(18f);
        wb.tint.Override(1f);

        var smh = profile.Add<ShadowsMidtonesHighlights>(true);
        smh.shadows.Override(new Vector4(0.92f, 0.98f, 1.08f, 0f));    // bóng hơi xanh
        smh.highlights.Override(new Vector4(1.08f, 1.02f, 0.92f, 0f)); // sáng hơi ấm

        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.28f);
        vig.smoothness.Override(0.5f);
        vig.color.Override(new Color(0.10f, 0.08f, 0.06f));

        var grain = profile.Add<FilmGrain>(true);
        grain.type.Override(FilmGrainLookup.Thin1);
        grain.intensity.Override(0.18f);
        grain.response.Override(0.8f);

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    private static void TuneUrpAsset()
    {
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
        if (urp == null)
        {
            return;
        }

        var so = new SerializedObject(urp);
        SetFloat(so, "m_ShadowDistance", 55f);
        SetBool(so, "m_SoftShadowsSupported", true);
        SetBool(so, "m_SupportsHDR", true);
        SetInt(so, "m_MainLightShadowmapResolution", 1024);
        SetInt(so, "m_ShadowCascadeCount", 2);
        SetInt(so, "m_MSAA", 2);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);
    }

    private static void SetFloat(SerializedObject so, string name, float v)
    {
        var p = so.FindProperty(name);
        if (p != null)
        {
            p.floatValue = v;
        }
    }

    private static void SetBool(SerializedObject so, string name, bool v)
    {
        var p = so.FindProperty(name);
        if (p != null)
        {
            p.boolValue = v;
        }
    }

    private static void SetInt(SerializedObject so, string name, int v)
    {
        var p = so.FindProperty(name);
        if (p != null)
        {
            p.intValue = v;
        }
    }

    private static void BuildAtmosphereParticles(Transform parent)
    {
        Material dustMat = LoadOrCreateParticleMat();

        var go = new GameObject("Dust_Motes");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(55f, 4f, 0f);

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = 12f;
        main.startSpeed = 0.10f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 1f, 1f, 0.16f), new Color(0.95f, 0.97f, 1f, 0.06f));
        main.maxParticles = 110;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.prewarm = true;

        var emission = ps.emission;
        emission.rateOverTime = 6f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(MapMaxX - MapMinX, 4f, MapMaxZ - MapMinZ);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
        vel.y = new ParticleSystem.MinMaxCurve(0.02f, 0.10f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.18f;
        noise.frequency = 0.25f;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        if (renderer != null && dustMat != null)
        {
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = dustMat;
            renderer.sortingFudge = 0f;
        }
    }

    private static Material LoadOrCreateParticleMat()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(ParticleMatPath);
        if (m != null)
        {
            return m;
        }

        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null)
        {
            s = Shader.Find("Universal Render Pipeline/Unlit");
        }

        if (s == null)
        {
            return null;
        }

        EnsureFolder("Assets/Materials");
        m = new Material(s) { name = "Dust_Mote" };
        m.SetColor("_BaseColor", new Color(1f, 0.98f, 0.9f, 0.5f));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 1f); // additive
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.One);
        m.SetInt("_ZWrite", 0);
        m.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(m, ParticleMatPath);
        return m;
    }

    // =====================================================================
    // SCATTER HELPERS
    // =====================================================================

    private static void BushesAlongPath(Transform zone, int fromIndex, int toIndex, float sideOffset, float spacing)
    {
        for (int i = fromIndex; i < toIndex; i++)
        {
            Vector2 a = MainPath[i];
            Vector2 b = MainPath[i + 1];
            float dist = Vector2.Distance(a, b);
            int steps = Mathf.Max(1, Mathf.FloorToInt(dist / spacing));
            Vector2 dir = (b - a).normalized;
            Vector2 perp = new Vector2(-dir.y, dir.x);

            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps;
                Vector2 p = Vector2.Lerp(a, b, t);
                float jit = Random.Range(-0.6f, 0.6f);
                Vector2 left = p + perp * (sideOffset + jit);
                Vector2 right = p - perp * (sideOffset + jit);
                Place(P("BR"), left.x, left.y, zone, scale: Random.Range(0.8f, 1.15f), randomYaw: true);
                Place(P("BR"), right.x, right.y, zone, scale: Random.Range(0.8f, 1.15f), randomYaw: true);
            }
        }
    }

    private static void ScatterInRect(
        Transform zone, string key, float minX, float maxX, float minZ, float maxZ,
        int count, bool big, float minSep)
    {
        var placed = new List<Vector2>();
        int attempts = 0;
        while (placed.Count < count && attempts < count * 12)
        {
            attempts++;
            float x = Random.Range(minX, maxX);
            float z = Random.Range(minZ, maxZ);

            bool tooClose = false;
            foreach (Vector2 q in placed)
            {
                if (Vector2.Distance(q, new Vector2(x, z)) < minSep)
                {
                    tooClose = true;
                    break;
                }
            }

            if (tooClose)
            {
                continue;
            }

            Place(P(key), x, z, zone, scale: Random.Range(0.8f, 1.15f), randomYaw: true);
            placed.Add(new Vector2(x, z));
        }
    }

    private static void ScatterAlongArc(
        Transform zone, string key, Vector2 center, float rMin, float rMax, int count, bool big)
    {
        for (int i = 0; i < count; i++)
        {
            float ang = Random.Range(0f, Mathf.PI * 2f);
            float r = Random.Range(rMin, rMax);
            float x = center.x + Mathf.Cos(ang) * r;
            float z = center.y + Mathf.Sin(ang) * r;
            Place(P(key), x, z, zone, scale: Random.Range(0.8f, 1.1f), randomYaw: true);
        }
    }

    // =====================================================================
    // PLACE
    // =====================================================================

    private static GameObject Place(GameObject prefab, float x, float z, Transform parent)
        => Place(prefab, x, z, parent, scale: 1f, randomYaw: true);

    private static GameObject Place(GameObject prefab, float x, float z, float yaw, Transform parent)
        => Place(prefab, x, z, parent, scale: 1f, randomYaw: false, yawDeg: yaw);

    private static GameObject Place(
        GameObject prefab, float x, float z, Transform parent,
        float scale = 1f, bool randomYaw = true, float yawDeg = 0f, bool collider = true)
    {
        if (prefab == null)
        {
            return null;
        }

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        float yaw = randomYaw ? Random.Range(0f, 360f) : yawDeg;
        float y = SampleTerrainY(x, z);
        instance.transform.SetPositionAndRotation(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f));
        if (!Mathf.Approximately(scale, 1f))
        {
            instance.transform.localScale = prefab.transform.localScale * scale;
        }

        if (collider)
        {
            EnsureCollider(instance);
        }

        // Cây "Cay": glTFast hiểu sai texture -> ép material URP/Lit xanh chuẩn.
        // Dùng NHIỀU biến thể material (SRP Batcher bỏ qua MaterialPropertyBlock nên
        // phải nướng màu thẳng vào material) để tán rừng có chiều sâu, hết "neon một màu".
        Material[] cvars = prefab == P("Cay") ? GetCayMaterials() : null;
        if (cvars != null && cvars.Length > 0)
        {
            // Biến dạng hữu cơ: tán không đối xứng + thân nghiêng nhẹ -> hết "cây rập khuôn".
            Vector3 s2 = instance.transform.localScale;
            s2.x *= Random.Range(0.82f, 1.2f);
            s2.z *= Random.Range(0.82f, 1.2f);
            s2.y *= Random.Range(0.9f, 1.3f);
            instance.transform.localScale = s2;
            instance.transform.rotation *= Quaternion.Euler(
                Random.Range(-4f, 4f), 0f, Random.Range(-4f, 4f));

            Material cm = cvars[Random.Range(0, cvars.Length)];
            foreach (var r in instance.GetComponentsInChildren<MeshRenderer>())
            {
                var slots = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int i = 0; i < slots.Length; i++)
                {
                    slots[i] = cm;
                }

                r.sharedMaterials = slots;
            }
        }
        else
        {
            Matte(instance);
        }

        return instance;
    }

    private static Material[] _cayMats;

    // Tạo 4 biến thể tán cây (xanh rừng muted, khác nhau nhẹ) để phá "neon một màu".
    private static Material[] GetCayMaterials()
    {
        if (_cayMats != null)
        {
            return _cayMats;
        }

        Material baseMat = GetCayMaterial();
        if (baseMat == null)
        {
            return null;
        }

        // Multiply tint nướng thẳng vào _BaseColor (SRP Batcher tôn trọng).
        Color[] tints =
        {
            new Color(0.46f, 0.52f, 0.30f, 1f), // lục rêu
            new Color(0.40f, 0.47f, 0.26f, 1f), // lục đậm ẩm
            new Color(0.55f, 0.56f, 0.32f, 1f), // lục ngả vàng khô
            new Color(0.50f, 0.55f, 0.34f, 1f), // lục trung tính
        };

        EnsureFolder("Assets/Materials");
        _cayMats = new Material[tints.Length];
        for (int i = 0; i < tints.Length; i++)
        {
            string p = $"Assets/Materials/Cay_Lit_v{i}.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null)
            {
                m = new Material(baseMat) { name = $"Cay_Lit_v{i}" };
                AssetDatabase.CreateAsset(m, p);
            }

            m.CopyPropertiesFromMaterial(baseMat);
            m.name = $"Cay_Lit_v{i}";
            m.SetColor("_BaseColor", tints[i]);
            if (m.HasProperty("_Smoothness"))
            {
                m.SetFloat("_Smoothness", 0.05f);
            }

            EditorUtility.SetDirty(m);
            _cayMats[i] = m;
        }

        AssetDatabase.SaveAssets();
        return _cayMats;
    }

    private static Material _cayMat;

    private static Material GetCayMaterial()
    {
        if (_cayMat != null)
        {
            return _cayMat;
        }

        const string matPath = "Assets/Materials/Cay_Lit.mat";
        _cayMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (_cayMat != null)
        {
            return _cayMat;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            return null;
        }

        const string normPath = "Assets/Textures/Environment/Cay_Normal.jpg";
        var ni = AssetImporter.GetAtPath(normPath) as TextureImporter;
        if (ni != null && ni.textureType != TextureImporterType.NormalMap)
        {
            ni.textureType = TextureImporterType.NormalMap;
            ni.SaveAndReimport();
        }

        var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Environment/Cay_Albedo.jpg");
        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normPath);

        EnsureFolder("Assets/Materials");
        _cayMat = new Material(urpLit) { name = "Cay_Lit" };
        _cayMat.SetTexture("_BaseMap", albedo);
        _cayMat.SetColor("_BaseColor", Color.white);
        if (normal != null)
        {
            _cayMat.SetTexture("_BumpMap", normal);
            _cayMat.EnableKeyword("_NORMALMAP");
        }

        if (_cayMat.HasProperty("_Metallic"))
        {
            _cayMat.SetFloat("_Metallic", 0f);
        }

        if (_cayMat.HasProperty("_Smoothness"))
        {
            _cayMat.SetFloat("_Smoothness", 0.12f);
        }

        // Tán lá 2 mặt (model doubleSided) -> tắt cull để không mất lá.
        if (_cayMat.HasProperty("_Cull"))
        {
            _cayMat.SetFloat("_Cull", 0f);
        }

        AssetDatabase.CreateAsset(_cayMat, matPath);
        return _cayMat;
    }

    // GLB Meshy thường import metallicFactor=1 -> tán cây phản chiếu trời ngả vàng.
    // Clone material (cache) đặt metallic=0, bớt smoothness, tắt emission.
    private static readonly Dictionary<Material, Material> _matteCache = new Dictionary<Material, Material>();

    private static void Matte(GameObject root)
    {
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            Material[] src = r.sharedMaterials;
            var outm = new Material[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                Material m = src[i];
                if (m == null)
                {
                    outm[i] = null;
                    continue;
                }

                if (!_matteCache.TryGetValue(m, out Material clone))
                {
                    clone = new Material(m) { name = m.name + "_matte" };

                    // Metallic của GLB Meshy nằm trong TEXTURE -> phải gỡ map mới hết phản chiếu vàng.
                    foreach (string mapProp in new[] { "_MetallicGlossMap", "_SpecGlossMap" })
                    {
                        if (clone.HasProperty(mapProp))
                        {
                            clone.SetTexture(mapProp, null);
                        }
                    }

                    clone.DisableKeyword("_METALLICSPECGLOSSMAP");
                    clone.DisableKeyword("_METALLICGLOSSMAP");
                    clone.DisableKeyword("_SPECGLOSSMAP");

                    // glTFast shader (com.unity.cloud.gltfast) dùng tên property riêng.
                    if (clone.HasProperty("metallicFactor"))
                    {
                        clone.SetFloat("metallicFactor", 0f);
                    }

                    if (clone.HasProperty("roughnessFactor"))
                    {
                        clone.SetFloat("roughnessFactor", 1f);
                    }

                    if (clone.HasProperty("metallicRoughnessTexture"))
                    {
                        clone.SetTexture("metallicRoughnessTexture", null);
                    }

                    if (clone.HasProperty("emissiveFactor"))
                    {
                        clone.SetColor("emissiveFactor", Color.black);
                    }

                    if (clone.HasProperty("emissiveTexture"))
                    {
                        clone.SetTexture("emissiveTexture", null);
                    }

                    if (clone.HasProperty("_Metallic"))
                    {
                        clone.SetFloat("_Metallic", 0f);
                    }

                    if (clone.HasProperty("_Smoothness"))
                    {
                        clone.SetFloat("_Smoothness", 0.1f);
                    }

                    if (clone.HasProperty("_Glossiness"))
                    {
                        clone.SetFloat("_Glossiness", 0.1f);
                    }

                    // Emission texture cũng góp phần làm sáng tán -> tắt hẳn.
                    if (clone.HasProperty("_EmissionMap"))
                    {
                        clone.SetTexture("_EmissionMap", null);
                    }

                    if (clone.HasProperty("_EmissionColor"))
                    {
                        clone.SetColor("_EmissionColor", Color.black);
                    }

                    clone.DisableKeyword("_EMISSION");
                    clone.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                    _matteCache[m] = clone;
                }

                outm[i] = clone;
            }

            r.sharedMaterials = outm;
        }
    }

    private static void EnsureCollider(GameObject root)
    {
        if (root.GetComponentInChildren<Collider>() != null)
        {
            return;
        }

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return;
        }

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            b.Encapsulate(renderers[i].bounds);
        }

        // Cây: chỉ chặn THÂN (capsule mảnh) -> không đứng được trên tán ("đi trên không").
        if (root.name.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase))
        {
            Vector3 ts = root.transform.lossyScale;
            float tsx = Mathf.Max(Mathf.Abs(ts.x), 0.001f);
            float tsy = Mathf.Max(Mathf.Abs(ts.y), 0.001f);
            float tsz = Mathf.Max(Mathf.Abs(ts.z), 0.001f);
            float hLocal = b.size.y / tsy;
            float rWorld = Mathf.Clamp(Mathf.Min(b.size.x, b.size.z) * 0.12f, 0.15f, 0.6f);
            var cap = root.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            cap.height = hLocal;
            cap.radius = Mathf.Min(rWorld / Mathf.Max(tsx, tsz), hLocal * 0.45f);
            cap.center = root.transform.InverseTransformPoint(
                new Vector3(b.center.x, b.min.y + b.size.y * 0.5f, b.center.z));
            return;
        }

        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = root.transform.InverseTransformPoint(b.center);
        Vector3 s = root.transform.lossyScale;
        box.size = new Vector3(
            b.size.x / Mathf.Max(Mathf.Abs(s.x), 0.001f),
            b.size.y / Mathf.Max(Mathf.Abs(s.y), 0.001f),
            b.size.z / Mathf.Max(Mathf.Abs(s.z), 0.001f));
    }

    // =====================================================================
    // UTIL
    // =====================================================================

    private static Transform CreateZone(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static float DistanceToPath(float x, float z)
    {
        var p = new Vector2(x, z);
        float min = float.MaxValue;
        for (int i = 0; i < MainPath.Length - 1; i++)
        {
            float d = DistancePointToSegment(p, MainPath[i], MainPath[i + 1]);
            if (d < min)
            {
                min = d;
            }
        }

        return min;
    }

    private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
        Vector2 proj = a + t * ab;
        return Vector2.Distance(p, proj);
    }

    private static void SetMat(GameObject go, Material mat)
    {
        if (mat == null)
        {
            return;
        }

        var r = go.GetComponent<MeshRenderer>();
        if (r != null)
        {
            r.sharedMaterial = mat;
        }
    }

    private static void DestroyCollider(GameObject go)
    {
        Collider c = go.GetComponent<Collider>();
        if (c != null)
        {
            Object.DestroyImmediate(c);
        }
    }

    private static Material LoadOrCreateColorMat(string path, string name, Color color, float smoothness)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null)
        {
            return m;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            return null;
        }

        EnsureFolder("Assets/Materials");
        m = new Material(urpLit) { name = name };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", 0f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static Material LoadOrCreateWaterMat()
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(WaterMatPath);
        if (m != null)
        {
            return m;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            return null;
        }

        EnsureFolder("Assets/Materials");
        m = new Material(urpLit) { name = "Water_Stream" };
        // Transparent surface
        m.SetFloat("_Surface", 1f); // 0=Opaque,1=Transparent
        m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.DisableKeyword("_SURFACE_TYPE_OPAQUE");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        m.SetColor("_BaseColor", new Color(0.30f, 0.55f, 0.62f, 0.62f));
        m.SetFloat("_Smoothness", 0.85f);
        m.SetFloat("_Metallic", 0.1f);
        AssetDatabase.CreateAsset(m, WaterMatPath);
        return m;
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder))
        {
            return;
        }

        string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
        string child = Path.GetFileName(folder);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }

        AssetDatabase.CreateFolder(parent, child);
    }

    private static void FrameSceneView()
    {
        SceneView sv = SceneView.lastActiveSceneView;
        if (sv == null)
        {
            return;
        }

        sv.in2DMode = false;
        sv.rotation = Quaternion.Euler(42f, 45f, 0f);
        sv.Frame(new Bounds(
            new Vector3((MapMinX + MapMaxX) * 0.5f, 2f, 0f),
            new Vector3(MapMaxX - MapMinX, 14f, MapMaxZ - MapMinZ)), false);
        sv.Repaint();
    }
}

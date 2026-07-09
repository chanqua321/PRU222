using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Lead Level Design — scatter 18 GLB assets across 5 narrative zones on 150m terrain.
/// Snaps via Physics.Raycast onto Terrain Shaper colliders.
/// Menu: Kim Đồng / Level 1 Props Placer
/// </summary>
public class Level1PropsPlacer : EditorWindow
{
    private const string RootName = "--- LEVEL 1 ENVIRONMENT ---";
    private const string UndoLabel = "Populate Stealth World";
    private const string IsometricCameraName = "IsometricCamera";

    private const float MapOriginOffsetX = -75f; // terrain centered: map X 0..150 → world X -75..75
    private const float RaycastHeight = 400f;
    private const float RaycastDistance = 800f;

    // GLB paths
    private const string StrawHutPath = "Assets/Models/Straw_Hut_.glb";
    private const string HenHousePath = "Assets/Models/Thatched_Hen_House.glb";
    private const string BambooPath = "Assets/Models/Bamboo_Grove.glb";
    private const string CavePath = "Assets/Models/Rock_Cave_Entra.glb";
    private const string HomeOldPath = "Assets/Models/Environment/Home.glb";

    // Environment
    [SerializeField] private GameObject bambooPrefab;
    [SerializeField] private GameObject strawHutPrefab;
    [SerializeField] private GameObject henHousePrefab;
    [SerializeField] private GameObject cavePrefab;
    [SerializeField] private GameObject homeOldPrefab;
    [SerializeField] private GameObject cayPrefab;
    [SerializeField] private GameObject brPrefab;
    [SerializeField] private GameObject cauPrefab;
    [SerializeField] private GameObject daPrefab;
    [SerializeField] private GameObject thapCanhPrefab;
    [SerializeField] private GameObject choiCanhPrefab;

    // Props
    [SerializeField] private GameObject thuPrefab;
    [SerializeField] private GameObject saoPrefab;
    [SerializeField] private GameObject trauPrefab;

    // Characters
    [SerializeField] private GameObject dogPrefab;
    [SerializeField] private GameObject kdPrefab;
    [SerializeField] private GameObject cbPrefab;
    [SerializeField] private GameObject linhPhapPrefab;

    private Vector2 scrollPosition;

    [MenuItem("Kim Đồng/Level 1 Props Placer")]
    public static void ShowWindow()
    {
        var window = GetWindow<Level1PropsPlacer>("Level 1 Props Placer");
        window.minSize = new Vector2(460f, 640f);
    }

    [MenuItem("Kim Đồng/Props Placer — Auto-Load Inventory")]
    public static void AutoLoadMenu()
    {
        GetWindow<Level1PropsPlacer>("Level 1 Props Placer").LoadAllPrefabs();
    }

    [MenuItem("Kim Đồng/★ Build Level 1 (Terrain + Props)")]
    public static void BuildTerrainAndPropsFromMenu()
    {
        if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Build Level 1 (Terrain + Props)"))
        {
            return;
        }

        ClearObsoleteGroundLayersSilent();
        Level1TerrainShaper.BatchShapeTerrain();
        var placer = GetWindow<Level1PropsPlacer>("Level 1 Props Placer");
        placer.LoadAllPrefabs();
        placer.PopulateStealthWorld();
        FrameCameraForFullMap();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    [MenuItem("Kim Đồng/★ Populate Stealth World")]
    public static void PopulateFromMenu()
    {
        var window = GetWindow<Level1PropsPlacer>("Level 1 Props Placer");
        window.LoadAllPrefabs();
        window.PopulateStealthWorld();
    }

    public static void BatchPopulate()
    {
        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        OpenLevel1TutorialScene();

        var placer = ScriptableObject.CreateInstance<Level1PropsPlacer>();
        placer.LoadAllPrefabs();
        placer.PopulateStealthWorld();
        AssetDatabase.SaveAssets();
    }

    /// <summary>Batch: terrain shaper + props placer. Unity -executeMethod Level1PropsPlacer.BatchTerrainAndProps</summary>
    public static void BatchTerrainAndProps()
    {
        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        OpenLevel1TutorialScene();

        Debug.Log("[Level1PropsPlacer] Step 0/3 — Removing obsolete ground layers...");
        ClearObsoleteGroundLayersSilent();
        Debug.Log("[Level1PropsPlacer] Step 1/3 — Shaping terrain...");
        Level1TerrainShaper.BatchShapeTerrain();
        Debug.Log("[Level1PropsPlacer] Step 2/3 — Populating props...");
        BatchPopulate();
        ClearObsoleteGroundLayersSilent();
        Debug.Log("[Level1PropsPlacer] Step 3/3 — Framing camera for full map...");
        FrameCameraForFullMap();
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("[Level1PropsPlacer] Build complete — terrain + props + camera.");
    }

    private void OnGUI()
    {
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

        EditorGUILayout.LabelField("Level 1 — Props Placer (150m · 5 Zones)", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Requires shaped terrain (Terrain Shaper). Raycast snap + height fallback.\n" +
            "Root: --- LEVEL 1 ENVIRONMENT ---",
            MessageType.Info);

        if (GUILayout.Button("Auto-Load Inventory (18 GLB/Prefabs)"))
        {
            LoadAllPrefabs();
        }

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Environment", EditorStyles.boldLabel);
        Draw(ref bambooPrefab, "bambooPrefab — Bamboo_Grove");
        Draw(ref strawHutPrefab, "strawHutPrefab — Straw_Hut_");
        Draw(ref henHousePrefab, "henHousePrefab — Thatched_Hen_House");
        Draw(ref cavePrefab, "cavePrefab — Rock_Cave_Entra");
        Draw(ref homeOldPrefab, "homeOldPrefab — Home.glb");
        Draw(ref cayPrefab, "cayPrefab");
        Draw(ref brPrefab, "brPrefab");
        Draw(ref cauPrefab, "cauPrefab");
        Draw(ref daPrefab, "daPrefab");
        Draw(ref thapCanhPrefab, "thapCanhPrefab");
        Draw(ref choiCanhPrefab, "choiCanhPrefab");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Props", EditorStyles.boldLabel);
        Draw(ref thuPrefab, "thuPrefab");
        Draw(ref saoPrefab, "saoPrefab");
        Draw(ref trauPrefab, "trauPrefab");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Characters", EditorStyles.boldLabel);
        Draw(ref dogPrefab, "dogPrefab");
        Draw(ref kdPrefab, "kdPrefab");
        Draw(ref cbPrefab, "cbPrefab");
        Draw(ref linhPhapPrefab, "linhPhapPrefab");

        EditorGUILayout.Space(16f);

        using (new EditorGUI.DisabledScope(!AllAssigned()))
        {
            if (GUILayout.Button("Populate Stealth World", GUILayout.Height(44f)))
            {
                PopulateStealthWorld();
            }
        }

        if (!AllAssigned())
        {
            EditorGUILayout.HelpBox("Gán đủ 18 asset trước khi populate.", MessageType.Warning);
        }

        EditorGUILayout.Space(4f);

        using (new EditorGUI.DisabledScope(GameObject.Find(RootName) == null))
        {
            if (GUILayout.Button("Clear All Layout", GUILayout.Height(30f)))
            {
                ClearAllLayoutWithDialog();
            }
        }

        EditorGUILayout.EndScrollView();
    }

    private void LoadAllPrefabs()
    {
        strawHutPrefab = LoadGlb(StrawHutPath);
        henHousePrefab = LoadGlb(HenHousePath);
        bambooPrefab = LoadGlb(BambooPath);
        cavePrefab = LoadGlb(CavePath);
        homeOldPrefab = LoadGlb(HomeOldPath) ?? LoadPrefab("Home");

        cayPrefab = LoadPrefab("Cay");
        brPrefab = LoadPrefab("BR");
        cauPrefab = LoadPrefab("Cau");
        daPrefab = LoadPrefab("Da");
        thapCanhPrefab = LoadPrefab("ThapCanh");
        choiCanhPrefab = LoadPrefab("ChoiCanh");
        thuPrefab = LoadPrefab("Thu");
        saoPrefab = LoadPrefab("Sao");
        trauPrefab = LoadPrefab("Trau");
        dogPrefab = LoadPrefab("Dog");

        kdPrefab = LoadGlb("Assets/Animations/KD/Meshy_AI_Nung_Ethnic_Attire_biped_Animation_Walking_withSkin.glb");
        cbPrefab = LoadGlb("Assets/Animations/CB/Meshy_AI_Vietnamese_Revolution_biped_Animation_Walking_withSkin.glb");
        linhPhapPrefab = LoadGlb(
            "Assets/Animations/LinhPhap/Meshy_AI_French_Colonial_Soldi_biped_Animation_Walking_withSkin.glb");

        kdPrefab ??= LoadFirstInFolder("Assets/Animations/KD");
        cbPrefab ??= LoadFirstInFolder("Assets/Animations/CB");
        linhPhapPrefab ??= LoadFirstInFolder("Assets/Animations/LinhPhap");

        Repaint();
    }

    private static void Draw(ref GameObject field, string label) =>
        field = (GameObject)EditorGUILayout.ObjectField(label, field, typeof(GameObject), false);

    private static GameObject LoadGlb(string path)
    {
        if (!System.IO.File.Exists(System.IO.Path.Combine(Application.dataPath, "..", path)
                .Replace('/', System.IO.Path.DirectorySeparatorChar)))
        {
            return null;
        }

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    private static GameObject LoadPrefab(string name) =>
        AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Level1/{name}.prefab");

    private static GameObject LoadFirstInFolder(string folder)
    {
        foreach (string guid in AssetDatabase.FindAssets("t:GameObject", new[] { folder }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (p.EndsWith(".glb") || p.EndsWith(".fbx"))
            {
                GameObject g = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (g != null)
                {
                    return g;
                }
            }
        }

        return null;
    }

    private bool AllAssigned() =>
        bambooPrefab != null && strawHutPrefab != null && henHousePrefab != null && cavePrefab != null
        && homeOldPrefab != null && cayPrefab != null && brPrefab != null && cauPrefab != null
        && daPrefab != null && thapCanhPrefab != null && choiCanhPrefab != null
        && thuPrefab != null && saoPrefab != null && trauPrefab != null
        && dogPrefab != null && kdPrefab != null && cbPrefab != null && linhPhapPrefab != null;

    // =========================================================================
    // Populate
    // =========================================================================

    private void PopulateStealthWorld()
    {
        if (!Application.isBatchMode
            && !KimDongEditorSceneGuard.EnsureEditModeWithDialog("Populate Stealth World"))
        {
            return;
        }

        if (!AllAssigned())
        {
            EditorUtility.DisplayDialog("Thiếu asset", "Chưa đủ 18 prefab/GLB.", "OK");
            return;
        }

        if (GameObject.Find("Terrain_Shaper_150x60") == null)
        {
            bool proceed = EditorUtility.DisplayDialog(
                "Chưa có terrain",
                "Chưa thấy Terrain_Shaper_150x60.\nChạy Level 1 Terrain Shaper trước?\n\nVẫn tiếp tục dùng height math.",
                "Tiếp tục",
                "Hủy");
            if (!proceed)
            {
                return;
            }
        }

        ClearLegacySilent();
        ClearAllLayoutSilent();

        GameObject root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, UndoLabel);

        BuildZoneAVillage(CreateZone(root.transform, "ZoneA_Village"));
        BuildZoneBPasture(CreateZone(root.transform, "ZoneB_Pasture"));
        BuildZoneCBambooMaze(CreateZone(root.transform, "ZoneC_BambooMaze"));
        BuildZoneDRiver(CreateZone(root.transform, "ZoneD_RiverCrossing"));
        BuildZoneECave(CreateZone(root.transform, "ZoneE_SecretCave"));

        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(root);
        FrameScene();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log("[Level1PropsPlacer] Stealth world populated.");
    }

    private void BuildZoneAVillage(Transform zone)
    {
        GameObject mainHouse = PlaceStructure(strawHutPrefab, MapPos(5f, 0f), Quaternion.Euler(0f, 20f, 0f), zone, "Main_Straw_Hut");
        PlaceLocal(cbPrefab, new Vector3(-0.4f, 0.9f, 0.25f), Quaternion.Euler(0f, 110f, 0f), mainHouse.transform, "CB_Inside");
        PlaceLocal(thuPrefab, new Vector3(0.35f, 1.0f, 0.15f), Quaternion.identity, mainHouse.transform, "Thu_Inside");
        PlaceCharacter(kdPrefab, MapPos(5f, 2.6f), Quaternion.Euler(0f, 180f, 0f), zone, "KD_AtDoor");

        PlaceStructure(homeOldPrefab, MapPos(12f, 6f), Quaternion.Euler(0f, -40f, 0f), zone, "HomeOld_01");
        PlaceStructure(homeOldPrefab, MapPos(2f, -7f), Quaternion.Euler(0f, 55f, 0f), zone, "HomeOld_02");
        PlaceStructure(homeOldPrefab, MapPos(18f, -4f), Quaternion.Euler(0f, 130f, 0f), zone, "HomeOld_03");

        PlaceStructure(henHousePrefab, MapPos(15f, 8f), Quaternion.Euler(0f, -10f, 0f), zone, "Hen_House");

        float[] enclosureX = { 2f, 8f, 14f, 22f, 28f, 32f, 30f, 24f, 16f, 8f, 2f, -2f };
        float[] enclosureZ = { 12f, 14f, 12f, 10f, 6f, 0f, -6f, -10f, -12f, -11f, -6f, 4f };
        for (int i = 0; i < enclosureX.Length; i++)
        {
            PlaceNature(daPrefab, enclosureX[i], enclosureZ[i], zone);
        }

        ScatterInBounds(zone, brPrefab, 8, 0f, 35f, -18f, 18f, 4f);
        PlaceNature(cayPrefab, 10f, 10f, zone);
        PlaceNature(cayPrefab, 22f, -8f, zone);
    }

    private void BuildZoneBPasture(Transform zone)
    {
        PlaceProp(trauPrefab, MapPos(45f, -6f), Quaternion.identity, zone, "Trau");
        PlaceProp(saoPrefab, MapPos(46f, -5f), Quaternion.Euler(0f, 30f, 0f), zone, "Sao");

        ScatterInBounds(zone, brPrefab, 8, 36f, 60f, -14f, 10f, 3.5f);

        float patrolX = 52f;
        GameObject patrol = PlaceCharacter(
            linhPhapPrefab,
            MapPos(patrolX, 0f),
            Quaternion.Euler(0f, 90f, 0f),
            zone,
            "LinhPhap_PasturePatrol");

        var route = new GameObject("PatrolRoute_Z_Broad");
        Undo.RegisterCreatedObjectUndo(route, UndoLabel);
        route.transform.SetParent(zone, false);
        CreateWaypoint(route.transform, "WP_South", MapPos(patrolX, -12f));
        CreateWaypoint(route.transform, "WP_North", MapPos(patrolX, 12f));
        patrol.transform.SetParent(route.transform, true);
    }

    private void BuildZoneCBambooMaze(Transform zone)
    {
        const float minX = 61f;
        const float maxX = 95f;
        const float minZ = -22f;
        const float maxZ = 22f;

        int bambooPlaced = 0;
        int bushPlaced = 0;
        int attempts = 0;
        int maxAttempts = 600;

        while ((bambooPlaced < 50 || bushPlaced < 30) && attempts < maxAttempts)
        {
            attempts++;
            float x = Random.Range(minX, maxX);
            float z = Random.Range(minZ, maxZ);

            if (IsInWindingCorridor(x, z))
            {
                continue;
            }

            if (bambooPlaced < 50)
            {
                PlaceNature(bambooPrefab, x, z, zone);
                bambooPlaced++;
            }
            else if (bushPlaced < 30)
            {
                PlaceNature(brPrefab, x, z, zone);
                bushPlaced++;
            }
        }

        GameObject alertGuard = PlaceCharacter(
            linhPhapPrefab,
            MapPos(78f, 0f),
            Quaternion.Euler(0f, 270f, 0f),
            zone,
            "LinhPhap_BambooAlert");

        var alertRoute = new GameObject("PatrolRoute_Bamboo_Alert");
        Undo.RegisterCreatedObjectUndo(alertRoute, UndoLabel);
        alertRoute.transform.SetParent(zone, false);
        CreateWaypoint(alertRoute.transform, "WP_A", MapPos(72f, -6f));
        CreateWaypoint(alertRoute.transform, "WP_B", MapPos(84f, 6f));
        CreateWaypoint(alertRoute.transform, "WP_C", MapPos(88f, -4f));
        alertGuard.transform.SetParent(alertRoute.transform, true);

        Debug.Log($"[Level1PropsPlacer] Zone C: {bambooPlaced} bamboo, {bushPlaced} bushes.");
    }

    private static bool IsInWindingCorridor(float mapX, float mapZ)
    {
        float corridorCenterZ = Mathf.Sin(mapX * 0.12f) * 3f;
        return Mathf.Abs(mapZ - corridorCenterZ) < 4f;
    }

    private void BuildZoneDRiver(Transform zone)
    {
        PlaceStructure(cauPrefab, MapPos(105f, 0f), Quaternion.identity, zone, "Cau_Bridge");
        PlaceStructure(thapCanhPrefab, MapPos(98f, -8f), Quaternion.Euler(0f, 70f, 0f), zone, "ThapCanh_WestBank");
        PlaceStructure(choiCanhPrefab, MapPos(112f, 8f), Quaternion.Euler(0f, 250f, 0f), zone, "ChoiCanh_EastBank");

        PlaceProp(dogPrefab, MapPos(103f, 3f), Quaternion.identity, zone, "Dog_BridgeGuard");
        PlaceCharacter(
            linhPhapPrefab,
            MapPos(106f, -3f),
            Quaternion.Euler(0f, 90f, 0f),
            zone,
            "LinhPhap_BridgeGuard");
    }

    private void BuildZoneECave(Transform zone)
    {
        GameObject cave = PlaceStructure(cavePrefab, MapPos(140f, 0f), Quaternion.Euler(0f, 270f, 0f), zone, "Cave_Entrance");
        PlaceLocal(
            cbPrefab,
            new Vector3(0f, 0.5f, -3.5f),
            Quaternion.Euler(0f, 90f, 0f),
            cave.transform,
            "CB_QuestReceiver_InsideCave");

        PlaceNature(daPrefab, 128f, 12f, zone);
        PlaceNature(daPrefab, 128f, -12f, zone);
        PlaceNature(daPrefab, 135f, 8f, zone);
    }

    private void ScatterInBounds(
        Transform zone,
        GameObject prefab,
        int count,
        float minX,
        float maxX,
        float minZ,
        float maxZ,
        float minSeparation)
    {
        var placed = new List<Vector2>();

        for (int i = 0; i < count; i++)
        {
            for (int attempt = 0; attempt < 30; attempt++)
            {
                float x = Random.Range(minX, maxX);
                float z = Random.Range(minZ, maxZ);

                bool tooClose = false;
                foreach (Vector2 p in placed)
                {
                    if (Vector2.Distance(p, new Vector2(x, z)) < minSeparation)
                    {
                        tooClose = true;
                        break;
                    }
                }

                if (tooClose)
                {
                    continue;
                }

                PlaceNature(prefab, x, z, zone);
                placed.Add(new Vector2(x, z));
                break;
            }
        }
    }

    // =========================================================================
    // Ground snap — raycast + height fallback
    // =========================================================================

    private static Vector3 MapPos(float mapX, float mapZ)
    {
        Vector3 worldProbe = new Vector3(MapOriginOffsetX + mapX, RaycastHeight, mapZ);
        if (TryRaycastGround(worldProbe, out Vector3 hit))
        {
            return hit;
        }

        float h = Level1TerrainShaper.CalculateHeight(mapX, mapZ);
        return new Vector3(MapOriginOffsetX + mapX, h, mapZ);
    }

    private static bool TryRaycastGround(Vector3 worldProbe, out Vector3 snapped)
    {
        if (Physics.Raycast(worldProbe, Vector3.down, out RaycastHit hit, RaycastDistance))
        {
            snapped = hit.point;
            return true;
        }

        snapped = worldProbe;
        return false;
    }

    // =========================================================================
    // Placement helpers
    // =========================================================================

    private static Transform CreateZone(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(go, UndoLabel);
        return go.transform;
    }

    private static void CreateWaypoint(Transform parent, string name, Vector3 worldPos)
    {
        var wp = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(wp, UndoLabel);
        wp.transform.SetParent(parent, false);
        wp.transform.position = worldPos;
    }

    private static GameObject PlaceStructure(
        GameObject prefab, Vector3 worldPos, Quaternion rot, Transform parent, string name)
    {
        GameObject instance = Instantiate(prefab, parent);
        instance.transform.SetPositionAndRotation(worldPos, rot);
        instance.name = name;
        Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
        return instance;
    }

    private static GameObject PlaceNature(GameObject prefab, float mapX, float mapZ, Transform parent)
    {
        Quaternion rot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        float scale = Random.Range(0.85f, 1.2f);
        Vector3 pos = MapPos(mapX, mapZ);

        GameObject instance = Instantiate(prefab, parent);
        instance.transform.SetPositionAndRotation(pos, rot);
        instance.transform.localScale = Vector3.one * scale;
        Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
        return instance;
    }

    private static GameObject PlaceProp(
        GameObject prefab, Vector3 worldPos, Quaternion rot, Transform parent, string name)
    {
        GameObject instance = Instantiate(prefab, parent);
        instance.transform.SetPositionAndRotation(worldPos, rot);
        instance.name = name;
        Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
        return instance;
    }

    private static GameObject PlaceCharacter(
        GameObject prefab, Vector3 worldPos, Quaternion rot, Transform parent, string name)
    {
        GameObject instance = Instantiate(prefab, parent);
        instance.transform.SetPositionAndRotation(worldPos, rot);
        instance.name = name;
        Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
        return instance;
    }

    private static void PlaceLocal(
        GameObject prefab, Vector3 localPos, Quaternion localRot, Transform parent, string name)
    {
        GameObject instance = Instantiate(prefab, parent);
        instance.transform.localPosition = localPos;
        instance.transform.localRotation = localRot;
        instance.name = name;
        Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
    }

    private static GameObject Instantiate(GameObject source, Transform parent)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
        return instance != null ? instance : (GameObject)Object.Instantiate(source, parent);
    }

    private static void FrameScene()
    {
        SceneView sv = SceneView.lastActiveSceneView;
        if (sv == null)
        {
            return;
        }

        sv.in2DMode = false;
        sv.rotation = Quaternion.Euler(42f, -30f, 0f);
        sv.Frame(new Bounds(Vector3.zero, new Vector3(150f, 12f, 60f)), false);
        sv.Repaint();
    }

    // =========================================================================
    // Clear
    // =========================================================================

    private void ClearAllLayoutWithDialog()
    {
        if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Clear All Layout"))
        {
            return;
        }

        if (!EditorUtility.DisplayDialog("Clear All Layout", $"Xóa \"{RootName}\"?", "Clear", "Cancel"))
        {
            return;
        }

        ClearAllLayoutSilent();
    }

    private static void ClearAllLayoutSilent()
    {
        GameObject root = GameObject.Find(RootName);
        if (root != null)
        {
            Undo.DestroyObjectImmediate(root);
        }
    }

    private static void ClearLegacySilent()
    {
        string[] legacy =
        {
            "--- FINISHED LEVEL 1 MASTER MAP ---",
            "--- FINAL 100M TUTORIAL MAP ---",
            "TerrainSizer_NewAssets",
        };

        foreach (string n in legacy)
        {
            GameObject go = GameObject.Find(n);
            if (go != null)
            {
                Undo.DestroyObjectImmediate(go);
            }
        }
    }

    private static void OpenLevel1TutorialScene()
    {
        KimDongEditorSceneGuard.EnsureLevel1TutorialSceneOpen();
    }

    /// <summary>Remove flat/outdated ground meshes that overlap Terrain_Shaper_150x60.</summary>
    private static void ClearObsoleteGroundLayersSilent()
    {
        string[] obsolete =
        {
            "Ground_80x30",
            "Ground_Outpost_DatWar",
            "Terrain_Level1_150x60",
        };

        foreach (string name in obsolete)
        {
            GameObject go = GameObject.Find(name);
            if (go == null)
            {
                continue;
            }

            Undo.DestroyObjectImmediate(go);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Level1PropsPlacer] Removed obsolete object: {name}");
        }
    }

    /// <summary>Isometric orthographic camera centered on 150m × 60m map (world origin).</summary>
    private static void FrameCameraForFullMap()
    {
        GameObject camGo = GameObject.Find(IsometricCameraName);
        if (camGo == null)
        {
            camGo = new GameObject(IsometricCameraName);
            Undo.RegisterCreatedObjectUndo(camGo, UndoLabel);
        }

        Camera cam = camGo.GetComponent<Camera>();
        if (cam == null)
        {
            cam = Undo.AddComponent<Camera>(camGo);
        }

        Undo.RecordObject(camGo.transform, UndoLabel);
        Undo.RecordObject(cam, UndoLabel);

        camGo.tag = "MainCamera";
        cam.orthographic = true;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 300f;
        cam.clearFlags = CameraClearFlags.Skybox;

        // Map spans world X −75..+75, Z −30..+30 (terrain root at X = −75).
        camGo.transform.rotation = Quaternion.Euler(42f, 45f, 0f);
        camGo.transform.position = new Vector3(0f, 52f, -38f);
        cam.orthographicSize = 52f;

        EditorUtility.SetDirty(camGo);
        EditorUtility.SetDirty(cam);
        EditorUtility.SetDirty(camGo.transform);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        Debug.Log("[Level1PropsPlacer] IsometricCamera framed for 150m × 60m map.");
    }
}

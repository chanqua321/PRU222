using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Lead Level Design — Level 1 stealth tutorial (100m × 40m).
/// GDD cite 12: village → pasture trail → bamboo maze with dense cover.
/// Menu: Kim Đồng / Level 1 Final Choreographer
/// </summary>
public class Level1FinalChoreographer : EditorWindow
{
    private const string RootName = "--- FINISHED LEVEL 1 MASTER MAP ---";
    private const string TerrainName = "Terrain_Master_100x40";
    private const string PhysicsTilesRootName = "PhysicsTiles";
    private const string GroundMaterialPath = "Assets/Materials/Ground_Dat.mat";
    private const string TerrainMeshAssetPath = "Assets/Meshes/Level1_Master_100x40.asset";
    private const string UndoLabel = "Generate Completed Map";

    private const float MapWidth = 100f;
    private const float MapDepth = 40f;
    private const float MapMinZ = -20f;
    private const float MapMaxZ = 20f;
    private const float MaxTriangleEdgeMeters = 4f;
    private const int ColliderTilesX = 4;
    private const int ColliderTilesZ = 2;
    private const int VerticesX = 201;
    private const int VerticesZ = 81;

    // New GLB paths (Assets/Models root)
    private const string StrawHutPath = "Assets/Models/Straw_Hut_.glb";
    private const string HenHousePath = "Assets/Models/Thatched_Hen_House.glb";
    private const string BambooGrovePath = "Assets/Models/Bamboo_Grove.glb";
    private const string CaveEntrancePath = "Assets/Models/Rock_Cave_Entra.glb";

    // Environment
    [SerializeField] private GameObject homePrefab;
    [SerializeField] private GameObject henHousePrefab;
    [SerializeField] private GameObject bambooPrefab;
    [SerializeField] private GameObject cayPrefab;
    [SerializeField] private GameObject brPrefab;
    [SerializeField] private GameObject cauPrefab;
    [SerializeField] private GameObject daPrefab;
    [SerializeField] private GameObject cavePrefab;

    // Props
    [SerializeField] private GameObject thuPrefab;
    [SerializeField] private GameObject saoPrefab;
    [SerializeField] private GameObject trauPrefab;
    [SerializeField] private GameObject dogPrefab;

    // Characters
    [SerializeField] private GameObject kdPrefab;
    [SerializeField] private GameObject cbPrefab;
    [SerializeField] private GameObject linhPhapPrefab;

    private Vector2 scrollPosition;

    [MenuItem("Kim Đồng/Level 1 Final Choreographer")]
    public static void ShowWindow()
    {
        var window = GetWindow<Level1FinalChoreographer>("Level 1 Final Choreographer");
        window.minSize = new Vector2(460f, 720f);
    }

    [MenuItem("Kim Đồng/Final Choreographer — Auto-Load Prefabs")]
    public static void AutoLoadPrefabsMenu()
    {
        GetWindow<Level1FinalChoreographer>("Level 1 Final Choreographer").LoadAllPrefabs();
    }

    [MenuItem("Kim Đồng/★ Generate Completed Master Map")]
    public static void GenerateFromMenu()
    {
        var window = GetWindow<Level1FinalChoreographer>("Level 1 Final Choreographer");
        window.LoadAllPrefabs();
        window.GenerateCompletedMap();
    }

    public static void BatchGenerateAndSave()
    {
        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        if (System.IO.File.Exists(System.IO.Path.Combine(Application.dataPath, "Scenes/Level1_Tutorial.unity")))
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Level1_Tutorial.unity", OpenSceneMode.Single);
        }

        var window = ScriptableObject.CreateInstance<Level1FinalChoreographer>();
        window.LoadAllPrefabs();
        window.GenerateCompletedMap();
        AssetDatabase.SaveAssets();
    }

    private void OnGUI()
    {
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

        EditorGUILayout.LabelField("Level 1 — Master Stealth Choreographer (GDD §12)", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "100m × 40m · Rolling Perlin terrain · No open fields.\n" +
            "Zone A village → Zone B pasture trail → Zone C bamboo maze corridors.",
            MessageType.Info);

        if (GUILayout.Button("Auto-Load All Prefabs"))
        {
            LoadAllPrefabs();
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("Environment (GLB + Prefabs)", EditorStyles.boldLabel);
        DrawField(ref homePrefab, "Home — Straw_Hut_.glb");
        DrawField(ref henHousePrefab, "Hen House — Thatched_Hen_House.glb");
        DrawField(ref bambooPrefab, "Bamboo — Bamboo_Grove.glb ★");
        DrawField(ref cayPrefab, "Cay (tree)");
        DrawField(ref brPrefab, "BR (bush cover)");
        DrawField(ref cauPrefab, "Cau (bridge)");
        DrawField(ref daPrefab, "Da (rock)");
        DrawField(ref cavePrefab, "Cave — Rock_Cave_Entra.glb");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Props", EditorStyles.boldLabel);
        DrawField(ref thuPrefab, "Thu");
        DrawField(ref saoPrefab, "Sao");
        DrawField(ref trauPrefab, "Trau");
        DrawField(ref dogPrefab, "Dog");

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Characters", EditorStyles.boldLabel);
        DrawField(ref kdPrefab, "KD (Kim Đồng)");
        DrawField(ref cbPrefab, "CB (Cán bộ)");
        DrawField(ref linhPhapPrefab, "Linh Pháp");

        if (bambooPrefab == null)
        {
            EditorGUILayout.HelpBox(
                "bambooPrefab chưa load — đặt Bamboo_Grove.glb trong Assets/Models/ rồi bấm Auto-Load.",
                MessageType.Error);
        }

        EditorGUILayout.Space(16f);

        using (new EditorGUI.DisabledScope(!AllPrefabsAssigned()))
        {
            if (GUILayout.Button("Generate Completed Map", GUILayout.Height(44f)))
            {
                GenerateCompletedMap();
            }
        }

        if (!AllPrefabsAssigned())
        {
            EditorGUILayout.HelpBox("Gán đủ 16 prefab (đặc biệt bambooPrefab) trước khi generate.", MessageType.Warning);
        }

        EditorGUILayout.Space(4f);

        using (new EditorGUI.DisabledScope(GameObject.Find(RootName) == null))
        {
            if (GUILayout.Button("Clear All", GUILayout.Height(30f)))
            {
                ClearAllWithDialog();
            }
        }

        EditorGUILayout.EndScrollView();
    }

    private void LoadAllPrefabs()
    {
        // New GLBs — force import then load
        homePrefab = LoadGlbModel(StrawHutPath) ?? LoadLevelPrefab("Home");
        henHousePrefab = LoadGlbModel(HenHousePath);
        bambooPrefab = LoadGlbModel(BambooGrovePath);
        cavePrefab = LoadGlbModel(CaveEntrancePath);

        cayPrefab = LoadLevelPrefab("Cay");
        brPrefab = LoadLevelPrefab("BR");
        cauPrefab = LoadLevelPrefab("Cau");
        daPrefab = LoadLevelPrefab("Da");
        thuPrefab = LoadLevelPrefab("Thu");
        saoPrefab = LoadLevelPrefab("Sao");
        trauPrefab = LoadLevelPrefab("Trau");
        dogPrefab = LoadLevelPrefab("Dog");

        kdPrefab = LoadGlbModel(
            "Assets/Animations/KD/Meshy_AI_Nung_Ethnic_Attire_biped_Animation_Walking_withSkin.glb");
        cbPrefab = LoadGlbModel(
            "Assets/Animations/CB/Meshy_AI_Vietnamese_Revolution_biped_Animation_Walking_withSkin.glb");
        linhPhapPrefab = LoadGlbModel(
            "Assets/Animations/LinhPhap/Meshy_AI_French_Colonial_Soldi_biped_Animation_Walking_withSkin.glb");

        kdPrefab ??= LoadFirstInFolder("Assets/Animations/KD");
        cbPrefab ??= LoadFirstInFolder("Assets/Animations/CB");
        linhPhapPrefab ??= LoadFirstInFolder("Assets/Animations/LinhPhap");

        if (bambooPrefab == null)
        {
            Debug.LogError(
                $"[Level1FinalChoreographer] bambooPrefab FAILED — kiểm tra file tại: {BambooGrovePath}");
        }
        else
        {
            Debug.Log($"[Level1FinalChoreographer] bambooPrefab loaded: {BambooGrovePath}");
        }

        Repaint();
    }

    private static GameObject LoadGlbModel(string assetPath)
    {
        if (!System.IO.File.Exists(System.IO.Path.Combine(Application.dataPath, "..", assetPath).Replace('/', System.IO.Path.DirectorySeparatorChar)))
        {
            Debug.LogWarning($"[Level1FinalChoreographer] File not on disk: {assetPath}");
            return null;
        }

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        return AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
    }

    private static GameObject LoadLevelPrefab(string name) =>
        AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Level1/{name}.prefab");

    private static GameObject LoadFirstInFolder(string folder)
    {
        foreach (string guid in AssetDatabase.FindAssets("t:GameObject", new[] { folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.EndsWith(".glb") || path.EndsWith(".fbx"))
            {
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (model != null)
                {
                    return model;
                }
            }
        }

        return null;
    }

    private static void DrawField(ref GameObject field, string label) =>
        field = (GameObject)EditorGUILayout.ObjectField(label, field, typeof(GameObject), false);

    private bool AllPrefabsAssigned() =>
        homePrefab != null && henHousePrefab != null && bambooPrefab != null
        && cayPrefab != null && brPrefab != null && cauPrefab != null
        && daPrefab != null && cavePrefab != null
        && thuPrefab != null && saoPrefab != null && trauPrefab != null && dogPrefab != null
        && kdPrefab != null && cbPrefab != null && linhPhapPrefab != null;

    // =========================================================================
    // Generation
    // =========================================================================

    private void GenerateCompletedMap()
    {
        if (Application.isBatchMode)
        {
            if (!KimDongEditorSceneGuard.IsEditMode())
            {
                return;
            }
        }
        else if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Generate Completed Map"))
        {
            return;
        }

        if (!AllPrefabsAssigned())
        {
            EditorUtility.DisplayDialog(
                "Thiếu Prefab",
                "Chưa đủ 16 prefab.\n\nĐặc biệt kiểm tra bambooPrefab (Bamboo_Grove.glb).",
                "OK");
            return;
        }

        ClearLegacyMapsSilent();
        ClearAllSilent();

        GameObject root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, UndoLabel);

        BuildTerrain(root.transform);

        BuildZoneAStart(CreateZone(root.transform, "ZoneA_StartVillage"));
        BuildZoneBPasture(CreateZone(root.transform, "ZoneB_Pasture"));
        BuildZoneCBambooMaze(CreateZone(root.transform, "ZoneC_BambooMaze"));
        BuildZoneDExit(CreateZone(root.transform, "ZoneD_Exit"));

        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(root);
        FrameSceneView();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log("[Level1FinalChoreographer] Master map generated — bambooPrefab OK.");
    }

    private void BuildZoneAStart(Transform zone)
    {
        float hHome = H(2f, 0f);
        float hHen = H(10f, -5f);

        PlaceStructure(homePrefab, new Vector3(2f, hHome, 0f), Quaternion.Euler(0f, 25f, 0f), zone, "Straw_Hut");
        PlaceStructure(henHousePrefab, new Vector3(10f, hHen, -5f), Quaternion.Euler(0f, -15f, 0f), zone, "Hen_House");

        ScatterNatureInRadius(zone, daPrefab, 8, 6f, -2f, 8f, 3.5f, 0f, 15f);
        ScatterNatureInRadius(zone, brPrefab, 10, 6f, -2f, 9f, 3f, 0f, 15f);

        PlaceNature(cayPrefab, 5f, 6f, zone);
        PlaceNature(cayPrefab, 12f, 4f, zone);

        float clearingH = H(6f, 1f);
        PlaceCharacter(kdPrefab, new Vector3(6f, clearingH, 1f), Quaternion.Euler(0f, 180f, 0f), zone, "KD");
        PlaceCharacter(cbPrefab, new Vector3(5.2f, clearingH, 0.2f), Quaternion.Euler(0f, 160f, 0f), zone, "CB");
        PlaceProp(thuPrefab, new Vector3(6.8f, clearingH + 0.1f, 0.4f), Quaternion.identity, zone, "Thu");
    }

    private void BuildZoneBPasture(Transform zone)
    {
        PlaceProp(trauPrefab, Snap(22f, -5f), Quaternion.identity, zone, "Trau");
        PlaceProp(saoPrefab, Snap(22.5f, -4.5f), Quaternion.identity, zone, "Sao");

        BuildBushTrailToPasture(zone, new Vector2(12f, 0f), new Vector2(22f, -5f), 4f);

        float patrolH = H(28f, 4f);
        GameObject patrol = PlaceCharacter(
            linhPhapPrefab,
            new Vector3(28f, patrolH, 4f),
            Quaternion.Euler(0f, 90f, 0f),
            zone,
            "LinhPhap_Patrol");
        CreateBroadPatrolPath(patrol.transform, 28f, patrolH, 4f, zone);
    }

    private void BuildBushTrailToPasture(Transform zone, Vector2 from, Vector2 to, float spacing)
    {
        float distance = Vector2.Distance(from, to);
        int steps = Mathf.Max(1, Mathf.FloorToInt(distance / spacing));

        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            float x = Mathf.Lerp(from.x, to.x, t) + Random.Range(-0.5f, 0.5f);
            float z = Mathf.Lerp(from.y, to.y, t) + Random.Range(-0.5f, 0.5f);
            PlaceNature(brPrefab, x, z, zone);
        }
    }

    private void CreateBroadPatrolPath(Transform guard, float centerX, float height, float centerZ, Transform zone)
    {
        var route = new GameObject("PatrolRoute_Broad");
        Undo.RegisterCreatedObjectUndo(route, UndoLabel);
        route.transform.SetParent(zone, false);

        CreateWaypoint(route.transform, "Waypoint_West", new Vector3(centerX - 8f, height, centerZ));
        CreateWaypoint(route.transform, "Waypoint_East", new Vector3(centerX + 8f, height, centerZ));
        CreateWaypoint(route.transform, "Waypoint_North", new Vector3(centerX, height, centerZ + 6f));

        guard.SetParent(route.transform, true);
    }

    private void CreateWaypoint(Transform parent, string name, Vector3 worldPos)
    {
        var waypoint = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(waypoint, UndoLabel);
        waypoint.transform.SetParent(parent, false);
        waypoint.transform.position = worldPos;
    }

    private void BuildZoneCBambooMaze(Transform zone)
    {
        const float mazeStartX = 34f;
        const float mazeEndX = 68f;
        const float bambooSpacingX = 3.2f;
        float[] wallRowsZ = { -12f, -4.5f, 4.5f, 12f };
        float[] corridorCentersZ = { -8f, 0f, 8f };

        for (float x = mazeStartX; x <= mazeEndX; x += bambooSpacingX)
        {
            foreach (float wallZ in wallRowsZ)
            {
                PlaceNature(bambooPrefab, x + Random.Range(-0.25f, 0.25f), wallZ, zone);
            }

            if (Mathf.Repeat(x, 7f) < 3.5f)
            {
                continue;
            }

            foreach (float corridorZ in corridorCentersZ)
            {
                PlaceNature(brPrefab, x, corridorZ + Random.Range(-0.8f, 0.8f), zone);
            }
        }

        for (float x = mazeStartX + 1.5f; x < mazeEndX; x += bambooSpacingX * 2f)
        {
            PlaceNature(bambooPrefab, x, -8f, zone);
            PlaceNature(bambooPrefab, x, 0f, zone);
            PlaceNature(bambooPrefab, x, 8f, zone);
        }

        PlaceStructure(cauPrefab, Snap(40f, 0f), Quaternion.identity, zone, "Cau_RiverBridge");
    }

    private void BuildZoneDExit(Transform zone)
    {
        PlaceStructure(cavePrefab, Snap(74f, 0f), Quaternion.Euler(0f, 270f, 0f), zone, "Cave_Entrance");
        PlaceNature(daPrefab, 78f, 14f, zone);
        PlaceNature(daPrefab, 78f, -14f, zone);
        PlaceProp(dogPrefab, Snap(70f, 3f), Quaternion.identity, zone, "Dog_MazeExit");
    }

    private void ScatterNatureInRadius(
        Transform zone,
        GameObject prefab,
        int count,
        float centerX,
        float centerZ,
        float radius,
        float minSeparation,
        float minX,
        float maxX)
    {
        var placed = new List<Vector2>();

        for (int i = 0; i < count; i++)
        {
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float dist = Random.Range(minSeparation * 0.8f, radius);
                float x = centerX + Mathf.Cos(angle) * dist;
                float z = centerZ + Mathf.Sin(angle) * dist;

                if (x < minX || x > maxX)
                {
                    continue;
                }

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
    // Terrain — rolling Perlin hills (anti-flatness)
    // =========================================================================

    private static void BuildTerrain(Transform parent)
    {
        var terrainObject = new GameObject(TerrainName);
        terrainObject.transform.SetParent(parent, false);
        terrainObject.transform.SetPositionAndRotation(new Vector3(-MapWidth * 0.5f, 0f, 0f), Quaternion.identity);
        Undo.RegisterCreatedObjectUndo(terrainObject, UndoLabel);

        Mesh mesh = SaveTerrainMesh(CreateTerrainMesh());

        var meshFilter = terrainObject.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = mesh;

        var meshRenderer = terrainObject.AddComponent<MeshRenderer>();
        Material groundMat = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
        if (groundMat != null)
        {
            meshRenderer.sharedMaterial = groundMat;
        }

        ApplyTiledPhysicsColliders(terrainObject);
    }

    public static float H(float x, float z)
    {
        x = Mathf.Clamp(x, 0f, MapWidth);
        z = Mathf.Clamp(z, MapMinZ, MapMaxZ);
        float height = Mathf.PerlinNoise(x * 0.02f, z * 0.02f) * 0.6f;
        return Mathf.Clamp(height, -1f, 3f);
    }

    private static Mesh CreateTerrainMesh()
    {
        int vertCountX = VerticesX;
        int vertCountZ = VerticesZ;
        int vertexCount = vertCountX * vertCountZ;

        var vertices = new Vector3[vertexCount];
        var uvs = new Vector2[vertexCount];
        var triangles = new int[(vertCountX - 1) * (vertCountZ - 1) * 6];

        for (int z = 0; z < vertCountZ; z++)
        {
            float tZ = z / (float)(vertCountZ - 1);
            float mapZ = Mathf.Lerp(MapMinZ, MapMaxZ, tZ);

            for (int x = 0; x < vertCountX; x++)
            {
                float tX = x / (float)(vertCountX - 1);
                float mapX = tX * MapWidth;
                int index = z * vertCountX + x;
                vertices[index] = new Vector3(mapX, H(mapX, mapZ), mapZ);
                uvs[index] = new Vector2(tX * 10f, tZ * 4f);
            }
        }

        int tri = 0;
        for (int z = 0; z < vertCountZ - 1; z++)
        {
            for (int x = 0; x < vertCountX - 1; x++)
            {
                int i0 = z * vertCountX + x;
                int i1 = i0 + 1;
                int i2 = i0 + vertCountX;
                int i3 = i2 + 1;

                triangles[tri++] = i0;
                triangles[tri++] = i2;
                triangles[tri++] = i1;
                triangles[tri++] = i1;
                triangles[tri++] = i2;
                triangles[tri++] = i3;
            }
        }

        var mesh = new Mesh
        {
            name = "Level1_Master_100x40",
            indexFormat = vertexCount > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16,
        };
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    private static Mesh SaveTerrainMesh(Mesh runtimeMesh)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Meshes"))
        {
            AssetDatabase.CreateFolder("Assets", "Meshes");
        }

        if (AssetDatabase.LoadAssetAtPath<Mesh>(TerrainMeshAssetPath) != null)
        {
            AssetDatabase.DeleteAsset(TerrainMeshAssetPath);
        }

        AssetDatabase.CreateAsset(runtimeMesh, TerrainMeshAssetPath);
        AssetDatabase.SaveAssets();
        return AssetDatabase.LoadAssetAtPath<Mesh>(TerrainMeshAssetPath);
    }

    private static void ApplyTiledPhysicsColliders(GameObject terrainObject)
    {
        Transform existing = terrainObject.transform.Find(PhysicsTilesRootName);
        if (existing != null)
        {
            Object.DestroyImmediate(existing.gameObject);
        }

        var physicsRoot = new GameObject(PhysicsTilesRootName);
        physicsRoot.transform.SetParent(terrainObject.transform, false);

        float tileW = MapWidth / ColliderTilesX;
        float tileD = MapDepth / ColliderTilesZ;

        for (int tz = 0; tz < ColliderTilesZ; tz++)
        {
            for (int tx = 0; tx < ColliderTilesX; tx++)
            {
                float x0 = tx * tileW;
                float z0 = MapMinZ + tz * tileD;
                Mesh tileMesh = BuildColliderTileMesh(x0, z0, tileW, tileD);

                var tileObject = new GameObject($"ColliderTile_{tx}_{tz}");
                tileObject.transform.SetParent(physicsRoot.transform, false);

                MeshCollider collider = tileObject.AddComponent<MeshCollider>();
                collider.sharedMesh = tileMesh;
                collider.cookingOptions =
                    MeshColliderCookingOptions.CookForFasterSimulation
                    | MeshColliderCookingOptions.EnableMeshCleaning
                    | MeshColliderCookingOptions.WeldColocatedVertices;
            }
        }
    }

    private static Mesh BuildColliderTileMesh(float mapX0, float mapZ0, float width, float depth)
    {
        int vertsX = Mathf.Max(10, Mathf.CeilToInt(width / MaxTriangleEdgeMeters) + 1);
        int vertsZ = Mathf.Max(10, Mathf.CeilToInt(depth / MaxTriangleEdgeMeters) + 1);
        int vertexCount = vertsX * vertsZ;

        var vertices = new Vector3[vertexCount];
        var triangles = new int[(vertsX - 1) * (vertsZ - 1) * 6];

        for (int z = 0; z < vertsZ; z++)
        {
            float tZ = z / (float)(vertsZ - 1);
            float mapZ = mapZ0 + tZ * depth;

            for (int x = 0; x < vertsX; x++)
            {
                float tX = x / (float)(vertsX - 1);
                float mapX = mapX0 + tX * width;
                vertices[z * vertsX + x] = new Vector3(mapX, H(mapX, mapZ), mapZ);
            }
        }

        int tri = 0;
        for (int z = 0; z < vertsZ - 1; z++)
        {
            for (int x = 0; x < vertsX - 1; x++)
            {
                int i0 = z * vertsX + x;
                int i1 = i0 + 1;
                int i2 = i0 + vertsX;
                int i3 = i2 + 1;

                triangles[tri++] = i0;
                triangles[tri++] = i2;
                triangles[tri++] = i1;
                triangles[tri++] = i1;
                triangles[tri++] = i2;
                triangles[tri++] = i3;
            }
        }

        var mesh = new Mesh { name = $"Collider_{mapX0:0}_{mapZ0:0}" };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // =========================================================================
    // Placement + BoxColliders
    // =========================================================================

    private static Transform CreateZone(Transform parent, string zoneName)
    {
        var zoneObject = new GameObject(zoneName);
        zoneObject.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(zoneObject, UndoLabel);
        return zoneObject.transform;
    }

    private static Vector3 Snap(float x, float z) => new Vector3(x, H(x, z), z);

    private static GameObject PlaceStructure(
        GameObject prefab, Vector3 pos, Quaternion rot, Transform parent, string name = null)
    {
        GameObject instance = Instantiate(prefab, parent);
        instance.transform.SetPositionAndRotation(pos, rot);
        if (!string.IsNullOrEmpty(name))
        {
            instance.name = name;
        }

        EnsureBoxCollider(instance);
        Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
        return instance;
    }

    private static GameObject PlaceNature(GameObject prefab, float x, float z, Transform parent)
    {
        GameObject instance = Instantiate(prefab, parent);
        instance.transform.SetPositionAndRotation(
            Snap(x, z),
            Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        instance.transform.localScale = Vector3.one * Random.Range(0.9f, 1.1f);

        EnsureBoxCollider(instance);
        Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
        return instance;
    }

    private static GameObject PlaceProp(
        GameObject prefab, Vector3 pos, Quaternion rot, Transform parent, string name = null)
    {
        GameObject instance = Instantiate(prefab, parent);
        instance.transform.SetPositionAndRotation(pos, rot);
        if (!string.IsNullOrEmpty(name))
        {
            instance.name = name;
        }

        EnsureBoxCollider(instance);
        Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
        return instance;
    }

    private static GameObject PlaceCharacter(
        GameObject prefab, Vector3 pos, Quaternion rot, Transform parent, string name = null)
    {
        GameObject instance = Instantiate(prefab, parent);
        instance.transform.SetPositionAndRotation(pos, rot);
        if (!string.IsNullOrEmpty(name))
        {
            instance.name = name;
        }

        EnsureBoxCollider(instance);
        Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
        return instance;
    }

    private static GameObject Instantiate(GameObject source, Transform parent)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
        return instance != null ? instance : (GameObject)Object.Instantiate(source, parent);
    }

    private static void EnsureBoxCollider(GameObject root)
    {
        if (root.GetComponentInChildren<Collider>() != null)
        {
            return;
        }

        Bounds bounds = CalculateBounds(root);
        if (bounds.size.sqrMagnitude < 0.0001f)
        {
            root.AddComponent<BoxCollider>();
            return;
        }

        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = root.transform.InverseTransformPoint(bounds.center);
        Vector3 s = root.transform.lossyScale;
        box.size = new Vector3(
            bounds.size.x / Mathf.Max(s.x, 0.001f),
            bounds.size.y / Mathf.Max(s.y, 0.001f),
            bounds.size.z / Mathf.Max(s.z, 0.001f));
    }

    private static Bounds CalculateBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return new Bounds(root.transform.position, Vector3.one);
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return bounds;
    }

    private static void FrameSceneView()
    {
        SceneView sv = SceneView.lastActiveSceneView;
        if (sv == null)
        {
            return;
        }

        sv.in2DMode = false;
        sv.rotation = Quaternion.Euler(42f, -35f, 0f);
        sv.Frame(new Bounds(Vector3.zero, new Vector3(MapWidth, 8f, MapDepth)), false);
        sv.Repaint();
    }

    // =========================================================================
    // Clear
    // =========================================================================

    private void ClearAllWithDialog()
    {
        if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Clear All"))
        {
            return;
        }

        if (!EditorUtility.DisplayDialog("Clear All", $"Xóa \"{RootName}\" và toàn bộ nội dung?", "Clear", "Cancel"))
        {
            return;
        }

        ClearAllSilent();
        Debug.Log("[Level1FinalChoreographer] Cleared.");
    }

    private static void ClearAllSilent()
    {
        GameObject existing = GameObject.Find(RootName);
        if (existing != null)
        {
            Undo.DestroyObjectImmediate(existing);
        }
    }

    private static void ClearLegacyMapsSilent()
    {
        string[] legacy =
        {
            "--- FINAL 100M TUTORIAL MAP ---",
            "--- FINISHED LEVEL 1 DESIGN ---",
            "--- LEVEL 1 ENVIRONMENT ---",
            "Terrain_Level1_150x60",
            "Terrain_Final_100x40",
            "TerrainSizer_NewAssets",
            "Ground_80x30",
            "Ground_Outpost_DatWar",
        };

        foreach (string name in legacy)
        {
            GameObject go = GameObject.Find(name);
            if (go != null)
            {
                Undo.DestroyObjectImmediate(go);
            }
        }
    }
}

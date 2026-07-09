using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
internal static class Level1TerrainSizerQueuedRun
{
    private static string QueueFlagPath =>
        Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "TerrainSizerRunQueued"));

    static Level1TerrainSizerQueuedRun()
    {
        EditorApplication.delayCall += TryRunQueuedGenerate;
    }

    private static void TryRunQueuedGenerate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        if (!File.Exists(QueueFlagPath))
        {
            return;
        }

        File.Delete(QueueFlagPath);
        Debug.Log("[Level1TerrainSizer] Queued generate starting...");
        Level1TerrainSizer.BatchGenerateAndSave();
    }

    public static void QueueGenerate()
    {
        File.WriteAllText(QueueFlagPath, "1");
        EditorApplication.delayCall += TryRunQueuedGenerate;
    }
}

/// <summary>
/// Procedural 150m × 60m terrain for Level 1 Tutorial — smooth height field, no cliff bugs.
/// Unity 6 URP · Menu: Kim Đồng / Level 1 Terrain Sizer
/// </summary>
public class Level1TerrainSizer : EditorWindow
{
    private const string UndoLabel = "Generate Polished 150m Terrain";
    private const string DefaultTerrainName = "Terrain_Level1_150x60";
    private const string PropsRootName = "TerrainSizer_NewAssets";
    private const string GroundMaterialPath = "Assets/Materials/Ground_Dat.mat";
    private const string TerrainMeshAssetPath = "Assets/Meshes/Level1_Terrain_150x60.asset";
    private const string PhysicsTilesRootName = "PhysicsTiles";

    public const float MapWidth = 150f;
    public const float MapDepth = 60f;
    public const float MapMinZ = -30f;
    public const float MapMaxZ = 30f;
    public const float MaxWalkableSlopeDegrees = 25f;

    private const int VerticesX = 301;
    private const int VerticesZ = 121;
    private const float MaxVertexHeight = 20f;
    private const float MaxTriangleEdgeMeters = 4f;

    // Physics tiles — keep each collider mesh under PhysX large-triangle limits
    private const int ColliderTilesX = 5;
    private const int ColliderTilesZ = 2;

    // River Zone D
    private const float RiverZoneMinX = 95f;
    private const float RiverZoneMaxX = 115f;
    private const float RiverCenterX = 105f;
    private const float RiverDepth = -1.5f;
    private const float RiverTransitionWidth = 12f;

    // Outpost plateau sector
    private const float OutpostMinX = 50f;
    private const float OutpostMaxX = 85f;
    private const float OutpostMinZ = 10f;
    private const float OutpostPeakHeight = 2.0f;

    [SerializeField] private MeshFilter targetTerrainMesh;
    [SerializeField] private bool placeNewEnvironmentAssets = true;

    [SerializeField] private GameObject bambooGrovePrefab;
    [SerializeField] private GameObject rockCaveEntraPrefab;
    [SerializeField] private GameObject strawHutPrefab;
    [SerializeField] private GameObject thatchedHenHousePrefab;

    private Vector2 scrollPosition;

    [MenuItem("Kim Đồng/Level 1 Terrain Sizer")]
    public static void ShowWindow()
    {
        var window = GetWindow<Level1TerrainSizer>("Level 1 Terrain Sizer");
        window.minSize = new Vector2(420f, 520f);
    }

    [MenuItem("Kim Đồng/Terrain Sizer — Auto-Load New GLBs")]
    public static void AutoLoadNewGlbs()
    {
        var window = GetWindow<Level1TerrainSizer>("Level 1 Terrain Sizer");
        window.LoadNewEnvironmentModels();
    }

    [MenuItem("Kim Đồng/★ Generate 150m Terrain (Now)")]
    public static void GenerateFromMenu()
    {
        var window = GetWindow<Level1TerrainSizer>("Level 1 Terrain Sizer");
        window.placeNewEnvironmentAssets = true;
        window.LoadNewEnvironmentModels();
        window.GeneratePolishedTerrain();
    }

    /// <summary>Unity batchmode: -executeMethod Level1TerrainSizer.BatchGenerateAndSave</summary>
    public static void BatchGenerateAndSave()
    {
        Debug.Log("[Level1TerrainSizer] Batch generate start...");

        KimDongUrpSetup.FixPurpleGround();
        KimDongGroundMaterials.ApplySoilTextures();

        string scenePath = "Assets/Scenes/Level1_Tutorial.unity";
        if (File.Exists(Path.Combine(Application.dataPath, "Scenes/Level1_Tutorial.unity")))
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        }

        Level1TerrainSizer sizer = ScriptableObject.CreateInstance<Level1TerrainSizer>();
        sizer.placeNewEnvironmentAssets = true;
        sizer.LoadNewEnvironmentModels();
        sizer.GeneratePolishedTerrain();

        AssetDatabase.SaveAssets();
        Debug.Log("[Level1TerrainSizer] Batch generate done.");
    }

    private void OnGUI()
    {
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

        EditorGUILayout.LabelField("Level 1 — Terrain Sizer (150m × 60m)", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Smooth procedural mesh centered at world (0,0,0).\n" +
            "• Perlin micro-variation\n" +
            "• River valley X=95–115 (depth −1.5m, 12m transition)\n" +
            "• Outpost plateau X=50–85, Z>10 (peak +2.0m, cosine slopes)",
            MessageType.Info);

        targetTerrainMesh = (MeshFilter)EditorGUILayout.ObjectField(
            "Target Terrain (optional)",
            targetTerrainMesh,
            typeof(MeshFilter),
            true);

        EditorGUILayout.Space(8f);

        if (GUILayout.Button("Auto-Load New GLB Assets"))
        {
            LoadNewEnvironmentModels();
        }

        placeNewEnvironmentAssets = EditorGUILayout.ToggleLeft(
            "Place new environment assets on generate",
            placeNewEnvironmentAssets);

        using (new EditorGUI.DisabledScope(!placeNewEnvironmentAssets))
        {
            DrawField(ref bambooGrovePrefab, "Bamboo_Grove (stealth cover)");
            DrawField(ref rockCaveEntraPrefab, "Rock_Cave_Entra (cave mouth)");
            DrawField(ref strawHutPrefab, "Straw_Hut_ (village)");
            DrawField(ref thatchedHenHousePrefab, "Thatched_Hen_House (farm prop)");
        }

        EditorGUILayout.Space(16f);

        if (GUILayout.Button("Generate Polished 150m Terrain", GUILayout.Height(44f)))
        {
            GeneratePolishedTerrain();
        }

        EditorGUILayout.Space(4f);

        if (GUILayout.Button("Validate Max Slope (sample grid)", GUILayout.Height(26f)))
        {
            float maxSlope = SampleMaxTerrainSlope();
            EditorUtility.DisplayDialog(
                "Terrain Slope Check",
                $"Max sampled slope: {maxSlope:F1}°\nTarget: ≤ {MaxWalkableSlopeDegrees}°",
                "OK");
        }

        EditorGUILayout.EndScrollView();
    }

    private static void DrawField(ref GameObject field, string label)
    {
        field = (GameObject)EditorGUILayout.ObjectField(label, field, typeof(GameObject), false);
    }

    private void LoadNewEnvironmentModels()
    {
        bambooGrovePrefab = LoadModelAsset("Assets/Models/Bamboo_Grove.glb");
        rockCaveEntraPrefab = LoadModelAsset("Assets/Models/Rock_Cave_Entra.glb");
        strawHutPrefab = LoadModelAsset("Assets/Models/Straw_Hut_.glb");
        thatchedHenHousePrefab = LoadModelAsset("Assets/Models/Thatched_Hen_House.glb");
        Repaint();
    }

    private static GameObject LoadModelAsset(string assetPath)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
    }

    private void GeneratePolishedTerrain()
    {
        if (Application.isBatchMode)
        {
            if (!KimDongEditorSceneGuard.IsEditMode())
            {
                return;
            }
        }
        else if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Generate Polished 150m Terrain"))
        {
            return;
        }

        GameObject terrainObject = ResolveTerrainObject();
        if (terrainObject == null)
        {
            return;
        }

        Mesh mesh = BuildTerrainMeshAsset();
        mesh = SaveTerrainMeshAsset(mesh);
        ApplyMeshToTerrain(terrainObject, mesh);

        CenterTerrainAtOrigin(terrainObject);

        if (placeNewEnvironmentAssets)
        {
            PlaceNewEnvironmentAssets();
        }

        float maxSlope = SampleMaxTerrainSlope();
        Debug.Log($"[Level1TerrainSizer] Terrain generated. Max sampled slope: {maxSlope:F1}°.");

        if (maxSlope > MaxWalkableSlopeDegrees)
        {
            Debug.LogWarning(
                $"[Level1TerrainSizer] Slope {maxSlope:F1}° exceeds {MaxWalkableSlopeDegrees}° — " +
                "review outpost/river blend radii.");
        }

        Selection.activeGameObject = terrainObject;
        EditorGUIUtility.PingObject(terrainObject);
        FrameSceneView();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();

        Debug.Log("[Level1TerrainSizer] Polished 150m terrain complete.");
    }

    private GameObject ResolveTerrainObject()
    {
        if (targetTerrainMesh != null)
        {
            Undo.RegisterCompleteObjectUndo(targetTerrainMesh.gameObject, UndoLabel);
            return targetTerrainMesh.gameObject;
        }

        GameObject existing = GameObject.Find(DefaultTerrainName);
        if (existing != null)
        {
            Undo.RegisterCompleteObjectUndo(existing, UndoLabel);
            return existing;
        }

        var terrainObject = new GameObject(DefaultTerrainName);
        Undo.RegisterCreatedObjectUndo(terrainObject, UndoLabel);
        terrainObject.AddComponent<MeshFilter>();
        terrainObject.AddComponent<MeshRenderer>();
        return terrainObject;
    }

    private static void ApplyMeshToTerrain(GameObject terrainObject, Mesh mesh)
    {
        var meshFilter = terrainObject.GetComponent<MeshFilter>();
        if (meshFilter == null)
        {
            meshFilter = terrainObject.AddComponent<MeshFilter>();
        }

        Undo.RegisterCompleteObjectUndo(meshFilter, UndoLabel);
        Undo.RegisterCompleteObjectUndo(mesh, UndoLabel);
        meshFilter.sharedMesh = mesh;

        var meshRenderer = terrainObject.GetComponent<MeshRenderer>();
        if (meshRenderer == null)
        {
            meshRenderer = terrainObject.AddComponent<MeshRenderer>();
        }

        Undo.RegisterCompleteObjectUndo(meshRenderer, UndoLabel);
        Material groundMat = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
        if (groundMat != null)
        {
            meshRenderer.sharedMaterial = groundMat;
        }
        else
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit != null)
            {
                meshRenderer.sharedMaterial = new Material(urpLit)
                {
                    color = new Color(0.42f, 0.32f, 0.22f),
                };
            }
        }

        ApplyTiledPhysicsColliders(terrainObject);
    }

    /// <summary>Mesh vertices are centered on world origin; terrain root stays at (0,0,0).</summary>
    private static void CenterTerrainAtOrigin(GameObject terrainObject)
    {
        Undo.RegisterCompleteObjectUndo(terrainObject.transform, UndoLabel);
        terrainObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        terrainObject.transform.localScale = Vector3.one;
    }

    private static void EnsureMeshesFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Meshes"))
        {
            AssetDatabase.CreateFolder("Assets", "Meshes");
        }
    }

    private static Mesh SaveTerrainMeshAsset(Mesh runtimeMesh)
    {
        EnsureMeshesFolder();
        SanitizeMeshVertices(runtimeMesh);

        if (AssetDatabase.LoadAssetAtPath<Mesh>(TerrainMeshAssetPath) != null)
        {
            AssetDatabase.DeleteAsset(TerrainMeshAssetPath);
        }

        AssetDatabase.CreateAsset(runtimeMesh, TerrainMeshAssetPath);
        AssetDatabase.SaveAssets();
        return AssetDatabase.LoadAssetAtPath<Mesh>(TerrainMeshAssetPath);
    }

    private static Mesh BuildTerrainMeshAsset()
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
                float localX = Mathf.Lerp(-MapWidth * 0.5f, MapWidth * 0.5f, tX);
                float mapX = localX + MapWidth * 0.5f;
                float height = SanitizeHeight(mapX, mapZ);

                int index = z * vertCountX + x;
                vertices[index] = new Vector3(localX, height, mapZ);
                uvs[index] = new Vector2(tX * 15f, (tZ - 0.5f) * 6f + 3f);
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
            name = "Level1_Terrain_150x60",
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

        SanitizeMeshVertices(mesh);
        return mesh;
    }

    private static float SanitizeHeight(float mapX, float mapZ)
    {
        mapX = Mathf.Clamp(mapX, 0f, MapWidth);
        mapZ = Mathf.Clamp(mapZ, MapMinZ, MapMaxZ);
        float height = CalculateSmoothHeight(mapX, mapZ);
        if (float.IsNaN(height) || float.IsInfinity(height))
        {
            height = 0f;
        }

        return Mathf.Clamp(height, -3f, 5f);
    }

    private static void SanitizeMeshVertices(Mesh mesh)
    {
        Vector3[] vertices = mesh.vertices;

        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 v = vertices[i];
            float mapX = Mathf.Clamp(v.x + MapWidth * 0.5f, 0f, MapWidth);
            float mapZ = Mathf.Clamp(v.z, MapMinZ, MapMaxZ);
            float localX = mapX - MapWidth * 0.5f;
            float height = SanitizeHeight(mapX, mapZ);
            vertices[i] = new Vector3(localX, height, mapZ);
        }

        mesh.vertices = vertices;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
    }

    private static void ApplyTiledPhysicsColliders(GameObject terrainObject)
    {
        MeshCollider legacyCollider = terrainObject.GetComponent<MeshCollider>();
        if (legacyCollider != null)
        {
            Undo.DestroyObjectImmediate(legacyCollider);
        }

        Transform existingTiles = terrainObject.transform.Find(PhysicsTilesRootName);
        if (existingTiles != null)
        {
            Undo.DestroyObjectImmediate(existingTiles.gameObject);
        }

        var physicsRoot = new GameObject(PhysicsTilesRootName);
        Undo.RegisterCreatedObjectUndo(physicsRoot, UndoLabel);
        physicsRoot.transform.SetParent(terrainObject.transform, false);

        float tileWidth = MapWidth / ColliderTilesX;
        float tileDepth = MapDepth / ColliderTilesZ;

        for (int tileZ = 0; tileZ < ColliderTilesZ; tileZ++)
        {
            for (int tileX = 0; tileX < ColliderTilesX; tileX++)
            {
                float localX0 = -MapWidth * 0.5f + tileX * tileWidth;
                float localZ0 = MapMinZ + tileZ * tileDepth;
                Mesh tileMesh = BuildTerrainColliderTileMesh(localX0, localZ0, tileWidth, tileDepth);

                var tileObject = new GameObject($"ColliderTile_{tileX}_{tileZ}");
                Undo.RegisterCreatedObjectUndo(tileObject, UndoLabel);
                tileObject.transform.SetParent(physicsRoot.transform, false);

                MeshCollider collider = tileObject.AddComponent<MeshCollider>();
                collider.sharedMesh = tileMesh;
                collider.convex = false;
                collider.cookingOptions =
                    MeshColliderCookingOptions.CookForFasterSimulation
                    | MeshColliderCookingOptions.EnableMeshCleaning
                    | MeshColliderCookingOptions.WeldColocatedVertices;
            }
        }
    }

    private static Mesh BuildTerrainColliderTileMesh(float localX0, float localZ0, float width, float depth)
    {
        int vertsX = Mathf.Max(12, Mathf.CeilToInt(width / MaxTriangleEdgeMeters) + 1);
        int vertsZ = Mathf.Max(12, Mathf.CeilToInt(depth / MaxTriangleEdgeMeters) + 1);
        int vertexCount = vertsX * vertsZ;

        var vertices = new Vector3[vertexCount];
        var triangles = new int[(vertsX - 1) * (vertsZ - 1) * 6];

        for (int z = 0; z < vertsZ; z++)
        {
            float tZ = z / (float)(vertsZ - 1);
            float localZ = localZ0 + tZ * depth;

            for (int x = 0; x < vertsX; x++)
            {
                float tX = x / (float)(vertsX - 1);
                float localX = localX0 + tX * width;
                float mapX = localX + MapWidth * 0.5f;
                float height = SanitizeHeight(mapX, localZ);

                vertices[z * vertsX + x] = new Vector3(localX, height, localZ);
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

        var mesh = new Mesh
        {
            name = $"Level1_TerrainCollider_{localX0:0}_{localZ0:0}",
            indexFormat = vertexCount > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16,
        };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        SanitizeMeshVertices(mesh);
        return mesh;
    }

    /// <summary>
    /// Anti-steep-wall height field — Perlin base + river valley + outpost cosine plateau.
    /// Coordinates: X ∈ [0, 150], Z ∈ [-30, 30].
    /// </summary>
    public static float CalculateSmoothHeight(float x, float z)
    {
        float height = Mathf.PerlinNoise(x * 0.02f, z * 0.02f) * 0.6f;
        height += SampleRiverValley(x, z);
        height += SampleOutpostPlateau(x, z);
        return height;
    }

    private static float SampleRiverValley(float x, float z)
    {
        float halfTransition = RiverTransitionWidth * 0.5f;
        float sigma = halfTransition / 1.2f;

        float gaussian = Mathf.Exp(-Mathf.Pow((x - RiverCenterX) / sigma, 2f));

        float zoneEntry = Mathf.SmoothStep(RiverZoneMinX - halfTransition, RiverZoneMinX, x);
        float zoneExit = 1f - Mathf.SmoothStep(RiverZoneMaxX, RiverZoneMaxX + halfTransition, x);
        float zoneMask = zoneEntry * zoneExit;

        float zMask = 1f - Mathf.SmoothStep(24f, MapMaxZ, Mathf.Abs(z));
        return RiverDepth * gaussian * zoneMask * zMask;
    }

    private static float SampleOutpostPlateau(float x, float z)
    {
        if (z <= OutpostMinZ || x < OutpostMinX || x > OutpostMaxX)
        {
            return 0f;
        }

        float zNormalized = Mathf.Clamp01((z - OutpostMinZ) / 12f);
        float zFactor = 0.5f * (1f - Mathf.Cos(zNormalized * Mathf.PI));

        float xNormalized = Mathf.Clamp01((x - OutpostMinX) / (OutpostMaxX - OutpostMinX));
        float xFactor = 0.5f * (1f - Mathf.Cos(xNormalized * Mathf.PI));

        return OutpostPeakHeight * xFactor * zFactor;
    }

    public static float SampleMaxTerrainSlope()
    {
        float maxSlope = 0f;
        const float step = 0.75f;

        for (float x = 0f; x <= MapWidth; x += step)
        {
            for (float z = MapMinZ; z <= MapMaxZ; z += step)
            {
                float h = CalculateSmoothHeight(x, z);
                float slopeX = Mathf.Atan2(Mathf.Abs(CalculateSmoothHeight(x + step, z) - h), step) * Mathf.Rad2Deg;
                float slopeZ = Mathf.Atan2(Mathf.Abs(CalculateSmoothHeight(x, z + step) - h), step) * Mathf.Rad2Deg;
                maxSlope = Mathf.Max(maxSlope, slopeX, slopeZ);
            }
        }

        return maxSlope;
    }

    private void PlaceNewEnvironmentAssets()
    {
        GameObject existingRoot = GameObject.Find(PropsRootName);
        if (existingRoot != null)
        {
            Undo.DestroyObjectImmediate(existingRoot);
        }

        var rootObject = new GameObject(PropsRootName);
        Undo.RegisterCreatedObjectUndo(rootObject, UndoLabel);

        if (strawHutPrefab != null)
        {
            PlaceOnTerrain(strawHutPrefab, 12f, -6f, rootObject.transform, Quaternion.Euler(0f, 35f, 0f));
        }

        if (thatchedHenHousePrefab != null)
        {
            PlaceOnTerrain(thatchedHenHousePrefab, 22f, 8f, rootObject.transform, Quaternion.Euler(0f, -20f, 0f));
        }

        if (bambooGrovePrefab != null)
        {
            Vector2[] coverClusters =
            {
                new Vector2(38f, 2f), new Vector2(44f, -4f), new Vector2(52f, 5f),
                new Vector2(68f, 14f), new Vector2(74f, 18f),
            };

            foreach (Vector2 xz in coverClusters)
            {
                PlaceOrganicOnTerrain(bambooGrovePrefab, xz.x, xz.y, rootObject.transform);
            }
        }

        if (rockCaveEntraPrefab != null)
        {
            PlaceOnTerrain(rockCaveEntraPrefab, 78f, 22f, rootObject.transform, Quaternion.Euler(0f, 200f, 0f));
        }
    }

    private static void PlaceOnTerrain(
        GameObject prefab,
        float mapX,
        float mapZ,
        Transform parent,
        Quaternion rotation,
        float? scaleOverride = null)
    {
        if (prefab == null)
        {
            return;
        }

        float height = CalculateSmoothHeight(mapX, mapZ);
        Vector3 worldPos = MapLocalToWorld(mapX, height, mapZ);

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        if (instance == null)
        {
            instance = (GameObject)Object.Instantiate(prefab);
        }

        Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
        instance.transform.SetPositionAndRotation(worldPos, rotation);

        if (scaleOverride.HasValue)
        {
            instance.transform.localScale = Vector3.one * scaleOverride.Value;
        }

        instance.transform.SetParent(parent, true);
    }

    private static void PlaceOrganicOnTerrain(GameObject prefab, float mapX, float mapZ, Transform parent)
    {
        Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        float scale = Random.Range(0.85f, 1.15f);
        PlaceOnTerrain(prefab, mapX, mapZ, parent, rotation, scale);
    }

    private static Vector3 MapLocalToWorld(float mapX, float height, float mapZ)
    {
        return new Vector3(mapX - MapWidth * 0.5f, height, mapZ);
    }

    private static void FrameSceneView()
    {
        SceneView sceneView = SceneView.lastActiveSceneView;
        if (sceneView == null)
        {
            return;
        }

        sceneView.in2DMode = false;
        sceneView.rotation = Quaternion.Euler(42f, -30f, 0f);
        sceneView.Frame(new Bounds(Vector3.zero, new Vector3(MapWidth, 10f, MapDepth)), false);
        sceneView.Repaint();
    }
}

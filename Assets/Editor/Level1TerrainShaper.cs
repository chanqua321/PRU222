using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Procedural 150m × 60m stealth terrain — 5-zone smooth elevation profile.
/// Unity 6 URP · Menu: Kim Đồng / Level 1 Terrain Shaper
/// </summary>
public class Level1TerrainShaper : EditorWindow
{
    private const string UndoLabel = "Shape Organic 150m Terrain";
    private const string TerrainObjectName = "Terrain_Shaper_150x60";
    private const string PhysicsTilesRootName = "PhysicsTiles";
    private const string MaterialPath = "Assets/Materials/TerrainShaper_Ground.mat";
    private const string MeshAssetPath = "Assets/Meshes/TerrainShaper_150x60.asset";
    private const string GroundTexturePath = "Assets/Textures/Ground/Dat.jpg";

    public const float MapWidth = 150f;
    public const float MapDepth = 60f;
    public const float MapMinZ = -30f;
    public const float MapMaxZ = 30f;

    private const int VerticesX = 301;
    private const int VerticesZ = 121;
    private const float MaxTriangleEdgeMeters = 4f;
    private const int ColliderTilesX = 5;
    private const int ColliderTilesZ = 2;

    // Zone X boundaries
    private const float ZoneAB_End = 50f;
    private const float ZoneC_Start = 51f;
    private const float ZoneC_End = 90f;
    private const float ZoneD_Start = 91f;
    private const float ZoneD_End = 115f;
    private const float ZoneE_Start = 116f;
    private const float ZoneE_End = 150f;

    private const float PlateauHeight = 1.5f;
    private const float RiverCenterX = 105f;
    private const float RiverBedDepth = -1.8f;
    private const float RiverHalfWidth = 8f; // 16m total transition width

    [SerializeField] private MeshFilter targetTerrainMesh;

    [MenuItem("Kim Đồng/Level 1 Terrain Shaper")]
    public static void ShowWindow()
    {
        var window = GetWindow<Level1TerrainShaper>("Level 1 Terrain Shaper");
        window.minSize = new Vector2(400f, 220f);
    }

    public static void BatchShapeTerrain()
    {
        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        KimDongEditorSceneGuard.EnsureLevel1TutorialSceneOpen();

        var shaper = CreateInstance<Level1TerrainShaper>();
        shaper.ShapeOrganicTerrain();
        AssetDatabase.SaveAssets();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Level 1 — Terrain Shaper (150m × 60m)", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "5-zone stealth elevation:\n" +
            "A/B flat → C bamboo plateau (+1.5m) → D river (−1.8m @ X=105) → E cave approach",
            MessageType.Info);

        targetTerrainMesh = (MeshFilter)EditorGUILayout.ObjectField(
            "Target Terrain (optional)",
            targetTerrainMesh,
            typeof(MeshFilter),
            true);

        EditorGUILayout.Space(12f);

        if (GUILayout.Button("Shape Organic 150m Terrain", GUILayout.Height(44f)))
        {
            ShapeOrganicTerrain();
        }

        if (GUILayout.Button("Validate Max Slope", GUILayout.Height(24f)))
        {
            float maxSlope = SampleMaxSlope();
            EditorUtility.DisplayDialog(
                "Slope Check",
                $"Max sampled slope: {maxSlope:F1}°\n(Target banks < 25°)",
                "OK");
        }
    }

    private void ShapeOrganicTerrain()
    {
        if (!Application.isBatchMode
            && !KimDongEditorSceneGuard.EnsureEditModeWithDialog("Shape Organic 150m Terrain"))
        {
            return;
        }

        KimDongUrpSetup.FixPurpleGround();
        Material groundMaterial = EnsureUrpGroundMaterial();

        GameObject terrainObject = ResolveTerrainObject();
        Mesh mesh = SaveMeshAsset(BuildTerrainMesh());
        ApplyMeshToTerrain(terrainObject, mesh, groundMaterial);
        CenterTerrainRoot(terrainObject);
        ApplyTiledPhysicsColliders(terrainObject);

        float maxSlope = SampleMaxSlope();
        Debug.Log($"[Level1TerrainShaper] Terrain shaped. Max slope: {maxSlope:F1}°.");

        Selection.activeGameObject = terrainObject;
        EditorGUIUtility.PingObject(terrainObject);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
    }

    // =========================================================================
    // Height field — 5-zone smooth progression
    // =========================================================================

    /// <summary>
    /// Map coordinates: X ∈ [0, 150], Z ∈ [-30, 30].
    /// </summary>
    public static float CalculateHeight(float x, float z)
    {
        x = Mathf.Clamp(x, 0f, MapWidth);
        z = Mathf.Clamp(z, MapMinZ, MapMaxZ);

        float height = SampleZoneAB(x);
        height = BlendZone(height, SampleZoneC(x), x, ZoneAB_End, ZoneC_Start);
        height = ApplyRiverValley(x, z, height);
        height = ApplyZoneE(x, height);
        height += SampleZoneCPerlin(x, z);

        return Mathf.Clamp(height, -3f, 5f);
    }

    private static float SampleZoneAB(float x)
    {
        if (x > ZoneAB_End)
        {
            return 0f;
        }

        return 0f;
    }

    private static float SampleZoneC(float x)
    {
        if (x < ZoneC_Start)
        {
            return 0f;
        }

        if (x > ZoneC_End)
        {
            return PlateauHeight;
        }

        float t = (x - ZoneC_Start) / (ZoneC_End - ZoneC_Start);
        float cosine = 0.5f * (1f - Mathf.Cos(t * Mathf.PI));
        return cosine * PlateauHeight;
    }

    private static float SampleZoneCPerlin(float x, float z)
    {
        if (x < ZoneC_Start || x > ZoneC_End)
        {
            return 0f;
        }

        float edgeFade = Mathf.SmoothStep(ZoneC_Start, ZoneC_Start + 4f, x)
                         * (1f - Mathf.SmoothStep(ZoneC_End - 4f, ZoneC_End, x));
        return Mathf.PerlinNoise(x * 0.02f, z * 0.02f) * 0.3f * edgeFade;
    }

    private static float ApplyRiverValley(float x, float z, float baseHeight)
    {
        if (x < ZoneD_Start || x > ZoneD_End)
        {
            return baseHeight;
        }

        float zMask = 1f - Mathf.SmoothStep(22f, MapMaxZ, Mathf.Abs(z));
        float distFromCenter = Mathf.Abs(x - RiverCenterX);
        float riverFactor = 1f - Mathf.SmoothStep(0f, RiverHalfWidth, distFromCenter);

        float bankHeight = Mathf.Lerp(PlateauHeight, 0f, Mathf.InverseLerp(ZoneD_Start, ZoneD_End, x));
        float riverHeight = Mathf.Lerp(bankHeight, RiverBedDepth, riverFactor);

        float zoneEntry = Mathf.SmoothStep(ZoneD_Start - 2f, ZoneD_Start + 2f, x);
        float zoneExit = 1f - Mathf.SmoothStep(ZoneD_End - 2f, ZoneD_End + 2f, x);
        float blended = Mathf.Lerp(baseHeight, riverHeight, zoneEntry * zoneExit * zMask);

        return Mathf.Lerp(baseHeight, blended, zoneEntry * zoneExit);
    }

    private static float ApplyZoneE(float x, float currentHeight)
    {
        if (x < ZoneE_Start)
        {
            return currentHeight;
        }

        float exitHeight = Mathf.Lerp(currentHeight, 0f, 0.65f);
        float t = Mathf.SmoothStep(0f, 1f, (x - ZoneE_Start) / (ZoneE_End - ZoneE_Start));
        return Mathf.Lerp(exitHeight, 0f, t);
    }

    private static float BlendZone(float from, float to, float x, float blendStart, float blendEnd)
    {
        if (x <= blendStart)
        {
            return from;
        }

        if (x >= blendEnd)
        {
            return to;
        }

        float t = Mathf.SmoothStep(blendStart, blendEnd, x);
        return Mathf.Lerp(from, to, t);
    }

    public static float SampleMaxSlope()
    {
        float maxSlope = 0f;
        const float step = 0.75f;

        for (float x = 0f; x <= MapWidth; x += step)
        {
            for (float z = MapMinZ; z <= MapMaxZ; z += step)
            {
                float h = CalculateHeight(x, z);
                float slopeX = Mathf.Atan2(Mathf.Abs(CalculateHeight(x + step, z) - h), step) * Mathf.Rad2Deg;
                float slopeZ = Mathf.Atan2(Mathf.Abs(CalculateHeight(x, z + step) - h), step) * Mathf.Rad2Deg;
                maxSlope = Mathf.Max(maxSlope, slopeX, slopeZ);
            }
        }

        return maxSlope;
    }

    // =========================================================================
    // URP material (anti-pink)
    // =========================================================================

    private static Material EnsureUrpGroundMaterial()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
        {
            AssetDatabase.CreateFolder("Assets", "Materials");
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[Level1TerrainShaper] URP Lit shader not found.");
            return null;
        }

        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(urpLit) { name = "TerrainShaper_Ground" };
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        material.shader = urpLit;
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Smoothness", 0.12f);
        material.SetFloat("_Metallic", 0f);

        Texture2D groundTex = AssetDatabase.LoadAssetAtPath<Texture2D>(GroundTexturePath);
        if (groundTex != null)
        {
            material.SetTexture("_BaseMap", groundTex);
            material.SetTextureScale("_BaseMap", new Vector2(30f, 12f));
        }
        else
        {
            material.SetColor("_BaseColor", new Color(0.38f, 0.30f, 0.20f));
            Debug.LogWarning("[Level1TerrainShaper] Dat.jpg not found — using fallback dirt color.");
        }

        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
        return material;
    }

    // =========================================================================
    // Mesh build
    // =========================================================================

    private GameObject ResolveTerrainObject()
    {
        if (targetTerrainMesh != null)
        {
            Undo.RegisterCompleteObjectUndo(targetTerrainMesh.gameObject, UndoLabel);
            return targetTerrainMesh.gameObject;
        }

        GameObject existing = GameObject.Find(TerrainObjectName);
        if (existing != null)
        {
            Undo.RegisterCompleteObjectUndo(existing, UndoLabel);
            return existing;
        }

        var terrainObject = new GameObject(TerrainObjectName);
        Undo.RegisterCreatedObjectUndo(terrainObject, UndoLabel);
        return terrainObject;
    }

    private static void CenterTerrainRoot(GameObject terrainObject)
    {
        Undo.RegisterCompleteObjectUndo(terrainObject.transform, UndoLabel);
        terrainObject.transform.SetPositionAndRotation(new Vector3(-MapWidth * 0.5f, 0f, 0f), Quaternion.identity);
        terrainObject.transform.localScale = Vector3.one;
    }

    private static Mesh BuildTerrainMesh()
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

                vertices[index] = new Vector3(mapX, CalculateHeight(mapX, mapZ), mapZ);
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
            name = "TerrainShaper_150x60",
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
        SanitizeMesh(mesh);
        return mesh;
    }

    private static void SanitizeMesh(Mesh mesh)
    {
        Vector3[] verts = mesh.vertices;
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 v = verts[i];
            if (float.IsNaN(v.y) || float.IsInfinity(v.y) || Mathf.Abs(v.y) > 10f)
            {
                v.y = CalculateHeight(v.x, v.z);
            }

            verts[i] = v;
        }

        mesh.vertices = verts;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
    }

    private static Mesh SaveMeshAsset(Mesh runtimeMesh)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Meshes"))
        {
            AssetDatabase.CreateFolder("Assets", "Meshes");
        }

        if (AssetDatabase.LoadAssetAtPath<Mesh>(MeshAssetPath) != null)
        {
            AssetDatabase.DeleteAsset(MeshAssetPath);
        }

        AssetDatabase.CreateAsset(runtimeMesh, MeshAssetPath);
        AssetDatabase.SaveAssets();
        return AssetDatabase.LoadAssetAtPath<Mesh>(MeshAssetPath);
    }

    private static void ApplyMeshToTerrain(GameObject terrainObject, Mesh mesh, Material material)
    {
        MeshFilter meshFilter = terrainObject.GetComponent<MeshFilter>();
        if (meshFilter == null)
        {
            meshFilter = terrainObject.AddComponent<MeshFilter>();
        }

        Undo.RegisterCompleteObjectUndo(meshFilter, UndoLabel);
        Undo.RegisterCompleteObjectUndo(mesh, UndoLabel);
        meshFilter.sharedMesh = mesh;

        MeshRenderer renderer = terrainObject.GetComponent<MeshRenderer>();
        if (renderer == null)
        {
            renderer = terrainObject.AddComponent<MeshRenderer>();
        }

        Undo.RegisterCompleteObjectUndo(renderer, UndoLabel);
        if (material != null)
        {
            renderer.sharedMaterial = material;
        }
    }

    private static void ApplyTiledPhysicsColliders(GameObject terrainObject)
    {
        MeshCollider legacy = terrainObject.GetComponent<MeshCollider>();
        if (legacy != null)
        {
            Undo.DestroyObjectImmediate(legacy);
        }

        Transform existing = terrainObject.transform.Find(PhysicsTilesRootName);
        if (existing != null)
        {
            Undo.DestroyObjectImmediate(existing.gameObject);
        }

        var physicsRoot = new GameObject(PhysicsTilesRootName);
        Undo.RegisterCreatedObjectUndo(physicsRoot, UndoLabel);
        physicsRoot.transform.SetParent(terrainObject.transform, false);

        float tileW = MapWidth / ColliderTilesX;
        float tileD = MapDepth / ColliderTilesZ;

        for (int tz = 0; tz < ColliderTilesZ; tz++)
        {
            for (int tx = 0; tx < ColliderTilesX; tx++)
            {
                float x0 = tx * tileW;
                float z0 = MapMinZ + tz * tileD;
                Mesh tileMesh = BuildColliderTile(x0, z0, tileW, tileD);

                var tileObject = new GameObject($"ColliderTile_{tx}_{tz}");
                Undo.RegisterCreatedObjectUndo(tileObject, UndoLabel);
                tileObject.transform.SetParent(physicsRoot.transform, false);

                MeshCollider collider = tileObject.AddComponent<MeshCollider>();
                Undo.RegisterCompleteObjectUndo(collider, UndoLabel);
                collider.sharedMesh = tileMesh;
                collider.cookingOptions =
                    MeshColliderCookingOptions.CookForFasterSimulation
                    | MeshColliderCookingOptions.EnableMeshCleaning
                    | MeshColliderCookingOptions.WeldColocatedVertices;
            }
        }
    }

    private static Mesh BuildColliderTile(float mapX0, float mapZ0, float width, float depth)
    {
        int vertsX = Mathf.Max(12, Mathf.CeilToInt(width / MaxTriangleEdgeMeters) + 1);
        int vertsZ = Mathf.Max(12, Mathf.CeilToInt(depth / MaxTriangleEdgeMeters) + 1);
        int vertexCount = vertsX * vertsZ;

        var vertices = new Vector3[vertexCount];
        var triangles = new int[(vertsX - 1) * (vertsZ - 1) * 6];

        for (int z = 0; z < vertsZ; z++)
        {
            float mapZ = mapZ0 + (z / (float)(vertsZ - 1)) * depth;
            for (int x = 0; x < vertsX; x++)
            {
                float mapX = mapX0 + (x / (float)(vertsX - 1)) * width;
                vertices[z * vertsX + x] = new Vector3(mapX, CalculateHeight(mapX, mapZ), mapZ);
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

        var mesh = new Mesh { name = $"ShaperCollider_{mapX0:0}" };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}

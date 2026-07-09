using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Advanced Level 1 generator — procedural terrain (hill + riverbed) + prop layout.
/// Unity 6 URP · Menu: Kim Đồng / Level 1 Advanced Builder
/// </summary>
public class Level1AdvancedBuilder : EditorWindow
{
    private const string RootName = "--- ADVANCED ENVIRONMENT MAP ---";
    private const string TerrainName = "Terrain_Level1_Advanced";
    private const string GroundMaterialPath = "Assets/Materials/Ground_Dat.mat";

    private const float MapWidth = 80f;
    private const float MapDepth = 30f;
    private const float MapMinZ = -15f;
    private const float MapMaxZ = 15f;

    private const int VerticesX = 161;
    private const int VerticesZ = 61;
    private const string ScenePath = "Assets/Scenes/Level1_Tutorial.unity";
    private const string FlatEnvironmentRoot = "--- LEVEL 1 ENVIRONMENT ---";

    private readonly struct PrefabBundle
    {
        public readonly GameObject Home;
        public readonly GameObject Thu;
        public readonly GameObject Cay;
        public readonly GameObject Br;
        public readonly GameObject Trau;
        public readonly GameObject Sao;
        public readonly GameObject Cau;
        public readonly GameObject Da;
        public readonly GameObject ThapCanh;
        public readonly GameObject ChoiCanh;
        public readonly GameObject Dog;

        public PrefabBundle(
            GameObject home, GameObject thu, GameObject cay, GameObject br,
            GameObject trau, GameObject sao, GameObject cau, GameObject da,
            GameObject thapCanh, GameObject choiCanh, GameObject dog)
        {
            Home = home;
            Thu = thu;
            Cay = cay;
            Br = br;
            Trau = trau;
            Sao = sao;
            Cau = cau;
            Da = da;
            ThapCanh = thapCanh;
            ChoiCanh = choiCanh;
            Dog = dog;
        }

        public bool IsComplete =>
            Home != null && Thu != null && Cay != null && Br != null
            && Trau != null && Sao != null && Cau != null && Da != null
            && ThapCanh != null && ChoiCanh != null && Dog != null;

        public static PrefabBundle LoadFromProject()
        {
            return new PrefabBundle(
                LoadPrefab("Home"), LoadPrefab("Thu"), LoadPrefab("Cay"), LoadPrefab("BR"),
                LoadPrefab("Trau"), LoadPrefab("Sao"), LoadPrefab("Cau"), LoadPrefab("Da"),
                LoadPrefab("ThapCanh"), LoadPrefab("ChoiCanh"), LoadPrefab("Dog"));
        }
    }

    [SerializeField] private GameObject homePrefab;
    [SerializeField] private GameObject thuPrefab;
    [SerializeField] private GameObject cayPrefab;
    [SerializeField] private GameObject trauPrefab;
    [SerializeField] private GameObject saoPrefab;
    [SerializeField] private GameObject cauPrefab;
    [SerializeField] private GameObject daPrefab;
    [SerializeField] private GameObject brPrefab;
    [SerializeField] private GameObject choiCanhPrefab;
    [SerializeField] private GameObject thapCanhPrefab;
    [SerializeField] private GameObject dogPrefab;

    private Vector2 scrollPosition;

    [MenuItem("Kim Đồng/Level 1 Advanced Builder")]
    public static void ShowWindow()
    {
        var window = GetWindow<Level1AdvancedBuilder>("Level 1 Advanced Builder");
        window.minSize = new Vector2(420f, 620f);
    }

    [MenuItem("Kim Đồng/Advanced Builder — Auto-Load Prefabs")]
    public static void AutoLoadPrefabs()
    {
        var window = GetWindow<Level1AdvancedBuilder>("Level 1 Advanced Builder");
        window.homePrefab = LoadPrefab("Home");
        window.thuPrefab = LoadPrefab("Thu");
        window.cayPrefab = LoadPrefab("Cay");
        window.brPrefab = LoadPrefab("BR");
        window.trauPrefab = LoadPrefab("Trau");
        window.saoPrefab = LoadPrefab("Sao");
        window.cauPrefab = LoadPrefab("Cau");
        window.daPrefab = LoadPrefab("Da");
        window.thapCanhPrefab = LoadPrefab("ThapCanh");
        window.choiCanhPrefab = LoadPrefab("ChoiCanh");
        window.dogPrefab = LoadPrefab("Dog");
    }

    private static GameObject LoadPrefab(string name)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Level1/{name}.prefab");
    }

    private void OnGUI()
    {
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

        EditorGUILayout.LabelField("Level 1 — Advanced Terrain Builder", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "THỬ NGHIỆM — tạo địa hình lõm (sông) và đồi (canh gác). " +
            "Dễ trông như khối xanh khổng lồ; dùng map phẳng (Setup A-Z) cho layout chính thức.",
            MessageType.Warning);

        if (GUILayout.Button("Auto-Load Prefabs From Assets/Prefabs/Level1"))
        {
            AutoLoadPrefabs();
        }

        EditorGUILayout.Space(8f);
        DrawPrefabField(ref homePrefab, "Home (stilt house)");
        DrawPrefabField(ref thuPrefab, "Thu (letter)");
        DrawPrefabField(ref cayPrefab, "Cay (big tree)");
        DrawPrefabField(ref brPrefab, "BR (bush cluster)");
        DrawPrefabField(ref trauPrefab, "Trau (buffalo)");
        DrawPrefabField(ref saoPrefab, "Sao (flute)");
        DrawPrefabField(ref cauPrefab, "Cau (bridge + stream)");
        DrawPrefabField(ref daPrefab, "Da (cliff rocks)");
        DrawPrefabField(ref thapCanhPrefab, "Thap Canh (hill outpost)");
        DrawPrefabField(ref choiCanhPrefab, "Choi Canh (watchtower)");
        DrawPrefabField(ref dogPrefab, "Dog (patrol)");

        EditorGUILayout.Space(16f);

        using (new EditorGUI.DisabledScope(!AllPrefabsAssigned()))
        {
            if (GUILayout.Button("Generate Advanced Level 1", GUILayout.Height(40f)))
            {
                GenerateAdvancedLevel();
            }
        }

        EditorGUILayout.Space(4f);

        using (new EditorGUI.DisabledScope(GameObject.Find(RootName) == null))
        {
            if (GUILayout.Button("Clear Advanced Map", GUILayout.Height(28f)))
            {
                ClearAdvancedMap();
            }
        }

        EditorGUILayout.EndScrollView();
    }

    private static void DrawPrefabField(ref GameObject field, string label)
    {
        field = (GameObject)EditorGUILayout.ObjectField(label, field, typeof(GameObject), false);
    }

    private bool AllPrefabsAssigned()
    {
        return homePrefab != null && thuPrefab != null && cayPrefab != null && brPrefab != null
               && trauPrefab != null && saoPrefab != null && cauPrefab != null && daPrefab != null
               && thapCanhPrefab != null && choiCanhPrefab != null && dogPrefab != null;
    }

    // =========================================================================
    // Generation
    // =========================================================================

    private void GenerateAdvancedLevel()
    {
        if (!AllPrefabsAssigned())
        {
            EditorUtility.DisplayDialog("Missing Prefabs", "Assign all 11 prefabs before generating.", "OK");
            return;
        }

        GenerateAdvancedLevelCore(MakeBundleFromFields(), useUndo: true);
    }

    private PrefabBundle MakeBundleFromFields()
    {
        return new PrefabBundle(
            homePrefab, thuPrefab, cayPrefab, brPrefab,
            trauPrefab, saoPrefab, cauPrefab, daPrefab,
            thapCanhPrefab, choiCanhPrefab, dogPrefab);
    }

    [MenuItem("Kim Đồng/Open Advanced Level 1 (Preview)")]
    public static void OpenAdvancedPreview()
    {
        if (!KimDongEditorSceneGuard.EnsureEditMode("Open Advanced Level 1"))
        {
            return;
        }

        KimDongUrpSetup.FixPurpleGround();

        if (!System.IO.File.Exists(ScenePath))
        {
            Debug.LogWarning("[Level1AdvancedBuilder] Scene not found. Run Setup A-Z first.");
            return;
        }

        if (EditorSceneManager.GetActiveScene().path != ScenePath)
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject root = GameObject.Find(RootName);
        if (root == null)
        {
            BatchGenerateAndSave();
            root = GameObject.Find(RootName);
        }

        if (root != null)
        {
            Selection.activeGameObject = root;
            EditorGUIUtility.PingObject(root);
        }

        FrameAdvancedSceneView();
        Debug.Log("[Level1AdvancedBuilder] Advanced Level 1 opened in Scene View.");
    }

    public static void BatchGenerateAndSave()
    {
        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        KimDongUrpSetup.FixPurpleGround();

        if (!System.IO.File.Exists(ScenePath))
        {
            Debug.LogError("[Level1AdvancedBuilder] Scene not found at " + ScenePath);
            return;
        }

        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        PrefabBundle bundle = PrefabBundle.LoadFromProject();
        if (!bundle.IsComplete)
        {
            Debug.LogError("[Level1AdvancedBuilder] Missing prefabs. Run Kim Đồng / Setup A-Z first.");
            return;
        }

        GenerateAdvancedLevelCore(bundle, useUndo: false);
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("[Level1AdvancedBuilder] Advanced Level 1 built and scene saved.");
    }

    private static void GenerateAdvancedLevelCore(PrefabBundle bundle, bool useUndo)
    {
        ClearFlatLevelIfPresent();
        ClearAdvancedMapSilent(useUndo);

        GameObject root = new GameObject(RootName);
        if (useUndo)
        {
            Undo.RegisterCreatedObjectUndo(root, "Generate Advanced Level 1");
        }

        BuildTerrainMesh(root.transform);
        BuildZones(root.transform, bundle);

        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(root);
        FrameAdvancedSceneView();

        Debug.Log("[Level1AdvancedBuilder] Advanced Level 1 generated.");
    }

    private static void FrameAdvancedSceneView()
    {
        SceneView sceneView = SceneView.lastActiveSceneView;
        if (sceneView == null)
        {
            return;
        }

        sceneView.in2DMode = false;
        sceneView.rotation = Quaternion.Euler(42f, 45f, 0f);
        sceneView.Frame(
            new Bounds(new Vector3(40f, 2f, 0f), new Vector3(MapWidth, 12f, MapDepth)),
            false);
        sceneView.Repaint();
    }

    private static GameObject BuildTerrainMesh(Transform parent)
    {
        var terrainObject = new GameObject(TerrainName);
        terrainObject.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(terrainObject, "Generate Advanced Level 1");

        Mesh mesh = CreateProceduralTerrainMesh();
        mesh.name = "Level1_TerrainMesh";

        var meshFilter = terrainObject.AddComponent<MeshFilter>();
        meshFilter.sharedMesh = mesh;

        var meshRenderer = terrainObject.AddComponent<MeshRenderer>();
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
                meshRenderer.sharedMaterial = new Material(urpLit) { color = new Color(0.28f, 0.42f, 0.24f) };
            }
        }

        var meshCollider = terrainObject.AddComponent<MeshCollider>();
        meshCollider.sharedMesh = mesh;

        return terrainObject;
    }

    private static Mesh CreateProceduralTerrainMesh()
    {
        int vertCountX = VerticesX;
        int vertCountZ = VerticesZ;
        int vertexCount = vertCountX * vertCountZ;

        var vertices = new Vector3[vertexCount];
        var uvs = new Vector2[vertexCount];
        var normals = new Vector3[vertexCount];
        var triangles = new int[(vertCountX - 1) * (vertCountZ - 1) * 6];

        for (int z = 0; z < vertCountZ; z++)
        {
            float tZ = z / (float)(vertCountZ - 1);
            float worldZ = Mathf.Lerp(MapMinZ, MapMaxZ, tZ);

            for (int x = 0; x < vertCountX; x++)
            {
                float tX = x / (float)(vertCountX - 1);
                float worldX = tX * MapWidth;
                float height = GetTerrainHeight(worldX, worldZ);

                int index = z * vertCountX + x;
                vertices[index] = new Vector3(worldX, height, worldZ);
                uvs[index] = new Vector2(tX * 8f, tZ * 3f);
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

        RecalculateNormals(vertices, triangles, normals);

        var mesh = new Mesh
        {
            indexFormat = vertexCount > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16,
        };
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.normals = normals;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();

        return mesh;
    }

    private static void RecalculateNormals(Vector3[] vertices, int[] triangles, Vector3[] normals)
    {
        for (int i = 0; i < normals.Length; i++)
        {
            normals[i] = Vector3.zero;
        }

        for (int i = 0; i < triangles.Length; i += 3)
        {
            int i0 = triangles[i];
            int i1 = triangles[i + 1];
            int i2 = triangles[i + 2];

            Vector3 v0 = vertices[i0];
            Vector3 v1 = vertices[i1];
            Vector3 v2 = vertices[i2];
            Vector3 faceNormal = Vector3.Cross(v1 - v0, v2 - v0).normalized;

            normals[i0] += faceNormal;
            normals[i1] += faceNormal;
            normals[i2] += faceNormal;
        }

        for (int i = 0; i < normals.Length; i++)
        {
            normals[i] = normals[i].normalized;
            if (normals[i] == Vector3.zero)
            {
                normals[i] = Vector3.up;
            }
        }
    }

    /// <summary>
    /// Analytical height field: flat village, river trench at X=40, ridge outpost X=45–65.
    /// </summary>
    public static float GetTerrainHeight(float x, float z)
    {
        float height = 0f;
        height += SampleRiverBed(x, z);
        height += SampleOutpostRidge(x, z);
        return height;
    }

    private static float SampleRiverBed(float x, float z)
    {
        if (z < MapMinZ || z > MapMaxZ)
        {
            return 0f;
        }

        // Trench centered on X=40, running full Z span, max depth -1.5m
        float alongZ = 1f - Mathf.SmoothStep(14f, 15f, Mathf.Abs(z));
        float alongX = Mathf.Exp(-Mathf.Pow((x - 40f) / 3.5f, 2f));
        return -1.5f * alongX * alongZ;
    }

    private static float SampleOutpostRidge(float x, float z)
    {
        if (x < 45f || x > 65f || z < MapMinZ || z > MapMaxZ)
        {
            return 0f;
        }

        // Ridge ramps up toward X≈58 (choi canh), max +4m
        float peakX = 58f;
        float xFactor;
        if (x <= peakX)
        {
            xFactor = Mathf.SmoothStep(0f, 1f, (x - 45f) / (peakX - 45f));
        }
        else
        {
            xFactor = 1f - Mathf.SmoothStep(0f, 1f, (x - peakX) / (65f - peakX)) * 0.35f;
        }

        float zFactor = 1f - Mathf.SmoothStep(12f, 15f, Mathf.Abs(z)) * 0.2f;
        return 4f * xFactor * zFactor;
    }

    // =========================================================================
    // Zones & props
    // =========================================================================

    private static void BuildZones(Transform root, PrefabBundle p)
    {
        BuildZone1Village(CreateZone(root, "Zone1_Village"), p);
        BuildZone2Pasture(CreateZone(root, "Zone2_Pasture"), p);
        BuildZone3River(CreateZone(root, "Zone3_River"), p);
        BuildZone4Outpost(CreateZone(root, "Zone4_Outpost"), p);
    }

    private static void BuildZone1Village(Transform zone, PrefabBundle p)
    {
        float h0 = GetTerrainHeight(0f, 0f);
        GameObject home = Place(p.Home, new Vector3(0f, h0, 0f), Quaternion.identity, zone, false);
        PlaceLocal(p.Thu, new Vector3(0f, 0.8f, 0f), Quaternion.identity, home.transform);

        PlaceOrganic(p.Cay, 8f, 5f, zone);
        PlaceOrganic(p.Cay, 12f, -6f, zone);

        PlaceOrganic(p.Br, 6f, 2f, zone);
        PlaceOrganic(p.Br, 10f, -2f, zone);
        PlaceOrganic(p.Br, 14f, 3f, zone);
    }

    private static void BuildZone2Pasture(Transform zone, PrefabBundle p)
    {
        Place(p.Trau, Snap(22f, -4f), Quaternion.identity, zone, false);
        Place(p.Sao, Snap(22.5f, -3.5f), Quaternion.identity, zone, false);
        PlaceOrganic(p.Br, 18f, -4f, zone);
    }

    private static void BuildZone3River(Transform zone, PrefabBundle p)
    {
        Place(p.Cau, Snap(40f, 0f), Quaternion.identity, zone, false);
        PlaceOrganic(p.Da, 40f, 12f, zone);
        PlaceOrganic(p.Da, 40f, -12f, zone);
    }

    private static void BuildZone4Outpost(Transform zone, PrefabBundle p)
    {
        Place(p.ThapCanh, Snap(48f, -4f), Quaternion.identity, zone, false);
        Place(p.ChoiCanh, Snap(58f, 6f), Quaternion.identity, zone, false);
        Place(p.Dog, Snap(55f, 4f), Quaternion.identity, zone, false);
    }

    private static Vector3 Snap(float x, float z)
    {
        return new Vector3(x, GetTerrainHeight(x, z), z);
    }

    private static void PlaceOrganic(GameObject prefab, float x, float z, Transform parent)
    {
        float height = GetTerrainHeight(x, z);
        Quaternion rotation = OrganicRotation();
        Vector3 scale = OrganicScale();
        Place(prefab, new Vector3(x, height, z), rotation, parent, true, scale);
    }

    private static Quaternion OrganicRotation()
    {
        return Quaternion.Euler(0f, Random.Range(-20f, 20f), 0f);
    }

    private static Vector3 OrganicScale()
    {
        float s = Random.Range(0.9f, 1.1f);
        return Vector3.one * s;
    }

    // =========================================================================
    // Instantiate helpers
    // =========================================================================

    private static Transform CreateZone(Transform parent, string zoneName)
    {
        var zoneObject = new GameObject(zoneName);
        zoneObject.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(zoneObject, "Generate Advanced Level 1");
        return zoneObject.transform;
    }

    private static GameObject Place(
        GameObject prefab,
        Vector3 worldPosition,
        Quaternion rotation,
        Transform parent,
        bool organicScale,
        Vector3? scaleOverride = null)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.transform.SetPositionAndRotation(worldPosition, rotation);

        if (organicScale && scaleOverride.HasValue)
        {
            instance.transform.localScale = scaleOverride.Value;
        }

        Undo.RegisterCreatedObjectUndo(instance, "Generate Advanced Level 1");
        return instance;
    }

    private static void PlaceLocal(
        GameObject prefab,
        Vector3 localPosition,
        Quaternion localRotation,
        Transform parent)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.transform.localPosition = localPosition;
        instance.transform.localRotation = localRotation;
        Undo.RegisterCreatedObjectUndo(instance, "Generate Advanced Level 1");
    }

    // =========================================================================
    // Clear
    // =========================================================================

    private void ClearAdvancedMap()
    {
        if (!EditorUtility.DisplayDialog(
                "Clear Advanced Map",
                $"Destroy all objects under \"{RootName}\"?",
                "Clear",
                "Cancel"))
        {
            return;
        }

        ClearAdvancedMapSilent();
        Debug.Log("[Level1AdvancedBuilder] Advanced map cleared.");
    }

    private static void ClearFlatLevelIfPresent()
    {
        GameObject flatRoot = GameObject.Find(FlatEnvironmentRoot);
        if (flatRoot != null)
        {
            Object.DestroyImmediate(flatRoot);
        }

        GameObject flatGround = GameObject.Find("Ground_80x30");
        if (flatGround != null)
        {
            Object.DestroyImmediate(flatGround);
        }

        GameObject outpostGround = GameObject.Find("Ground_Outpost_DatWar");
        if (outpostGround != null)
        {
            Object.DestroyImmediate(outpostGround);
        }
    }

    private static void ClearAdvancedMapSilent(bool useUndo = true)
    {
        GameObject existing = GameObject.Find(RootName);
        if (existing == null)
        {
            return;
        }

        if (useUndo)
        {
            Undo.DestroyObjectImmediate(existing);
        }
        else
        {
            Object.DestroyImmediate(existing);
        }
    }
}

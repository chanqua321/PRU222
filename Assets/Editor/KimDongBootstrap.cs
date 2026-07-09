using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-click A-Z setup for Kim Đồng — Level 1 Tutorial.
/// Menu: Kim Đồng / ★ Setup A-Z (Full Auto)
/// Batch: Unity -executeMethod KimDongBootstrap.RunFullSetup
/// </summary>
public static class KimDongBootstrap
{
    private const string ScenePath = "Assets/Scenes/Level1_Tutorial.unity";
    private const string PrefabFolder = "Assets/Prefabs/Level1";

    private static readonly (string key, string modelPath, float targetHeight)[] ModelDefs =
    {
        ("Home", "Assets/Models/Environment/Home.glb", 4f),
        ("Thu", "Assets/Models/Props/Thu.glb", 0.3f),
        ("Cay", "Assets/Models/Environment/Cay.glb", 10f),
        ("BR", "Assets/Models/Environment/BR.glb", 2.5f),
        ("Trau", "Assets/Models/Props/Trau.glb", 1.4f),
        ("Sao", "Assets/Models/Props/Sao.glb", 0.35f),
        ("Cau", "Assets/Models/Environment/CAU.glb", 1f),
        ("Da", "Assets/Models/Environment/Da.glb", 8f),
        ("ThapCanh", "Assets/Models/Environment/ThapCanh.glb", 3.5f),
        ("ChoiCanh", "Assets/Models/Environment/ChoiCanh.glb", 6.5f),
        ("Dog", "Assets/Models/Characters/Dog.glb", 0.65f),
    };

    [MenuItem("Kim Đồng/Restore Flat Level 1 Map")]
    public static void RestoreFlatFromMenu()
    {
        if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Restore Flat Level 1 Map"))
        {
            return;
        }

        RestoreFlatLevel1Map();
    }

    [MenuItem("Kim Đồng/★ Setup A-Z (Full Auto)")]
    public static void RunFromMenu()
    {
        if (!EditorUtility.DisplayDialog(
                "Kim Đồng — Setup A-Z",
                "Tự động:\n• Tạo Prefab từ GLB (scale chuẩn)\n• Tạo Scene + Ground + Camera\n• Dựng Map Level 1\n\nTiếp tục?",
                "Chạy ngay",
                "Hủy"))
        {
            return;
        }

        RunFullSetup();
    }

  /// <summary>Entry point for Unity batchmode.</summary>
    public static void RunFullSetup()
    {
        Debug.Log("=== Kim Đồng Bootstrap: START ===");

        EnsureFolders();
        CopyModelsFromSourceIfMissing();
        ForceImportAllModels();
        ConfigureModelImporters();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        Dictionary<string, GameObject> prefabs = CreateScaledPrefabs();
        if (prefabs.Count < 11)
        {
            Debug.LogError("[KimDongBootstrap] Failed to create all prefabs. Check Console.");
            return;
        }

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        CreateGround();
        CreateLighting();
        CreateIsometricCamera();

        var set = new Level1LayoutBuilder.PrefabSet
        {
            home = prefabs["Home"],
            thu = prefabs["Thu"],
            cay = prefabs["Cay"],
            br = prefabs["BR"],
            trau = prefabs["Trau"],
            sao = prefabs["Sao"],
            cau = prefabs["Cau"],
            da = prefabs["Da"],
            thapCanh = prefabs["ThapCanh"],
            choiCanh = prefabs["ChoiCanh"],
            dog = prefabs["Dog"],
        };

        GameObject layoutRoot = Level1LayoutBuilder.Build(set, "Kim Dong A-Z Setup");
        if (layoutRoot != null)
        {
            Selection.activeGameObject = layoutRoot;
        }

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        KimDongGroundMaterials.ApplySoilTextures();

        Debug.Log($"=== Kim Đồng Bootstrap: DONE — Scene saved to {ScenePath} ===");
    }

    /// <summary>Batch: khôi phục map phẳng Level 1 (bỏ địa hình procedural).</summary>
    public static void RestoreFlatLevel1Map()
    {
        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        KimDongUrpSetup.FixPurpleGround();
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        GameObject advanced = GameObject.Find("--- ADVANCED ENVIRONMENT MAP ---");
        if (advanced != null)
        {
            Object.DestroyImmediate(advanced);
        }

        EnsureGroundPlane();
        Level1LayoutBuilder.PrefabSet set = LoadLevel1Prefabs();
        if (!set.IsComplete)
        {
            Debug.LogError("[KimDongBootstrap] Missing prefabs. Run Setup A-Z first.");
            return;
        }

        Level1LayoutBuilder.Build(set, "Restore Flat Level 1");
        KimDongGroundMaterials.ApplySoilTextures();
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("[KimDongBootstrap] Flat Level 1 map restored.");
    }

    private static Level1LayoutBuilder.PrefabSet LoadLevel1Prefabs()
    {
        GameObject Load(string name) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Level1/{name}.prefab");

        return new Level1LayoutBuilder.PrefabSet
        {
            home = Load("Home"),
            thu = Load("Thu"),
            cay = Load("Cay"),
            br = Load("BR"),
            trau = Load("Trau"),
            sao = Load("Sao"),
            cau = Load("Cau"),
            da = Load("Da"),
            thapCanh = Load("ThapCanh"),
            choiCanh = Load("ChoiCanh"),
            dog = Load("Dog"),
        };
    }

    private static void EnsureFolders()
    {
        string[] folders =
        {
            "Assets/Scenes",
            "Assets/Prefabs/Level1",
            "Assets/Models/Environment",
            "Assets/Models/Props",
            "Assets/Models/Characters",
            "Assets/Animations/KD",
            "Assets/Animations/CB",
            "Assets/Animations/LinhPhap",
        };

        foreach (string folder in folders)
        {
            EnsureAssetFolder(folder);
        }
    }

    private static void EnsureAssetFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
        {
            return;
        }

        string parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
        string child = Path.GetFileName(folderPath);
        if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(child))
        {
            return;
        }

        if (!AssetDatabase.IsValidFolder(parent))
        {
            EnsureAssetFolder(parent);
        }

        AssetDatabase.CreateFolder(parent, child);
    }

    private static void CopyModelsFromSourceIfMissing()
    {
        var copyMap = new Dictionary<string, string>
        {
            { "Assets/Models/Environment/Home.glb", "New folder/Home.glb" },
            { "Assets/Models/Environment/BR.glb", "New folder/BR.glb" },
            { "Assets/Models/Environment/CAU.glb", "New folder/CAU.glb" },
            { "Assets/Models/Environment/Cay.glb", "New folder/Cay.glb" },
            { "Assets/Models/Environment/ChoiCanh.glb", "New folder/ChoiCanh.glb" },
            { "Assets/Models/Environment/Da.glb", "New folder/Da.glb" },
            { "Assets/Models/Environment/ThapCanh.glb", "New folder/ThapCanh.glb" },
            { "Assets/Models/Props/Thu.glb", "New folder/Thu.glb" },
            { "Assets/Models/Props/Sao.glb", "New folder/Sao.glb" },
            { "Assets/Models/Props/Trau.glb", "New folder/Trau.glb" },
            { "Assets/Models/Characters/Dog.glb", "New folder/Dog.glb" },
        };

        string projectRoot = Directory.GetParent(Application.dataPath)!.FullName;

        foreach (var pair in copyMap)
        {
            string dest = Path.Combine(projectRoot, pair.Key.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(dest))
            {
                continue;
            }

            string src = Path.Combine(projectRoot, pair.Value.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(src))
            {
                Debug.LogWarning($"[KimDongBootstrap] Source missing: {src}");
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(src, dest, true);
            Debug.Log($"[KimDongBootstrap] Copied model: {pair.Key}");
        }
    }

    private static void ForceImportAllModels()
    {
        foreach (var def in ModelDefs)
        {
            if (!File.Exists(AssetPathToFullPath(def.modelPath)))
            {
                Debug.LogWarning($"[KimDongBootstrap] File missing on disk: {def.modelPath}");
                continue;
            }

            AssetDatabase.ImportAsset(def.modelPath, ImportAssetOptions.ForceUpdate);
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
    }

    private static string AssetPathToFullPath(string assetPath)
    {
        string relative = assetPath.StartsWith("Assets/")
            ? assetPath.Substring("Assets/".Length)
            : assetPath;
        return Path.GetFullPath(Path.Combine(Application.dataPath, relative));
    }

    private static void ConfigureModelImporters()
    {
        foreach (var def in ModelDefs)
        {
            var importer = AssetImporter.GetAtPath(def.modelPath) as ModelImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[KimDongBootstrap] Model not found: {def.modelPath}");
                continue;
            }

            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.SaveAndReimport();
        }
    }

    private static Dictionary<string, GameObject> CreateScaledPrefabs()
    {
        var result = new Dictionary<string, GameObject>();
        var staging = new GameObject("_PrefabStaging");
        staging.hideFlags = HideFlags.HideAndDontSave;

        try
        {
            foreach (var def in ModelDefs)
            {
                GameObject source = LoadModelAsset(def.modelPath);
                if (source == null)
                {
                    Debug.LogWarning($"[KimDongBootstrap] Cannot load: {def.modelPath}");
                    continue;
                }

                string prefabPath = $"{PrefabFolder}/{def.key}.prefab";
                GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (existing != null)
                {
                    result[def.key] = existing;
                    continue;
                }

                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source, staging.transform)
                                    ?? Object.Instantiate(source, staging.transform);
                instance.name = def.key;

                SnapBottomToGround(instance);
                ScaleToTargetHeight(instance, def.targetHeight);
                SnapBottomToGround(instance);

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                Object.DestroyImmediate(instance);

                if (prefab != null)
                {
                    result[def.key] = prefab;
                    Debug.Log($"[KimDongBootstrap] Prefab created: {prefabPath} (target H={def.targetHeight}m)");
                }
            }
        }
        finally
        {
            Object.DestroyImmediate(staging);
        }

        return result;
    }

    private static GameObject LoadModelAsset(string assetPath)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (source != null)
            {
                return source;
            }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        return AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
    }

    private static void SnapBottomToGround(GameObject root)
    {
        Bounds bounds = CalculateWorldBounds(root);
        if (bounds.size.sqrMagnitude < 0.0001f)
        {
            return;
        }

        root.transform.position += new Vector3(0f, -bounds.min.y, 0f);
    }

    private static void ScaleToTargetHeight(GameObject root, float targetHeight)
    {
        Bounds bounds = CalculateWorldBounds(root);
        if (bounds.size.y < 0.001f)
        {
            return;
        }

        float factor = targetHeight / bounds.size.y;
        root.transform.localScale *= factor;
    }

    private static Bounds CalculateWorldBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return new Bounds(root.transform.position, Vector3.zero);
        }

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }

        return bounds;
    }

    public static void EnsureGroundPlane()
    {
        if (GameObject.Find("Ground_80x30") != null)
        {
            return;
        }

        CreateGround();
    }

    private static void CreateGround()
    {
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground_80x30";
        ground.transform.position = new Vector3(40f, 0f, 0f);
        ground.transform.localScale = new Vector3(8f, 1f, 3f);

        Material groundMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Ground_Dat.mat");
        if (groundMaterial == null)
        {
            groundMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Ground_Grass.mat");
        }

        if (groundMaterial == null)
        {
            KimDongUrpSetup.FixPurpleGround();
            KimDongGroundMaterials.ApplySoilTextures();
            groundMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Ground_Dat.mat");
        }

        MeshRenderer renderer = ground.GetComponent<MeshRenderer>();
        if (renderer != null && groundMaterial != null)
        {
            renderer.sharedMaterial = groundMaterial;
        }
    }

    private static void CreateLighting()
    {
        GameObject lightGo = new GameObject("Directional Light");
        Light light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        light.color = new Color(1f, 0.96f, 0.88f);
        lightGo.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.65f, 0.75f);
        RenderSettings.ambientEquatorColor = new Color(0.45f, 0.50f, 0.40f);
        RenderSettings.ambientGroundColor = new Color(0.25f, 0.30f, 0.22f);
    }

    private static void CreateIsometricCamera()
    {
        GameObject camGo = new GameObject("IsometricCamera");
        Camera cam = camGo.AddComponent<Camera>();
        camGo.tag = "MainCamera";
        cam.orthographic = true;
        cam.orthographicSize = 22f;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 200f;
        cam.clearFlags = CameraClearFlags.Skybox;

        camGo.transform.position = new Vector3(40f, 32f, -24f);
        camGo.transform.rotation = Quaternion.Euler(42f, 45f, 0f);
    }
}

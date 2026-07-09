using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Import ảnh màu đất (Dat.jpg, DatWar.jpg) và gán lên material mặt đất URP.
/// Menu: Kim Đồng / Apply Ground Soil Textures
/// </summary>
public static class KimDongGroundMaterials
{
    private const string ProjectRootDat = "Dat.jpg";
    private const string ProjectRootDatWar = "DatWar.jpg";

    private const string TextureFolder = "Assets/Textures/Ground";
    private const string TextureDatPath = "Assets/Textures/Ground/Dat.jpg";
    private const string TextureDatWarPath = "Assets/Textures/Ground/DatWar.jpg";

    private const string MaterialDatPath = "Assets/Materials/Ground_Dat.mat";
    private const string MaterialDatWarPath = "Assets/Materials/Ground_DatWar.mat";
    private const string MaterialDatWarOutpostPath = "Assets/Materials/Ground_DatWar_Outpost.mat";
    private const string MaterialDefaultPath = "Assets/Materials/Ground_Grass.mat";

    private const string OutpostGroundName = "Ground_Outpost_DatWar";

    // Khu chốt canh gác — X 48→58 (theo layout Level 1)
    private const float OutpostMinX = 48f;
    private const float OutpostMaxX = 58f;
    private const float OutpostMinZ = -10f;
    private const float OutpostMaxZ = 10f;
    private const float GroundOverlayHeight = 0.02f;
    private const float TextureMetersPerTile = 5f;

    // Plane 80×30m — lặp texture ~ mỗi 5m
    private static readonly Vector2 MainGroundTiling = new Vector2(16f, 6f);
    private static readonly Vector2 WornPathTiling = new Vector2(12f, 4f);

    [MenuItem("Kim Đồng/Apply Ground Soil Textures")]
    public static void ApplyFromMenu()
    {
        if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Apply Ground Soil Textures"))
        {
            return;
        }

        ApplySoilTextures();
        KimDongAutoOpen.OpenLevel1ForPreview();
        EditorUtility.DisplayDialog(
            "Đã gán texture đất",
            "• Dat.jpg → mặt đất chính (80×30m)\n" +
            "• DatWar.jpg → khu chốt canh gác (X 48–58)\n\n" +
            "Mặt đất scene đã cập nhật.",
            "OK");
    }

    public static void ApplySoilTextures()
    {
        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        Debug.Log("[KimDongGroundMaterials] Applying soil textures...");

        KimDongUrpSetup.FixPurpleGround();
        EnsureFolders();
        CopyFromProjectRootIfNeeded();

        ConfigureGroundTextureImporter(TextureDatPath);
        ConfigureGroundTextureImporter(TextureDatWarPath);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        Texture2D datTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureDatPath);
        Texture2D datWarTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureDatWarPath);

        if (datTexture == null || datWarTexture == null)
        {
            Debug.LogError("[KimDongGroundMaterials] Missing Dat.jpg or DatWar.jpg in Assets/Textures/Ground.");
            return;
        }

        Material datMaterial = CreateOrUpdateSoilMaterial(
            MaterialDatPath, "Ground_Dat", datTexture, MainGroundTiling, 0.12f);
        Material datWarMaterial = CreateOrUpdateSoilMaterial(
            MaterialDatWarPath, "Ground_DatWar", datWarTexture, WornPathTiling, 0.08f);

        float outpostWidth = OutpostMaxX - OutpostMinX;
        float outpostDepth = OutpostMaxZ - OutpostMinZ;
        Vector2 outpostTiling = new Vector2(
            outpostWidth / TextureMetersPerTile,
            outpostDepth / TextureMetersPerTile);
        Material outpostMaterial = CreateOrUpdateSoilMaterial(
            MaterialDatWarOutpostPath, "Ground_DatWar_Outpost", datWarTexture, outpostTiling, 0.08f);

        SyncDefaultGroundMaterial(datMaterial);
        ApplyMaterialToSceneGround(datMaterial);
        ApplyOutpostWarGround(outpostMaterial);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[KimDongGroundMaterials] Soil textures applied.");
    }

    private static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Textures"))
        {
            AssetDatabase.CreateFolder("Assets", "Textures");
        }

        if (!AssetDatabase.IsValidFolder(TextureFolder))
        {
            AssetDatabase.CreateFolder("Assets/Textures", "Ground");
        }

        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
        {
            AssetDatabase.CreateFolder("Assets", "Materials");
        }
    }

    private static void CopyFromProjectRootIfNeeded()
    {
        string projectRoot = Path.GetDirectoryName(Application.dataPath);
        if (projectRoot == null)
        {
            return;
        }

        CopyIfSourceNewer(Path.Combine(projectRoot, ProjectRootDat), TextureDatPath);
        CopyIfSourceNewer(Path.Combine(projectRoot, ProjectRootDatWar), TextureDatWarPath);
    }

    private static void CopyIfSourceNewer(string sourcePath, string assetPath)
    {
        if (!File.Exists(sourcePath))
        {
            return;
        }

        string destPath = Path.Combine(Application.dataPath, "..", assetPath).Replace('\\', '/');
        destPath = Path.GetFullPath(destPath);

        if (!File.Exists(destPath)
            || File.GetLastWriteTimeUtc(sourcePath) > File.GetLastWriteTimeUtc(destPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            File.Copy(sourcePath, destPath, true);
        }
    }

    private static void ConfigureGroundTextureImporter(string assetPath)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            return;
        }

        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.filterMode = FilterMode.Bilinear;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;

        var platform = importer.GetDefaultPlatformTextureSettings();
        platform.maxTextureSize = 2048;
        platform.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SetPlatformTextureSettings(platform);

        importer.SaveAndReimport();
    }

    private static Material CreateOrUpdateSoilMaterial(
        string materialPath,
        string materialName,
        Texture2D albedo,
        Vector2 tiling,
        float smoothness)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[KimDongGroundMaterials] URP Lit shader not found.");
            return null;
        }

        Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(urpLit) { name = materialName };
            AssetDatabase.CreateAsset(material, materialPath);
        }

        material.shader = urpLit;
        material.SetTexture("_BaseMap", albedo);
        material.SetTextureScale("_BaseMap", tiling);
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_Metallic", 0f);

        EditorUtility.SetDirty(material);
        return material;
    }

    private static void SyncDefaultGroundMaterial(Material datMaterial)
    {
        if (datMaterial == null)
        {
            return;
        }

        Material defaultMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialDefaultPath);
        if (defaultMaterial == null)
        {
            AssetDatabase.CopyAsset(MaterialDatPath, MaterialDefaultPath);
            defaultMaterial = AssetDatabase.LoadAssetAtPath<Material>(MaterialDefaultPath);
            if (defaultMaterial != null)
            {
                defaultMaterial.name = "Ground_Grass";
            }
        }

        if (defaultMaterial == null)
        {
            return;
        }

        defaultMaterial.shader = datMaterial.shader;
        defaultMaterial.CopyPropertiesFromMaterial(datMaterial);
        defaultMaterial.name = "Ground_Grass";
        EditorUtility.SetDirty(defaultMaterial);
    }

    private static void ApplyMaterialToSceneGround(Material groundMaterial)
    {
        if (groundMaterial == null)
        {
            return;
        }

        string scenePath = "Assets/Scenes/Level1_Tutorial.unity";
        if (!File.Exists(Path.Combine(Application.dataPath, "Scenes/Level1_Tutorial.unity")))
        {
            return;
        }

        if (EditorSceneManager.GetActiveScene().path != scenePath)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        }

        GameObject ground = GameObject.Find("Ground_80x30");
        if (ground == null)
        {
            KimDongBootstrap.EnsureGroundPlane();
            ground = GameObject.Find("Ground_80x30");
        }

        if (ground == null)
        {
            return;
        }

        MeshRenderer renderer = ground.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = groundMaterial;
            EditorUtility.SetDirty(ground);
        }

        if (EditorSceneManager.GetActiveScene().isLoaded)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }
    }

    private static void ApplyOutpostWarGround(Material outpostMaterial)
    {
        if (outpostMaterial == null)
        {
            return;
        }

        string scenePath = "Assets/Scenes/Level1_Tutorial.unity";
        if (!File.Exists(Path.Combine(Application.dataPath, "Scenes/Level1_Tutorial.unity")))
        {
            return;
        }

        if (EditorSceneManager.GetActiveScene().path != scenePath)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        }

        float width = OutpostMaxX - OutpostMinX;
        float depth = OutpostMaxZ - OutpostMinZ;
        float centerX = (OutpostMinX + OutpostMaxX) * 0.5f;
        float centerZ = (OutpostMinZ + OutpostMaxZ) * 0.5f;

        GameObject patch = GameObject.Find(OutpostGroundName);
        if (patch == null)
        {
            patch = GameObject.CreatePrimitive(PrimitiveType.Plane);
            patch.name = OutpostGroundName;

            Collider collider = patch.GetComponent<Collider>();
            if (collider != null)
            {
                Object.DestroyImmediate(collider);
            }
        }

        patch.transform.SetPositionAndRotation(
            new Vector3(centerX, GroundOverlayHeight, centerZ),
            Quaternion.identity);
        patch.transform.localScale = new Vector3(width / 10f, 1f, depth / 10f);

        MeshRenderer renderer = patch.GetComponent<MeshRenderer>();
        if (renderer != null)
        {
            renderer.sharedMaterial = outpostMaterial;
            EditorUtility.SetDirty(patch);
        }

        if (EditorSceneManager.GetActiveScene().isLoaded)
        {
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }

        Debug.Log(
            $"[KimDongGroundMaterials] Outpost DatWar ground: X {OutpostMinX}–{OutpostMaxX}, " +
            $"Z {OutpostMinZ}–{OutpostMaxZ}.");
    }
}

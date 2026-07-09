using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Thiết lập URP đúng chuẩn và sửa mặt đất bị màu tím (shader missing).
/// Menu: Kim Đồng / Fix Purple Ground (URP Setup)
/// </summary>
public static class KimDongUrpSetup
{
    private const string SettingsFolder = "Assets/Settings";
    private const string PipelinePath = "Assets/Settings/KimDong_URP.asset";
    private const string RendererPath = "Assets/Settings/KimDong_URP_Renderer.asset";
    private const string GroundMaterialPath = "Assets/Materials/Ground_Grass.mat";

    [MenuItem("Kim Đồng/Fix Purple Ground (URP Setup)")]
    public static void FixFromMenu()
    {
        if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Fix Purple Ground"))
        {
            return;
        }

        FixPurpleGround();
        KimDongAutoOpen.OpenLevel1ForPreview();
        EditorUtility.DisplayDialog(
            "Đã sửa URP",
            "Mặt đất đã chuyển sang shader URP Lit.\nNếu vẫn tím, đợi Unity compile xong rồi bấm lại.",
            "OK");
    }

    public static void FixPurpleGround()
    {
        Debug.Log("[KimDongUrpSetup] Fixing URP pipeline + ground material...");

        EnsureFolders();
        UniversalRenderPipelineAsset pipeline = EnsurePipelineAsset();
        Material groundMaterial = EnsureGroundMaterial();

        AssignPipelineToProject(pipeline);

        if (KimDongEditorSceneGuard.IsEditMode())
        {
            KimDongEditorSceneGuard.EnsureLevel1TutorialSceneOpen();
            ApplyGroundMaterialInOpenScene(groundMaterial);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[KimDongUrpSetup] URP fix complete.");
    }

    private static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Settings"))
        {
            AssetDatabase.CreateFolder("Assets", "Settings");
        }

        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
        {
            AssetDatabase.CreateFolder("Assets", "Materials");
        }
    }

    private static UniversalRenderPipelineAsset EnsurePipelineAsset()
    {
        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
        if (pipeline != null)
        {
            return pipeline;
        }

        UniversalRendererData renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        if (renderer == null)
        {
            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, RendererPath);
        }

        pipeline = UniversalRenderPipelineAsset.Create(renderer);
        AssetDatabase.CreateAsset(pipeline, PipelinePath);
        AssetDatabase.SaveAssets();

        return pipeline;
    }

    private static Material EnsureGroundMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
        if (material != null)
        {
            return material;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[KimDongUrpSetup] URP Lit shader not found. Is URP package installed?");
            return null;
        }

        material = new Material(urpLit)
        {
            name = "Ground_Grass",
        };
        material.SetColor("_BaseColor", new Color(0.28f, 0.42f, 0.24f, 1f));
        material.SetFloat("_Smoothness", 0.15f);

        AssetDatabase.CreateAsset(material, GroundMaterialPath);
        return material;
    }

    private static void AssignPipelineToProject(UniversalRenderPipelineAsset pipeline)
    {
        GraphicsSettings.defaultRenderPipeline = pipeline;

        var qualityAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
        if (qualityAsset != null && qualityAsset.Length > 0)
        {
            var serializedQuality = new SerializedObject(qualityAsset[0]);
            SerializedProperty qualityLevels = serializedQuality.FindProperty("m_QualitySettings");
            if (qualityLevels != null)
            {
                for (int i = 0; i < qualityLevels.arraySize; i++)
                {
                    SerializedProperty level = qualityLevels.GetArrayElementAtIndex(i);
                    SerializedProperty customPipeline = level.FindPropertyRelative("customRenderPipeline");
                    if (customPipeline != null)
                    {
                        customPipeline.objectReferenceValue = pipeline;
                    }
                }

                serializedQuality.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        EditorUtility.SetDirty(GraphicsSettings.GetGraphicsSettings());
    }

    private static void ApplyGroundMaterialInOpenScene(Material groundMaterial)
    {
        if (groundMaterial == null || !KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        GameObject ground = GameObject.Find("Ground_80x30");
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
}

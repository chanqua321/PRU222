using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tự mở scene Level 1 khi Unity Editor khởi động.
/// </summary>
[InitializeOnLoad]
public static class KimDongAutoOpen
{
    private const string ScenePath = "Assets/Scenes/Level1_Tutorial.unity";
    private const string EnvironmentRoot = "--- LEVEL 1 ENVIRONMENT ---";

    static KimDongAutoOpen()
    {
        EditorApplication.delayCall += OnEditorReady;
    }

    private static void OnEditorReady()
    {
        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        KimDongUrpSetup.FixPurpleGround();
        if (AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Ground_Dat.mat") == null)
        {
            KimDongGroundMaterials.ApplySoilTextures();
        }

        OpenLevel1ForPreview();
    }

    [MenuItem("Kim Đồng/Open Level 1 Map (Preview)")]
    public static void OpenLevel1ForPreview()
    {
        if (!KimDongEditorSceneGuard.EnsureEditMode("Open Level 1 Map"))
        {
            return;
        }

        if (!System.IO.File.Exists(ScenePath))
        {
            Debug.LogWarning("[KimDongAutoOpen] Scene not found. Run Setup A-Z first.");
            return;
        }

        if (EditorSceneManager.GetActiveScene().path != ScenePath)
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject env = GameObject.Find(EnvironmentRoot);
        if (env == null)
        {
            KimDongBootstrap.RestoreFlatLevel1Map();
            env = GameObject.Find(EnvironmentRoot);
        }

        if (env != null)
        {
            Selection.activeGameObject = env;
            EditorGUIUtility.PingObject(env);
        }

        SceneView sceneView = SceneView.lastActiveSceneView;
        if (sceneView != null)
        {
            sceneView.in2DMode = false;
            sceneView.rotation = Quaternion.Euler(42f, 45f, 0f);
            sceneView.Frame(new Bounds(new Vector3(40f, 0f, 0f), new Vector3(80f, 12f, 30f)), false);
            sceneView.Repaint();
        }

        Debug.Log("[KimDongAutoOpen] Level 1 flat map opened and framed in Scene View.");
    }
}

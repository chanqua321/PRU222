using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tự mở scene Level 1 khi Unity Editor khởi động.
/// </summary>
[InitializeOnLoad]
public static class KimDongAutoOpen
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string EnvironmentRoot = "=== MAP CHAN THAT (DOC) ===";
    private const string FallbackScenePath = "Assets/Scenes/Level1_Tutorial.unity";
    private const string FallbackEnvironmentRoot = "--- LEVEL 1 ENVIRONMENT ---";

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

        // Chỉ auto-open 1 lần mỗi phiên Editor — tránh giành scene khi Play / MapUpgrade.
        if (SessionState.GetBool("KimDong_AutoOpenDone", false))
        {
            return;
        }

        SessionState.SetBool("KimDong_AutoOpenDone", true);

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

        string scenePath = System.IO.File.Exists(ScenePath) ? ScenePath : FallbackScenePath;
        string envRoot = scenePath == ScenePath ? EnvironmentRoot : FallbackEnvironmentRoot;

        if (!System.IO.File.Exists(scenePath))
        {
            Debug.LogWarning("[KimDongAutoOpen] Scene not found. Run Setup A-Z first.");
            return;
        }

        if (EditorSceneManager.GetActiveScene().path != scenePath)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        }

        GameObject env = GameObject.Find(envRoot);
        if (env == null && scenePath == FallbackScenePath)
        {
            KimDongBootstrap.RestoreFlatLevel1Map();
            env = GameObject.Find(envRoot);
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

        Debug.Log($"[KimDongAutoOpen] Opened {scenePath}");
    }
}

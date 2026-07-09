using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Chặn thao tác Editor-only (OpenScene, SaveScene…) khi đang Play Mode.
/// </summary>
public static class KimDongEditorSceneGuard
{
    public const string Level1TutorialScenePath = "Assets/Scenes/Level1_Tutorial.unity";

    public static bool IsEditMode()
    {
        return !EditorApplication.isPlaying
               && !EditorApplication.isPlayingOrWillChangePlaymode;
    }

    public static bool EnsureEditMode(string operationLabel)
    {
        if (IsEditMode())
        {
            return true;
        }

        Debug.LogWarning($"[KimDong] \"{operationLabel}\" bỏ qua — đang Play Mode. Nhấn ■ thoát Play rồi thử lại.");
        return false;
    }

    public static bool EnsureEditModeWithDialog(string operationLabel)
    {
        if (IsEditMode())
        {
            return true;
        }

        EditorUtility.DisplayDialog(
            "Play Mode",
            $"{operationLabel}\n\nThoát Play Mode (nút ■) rồi thử lại.",
            "OK");
        return false;
    }

    /// <summary>Open Level1_Tutorial only when another scene is active — avoids discarding unsaved edits.</summary>
    public static void EnsureLevel1TutorialSceneOpen()
    {
        if (!IsEditMode())
        {
            return;
        }

        var active = EditorSceneManager.GetActiveScene();
        if (active.isLoaded && active.path == Level1TutorialScenePath)
        {
            return;
        }

        if (File.Exists(Path.Combine(Application.dataPath, "Scenes/Level1_Tutorial.unity")))
        {
            EditorSceneManager.OpenScene(Level1TutorialScenePath, OpenSceneMode.Single);
        }
    }
}

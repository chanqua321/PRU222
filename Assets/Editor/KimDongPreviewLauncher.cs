using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Mở Level1_Realistic + camera, tự vào Play — user chỉ cần xem.
/// Trigger file: Temp/launch_preview.trigger
/// Menu: Kim Đồng / ▶ Xem ngay (Auto Play)
/// </summary>
[InitializeOnLoad]
public static class KimDongPreviewLauncher
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private static readonly string TriggerPath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "launch_preview.trigger");

    static KimDongPreviewLauncher()
    {
        EditorApplication.update += PollTrigger;
    }

    private static void PollTrigger()
    {
        if (!File.Exists(TriggerPath))
        {
            return;
        }

        try
        {
            File.Delete(TriggerPath);
        }
        catch
        {
            return;
        }

        RequestAutoPlay();
    }

    private static void RequestAutoPlay()
    {
        if (EditorApplication.isPlaying)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.playModeStateChanged += AfterStopThenPlay;
            return;
        }

        StartPlaySequence();
    }

    private static void AfterStopThenPlay(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredEditMode)
        {
            return;
        }

        EditorApplication.playModeStateChanged -= AfterStopThenPlay;
        StartPlaySequence();
    }

    private static void StartPlaySequence()
    {
        PrepareView();
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.isPlaying = true;
            }

            Debug.Log("[KimDongPreview] Play Mode ON — nhấn Stop khi xong.");
        };
    }

    [MenuItem("Kim Đồng/▶ Xem ngay (Auto Play)", priority = 1)]
    public static void PrepareAndPlayFromMenu() => RequestAutoPlay();

    public static void PrepareAndPlay() => RequestAutoPlay();

    public static void PrepareView()
    {
        if (EditorApplication.isPlaying)
        {
            return;
        }

        if (File.Exists(Path.Combine(Application.dataPath, "Scenes/Level1_Realistic.unity")))
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject camGo = GameObject.Find("OpenWorldCamera") ?? GameObject.Find("IsometricCamera");
        if (camGo != null)
        {
            Selection.activeGameObject = camGo;
            SceneView.lastActiveSceneView?.FrameSelected();
        }
    }
}

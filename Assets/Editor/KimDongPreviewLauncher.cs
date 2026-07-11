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

    private static bool _launchQueued;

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
        if (_launchQueued)
        {
            return;
        }

        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            // Đã Play / đang vào Play — không toggle tắt.
            Debug.Log("[KimDongPreview] Da o Play Mode — mo Game view de xem.");
            return;
        }

        _launchQueued = true;
        StartPlaySequence();
    }

    private static void StartPlaySequence()
    {
        // Tránh OpenScene ngay trước Play (dễ gây InvalidOperation / thoát Play).
        // Scene Level1_Realistic đã mở sẵn thì chỉ vào Play.
        if (!EditorApplication.isPlayingOrWillChangePlaymode
            && EditorSceneManager.GetActiveScene().path != ScenePath
            && File.Exists(Path.Combine(Application.dataPath, "Scenes/Level1_Realistic.unity")))
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        EnsureCameraListener();

        EditorApplication.delayCall += () =>
        {
            _launchQueued = false;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            // Xoá cờ auto-test Zone A kẻo vào Play rồi bị ExitPlaymode ngay.
            if (PlayerPrefs.GetInt("KD_ZoneA_AutoPlay", 0) == 1)
            {
                PlayerPrefs.DeleteKey("KD_ZoneA_AutoPlay");
                PlayerPrefs.Save();
            }

            EditorApplication.isPlaying = true;
            Debug.Log("[KimDongPreview] Play Mode ON — nhin Game view (Ctrl+2). Nhan Stop khi xong.");
        };
    }

    [MenuItem("Kim Đồng/▶ Xem ngay (Auto Play)", priority = 1)]
    public static void PrepareAndPlayFromMenu() => RequestAutoPlay();

    public static void PrepareAndPlay() => RequestAutoPlay();

    public static void PrepareView()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        if (!File.Exists(Path.Combine(Application.dataPath, "Scenes/Level1_Realistic.unity")))
        {
            return;
        }

        if (EditorSceneManager.GetActiveScene().path != ScenePath)
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        EnsureCameraListener();
    }

    private static void EnsureCameraListener()
    {
        GameObject camGo = GameObject.Find("OpenWorldCamera")
            ?? GameObject.Find("IsometricCamera")
            ?? Camera.main?.gameObject;
        if (camGo == null)
        {
            return;
        }

        if (camGo.GetComponent<AudioListener>() == null)
        {
            camGo.AddComponent<AudioListener>();
        }

        Selection.activeGameObject = camGo;
        SceneView.lastActiveSceneView?.FrameSelected();
    }
}

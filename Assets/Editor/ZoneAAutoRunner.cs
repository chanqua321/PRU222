using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click automation: apply Zone A layout → enter Play Mode → verify quest → exit.
/// Batch: Unity -executeMethod ZoneAAutoRunner.BatchAutoRun (no -quit flag).
/// </summary>
public static class ZoneAAutoRunner
{
    private const string PlayerPrefsKey = "KD_ZoneA_AutoPlay";

    [MenuItem("Kim Đồng/★ Auto Run Zone A (Apply + Play Test)")]
    public static void RunFromMenu()
    {
        if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Auto Run Zone A"))
        {
            return;
        }

        QueueAutoPlayTest();
    }

    /// <summary>Batch entry — keep Unity open (omit -quit) until Play test finishes.</summary>
    public static void BatchAutoRun()
    {
        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        Debug.Log("[ZoneAAutoRunner] Batch auto-run starting...");
        KimDongEditorSceneGuard.EnsureLevel1TutorialSceneOpen();
        ZoneAChoreographerBatch.ApplyZoneALayout();
        QueueAutoPlayTest();
    }

    private static void QueueAutoPlayTest()
    {
        PlayerPrefs.SetInt(PlayerPrefsKey, 1);
        PlayerPrefs.Save();

        Debug.Log("[ZoneAAutoRunner] Entering Play Mode for automated Zone A test...");
        EditorApplication.EnterPlaymode();
    }
}

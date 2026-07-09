using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Batch entry: Unity -executeMethod ZoneAChoreographerBatch.ApplyZoneALayout</summary>
public static class ZoneAChoreographerBatch
{
    private const string EnvironmentRootName = "--- LEVEL 1 ENVIRONMENT ---";
    private const string ZoneRootName = "ZoneA_Village";

    [MenuItem("Kim Đồng/Zone A/Apply Tutorial Layout (Batch Save)")]
    public static void ApplyFromMenu()
    {
        if (!KimDongEditorSceneGuard.EnsureEditModeWithDialog("Apply Zone A Layout"))
        {
            return;
        }

        ApplyZoneALayout();
    }

    public static void ApplyZoneALayout()
    {
        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        KimDongEditorSceneGuard.EnsureLevel1TutorialSceneOpen();

        ZoneAChoreographer choreographer = FindOrCreateChoreographer();
        if (choreographer == null)
        {
            Debug.LogError("[ZoneAChoreographerBatch] Could not find or create ZoneAChoreographer.");
            return;
        }

        choreographer.ApplyZoneLayout();
        EditorSceneManager.MarkSceneDirty(choreographer.gameObject.scene);
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();

        Debug.Log("[ZoneAChoreographerBatch] Zone A layout applied and scene saved.");
    }

    private static ZoneAChoreographer FindOrCreateChoreographer()
    {
        GameObject env = GameObject.Find(EnvironmentRootName);
        if (env == null)
        {
            Debug.LogError($"[ZoneAChoreographerBatch] Missing \"{EnvironmentRootName}\".");
            return null;
        }

        Transform zone = env.transform.Find(ZoneRootName);
        if (zone == null)
        {
            Debug.LogError($"[ZoneAChoreographerBatch] Missing \"{ZoneRootName}\".");
            return null;
        }

        ZoneAChoreographer choreographer = zone.GetComponent<ZoneAChoreographer>();
        if (choreographer == null)
        {
            choreographer = zone.gameObject.AddComponent<ZoneAChoreographer>();
        }

        return choreographer;
    }
}

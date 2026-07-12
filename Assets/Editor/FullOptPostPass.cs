using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-shot FullOpt post-assign: phases 345 + safety + stats.
/// executeMethod: FullOptPostPass.RunAll
/// </summary>
public static class FullOptPostPass
{
    public static void RunAll()
    {
        var scene = EditorSceneManager.OpenScene(
            "Assets/Scenes/Level1_Realistic.unity",
            OpenSceneMode.Single);
        FullOptPhases345.Run();
        FullOptValidate.SafetyCheck();
        FullOptValidate.SampleStats();
        if (scene.IsValid())
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        Debug.Log("[FullOptPostPass] complete");
    }
}

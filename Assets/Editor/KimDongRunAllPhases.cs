using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// One-click runner to apply environment phases in sequence.
/// Runs inside Unity Editor (NOT batchmode) so it works while Unity is open.
/// </summary>
public static class KimDongRunAllPhases
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";

    [MenuItem("Kim Đồng/✅ Run Phases 1→3.5 (one click)", priority = 5)]
    public static void Run()
    {
        // Ensure correct scene open once.
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        Debug.Log("<color=#00E5FF>[RunAll] Starting Phase 1→3.5...</color>");

        // Phase 1 — De-plastic environment materials
        Debug.Log("<color=#00E5FF>[RunAll] Phase 1: De-plastic...</color>");
        KimDongDePlasticPhase1.Run();

        // Phase 2 + 2.5 — Tree color variation + terrain/zone context (combined in Phase2 script)
        Debug.Log("<color=#00E5FF>[RunAll] Phase 2/2.5: Tree colors...</color>");
        KimDongTreeColorPhase2.Run();

        // Phase 3 — Bush layering & vegetation depth
        Debug.Log("<color=#00E5FF>[RunAll] Phase 3: Bush layering...</color>");
        KimDongBushLayerPhase3.Run();

        // Phase 3.5 — Environmental storytelling clusters
        Debug.Log("<color=#00E5FF>[RunAll] Phase 3.5: Storytelling...</color>");
        KimDongStorytellingPhase35.Run();

        // Save open scenes once at end (each pass may also save; this keeps it consistent).
        EditorSceneManager.SaveOpenScenes();

        Debug.Log("<color=#7CFC00>[RunAll] DONE — Phases 1→3.5 applied.</color>");
    }
}


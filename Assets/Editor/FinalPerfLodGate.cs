using UnityEditor;
using UnityEngine;

/// <summary>
/// Prevents first-frame LOD deadlock: CrossFade/all-renderers-enabled made Iris Xe
/// never finish frame 1 so LODGroup never culled. On Play enter, force fade=None and
/// let Unity evaluate LODs from a clean single-renderer baseline.
/// </summary>
[InitializeOnLoad]
public static class FinalPerfLodGate
{
    static FinalPerfLodGate()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode)
            return;

        var lods = Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None);
        for (int i = 0; i < lods.Length; i++)
        {
            var lg = lods[i];
            if (lg == null) continue;
            lg.fadeMode = LODFadeMode.None;
            lg.animateCrossFading = false;
            lg.ForceLOD(-1);
        }
    }
}

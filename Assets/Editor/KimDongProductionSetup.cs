using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Cấu hình tối ưu cấp dự án (không đổi hình hài): Quality Settings, LOD bias,
/// camera (far clip + occlusion), và đảm bảo scene có trong Build Settings.
/// Bổ trợ cho KimDongPerf (LOD/instancing/occlusion) — chạy nhanh, không rebake nặng.
/// Batch: -executeMethod KimDongProductionSetup.Apply
/// </summary>
public static class KimDongProductionSetup
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";

    [MenuItem("Kim Đồng/⚙️ Tối ưu Production (Quality/Camera/Build)", priority = 20)]
    public static void ApplyFromMenu()
    {
        Apply();
        EditorSceneManager.SaveOpenScenes();
    }

    public static void Apply()
    {
        TuneQuality();
        EnsureSceneInBuild();

        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        TuneCamera();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log("<color=#7CFC00>[Production] Đã áp Quality + Camera + Build Settings. DONE</color>");
    }

    private static void TuneQuality()
    {
        // Áp cho mọi quality level để build luôn nhất quán.
        int original = QualitySettings.GetQualityLevel();
        string[] names = QualitySettings.names;

        for (int i = 0; i < names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);

            QualitySettings.vSyncCount = 1;                 // khóa xé hình, ổn định frame
            QualitySettings.lodBias = 1.4f;                 // giữ chi tiết gần, cull xa
            QualitySettings.maximumLODLevel = 0;
            QualitySettings.shadowDistance = 45f;           // đồng bộ với URP
            QualitySettings.shadowCascades = 2;
            QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Medium;
            QualitySettings.softParticles = false;
            QualitySettings.billboardsFaceCameraPosition = true;
            QualitySettings.skinWeights = SkinWeights.TwoBones;
            QualitySettings.particleRaycastBudget = 64;
            QualitySettings.asyncUploadTimeSlice = 2;
            QualitySettings.streamingMipmapsActive = true;
        }

        QualitySettings.SetQualityLevel(original, false);
        Debug.Log($"[Production] Tuned {names.Length} quality level(s).");
    }

    private static void TuneCamera()
    {
        GameObject camGo = GameObject.Find("OpenWorldCamera");
        Camera cam = camGo != null ? camGo.GetComponent<Camera>() : Camera.main;
        if (cam == null)
        {
            return;
        }

        cam.farClipPlane = 320f;         // đủ nhìn núi nền, cắt xa để giảm draw
        cam.nearClipPlane = 0.05f;       // FP: nhìn gần vật thể không bị cắt
        cam.useOcclusionCulling = true;
        cam.allowHDR = true;
        cam.allowMSAA = true;

        // SMAA: khử răng cưa cạnh rẻ hơn nhiều so với TAA/MSAA cao -> nét mà không lag.
        var data = cam.GetUniversalAdditionalCameraData();
        if (data != null)
        {
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.Medium;
            data.renderPostProcessing = true;
        }
    }

    private static void EnsureSceneInBuild()
    {
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(
            EditorBuildSettings.scenes);

        foreach (var s in scenes)
        {
            if (s.path == ScenePath)
            {
                s.enabled = true;
                EditorBuildSettings.scenes = scenes.ToArray();
                return;
            }
        }

        scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}

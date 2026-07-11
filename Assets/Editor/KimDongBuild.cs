using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Build bản Windows standalone (.exe) của Level1_Realistic để chạy ngoài Editor (mượt hơn).
/// Batch: -executeMethod KimDongBuild.BuildWindows
/// Menu: Kim Đồng / ⬇ Build EXE (Windows64)
/// Trigger: Temp/build_windows.trigger
/// </summary>
public static class KimDongBuild
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string OutDir = "Build/Windows";
    private const string ExeName = "KimDong.exe";

    private static readonly string TriggerPath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "build_windows.trigger");

    private static bool _watching;

    [InitializeOnLoadMethod]
    private static void WatchTrigger()
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        EditorApplication.update += PollTrigger;
    }

    private static void PollTrigger()
    {
        if (!File.Exists(TriggerPath))
        {
            return;
        }

        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.isPlaying = false;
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

        EditorApplication.delayCall += BuildWindows;
    }

    [MenuItem("Kim Đồng/⬇ Build EXE (Windows64)", priority = 10)]
    public static void BuildWindowsFromMenu()
    {
        BuildWindows();
    }

    /// <summary>
    /// Chuẩn bị (audit collider + tối ưu production) rồi build EXE trong 1 lần batch.
    /// Batch: -executeMethod KimDongBuild.PrepareAndBuild
    /// </summary>
    public static void PrepareAndBuild()
    {
        KimDongEnvironmentQA.Run();
        KimDongRockDetail.Enhance();
        KimDongPathClear.Clear();
        KimDongBushDress.Run();
        KimDongColliderFix.Fix();
        KimDongSceneFix.Fix();
        KimDongCourierSetup.Setup();
        KimDongGuardSetup.Setup();
        KimDongExtractionSetup.Setup();
        KimDongPolishPass.Run();
        KimDongStreamUpgrade.Run();
        KimDongForestPolish.Run();
        KimDongRoadBushDress.Run();
        KimDongTerrainStylize.Run();
        KimDongProductionSetup.Apply();
        KimDongGraphicsPolish.Polish();
        KimDongSSAO.Enable();
        BuildWindows();
    }

    /// <summary>
    /// Chỉ bật/chỉnh SSAO rồi build — nhanh, không chạy lại pass nặng.
    /// Batch: -executeMethod KimDongBuild.ApplySsaoAndBuild
    /// </summary>
    /// <summary>
    /// Polish rừng + terrain + lighting + SSAO rồi build (không chạy pass nặng khác).
    /// Batch: -executeMethod KimDongBuild.PolishForestVisualsAndBuild
    /// </summary>
    public static void PolishForestVisualsAndBuild()
    {
        KimDongForestPolish.Run();
        KimDongRoadBushDress.Run();
        KimDongTerrainStylize.Run();
        KimDongGraphicsPolish.Polish();
        KimDongSSAO.Enable();
        BuildWindows();
    }

    public static void ApplySsaoAndBuild()
    {
        KimDongSSAO.Enable();
        BuildWindows();
    }

    /// <summary>
    /// Chỉ chạy pass đa dạng hóa rừng rồi build (nhanh — không chạy lại toàn bộ pass nặng).
    /// Batch: -executeMethod KimDongBuild.PolishForestAndBuild
    /// </summary>
    public static void PolishForestAndBuild()
    {
        KimDongForestPolish.Run();
        BuildWindows();
    }

    /// <summary>
    /// Chỉ sơn lại mặt đất (stylized) rồi build — nhanh, không chạy lại pass nặng.
    /// Batch: -executeMethod KimDongBuild.StylizeTerrainAndBuild
    /// </summary>
    public static void StylizeTerrainAndBuild()
    {
        KimDongTerrainStylize.Run();
        BuildWindows();
    }

    /// <summary>
    /// AAA env compose trên Terrain hiện có rồi build — không MapComplete, không đụng gameplay.
    /// Batch: -executeMethod KimDongBuild.EnvComposeAndBuild
    /// </summary>
    public static void EnvComposeAndBuild()
    {
        KimDongEnvCompose.Run();
        BuildWindows();
    }

    /// <summary>
    /// Đồng bộ model từ D:\Model (MapComplete + Player FromUser) rồi build EXE.
    /// Batch: -executeMethod KimDongBuild.BuildWithUserModels
    /// </summary>
    public static void BuildWithUserModels()
    {
        KimDongMapComplete.Run();
        KimDongPlaythroughSetup.Setup();
        KimDongCourierSetup.Setup();
        KimDongGuardSetup.Setup();
        BuildWindows();
    }

    public static void BuildWindows()
    {
        string projectRoot = Directory.GetParent(Application.dataPath)!.FullName;
        string outDirAbs = Path.Combine(projectRoot, OutDir);
        Directory.CreateDirectory(outDirAbs);
        string exePath = Path.Combine(outDirAbs, ExeName);

        var opts = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = exePath,
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.None, // release (không phải development) -> nhanh nhất
        };

        Debug.Log($"[KimDongBuild] START -> {exePath}");
        BuildReport report = BuildPipeline.BuildPlayer(opts);
        BuildSummary s = report.summary;

        Debug.Log(
            $"[KimDongBuild] RESULT={s.result} | time={s.totalTime} | size={s.totalSize / (1024 * 1024)} MB | " +
            $"errors={s.totalErrors} | warnings={s.totalWarnings} | out={s.outputPath}");

        if (s.result == BuildResult.Succeeded)
        {
            Debug.Log("[KimDongBuild] BUILD SUCCEEDED");
        }
        else
        {
            Debug.LogError("[KimDongBuild] BUILD FAILED");
        }
    }
}

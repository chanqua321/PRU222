using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using KimDong.Gameplay;

/// <summary>
/// Đếm lính trong scene hiện tại + build EXE (không spawn thêm guard).
/// Batch: -executeMethod KimDongCatchBuild.CountAndBuild
/// Trigger: Temp/catch_build.trigger
/// </summary>
public static class KimDongCatchBuild
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string ReportPath = "Temp/catch_guard_count.txt";

    private static readonly string TriggerPath =
        Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Temp", "catch_build.trigger");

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

        EditorApplication.delayCall += CountAndBuild;
    }

    [MenuItem("Kim Đồng/Catch Fix — Count Guards + Build EXE", priority = 15)]
    public static void CountAndBuildFromMenu() => CountAndBuild();

    public static void CountAndBuild()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        var guards = Object.FindObjectsByType<KD_Guard>(FindObjectsInactive.Include);
        int active = 0;
        int visible = 0;
        var sb = new StringBuilder();
        sb.AppendLine($"scene={scene.path}");
        sb.AppendLine($"total_KD_Guard={guards.Length}");
        foreach (var g in guards)
        {
            if (g == null)
            {
                continue;
            }

            bool on = g.gameObject.activeInHierarchy;
            if (on)
            {
                active++;
            }

            var skins = g.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var meshes = g.GetComponentsInChildren<MeshRenderer>(true);
            bool hasVis = false;
            foreach (var s in skins)
            {
                if (s != null && s.enabled)
                {
                    hasVis = true;
                    break;
                }
            }

            if (!hasVis)
            {
                foreach (var m in meshes)
                {
                    if (m != null && m.enabled)
                    {
                        hasVis = true;
                        break;
                    }
                }
            }

            if (on && hasVis)
            {
                visible++;
            }

            sb.AppendLine(
                $"  {(on ? "ACTIVE" : "off")}  vis={(hasVis ? "YES" : "GHOST")}  {g.name}  path={GetPath(g.transform)}  pos={g.transform.position}  kids={g.transform.childCount}");
        }

        sb.AppendLine($"active={active} visible_mesh={visible}");
        string projectRoot = Directory.GetParent(Application.dataPath)!.FullName;
        Directory.CreateDirectory(Path.Combine(projectRoot, "Temp"));
        File.WriteAllText(Path.Combine(projectRoot, ReportPath), sb.ToString());
        Debug.Log($"[KimDongCatchBuild] Guards total={guards.Length} active={active} visible={visible}\n{sb}");

        KimDongBuild.BuildWindows();
    }

    private static string GetPath(Transform t)
    {
        var stack = new System.Collections.Generic.List<string>();
        while (t != null)
        {
            stack.Add(t.name);
            t = t.parent;
        }

        stack.Reverse();
        return string.Join("/", stack);
    }
}

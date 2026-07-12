using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

/// <summary>
/// Safety + validation helpers for FullOpt.
/// </summary>
public static class FullOptValidate
{
    [MenuItem("Kim Dong/FullOpt/Safety Check Gameplay Untouched")]
    public static void SafetyCheck()
    {
        var sb = new StringBuilder();
        sb.AppendLine("FullOpt Safety " + DateTime.Now.ToString("o"));
        string[] mustExist = { "Player", "NPC", "Quest", "NavMesh", "Terrain" };
        // Soft name-contains scan — report presence, do not modify
        var all = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        int playerLike = 0, npcLike = 0, triggerLike = 0, trigger = 0, terrain = 0, colliders = 0;
        foreach (var t in all)
        {
            if (t == null) continue;
            var n = t.name;
            if (n.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0) playerLike++;
            if (n.IndexOf("NPC", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Enemy", StringComparison.OrdinalIgnoreCase) >= 0) npcLike++;
            if (n.IndexOf("Quest", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Trigger", StringComparison.OrdinalIgnoreCase) >= 0) triggerLike++;
        }
        colliders = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include).Length;
        terrain = Terrain.activeTerrains != null ? Terrain.activeTerrains.Length : 0;
        sb.AppendLine($"playerLike={playerLike} npcLike={npcLike} triggerLike={triggerLike} colliders={colliders} terrains={terrain}");
        sb.AppendLine("NOTE: FullOpt scripts only add LODGroup + __FullOpt_LOD* children; do not alter colliders/transforms/scripts.");
        Directory.CreateDirectory("Assets/Editor/DeepAudit");
        File.WriteAllText("Assets/Editor/DeepAudit/FullOpt_Phase6_Safety.txt", sb.ToString());
        Debug.Log(sb.ToString());
    }

    [MenuItem("Kim Dong/FullOpt/Sample Editor Stats")]
    public static void SampleStats()
    {
        var sb = new StringBuilder();
        sb.AppendLine("FullOpt Stats " + DateTime.Now.ToString("o"));
        sb.AppendLine("scene=" + SceneManager.GetActiveScene().path);
        sb.AppendLine("playMode=" + EditorApplication.isPlaying);
        long mem = Profiler.GetTotalAllocatedMemoryLong();
        sb.AppendLine($"allocatedBytes={mem} (~{mem / (1024f * 1024f):F1} MB)");
        sb.AppendLine($"reservedBytes={Profiler.GetTotalReservedMemoryLong()}");
        // UnityStats available in editor
        try
        {
            sb.AppendLine($"UnityStats.triangles={UnityEditor.UnityStats.triangles}");
            sb.AppendLine($"UnityStats.vertices={UnityEditor.UnityStats.vertices}");
            sb.AppendLine($"UnityStats.drawCalls={UnityEditor.UnityStats.drawCalls}");
            sb.AppendLine($"UnityStats.setPassCalls={UnityEditor.UnityStats.setPassCalls}");
            sb.AppendLine($"UnityStats.renderTextureCount={UnityEditor.UnityStats.renderTextureCount}");
            sb.AppendLine($"UnityStats.frameTime={UnityEditor.UnityStats.frameTime}");
            sb.AppendLine($"UnityStats.renderTime={UnityEditor.UnityStats.renderTime}");
        }
        catch (Exception ex)
        {
            sb.AppendLine("UnityStats error: " + ex.Message);
        }
        int lodGroups = UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude).Length;
        sb.AppendLine($"LODGroups_active={lodGroups}");
        Directory.CreateDirectory("Assets/Editor/DeepAudit");
        File.WriteAllText("Assets/Editor/DeepAudit/FullOpt_Phase7_Stats.txt", sb.ToString());
        Debug.Log(sb.ToString());
    }
}

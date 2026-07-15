using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// FullOpt UV-safe LOD assigner. Menu: Kim Dong/FullOpt/Assign Top20 LOD UVSafe
/// executeMethod: FullOptAssignLOD.AssignTop20
/// </summary>
public static class FullOptAssignLOD
{
    static readonly string[] Top20 = new[]
    {
        "Bush_Dense","Da","Bush_Highland","Cay","Bush_Stealth_A",
        "Bush_Thick","Bush_Stealth_B","Bamboo_Grove","Ancient_Tree","Village_Prop_C",
        "Bush_Tangle","RockyOutcrop","Village_Prop_E","RockFormation","Village_Prop_F",
        "StumpsRocksBamboo","Village_Prop_D","Village_Prop_B","Riverbank_Modular","Nung_Stilt_House"
    };

    const string LodRoot = "Assets/Models/Generated/LOD_UVSafe";
    const string ReportDir = "Assets/Editor/DeepAudit";
    const string MarkerChild = "__FullOpt_LOD";

    [MenuItem("Kim Dong/FullOpt/Assign Top20 LOD UVSafe")]
    public static void AssignTop20()
    {
        Run(Top20.Length);
    }

    [MenuItem("Kim Dong/FullOpt/Assign Top10 LOD UVSafe")]
    public static void AssignTop10()
    {
        Run(10);
    }

    public static void AssignTop20Cli()
    {
        Run(20);
    }

    public static void AssignTop10Cli()
    {
        Run(10);
    }

    static void Run(int count)
    {
        var scenePath = "Assets/Scenes/Level1_Realistic.unity";
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var sb = new StringBuilder();
        sb.AppendLine("FullOptAssignLOD " + DateTime.Now.ToString("o"));
        sb.AppendLine("Scene=" + scene.path);
        DisableProximityStreamer(sb);

        int assigned = 0, skipped = 0, rolled = 0, uvFail = 0;
        var names = Top20.Take(count).Where(n =>
            n.IndexOf("Nung_Stilt", StringComparison.OrdinalIgnoreCase) < 0 &&
            n.IndexOf("Hen_House", StringComparison.OrdinalIgnoreCase) < 0).ToArray();
        sb.AppendLine("Skip hero houses: Nung_Stilt_House / Hen_House");
        foreach (var name in names)
        {
            try
            {
                var result = AssignOne(name, sb);
                if (result == "OK") assigned++;
                else if (result == "SKIP") skipped++;
                else if (result == "UVFAIL") { uvFail++; rolled++; }
                else if (result == "ROLLBACK") rolled++;
            }
            catch (Exception ex)
            {
                sb.AppendLine("EX " + name + ": " + ex.Message);
                rolled++;
            }
        }

        sb.AppendLine($"SUMMARY assigned={assigned} skipped={skipped} uvFail={uvFail} rolled={rolled}");
        Directory.CreateDirectory(ReportDir);
        File.WriteAllText(Path.Combine(ReportDir, "FullOpt_Phase2_Assign.txt"), sb.ToString());
        EditorSceneManager.MarkSceneDirty(scene);
        // Only save if we actually assigned something and no UV fails
        if (assigned > 0 && uvFail == 0)
        {
            EditorSceneManager.SaveScene(scene);
            sb.AppendLine("SCENE_SAVED=yes");
            File.WriteAllText(Path.Combine(ReportDir, "FullOpt_Phase2_Assign.txt"), sb.ToString());
        }
        else
        {
            sb.AppendLine("SCENE_SAVED=no (uvFail or nothing assigned)");
            File.WriteAllText(Path.Combine(ReportDir, "FullOpt_Phase2_Assign.txt"), sb.ToString());
        }
        AssetDatabase.Refresh();
        Debug.Log("[FullOptAssignLOD] Done. assigned=" + assigned + " uvFail=" + uvFail);
    }

    static void DisableProximityStreamer(StringBuilder sb)
    {
        var mbs = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include);
        foreach (var mb in mbs)
        {
            if (mb == null) continue;
            if (mb.GetType().Name.IndexOf("ProximityStreamer", StringComparison.OrdinalIgnoreCase) < 0) continue;
            sb.AppendLine($"ProximityStreamer {mb.gameObject.name} was enabled={mb.enabled}");
            mb.enabled = false;
        }
    }

    static Mesh LoadLodMesh(string meshName, int lod, StringBuilder sb)
    {
        var path = $"{LodRoot}/{meshName}/{meshName}_LOD{lod}.glb";
        var assets = AssetDatabase.LoadAllAssetsAtPath(path);
        Mesh best = null;
        int bestTris = -1;
        foreach (var a in assets)
        {
            if (a is Mesh m)
            {
                int t = m.triangles != null ? m.triangles.Length / 3 : 0;
                if (t > bestTris) { best = m; bestTris = t; }
            }
        }
        if (best == null)
        {
            sb.AppendLine($"MISS mesh {path}");
            return null;
        }
        int uv = best.uv != null ? best.uv.Length : 0;
        if (uv <= 0)
        {
            sb.AppendLine($"UVFAIL {path} uv0=0 tris={bestTris}");
            return null;
        }
        sb.AppendLine($"UVOK {meshName}_LOD{lod} tris={bestTris} uv0={uv} verts={best.vertexCount}");
        return best;
    }

    static string AssignOne(string meshName, StringBuilder sb)
    {
        var lod1 = LoadLodMesh(meshName, 1, sb);
        var lod2 = LoadLodMesh(meshName, 2, sb);
        if (lod1 == null || lod2 == null) return "UVFAIL";

        // Find MeshFilters whose sharedMesh name or asset path matches source mesh name
        var filters = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
        var targets = new List<MeshFilter>();
        foreach (var mf in filters)
        {
            if (mf == null || mf.sharedMesh == null) continue;
            // Skip our LOD helper children
            if (mf.gameObject.name.StartsWith(MarkerChild, StringComparison.Ordinal)) continue;
            var mn = mf.sharedMesh.name;
            // GLB imports often name mesh "Mesh_0" or meshName — also match via asset path
            var path = AssetDatabase.GetAssetPath(mf.sharedMesh);
            bool match = false;
            if (!string.IsNullOrEmpty(path) && path.IndexOf("/" + meshName + ".", StringComparison.OrdinalIgnoreCase) >= 0)
                match = true;
            else if (!string.IsNullOrEmpty(path) && path.IndexOf("/" + meshName + "/", StringComparison.OrdinalIgnoreCase) >= 0)
                match = true;
            else if (mn.Equals(meshName, StringComparison.OrdinalIgnoreCase) ||
                     mn.StartsWith(meshName + "_", StringComparison.OrdinalIgnoreCase))
                match = true;
            if (match) targets.Add(mf);
        }

        if (targets.Count == 0)
        {
            sb.AppendLine($"NO_TARGETS {meshName}");
            return "SKIP";
        }

        int wired = 0;
        foreach (var mf in targets)
        {
            // Keep original mesh on MeshFilter (LOD0 near camera) — do NOT replace with LOD0 glb unless needed
            var go = mf.gameObject;
            // Never LOD hero houses
            string pathGo = go.name;
            var p = go.transform;
            while (p != null) { pathGo = p.name + "/" + pathGo; p = p.parent; }
            if (pathGo.IndexOf("Nung_Stilt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                pathGo.IndexOf("Hen_House", StringComparison.OrdinalIgnoreCase) >= 0 ||
                pathGo.IndexOf("CanBo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                pathGo.IndexOf("ThapCanh", StringComparison.OrdinalIgnoreCase) >= 0 ||
                pathGo.IndexOf("ChoiCanh", StringComparison.OrdinalIgnoreCase) >= 0)
                continue;

            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) continue;

            // Idempotent: remove previous FullOpt LOD children
            var toKill = new List<GameObject>();
            for (int i = 0; i < go.transform.childCount; i++)
            {
                var c = go.transform.GetChild(i);
                if (c.name.StartsWith(MarkerChild, StringComparison.Ordinal))
                    toKill.Add(c.gameObject);
            }
            foreach (var k in toKill) UnityEngine.Object.DestroyImmediate(k);

            // Create LOD1 / LOD2 child renderers (same materials, local identity)
            var r0 = mr;
            var r1 = MakeLodChild(go, MarkerChild + "1", lod1, mr);
            var r2 = MakeLodChild(go, MarkerChild + "2", lod2, mr);

            var lodg = go.GetComponent<LODGroup>();
            if (lodg == null) lodg = Undo.AddComponent<LODGroup>(go);

            var lods = new LOD[3];
            // Aggressive enough that million-tri LOD0 is never used beyond ~20m for veg.
            lods[0] = new LOD(0.28f, new Renderer[] { r0 });
            lods[1] = new LOD(0.11f, new Renderer[] { r1 });
            lods[2] = new LOD(0.03f, new Renderer[] { r2 });
            lodg.SetLODs(lods);
            lodg.RecalculateBounds();
            lodg.fadeMode = LODFadeMode.None;
            lodg.animateCrossFading = false;
            wired++;
        }

        sb.AppendLine($"ASSIGNED {meshName} instances={wired}");
        return "OK";
    }

    static MeshRenderer MakeLodChild(GameObject parent, string childName, Mesh mesh, MeshRenderer src)
    {
        var child = new GameObject(childName);
        Undo.RegisterCreatedObjectUndo(child, "FullOpt LOD child");
        child.transform.SetParent(parent.transform, false);
        child.transform.localPosition = Vector3.zero;
        child.transform.localRotation = Quaternion.identity;
        child.transform.localScale = Vector3.one;
        child.layer = parent.layer;

        var mf = child.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = child.AddComponent<MeshRenderer>();
        mr.sharedMaterials = src.sharedMaterials;
        mr.shadowCastingMode = src.shadowCastingMode;
        mr.receiveShadows = src.receiveShadows;
        mr.lightProbeUsage = src.lightProbeUsage;
        mr.reflectionProbeUsage = src.reflectionProbeUsage;
        mr.allowOcclusionWhenDynamic = src.allowOcclusionWhenDynamic;
        mr.enabled = true;
        return mr;
    }
}

using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Restores original GLB meshes (with UVs) + materials for hero village buildings
/// after Decimated_Pass2 stripped UVs and left flat/magenta silhouettes.
/// Menu: Kim Dong / Restore Hero Building Meshes
/// </summary>
public static class KimDongRestoreHeroMeshes
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string ReportPath = "Assets/Editor/house_restore_report.txt";

    [MenuItem("Kim Dong/Restore Hero Building Meshes")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += Run;
            return;
        }

        var scene = SceneManager.GetActiveScene();
        if (!scene.path.Replace('\\', '/').EndsWith("Level1_Realistic.unity"))
        {
            var opened = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!opened.IsValid())
            {
                Debug.LogError("[RestoreHero] Failed to open " + ScenePath);
                return;
            }
        }

        var restoreMap = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            { "Nung_Stilt", "Assets/Models/MapComplete/Nung_Stilt_House.glb" },
            { "Hen_House", "Assets/Models/MapComplete/Hen_House.glb" },
            { "ThapCanh", "Assets/Models/Environment/ThapCanh.glb" },
            { "ChoiCanh", "Assets/Models/Environment/ChoiCanh.glb" },
            { "Outpost_Tent", "Assets/Models/MapComplete/Outpost_Tent.glb" },
            { "Outpost_Prop_B", "Assets/Models/MapComplete/Outpost_Prop_B.glb" },
            { "Outpost_Prop_C", "Assets/Models/MapComplete/Outpost_Prop_C.glb" },
            { "Outpost_Prop_A", "Assets/Models/MapComplete/Outpost_Prop_A.glb" },
            { "Outpost_OilDrum", "Assets/Models/MapComplete/Outpost_OilDrum.glb" },
        };

        var cacheMesh = new Dictionary<string, Mesh>();
        var cacheMats = new Dictionary<string, Material[]>();
        var sb = new StringBuilder();
        int restored = 0;
        int skipped = 0;

        var all = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var mf in all)
        {
            if (mf == null) continue;
            var go = mf.gameObject;
            string name = go.name;
            if (name.IndexOf("Distant_", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (name.IndexOf("Forest_Backdrop", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;

            string glb = null;
            foreach (var kv in restoreMap)
            {
                if (name.IndexOf(kv.Key, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    glb = kv.Value;
                    break;
                }
            }
            if (glb == null) continue;

            var curMesh = mf.sharedMesh;
            string mpath = curMesh != null ? AssetDatabase.GetAssetPath(curMesh) : "";
            bool needs = curMesh == null
                || curMesh.uv == null
                || curMesh.uv.Length == 0
                || mpath.IndexOf("Decimated", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (!needs)
            {
                skipped++;
                continue;
            }

            if (!cacheMesh.ContainsKey(glb))
                cacheMesh[glb] = LoadBestMesh(glb);
            if (!cacheMats.ContainsKey(glb))
                cacheMats[glb] = LoadMats(glb);

            Mesh newMesh = cacheMesh[glb];
            Material[] newMats = cacheMats[glb];
            if (newMesh == null)
            {
                sb.AppendLine("FAIL no mesh " + name + " " + glb);
                continue;
            }

            var mr = go.GetComponent<MeshRenderer>();
            float prevH = mr != null ? mr.bounds.size.y : 0f;
            float targetH = prevH > 0.01f ? prevH : newMesh.bounds.size.y;
            if (name.IndexOf("Nung_Stilt", System.StringComparison.OrdinalIgnoreCase) >= 0) targetH = 6.5f;
            else if (name.IndexOf("Hen_House", System.StringComparison.OrdinalIgnoreCase) >= 0) targetH = 3.4f;
            else if (name.IndexOf("ThapCanh", System.StringComparison.OrdinalIgnoreCase) >= 0) targetH = 10f;
            else if (name.IndexOf("ChoiCanh", System.StringComparison.OrdinalIgnoreCase) >= 0) targetH = 10f;

            Undo.RecordObject(mf, "restore mesh");
            if (mr != null) Undo.RecordObject(mr, "restore mats");
            Undo.RecordObject(go.transform, "restore scale");

            mf.sharedMesh = newMesh;
            if (mr != null && newMats != null && newMats.Length > 0)
                mr.sharedMaterials = newMats;

            float meshLocalH = Mathf.Max(1e-4f, newMesh.bounds.size.y);
            var tr = go.transform;
            float parentLossyY = tr.parent != null ? tr.parent.lossyScale.y : 1f;
            if (Mathf.Abs(parentLossyY) < 1e-5f) parentLossyY = 1f;
            float newLocal = (targetH / meshLocalH) / parentLossyY;
            tr.localScale = new Vector3(newLocal, newLocal, newLocal);

            var boxes = go.GetComponents<BoxCollider>();
            if (mr != null && boxes != null && boxes.Length > 0)
            {
                Bounds b = mr.bounds;
                foreach (var box in boxes)
                {
                    Undo.RecordObject(box, "sync box");
                    Vector3 localCenter = tr.InverseTransformPoint(b.center);
                    Vector3 localSize = tr.InverseTransformVector(b.size);
                    localSize = new Vector3(Mathf.Abs(localSize.x), Mathf.Abs(localSize.y), Mathf.Abs(localSize.z));
                    box.center = localCenter;
                    box.size = localSize;
                }
            }

            float newH = mr != null ? mr.bounds.size.y : 0f;
            int uvCount = newMesh.uv != null ? newMesh.uv.Length : 0;
            int triCount = newMesh.triangles.Length / 3;
            string texName = "NO";
            if (mr != null && mr.sharedMaterial != null && mr.sharedMaterial.HasProperty("baseColorTexture"))
            {
                var tex = mr.sharedMaterial.GetTexture("baseColorTexture");
                if (tex != null) texName = tex.name;
            }

            sb.AppendLine("OK " + name + " prevH=" + prevH.ToString("F2") + " newH=" + newH.ToString("F2")
                + " scale=" + newLocal.ToString("F3") + " tris=" + triCount + " uv0=" + uvCount + " tex=" + texName);
            restored++;
            EditorUtility.SetDirty(go);
        }

        // Backdrop: keep light P2 meshes; only ensure no magenta baseColorFactor
        int backdropFixed = 0;
        foreach (var mr in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mr == null) continue;
            string n = mr.gameObject.name;
            if (n.IndexOf("Distant_Mountains", System.StringComparison.OrdinalIgnoreCase) < 0
                && n.IndexOf("Forest_Backdrop", System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            var mat = mr.sharedMaterial;
            if (mat == null) continue;
            if (mat.HasProperty("baseColorFactor"))
            {
                Color c = mat.GetColor("baseColorFactor");
                if (c.r > 0.9f && c.g < 0.2f && c.b > 0.9f)
                {
                    // instance material so we don't mutate shared pink
                    var inst = new Material(mat);
                    Color earth = n.IndexOf("Forest", System.StringComparison.OrdinalIgnoreCase) >= 0
                        ? new Color(0.25f, 0.35f, 0.18f, 1f)
                        : new Color(0.45f, 0.42f, 0.38f, 1f);
                    inst.SetColor("baseColorFactor", earth);
                    Undo.RecordObject(mr, "fix backdrop color");
                    mr.sharedMaterial = inst;
                    backdropFixed++;
                }
            }
        }

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());

        sb.Insert(0, "restored=" + restored + " skipped=" + skipped + " backdropFixed=" + backdropFixed + "\n");
        File.WriteAllText(ReportPath, sb.ToString());
        AssetDatabase.Refresh();
        Debug.Log("[RestoreHero] " + sb.ToString());
    }

    private static Mesh LoadBestMesh(string glbPath)
    {
        var objs = AssetDatabase.LoadAllAssetsAtPath(glbPath);
        Mesh best = null;
        int bestTris = -1;
        if (objs == null) return null;
        foreach (var o in objs)
        {
            var m = o as Mesh;
            if (m == null) continue;
            int tcount = m.triangles != null ? m.triangles.Length / 3 : 0;
            if (tcount > bestTris)
            {
                bestTris = tcount;
                best = m;
            }
        }
        return best;
    }

    private static Material[] LoadMats(string glbPath)
    {
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
        if (root == null) return null;
        var mr = root.GetComponentInChildren<MeshRenderer>();
        return mr != null ? mr.sharedMaterials : null;
    }
}

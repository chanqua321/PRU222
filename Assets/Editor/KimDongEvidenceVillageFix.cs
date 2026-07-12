using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Evidence-driven village fix: restore MapComplete/Environment GLB meshes+materials
/// for uv0==0 renderers, disable placeholder primitives, bounds-snap floats.
/// Menu: Kim Dong / Evidence Village Fix
/// </summary>
public static class KimDongEvidenceVillageFix
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string ReportPath = "Assets/Editor/evidence_fix_report.txt";

    private static readonly Dictionary<string, string> RestoreMap = new Dictionary<string, string>
    {
        { "Bush_Stealth_A", "Assets/Models/MapComplete/Bush_Stealth_A.glb" },
        { "Bush_Stealth_B", "Assets/Models/MapComplete/Bush_Stealth_B.glb" },
        { "Bush_Highland", "Assets/Models/MapComplete/Bush_Highland.glb" },
        { "Bush_Dense", "Assets/Models/MapComplete/Bush_Dense.glb" },
        { "Bush_Thick", "Assets/Models/MapComplete/Bush_Thick.glb" },
        { "Bush_Tangle", "Assets/Models/MapComplete/Bush_Tangle.glb" },
        { "Bamboo_Grove", "Assets/Models/MapComplete/Bamboo_Grove.glb" },
        { "Ancient_Tree", "Assets/Models/MapComplete/Ancient_Tree.glb" },
        { "Village_Prop_A", "Assets/Models/MapComplete/Village_Prop_A.glb" },
        { "Village_Prop_B", "Assets/Models/MapComplete/Village_Prop_B.glb" },
        { "Village_Prop_C", "Assets/Models/MapComplete/Village_Prop_C.glb" },
        { "Village_Prop_D", "Assets/Models/MapComplete/Village_Prop_D.glb" },
        { "Village_Prop_E", "Assets/Models/MapComplete/Village_Prop_E.glb" },
        { "Village_Prop_F", "Assets/Models/MapComplete/Village_Prop_F.glb" },
        { "Village_Prop_G", "Assets/Models/MapComplete/Village_Prop_G.glb" },
        { "Village_Prop_H", "Assets/Models/MapComplete/Village_Prop_H.glb" },
        { "Outpost_Tent", "Assets/Models/MapComplete/Outpost_Tent.glb" },
        { "Outpost_Prop_A", "Assets/Models/MapComplete/Outpost_Prop_A.glb" },
        { "Outpost_Prop_B", "Assets/Models/MapComplete/Outpost_Prop_B.glb" },
        { "Outpost_Prop_C", "Assets/Models/MapComplete/Outpost_Prop_C.glb" },
        { "Outpost_OilDrum", "Assets/Models/MapComplete/Outpost_OilDrum.glb" },
        { "Forest_Backdrop", "Assets/Models/MapComplete/Forest_Backdrop.glb" },
        { "Distant_Mountains", "Assets/Models/MapComplete/Distant_Mountains.glb" },
        { "Ground_Path_Tile", "Assets/Models/MapComplete/Ground_Path_Tile.glb" },
        { "Riverbank_Modular", "Assets/Models/MapComplete/Riverbank_Modular.glb" },
        { "Riverbank_Curved", "Assets/Models/MapComplete/Riverbank_Curved.glb" },
        { "Nung_Stilt", "Assets/Models/MapComplete/Nung_Stilt_House.glb" },
        { "Hen_House", "Assets/Models/MapComplete/Hen_House.glb" },
        { "ThapCanh", "Assets/Models/Environment/ThapCanh.glb" },
        { "ChoiCanh", "Assets/Models/Environment/ChoiCanh.glb" },
        { "Cay", "Assets/Models/Environment/Cay.glb" },
        { "Da", "Assets/Models/Environment/Da.glb" },
        { "Thu", "Assets/Models/Props/Thu.glb" },
    };

    private static readonly HashSet<string> ProtectNameContains = new HashSet<string>
    {
        "Player_KimDong", "CanBo_GiaoLien", "SPAWN_KimDong", "EXTRACTION_BiaRung",
        "QUEST_NhatThuMat", "TUT_NupBui", "TUT_NguyTrangTrau", "TUT_LoiSuoiXoaMui",
        "DANGER_TramGac", "PatrolRoute_", "Guards_Real", "OpenWorldCamera",
        "Beacon", "WP_", "EXTRACTION_Zone", "Playthrough"
    };

    [MenuItem("Kim Dong/Evidence Village Fix", priority = 2)]
    public static void RunFromMenu() => Run();

    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += Run;
            return;
        }

        var scene = SceneManager.GetActiveScene();
        if (scene.path == null || !scene.path.Replace('\\', '/').EndsWith("Level1_Realistic.unity"))
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        Terrain terrain = Terrain.activeTerrain;
        if (terrain == null)
        {
            var ts = Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (ts.Length > 0) terrain = ts[0];
        }

        var cacheMesh = new Dictionary<string, Mesh>();
        var cacheMats = new Dictionary<string, Material[]>();
        var sb = new StringBuilder();
        int restored = 0, disabled = 0, snapped = 0, skipped = 0;

        // Village AABB from houses
        float minX = 9999f, maxX = -9999f, minZ = 9999f, maxZ = -9999f;
        var allR = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var r in allR)
        {
            string n = r.gameObject.name;
            if (n.IndexOf("Nung_Stilt", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Hen_House", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("ThapCanh", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("ChoiCanh", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var b = r.bounds;
                if (b.min.x < minX) minX = b.min.x;
                if (b.max.x > maxX) maxX = b.max.x;
                if (b.min.z < minZ) minZ = b.min.z;
                if (b.max.z > maxZ) maxZ = b.max.z;
            }
        }
        float margin = 55f;
        float vMinX = minX - margin, vMaxX = maxX + margin, vMinZ = minZ - margin, vMaxZ = maxZ + margin;
        sb.AppendLine("AABB " + vMinX.ToString("F1") + ".." + vMaxX.ToString("F1") + " x " + vMinZ.ToString("F1") + ".." + vMaxZ.ToString("F1"));

        Undo.IncrementCurrentGroup();
        int undo = Undo.GetCurrentGroup();

        // Pass 1: restore UV meshes
        var mfs = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var mf in mfs)
        {
            if (mf == null) continue;
            var go = mf.gameObject;
            if (IsProtected(go)) { skipped++; continue; }

            string n = go.name;
            string glb = MatchGlb(n);
            if (glb == null) continue;

            Mesh cur = mf.sharedMesh;
            int uv0 = (cur != null && cur.uv != null) ? cur.uv.Length : 0;
            string mpath = cur != null ? AssetDatabase.GetAssetPath(cur) : "";
            bool needs = cur == null || uv0 == 0
                || mpath.IndexOf("Decimated", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (!needs) continue;

            // prioritize village AABB; also restore backdrop keys even outside
            bool isBackdrop = n.IndexOf("Forest_Backdrop", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Distant_Mountains", System.StringComparison.OrdinalIgnoreCase) >= 0;
            var mr = go.GetComponent<MeshRenderer>();
            Bounds b = mr != null ? mr.bounds : new Bounds(go.transform.position, Vector3.one);
            bool inVillage = b.center.x >= vMinX && b.center.x <= vMaxX && b.center.z >= vMinZ && b.center.z <= vMaxZ;
            if (!inVillage && !isBackdrop) continue;

            if (!cacheMesh.ContainsKey(glb)) cacheMesh[glb] = LoadBestMesh(glb);
            if (!cacheMats.ContainsKey(glb)) cacheMats[glb] = LoadMats(glb);
            Mesh newMesh = cacheMesh[glb];
            Material[] newMats = cacheMats[glb];
            if (newMesh == null)
            {
                sb.AppendLine("FAIL_NO_MESH " + n + " " + glb);
                continue;
            }

            float prevH = mr != null ? mr.bounds.size.y : 0f;
            float targetH = prevH > 0.05f ? prevH : newMesh.bounds.size.y;
            if (n.IndexOf("Bush_Stealth", System.StringComparison.OrdinalIgnoreCase) >= 0)
                targetH = Mathf.Clamp(targetH, 0.85f, 1.15f);
            else if (n.IndexOf("Nung_Stilt", System.StringComparison.OrdinalIgnoreCase) >= 0)
                targetH = 7f;
            else if (n.IndexOf("Hen_House", System.StringComparison.OrdinalIgnoreCase) >= 0)
                targetH = 3.5f;
            else if (n.IndexOf("ThapCanh", System.StringComparison.OrdinalIgnoreCase) >= 0
                     || n.IndexOf("ChoiCanh", System.StringComparison.OrdinalIgnoreCase) >= 0)
                targetH = 10f;

            Undo.RecordObject(mf, "evidence restore mesh");
            if (mr != null) Undo.RecordObject(mr, "evidence restore mats");
            Undo.RecordObject(go.transform, "evidence restore scale");

            mf.sharedMesh = newMesh;
            if (mr != null && newMats != null && newMats.Length > 0)
                mr.sharedMaterials = newMats;

            float meshLocalH = Mathf.Max(1e-4f, newMesh.bounds.size.y);
            var tr = go.transform;
            float parentLossyY = tr.parent != null ? tr.parent.lossyScale.y : 1f;
            if (Mathf.Abs(parentLossyY) < 1e-5f) parentLossyY = 1f;
            float newLocal = (targetH / meshLocalH) / parentLossyY;
            // keep XZ ratio if non-uniform
            Vector3 ls = tr.localScale;
            float ratioX = Mathf.Abs(ls.y) > 1e-5f ? ls.x / ls.y : 1f;
            float ratioZ = Mathf.Abs(ls.y) > 1e-5f ? ls.z / ls.y : 1f;
            tr.localScale = new Vector3(newLocal * ratioX, newLocal, newLocal * ratioZ);

            float newH = mr != null ? mr.bounds.size.y : 0f;
            int newUv = newMesh.uv != null ? newMesh.uv.Length : 0;
            sb.AppendLine("RESTORE " + n + " prevH=" + prevH.ToString("F2") + " newH=" + newH.ToString("F2")
                + " uv0=" + newUv + " from=" + glb);
            restored++;
            EditorUtility.SetDirty(go);
        }

        // Pass 2: disable placeholder primitives (not gameplay)
        foreach (var mf in mfs)
        {
            if (mf == null || mf.sharedMesh == null) continue;
            var go = mf.gameObject;
            if (!go.activeInHierarchy) continue;
            if (IsProtected(go)) continue;
            string mn = mf.sharedMesh.name;
            bool prim = mn == "Cube" || mn == "Cylinder" || mn == "Capsule" || mn == "Sphere" || mn == "Quad" || mn == "Plane";
            if (!prim) continue;

            string n = go.name;
            bool kill =
                n.IndexOf("TallGrass", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Reed", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("BambooBasket", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("FallenLog", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Foam", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("MCP_TreeBase", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("MCP_Bush", System.StringComparison.OrdinalIgnoreCase) >= 0
                || (n.IndexOf("Branch", System.StringComparison.OrdinalIgnoreCase) >= 0 && mn == "Cylinder");

            // also kill large non-beacon cylinders near village with no matching GLB name
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null || !mr.enabled) continue;
            Bounds b = mr.bounds;
            bool inVillage = b.center.x >= vMinX && b.center.x <= vMaxX && b.center.z >= vMinZ && b.center.z <= vMaxZ;
            if (!inVillage && !kill) continue;

            if (!kill)
            {
                // generic: Cube/Cylinder dressing under LiveEnv / EnvCompose / MCP_Village
                string path = GetPath(go.transform);
                if (path.IndexOf("LiveEnvPass", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || path.IndexOf("EnvCompose", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || path.IndexOf("MCP_Village", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || path.IndexOf("MCP_Brief", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || path.IndexOf("ChiTiet_NenRung", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (n.IndexOf("Beacon", System.StringComparison.OrdinalIgnoreCase) < 0
                        && n.IndexOf("Flame", System.StringComparison.OrdinalIgnoreCase) < 0)
                        kill = true;
                }
            }

            if (!kill) continue;
            Undo.RecordObject(go, "disable placeholder");
            go.SetActive(false);
            disabled++;
            sb.AppendLine("DISABLE_PRIM " + GetPath(go.transform) + " mesh=" + mn);
            EditorUtility.SetDirty(go);
        }

        // Pass 3: bounds-snap floating env objects in village
        if (terrain != null)
        {
            foreach (var r in allR)
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                if (!(r is MeshRenderer)) continue;
                if (IsProtected(r.gameObject)) continue;
                string n = r.gameObject.name;
                bool env =
                    n.IndexOf("Bush_", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Bamboo", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Ancient_Tree", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Cay", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Da", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Village_Prop", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Outpost_", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Nung_Stilt", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Hen_House", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("ThapCanh", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("ChoiCanh", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("TreeBase", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Thu", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Rock", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!env) continue;

                Bounds b = r.bounds;
                bool inVillage = b.center.x >= vMinX && b.center.x <= vMaxX && b.center.z >= vMinZ && b.center.z <= vMaxZ;
                if (!inVillage) continue;

                float ty = terrain.SampleHeight(new Vector3(b.center.x, 0, b.center.z)) + terrain.transform.position.y;
                float gap = b.min.y - ty;
                if (gap <= 0.05f && gap >= -2f) continue; // already touching or mildly sunk
                if (gap < -2f) continue; // deeply buried — leave

                var tr = r.transform;
                Undo.RecordObject(tr, "bounds snap");
                Vector3 p = tr.position;
                p.y -= gap; // move so bounds.min.y == terrainY
                tr.position = p;
                snapped++;
                sb.AppendLine("SNAP " + n + " gapWas=" + gap.ToString("F3") + " -> y=" + p.y.ToString("F3"));
                EditorUtility.SetDirty(tr);
            }
        }

        // Force LOD groups in village to prefer restored LOD0 if higher LODs still broken
        var lods = Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int lodFixed = 0;
        foreach (var lg in lods)
        {
            if (lg == null) continue;
            var b = lg.GetComponentInChildren<Renderer>();
            if (b == null) continue;
            Bounds bb = b.bounds;
            bool inVillage = bb.center.x >= vMinX && bb.center.x <= vMaxX && bb.center.z >= vMinZ && bb.center.z <= vMaxZ;
            if (!inVillage) continue;
            var lodArr = lg.GetLODs();
            if (lodArr == null || lodArr.Length < 2) continue;
            bool higherBroken = false;
            for (int i = 1; i < lodArr.Length; i++)
            {
                foreach (var rr in lodArr[i].renderers)
                {
                    if (rr == null) continue;
                    var mf = rr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    int uv = mf.sharedMesh.uv != null ? mf.sharedMesh.uv.Length : 0;
                    string mp = AssetDatabase.GetAssetPath(mf.sharedMesh);
                    if (uv == 0 || mp.IndexOf("Decimated", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        higherBroken = true;
                        rr.enabled = false;
                    }
                }
            }
            if (higherBroken)
            {
                // ensure LOD0 enabled
                foreach (var rr in lodArr[0].renderers)
                    if (rr != null) rr.enabled = true;
                lodFixed++;
            }
        }

        Undo.CollapseUndoOperations(undo);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());

        sb.Insert(0, "restored=" + restored + " disabled=" + disabled + " snapped=" + snapped
            + " lodFixed=" + lodFixed + " skippedProtect=" + skipped + "\n");
        File.WriteAllText(ReportPath, sb.ToString());
        AssetDatabase.Refresh();
        Debug.Log("[EvidenceVillageFix] " + sb.ToString().Substring(0, Mathf.Min(2000, sb.Length)));
    }

    private static bool IsProtected(GameObject go)
    {
        string path = GetPath(go.transform);
        foreach (var p in ProtectNameContains)
        {
            if (path.IndexOf(p, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static string MatchGlb(string name)
    {
        // longest key first
        string best = null;
        int bestLen = -1;
        foreach (var kv in RestoreMap)
        {
            if (name.IndexOf(kv.Key, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (kv.Key.Length > bestLen)
                {
                    bestLen = kv.Key.Length;
                    best = kv.Value;
                }
            }
        }
        // avoid matching "Da" inside unrelated names like "Danger" — already protected
        if (best != null && best.EndsWith("Da.glb"))
        {
            // require name starts with Da or contains Da_ or == Da
            if (!(name == "Da" || name.StartsWith("Da_") || name.StartsWith("Da ")
                  || name.IndexOf("Da_P2", System.StringComparison.OrdinalIgnoreCase) >= 0
                  || name.IndexOf("/Da", System.StringComparison.OrdinalIgnoreCase) >= 0
                  || System.Text.RegularExpressions.Regex.IsMatch(name, @"^Da($|_| )")))
            {
                // still allow exact component names used in scene like "Da" or "Da_12_3"
                if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^Da([_ ].*)?$"))
                    return null;
            }
        }
        if (best != null && best.EndsWith("Cay.glb"))
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^Cay([_ ].*)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                && name.IndexOf("Cay_", System.StringComparison.OrdinalIgnoreCase) < 0
                && name != "Cay")
            {
                // MCP names containing Cay ok if starts with Cay
                if (!name.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase))
                    return null;
            }
        }
        return best;
    }

    private static string GetPath(Transform t)
    {
        string p = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            p = t.name + "/" + p;
        }
        return p;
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

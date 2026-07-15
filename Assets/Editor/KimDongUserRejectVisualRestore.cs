using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// User-reject visual restore: textured trees/stealth, buffalo mats, snap sunk foliage,
/// shrink/disable giant flute props, kill maxLOD=2 blobs, disable ProximityStreamer.
/// Menu: Kim Dong / User Reject Visual Restore
/// </summary>
public static class KimDongUserRejectVisualRestore
{
    const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    const string ReportPath = "Assets/Editor/DeepAudit/UserReject_VisualRestore_Report.txt";
    const string ShotDir = "Assets/Screenshots";
    const float LodBias = 1.1f;
    const int MaxLodLevel = 0;
    const float FoliageOffset = 0.04f;

    static readonly Dictionary<string, string> MeshRestore = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "Bush_Stealth_A", "Assets/Models/MapComplete/Bush_Stealth_A.glb" },
        { "Bush_Stealth_B", "Assets/Models/MapComplete/Bush_Stealth_B.glb" },
        { "Bush_Highland", "Assets/Models/MapComplete/Bush_Highland.glb" },
        { "Bush_Dense", "Assets/Models/MapComplete/Bush_Dense.glb" },
        { "Bush_Thick", "Assets/Models/MapComplete/Bush_Thick.glb" },
        { "Bush_Tangle", "Assets/Models/MapComplete/Bush_Tangle.glb" },
        { "Bamboo_Grove", "Assets/Models/MapComplete/Bamboo_Grove.glb" },
        { "Ancient_Tree", "Assets/Models/MapComplete/Ancient_Tree.glb" },
        { "Cay", "Assets/Models/Environment/Cay.glb" },
        { "Buffalo", "Assets/Models/MapComplete/Buffalo.glb" },
        { "Trau", "Assets/Models/MapComplete/Buffalo.glb" },
    };

    static StringBuilder _sb;
    static Dictionary<string, Mesh> _meshCache;
    static Dictionary<string, Material[]> _matCache;

    [MenuItem("Kim Dong/User Reject Visual Restore", priority = 1)]
    public static void RunFromMenu() => Run();

    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += Run;
            return;
        }

        _sb = new StringBuilder();
        _sb.AppendLine("=== USER REJECT VISUAL RESTORE ===");
        _sb.AppendLine(DateTime.Now.ToString("o"));
        _meshCache = new Dictionary<string, Mesh>();
        _matCache = new Dictionary<string, Material[]>();

        var scene = SceneManager.GetActiveScene();
        if (scene.path == null || !scene.path.Replace('\\', '/').EndsWith("Level1_Realistic.unity"))
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        Directory.CreateDirectory(ShotDir);
        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));

        Undo.IncrementCurrentGroup();
        int undo = Undo.GetCurrentGroup();

        DisableProximityStreamer();
        ApplyLodQuality();
        int matsTrees = RestoreFoliageMeshesAndMats();
        int buffalo = RestoreBuffalo();
        int stealth = FixHideBushCluster();
        int canbo = ForceEnableRenderers("CanBo");
        int snapped = SnapAllFoliage();
        int giants = FixGiantProps();
        SoftenNearLodGroups();

        Undo.CollapseUndoOperations(undo);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        _sb.AppendLine("SCENE_SAVED=yes");

        CaptureShots();

        _sb.AppendLine("--- SUMMARY ---");
        _sb.AppendLine("foliageRestored=" + matsTrees);
        _sb.AppendLine("buffaloFixed=" + buffalo);
        _sb.AppendLine("stealthFixed=" + stealth);
        _sb.AppendLine("canboEnabled=" + canbo);
        _sb.AppendLine("foliageSnapped=" + snapped);
        _sb.AppendLine("giantsFixed=" + giants);
        _sb.AppendLine("lodBias=" + QualitySettings.lodBias);
        _sb.AppendLine("maximumLODLevel=" + QualitySettings.maximumLODLevel);

        File.WriteAllText(ReportPath, _sb.ToString());
        AssetDatabase.Refresh();
        Debug.Log("<color=#7CFC00>[UserRejectRestore] DONE — see " + ReportPath + "</color>");
    }

    static void DisableProximityStreamer()
    {
        int n = 0;
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            if (mb.GetType().Name.IndexOf("ProximityStreamer", StringComparison.OrdinalIgnoreCase) < 0) continue;
            Undo.RecordObject(mb, "disable ProximityStreamer");
            mb.enabled = false;
            n++;
            _sb.AppendLine("ProximityStreamer '" + mb.gameObject.name + "' enabled=False");
        }
        if (n == 0) _sb.AppendLine("ProximityStreamer none found");
    }

    static void ApplyLodQuality()
    {
        QualitySettings.lodBias = LodBias;
        QualitySettings.maximumLODLevel = MaxLodLevel;
        _sb.AppendLine("QualitySettings.lodBias=" + LodBias);
        _sb.AppendLine("QualitySettings.maximumLODLevel=" + MaxLodLevel);

        // Best-effort patch ProjectSettings/QualitySettings.asset High tier
        try
        {
            string qpath = "ProjectSettings/QualitySettings.asset";
            if (File.Exists(qpath))
            {
                var lines = File.ReadAllLines(qpath);
                bool inHigh = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string t = lines[i];
                    if (t.Contains("m_Name: High") || t.Trim() == "High:")
                        inHigh = true;
                    if (inHigh && t.TrimStart().StartsWith("lodBias:", StringComparison.Ordinal))
                        lines[i] = "    lodBias: " + LodBias.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                    if (inHigh && t.TrimStart().StartsWith("maximumLODLevel:", StringComparison.Ordinal))
                        lines[i] = "    maximumLODLevel: " + MaxLodLevel;
                }
                File.WriteAllLines(qpath, lines);
                _sb.AppendLine("QualitySettings.asset patched (best-effort)");
            }
        }
        catch (Exception ex)
        {
            _sb.AppendLine("Quality patch warn: " + ex.Message);
        }
    }

    static int RestoreFoliageMeshesAndMats()
    {
        int n = 0;
        var player = GameObject.Find("Player_KimDong");
        Vector3 focus = player != null ? player.transform.position : new Vector3(18f, 2.5f, 8f);
        // Village / path focus also covers Trau / NupBui
        Vector3[] foci = {
            focus,
            new Vector3(26f, 3f, -2f),
            new Vector3(44f, 3f, -4f),
            new Vector3(10f, 3f, 10f),
        };

        var mfs = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var mf in mfs)
        {
            if (mf == null) continue;
            var go = mf.gameObject;
            if (IsProtectedCharacter(go)) continue;

            string path = GetPath(go.transform);
            string key = MatchKey(go.name);
            if (key == null) key = MatchKey(path);
            if (key == null) continue;

            // Never slam full GLB onto LOD1/LOD2 children — maxLOD=0 hides them.
            // Only restore LOD0 / root / non-__FullOpt_LOD* renderers.
            string nlow = go.name;
            bool isHigherLodChild =
                nlow.IndexOf("__FullOpt_LOD1", StringComparison.OrdinalIgnoreCase) >= 0
                || nlow.IndexOf("__FullOpt_LOD2", StringComparison.OrdinalIgnoreCase) >= 0
                || nlow.IndexOf("__FinalSafe_LOD1", StringComparison.OrdinalIgnoreCase) >= 0
                || nlow.IndexOf("__FinalSafe_LOD2", StringComparison.OrdinalIgnoreCase) >= 0
                || nlow.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase)
                || nlow.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase)
                || path.IndexOf("/__FullOpt_LOD1", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("/__FullOpt_LOD2", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isHigherLodChild)
            {
                // Ensure materials aren't DualFix green on higher LODs either (in case maxLOD slips)
                var mrHi = go.GetComponent<MeshRenderer>();
                if (mrHi != null && mrHi.sharedMaterial != null)
                {
                    string mp = AssetDatabase.GetAssetPath(mrHi.sharedMaterial);
                    if (mp.IndexOf("DualFix", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Material[] wantMatsHi = GetMats(MeshRestore[key]);
                        if (wantMatsHi != null && wantMatsHi.Length > 0)
                        {
                            Undo.RecordObject(mrHi, "fix DualFix on higher LOD");
                            mrHi.sharedMaterials = wantMatsHi;
                            n++;
                        }
                    }
                }
                continue;
            }

            bool priority =
                key.StartsWith("Bush_Stealth", StringComparison.OrdinalIgnoreCase)
                || key.Equals("Ancient_Tree", StringComparison.OrdinalIgnoreCase)
                || key.Equals("Bamboo_Grove", StringComparison.OrdinalIgnoreCase)
                || key.Equals("Cay", StringComparison.OrdinalIgnoreCase)
                || key.Equals("Bush_Thick", StringComparison.OrdinalIgnoreCase);
            float d = MinDist(go.transform.position, foci);
            if (priority) { if (d > 120f) continue; }
            else { if (d > 70f) continue; }

            string glb = MeshRestore[key];
            Mesh want = GetMesh(glb);
            Material[] wantMats = GetMats(glb);
            if (want == null) continue;

            string curPath = mf.sharedMesh != null ? AssetDatabase.GetAssetPath(mf.sharedMesh) : "";
            bool onLod2 = curPath.IndexOf("LOD2", StringComparison.OrdinalIgnoreCase) >= 0
                          || curPath.IndexOf("_LOD2", StringComparison.OrdinalIgnoreCase) >= 0;
            bool onUvSafe = curPath.IndexOf("LOD_UVSafe", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isDualFixMat = false;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mr.sharedMaterial != null)
            {
                string mp = AssetDatabase.GetAssetPath(mr.sharedMaterial);
                if (mp.IndexOf("DualFix", StringComparison.OrdinalIgnoreCase) >= 0) isDualFixMat = true;
                if (priority && key.IndexOf("Bush_Stealth", StringComparison.OrdinalIgnoreCase) < 0
                    && mp.IndexOf("Bush_Stealth", StringComparison.OrdinalIgnoreCase) >= 0)
                    isDualFixMat = true;
            }

            bool needs = onLod2 || onUvSafe || isDualFixMat || mf.sharedMesh == null
                         || (mf.sharedMesh.uv == null || mf.sharedMesh.uv.Length == 0)
                         || curPath.IndexOf("Decimated", StringComparison.OrdinalIgnoreCase) >= 0;

            if (!needs && priority && mr != null)
            {
                string mp = mr.sharedMaterial != null ? AssetDatabase.GetAssetPath(mr.sharedMaterial) : "";
                if (mp.IndexOf(glb, StringComparison.OrdinalIgnoreCase) < 0 && !string.IsNullOrEmpty(mp))
                    needs = true;
                if (mp.IndexOf("DualFix", StringComparison.OrdinalIgnoreCase) >= 0)
                    needs = true;
            }
            // Prefer MapComplete/Environment original even when already present but DualFix-tinted
            if (!needs && priority && (curPath.IndexOf("MapComplete", StringComparison.OrdinalIgnoreCase) < 0
                && curPath.IndexOf("Environment", StringComparison.OrdinalIgnoreCase) < 0))
                needs = true;

            if (!needs) continue;

            Undo.RecordObject(mf, "restore foliage mesh");
            if (mr != null) Undo.RecordObject(mr, "restore foliage mat");
            mf.sharedMesh = want;
            if (mr != null && wantMats != null && wantMats.Length > 0)
                mr.sharedMaterials = wantMats;
            if (mr != null)
            {
                mr.enabled = true;
                mr.forceRenderingOff = false;
            }
            go.SetActive(true);
            n++;
            EditorUtility.SetDirty(go);
        }

        // Force LOD0 on foliage LODGroups near focus
        int lodForced = 0;
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (lg == null) continue;
            string path = GetPath(lg.transform);
            if (!IsFoliagePath(path)) continue;
            float d = MinDist(lg.transform.position, foci);
            if (d > 90f) continue;

            var lods = lg.GetLODs();
            if (lods == null || lods.Length == 0) continue;

            // Soften thresholds so LOD0 holds longer; disable broken higher LODs visually via ForceLOD(0)
            for (int i = 0; i < lods.Length; i++)
            {
                float thr = i == 0 ? 0.55f : (i == 1 ? 0.18f : 0.04f);
                var L = lods[i];
                L.screenRelativeTransitionHeight = thr;
                if (L.renderers != null)
                {
                    foreach (var r in L.renderers)
                    {
                        if (r == null) continue;
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf == null) continue;
                        string key = MatchKey(r.gameObject.name) ?? MatchKey(path);
                        if (key == null || !MeshRestore.ContainsKey(key)) continue;
                        // Put original textured mesh on LOD0 always
                        if (i == 0)
                        {
                            string glb = MeshRestore[key];
                            Mesh want = GetMesh(glb);
                            Material[] wantMats = GetMats(glb);
                            if (want != null)
                            {
                                Undo.RecordObject(mf, "lod0 mesh");
                                mf.sharedMesh = want;
                                var mr = r as MeshRenderer;
                                if (mr != null && wantMats != null)
                                {
                                    Undo.RecordObject(mr, "lod0 mat");
                                    mr.sharedMaterials = wantMats;
                                }
                            }
                        }
                        r.enabled = true;
                    }
                }
                lods[i] = L;
            }
            Undo.RecordObject(lg, "soften LOD");
            lg.SetLODs(lods);
            lg.ForceLOD(0);
            lodForced++;
            EditorUtility.SetDirty(lg);
        }

        _sb.AppendLine("foliage mesh/mat restores=" + n + " lodForce0=" + lodForced);
        return n;
    }

    static int RestoreBuffalo()
    {
        int n = 0;
        Mesh mesh = GetMesh("Assets/Models/MapComplete/Buffalo.glb");
        Material[] mats = GetMats("Assets/Models/MapComplete/Buffalo.glb");
        // Fallback Trau.glb mats if Buffalo mats missing
        if (mats == null || mats.Length == 0)
            mats = GetMats("Assets/Models/Props/Trau.glb");
        if (mesh == null && File.Exists("Assets/Models/Props/Trau.glb"))
            mesh = GetMesh("Assets/Models/Props/Trau.glb");

        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t == null) continue;
            string name = t.name;
            bool hit = name.Equals("Trau", StringComparison.OrdinalIgnoreCase)
                       || name.StartsWith("Buffalo", StringComparison.OrdinalIgnoreCase)
                       || name.IndexOf("Buffalo_", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!hit) continue;

            // Prefer root with MeshFilter
            var mfs = t.GetComponentsInChildren<MeshFilter>(true);
            if (mfs == null || mfs.Length == 0) continue;

            t.gameObject.SetActive(true);
            foreach (var mf in mfs)
            {
                if (mf == null) continue;
                Undo.RecordObject(mf, "buffalo mesh");
                if (mesh != null) mf.sharedMesh = mesh;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    Undo.RecordObject(mr, "buffalo mat");
                    if (mats != null && mats.Length > 0) mr.sharedMaterials = mats;
                    mr.enabled = true;
                    mr.forceRenderingOff = false;
                }
                mf.gameObject.SetActive(true);
            }
            // Snap buffalo to terrain by bounds
            Renderer[] rs = t.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                Terrain terr = Terrain.activeTerrain;
                if (terr != null)
                {
                    float gy = terr.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) + terr.transform.position.y;
                    float dy = gy - b.min.y + 0.02f;
                    if (Mathf.Abs(dy) > 0.02f)
                    {
                        Undo.RecordObject(t, "buffalo snap");
                        t.position += new Vector3(0f, dy, 0f);
                    }
                }
            }
            n++;
            _sb.AppendLine("BUFFALO restore " + GetPath(t) + " pos=" + t.position);
            EditorUtility.SetDirty(t.gameObject);
        }
        _sb.AppendLine("buffaloFixed=" + n);
        return n;
    }

    static int FixHideBushCluster()
    {
        int n = 0;
        GameObject marker = GameObject.Find("TUT_NupBui");
        Vector3 mpos = marker != null ? marker.transform.position : new Vector3(26f, 0f, -2f);
        Terrain terr = Terrain.activeTerrain;
        float gy = terr != null
            ? terr.SampleHeight(new Vector3(mpos.x, 0f, mpos.z)) + terr.transform.position.y
            : 3f;

        GameObject group = GameObject.Find("HideBush_NupBui");
        Mesh stealthMesh = GetMesh("Assets/Models/MapComplete/Bush_Stealth_A.glb");
        Material[] stealthMats = GetMats("Assets/Models/MapComplete/Bush_Stealth_A.glb");
        Mesh stealthMeshB = GetMesh("Assets/Models/MapComplete/Bush_Stealth_B.glb");
        Material[] stealthMatsB = GetMats("Assets/Models/MapComplete/Bush_Stealth_B.glb");

        if (group == null)
        {
            group = new GameObject("HideBush_NupBui");
            group.transform.position = new Vector3(mpos.x, gy, mpos.z);
            _sb.AppendLine("created HideBush_NupBui");
        }
        else
        {
            group.SetActive(true);
        }

        // Restore / enable existing children
        var mfs = group.GetComponentsInChildren<MeshFilter>(true);
        if (mfs.Length == 0)
        {
            // Spawn a few stealth bushes
            Vector2[] offs = {
                new Vector2(0f, 0f), new Vector2(1.2f, 0.5f),
                new Vector2(-1.0f, 0.8f), new Vector2(0.5f, -1.1f),
            };
            for (int i = 0; i < offs.Length; i++)
            {
                bool useB = (i % 2) == 1;
                var go = new GameObject(useB ? "Bush_Stealth_B_Hide" : "Bush_Stealth_A_Hide");
                go.transform.SetParent(group.transform, false);
                go.transform.position = new Vector3(mpos.x + offs[i].x, gy, mpos.z + offs[i].y);
                var mf = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mf.sharedMesh = useB && stealthMeshB != null ? stealthMeshB : stealthMesh;
                mr.sharedMaterials = useB && stealthMatsB != null ? stealthMatsB : stealthMats;
                ScaleToHeight(go.transform, mf, mr, UnityEngine.Random.Range(1.0f, 1.3f));
                SnapRenderer(go.transform, mr, terr, FoliageOffset);
                n++;
            }
        }
        else
        {
            int idx = 0;
            foreach (var mf in mfs)
            {
                if (mf == null) continue;
                bool useB = (idx++ % 2) == 1;
                Undo.RecordObject(mf, "stealth mesh");
                mf.sharedMesh = useB && stealthMeshB != null ? stealthMeshB : stealthMesh;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    Undo.RecordObject(mr, "stealth mat");
                    mr.sharedMaterials = useB && stealthMatsB != null ? stealthMatsB : stealthMats;
                    mr.enabled = true;
                    mr.forceRenderingOff = false;
                }
                mf.gameObject.SetActive(true);
                // Remove LOD children forcing blobs — keep this renderer
                var lg = mf.GetComponentInParent<LODGroup>();
                if (lg != null) lg.ForceLOD(0);
                ScaleToHeight(mf.transform, mf, mr, Mathf.Clamp(mr != null ? mr.bounds.size.y : 1.15f, 1.0f, 1.3f));
                if (mr != null) SnapRenderer(GetSnapRoot(mf.transform, group.transform), mr, terr, FoliageOffset);
                n++;
            }
        }

        // Also restore any Bush_Stealth near marker (within 6m)
        foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r == null) continue;
            string path = GetPath(r.transform);
            if (path.IndexOf("Bush_Stealth", StringComparison.OrdinalIgnoreCase) < 0) continue;
            float dx = r.bounds.center.x - mpos.x;
            float dz = r.bounds.center.z - mpos.z;
            if (dx * dx + dz * dz > 36f) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null) continue;
            bool useB = path.IndexOf("Bush_Stealth_B", StringComparison.OrdinalIgnoreCase) >= 0;
            Undo.RecordObject(mf, "near stealth mesh");
            Undo.RecordObject(r, "near stealth mat");
            mf.sharedMesh = useB && stealthMeshB != null ? stealthMeshB : stealthMesh;
            r.sharedMaterials = useB && stealthMatsB != null ? stealthMatsB : stealthMats;
            r.enabled = true;
            r.gameObject.SetActive(true);
            var lg = r.GetComponentInParent<LODGroup>();
            if (lg != null) lg.ForceLOD(0);
            SnapRenderer(GetFoliageRoot(r.transform), r, terr, FoliageOffset);
            n++;
        }

        _sb.AppendLine("stealthFixed=" + n);
        return n;
    }

    static int ForceEnableRenderers(string nameContains)
    {
        int n = 0;
        foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r == null) continue;
            string path = GetPath(r.transform);
            if (path.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (path.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            r.gameObject.SetActive(true);
            Undo.RecordObject(r, "force enable");
            r.enabled = true;
            r.forceRenderingOff = false;
            n++;
        }
        _sb.AppendLine("forceEnable " + nameContains + "=" + n);
        return n;
    }

    static int SnapAllFoliage()
    {
        int n = 0;
        Terrain terr = Terrain.activeTerrain;
        if (terr == null) { _sb.AppendLine("NO TERRAIN — skip snap"); return 0; }

        var roots = new HashSet<Transform>();
        foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (r == null || !r.enabled) continue;
            string path = GetPath(r.transform);
            if (!IsFoliagePath(path)) continue;
            if (IsProtectedCharacter(r.gameObject)) continue;

            Transform root = GetFoliageRoot(r.transform);
            if (root == null || roots.Contains(root)) continue;
            roots.Add(root);

            // Combined bounds of all renderers under root
            var rs = root.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) continue;
            Bounds b = rs[0].bounds;
            bool any = false;
            foreach (var rr in rs)
            {
                if (rr == null || !rr.enabled) continue;
                if (!any) { b = rr.bounds; any = true; }
                else b.Encapsulate(rr.bounds);
            }
            if (!any) continue;

            float gy = terr.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) + terr.transform.position.y;
            float gap = b.min.y - gy;
            // Snap if sunk OR floating more than 0.35m
            if (gap >= -0.08f && gap <= 0.35f) continue;

            Undo.RecordObject(root, "foliage snap");
            root.position += new Vector3(0f, -gap + FoliageOffset, 0f);
            n++;
            if (n <= 40)
                _sb.AppendLine("SNAP " + root.name + " gapWas=" + gap.ToString("F2"));
            EditorUtility.SetDirty(root);
        }
        _sb.AppendLine("foliageSnapped=" + n);
        return n;
    }

    static int FixGiantProps()
    {
        int n = 0;
        Terrain terr = Terrain.activeTerrain;
        var processed = new HashSet<Transform>();

        foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (r == null) continue;
            string path = GetPath(r.transform);
            bool nameHit =
                path.IndexOf("Village_Prop_A", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("Village_Prop_B", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("/Sao", StringComparison.OrdinalIgnoreCase) >= 0
                || path.StartsWith("Sao", StringComparison.OrdinalIgnoreCase)
                || path.IndexOf("Flute", StringComparison.OrdinalIgnoreCase) >= 0
                || r.gameObject.name.Equals("Sao", StringComparison.OrdinalIgnoreCase);

            Vector3 sz = r.bounds.size;
            float longest = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
            bool sizeHit = longest > 2.5f && nameHit;
            // Vertical flute-like: height dominant and tall
            bool verticalFlute = sz.y > 2.5f && sz.y > sz.x * 1.8f && sz.y > sz.z * 1.8f
                                 && (nameHit || path.IndexOf("Village_Prop", StringComparison.OrdinalIgnoreCase) >= 0
                                     || path.IndexOf("Sao", StringComparison.OrdinalIgnoreCase) >= 0);

            if (!sizeHit && !verticalFlute) continue;
            // Skip hero buildings / trees
            if (path.IndexOf("Nung_Stilt", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (path.IndexOf("ThapCanh", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (path.IndexOf("ChoiCanh", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (path.IndexOf("Ancient_Tree", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (path.IndexOf("Bamboo", StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (path.IndexOf("Beacon", StringComparison.OrdinalIgnoreCase) >= 0) continue;

            Transform root = r.transform;
            // Prefer Village_Prop / Sao named ancestor
            Transform cur = r.transform;
            while (cur != null)
            {
                string cn = cur.name;
                if (cn.IndexOf("Village_Prop", StringComparison.OrdinalIgnoreCase) >= 0
                    || cn.Equals("Sao", StringComparison.OrdinalIgnoreCase)
                    || cn.IndexOf("Flute", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    root = cur;
                    break;
                }
                cur = cur.parent;
            }
            if (processed.Contains(root)) continue;
            processed.Add(root);

            // Recompute bounds at root
            var rs = root.GetComponentsInChildren<Renderer>(true);
            Bounds b = r.bounds;
            bool any = false;
            foreach (var rr in rs)
            {
                if (rr == null) continue;
                if (!any) { b = rr.bounds; any = true; }
                else b.Encapsulate(rr.bounds);
            }
            longest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (longest < 2.2f) continue;

            // If absurdly large (>6m) and decorative Village_Prop_A — disable
            if (longest > 6f && path.IndexOf("Village_Prop_A", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Undo.RecordObject(root.gameObject, "disable giant prop");
                root.gameObject.SetActive(false);
                n++;
                _sb.AppendLine("DISABLE_GIANT long=" + longest.ToString("F1") + " " + GetPath(root));
                continue;
            }

            float target = Mathf.Clamp(longest > 4f ? 0.7f : 0.9f, 0.4f, 1.0f);
            float scale = target / Mathf.Max(0.001f, longest);
            Undo.RecordObject(root, "rescale giant");
            root.localScale *= scale;
            // Snap after scale
            rs = root.GetComponentsInChildren<Renderer>(true);
            any = false;
            foreach (var rr in rs)
            {
                if (rr == null || !rr.enabled) continue;
                if (!any) { b = rr.bounds; any = true; }
                else b.Encapsulate(rr.bounds);
            }
            if (any && terr != null)
            {
                float gy = terr.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) + terr.transform.position.y;
                float dy = gy - b.min.y + 0.03f;
                root.position += new Vector3(0f, dy, 0f);
            }
            n++;
            _sb.AppendLine("RESCALE_GIANT " + longest.ToString("F1") + "->" + target.ToString("F1") + " " + GetPath(root));
            EditorUtility.SetDirty(root);
        }
        _sb.AppendLine("giantsFixed=" + n);
        return n;
    }

    static void SoftenNearLodGroups()
    {
        // With maximumLODLevel=0 this is belt-and-suspenders
        int n = 0;
        foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (lg == null) continue;
            if (!IsFoliagePath(GetPath(lg.transform))) continue;
            lg.animateCrossFading = false;
            lg.fadeMode = LODFadeMode.None;
            n++;
        }
        _sb.AppendLine("lodGroups softened=" + n);
    }

    static void CaptureShots()
    {
        // Position scene camera / temp camera for Game View-like shots via ScreenCapture after framing
        TryShot("Restore_Reject_01_Trees", new Vector3(22f, 8f, 5f), new Vector3(18f, 4f, 12f));
        TryShot("Restore_Reject_02_Buffalo", new Vector3(40f, 6f, -10f), new Vector3(44f, 3.5f, -4f));
        TryShot("Restore_Reject_03_Stealth", new Vector3(22f, 5f, -8f), new Vector3(26f, 3.2f, -2f));
        TryShot("Restore_Reject_04_Village", new Vector3(5f, 10f, -15f), new Vector3(12f, 4f, 8f));
    }

    static void TryShot(string name, Vector3 camPos, Vector3 lookAt)
    {
        try
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var cams = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if (cams.Length > 0) cam = cams[0];
            }
            if (cam == null)
            {
                _sb.AppendLine("SHOT_FAIL no camera " + name);
                return;
            }
            Undo.RecordObject(cam.transform, "shot cam");
            cam.transform.position = camPos;
            cam.transform.LookAt(lookAt);
            string path = ShotDir + "/" + name + ".png";
            // Use SceneView capture fallback via ScreenCapture in edit mode is unreliable;
            // write via camera target texture
            int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24);
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            cam.targetTexture = prev;
            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(rt);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            _sb.AppendLine("SHOT " + path);
            AssetDatabase.ImportAsset(path);
        }
        catch (Exception ex)
        {
            _sb.AppendLine("SHOT_FAIL " + name + " " + ex.Message);
        }
    }

    // ---- helpers ----

    static bool IsFoliagePath(string path)
    {
        if (path.IndexOf("Ancient_Tree", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (path.IndexOf("Bamboo", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (path.IndexOf("Bush_", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (path.IndexOf("HideBush", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (path.IndexOf("Bush_Stealth", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (path.IndexOf("Cay", StringComparison.OrdinalIgnoreCase) >= 0
            && path.IndexOf("CanBo", StringComparison.OrdinalIgnoreCase) < 0) return true;
        return false;
    }

    static bool IsProtectedCharacter(GameObject go)
    {
        string path = GetPath(go.transform);
        if (path.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (path.IndexOf("KimDong", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (path.IndexOf("Guards_Real", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (path.IndexOf("SkinnedMesh", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (go.GetComponentInParent<SkinnedMeshRenderer>() != null &&
            (path.IndexOf("char", StringComparison.OrdinalIgnoreCase) >= 0
             || path.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0))
            return true;
        return false;
    }

    static string MatchKey(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        // Longer keys first
        string[] order = {
            "Bush_Stealth_A", "Bush_Stealth_B", "Bush_Highland", "Bush_Dense", "Bush_Thick", "Bush_Tangle",
            "Bamboo_Grove", "Ancient_Tree", "Buffalo", "Trau", "Cay"
        };
        foreach (var k in order)
        {
            if (name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)
                return k;
        }
        return null;
    }

    static Mesh GetMesh(string glb)
    {
        if (_meshCache.TryGetValue(glb, out var m)) return m;
        var objs = AssetDatabase.LoadAllAssetsAtPath(glb);
        Mesh best = null;
        int bestTris = -1;
        if (objs != null)
        {
            foreach (var o in objs)
            {
                var mesh = o as Mesh;
                if (mesh == null) continue;
                int tcount = mesh.triangles != null ? mesh.triangles.Length / 3 : 0;
                if (tcount > bestTris) { bestTris = tcount; best = mesh; }
            }
        }
        _meshCache[glb] = best;
        return best;
    }

    static Material[] GetMats(string glb)
    {
        if (_matCache.TryGetValue(glb, out var mats)) return mats;
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(glb);
        Material[] result = null;
        if (root != null)
        {
            var mr = root.GetComponentInChildren<MeshRenderer>();
            if (mr != null) result = mr.sharedMaterials;
        }
        if (result == null)
        {
            var objs = AssetDatabase.LoadAllAssetsAtPath(glb);
            var list = new List<Material>();
            if (objs != null)
            {
                foreach (var o in objs)
                {
                    var mat = o as Material;
                    if (mat != null) list.Add(mat);
                }
            }
            if (list.Count > 0) result = list.ToArray();
        }
        _matCache[glb] = result;
        return result;
    }

    static void ScaleToHeight(Transform t, MeshFilter mf, MeshRenderer mr, float targetH)
    {
        if (mf == null || mf.sharedMesh == null) return;
        float meshH = Mathf.Max(1e-4f, mf.sharedMesh.bounds.size.y);
        float parentY = t.parent != null ? t.parent.lossyScale.y : 1f;
        if (Mathf.Abs(parentY) < 1e-5f) parentY = 1f;
        float newLocal = (targetH / meshH) / parentY;
        Undo.RecordObject(t, "scale height");
        Vector3 ls = t.localScale;
        float ratioX = Mathf.Abs(ls.y) > 1e-5f ? ls.x / ls.y : 1f;
        float ratioZ = Mathf.Abs(ls.y) > 1e-5f ? ls.z / ls.y : 1f;
        t.localScale = new Vector3(newLocal * ratioX, newLocal, newLocal * ratioZ);
    }

    static void SnapRenderer(Transform root, Renderer r, Terrain terr, float offset)
    {
        if (root == null || r == null || terr == null) return;
        Bounds b = r.bounds;
        float gy = terr.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) + terr.transform.position.y;
        float gap = b.min.y - gy;
        Undo.RecordObject(root, "snap");
        root.position += new Vector3(0f, -gap + offset, 0f);
    }

    static Transform GetSnapRoot(Transform t, Transform stopAt)
    {
        Transform cur = t;
        while (cur.parent != null && cur.parent != stopAt)
            cur = cur.parent;
        return cur;
    }

    static Transform GetFoliageRoot(Transform t)
    {
        Transform best = t;
        Transform cur = t;
        while (cur != null)
        {
            string n = cur.name;
            if (n.IndexOf("Ancient_Tree", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Bamboo", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Bush_", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("HideBush", StringComparison.OrdinalIgnoreCase) >= 0
                || (n.IndexOf("Cay", StringComparison.OrdinalIgnoreCase) >= 0
                    && n.IndexOf("CanBo", StringComparison.OrdinalIgnoreCase) < 0))
                best = cur;
            // Stop at dressing roots
            if (n.IndexOf("Dressing", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("MAP CHAN", StringComparison.OrdinalIgnoreCase) >= 0)
                break;
            cur = cur.parent;
        }
        return best;
    }

    static float MinDist(Vector3 p, Vector3[] foci)
    {
        float m = float.MaxValue;
        for (int i = 0; i < foci.Length; i++)
        {
            float d = Vector3.Distance(p, foci[i]);
            if (d < m) m = d;
        }
        return m;
    }

    static string GetPath(Transform t)
    {
        string p = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            p = t.name + "/" + p;
        }
        return p;
    }
}

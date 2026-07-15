using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-shot: snap buffalo feet, kill river green junk, restore HideBush at TUT_NupBui.
/// Menu: Kim Đồng / Fix Trau + Bush + Green Banks
/// </summary>
public static class FixTrauBushGreenOnce
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";

    [MenuItem("Kim Đồng/Fix Trau + Bush + Green Banks", priority = 5)]
    public static void Run()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var terrain = Terrain.activeTerrain;
        var log = new System.Text.StringBuilder();
        log.AppendLine("=== FixTrauBushGreenOnce " + System.DateTime.Now.ToString("o") + " ===");

        SnapBuffalos(terrain, log);
        ZeroEmissive(log);
        DisableRiverJunk(log);
        EnsureHideBush(terrain, log);
        DisableProximityStreamer(log);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        Debug.Log("<color=#7CFC00>[FixTrauBushGreenOnce] DONE</color>\n" + log);
    }

    /// <summary>Batch: -executeMethod FixTrauBushGreenOnce.BatchRunAndBuild</summary>
    public static void BatchRunAndBuild()
    {
        Run();
        KimDongBuild.BuildWindows();
    }

    private static void SnapBuffalos(Terrain terrain, System.Text.StringBuilder log)
    {
        string[] names = { "Trau", "Buffalo_44_-11", "Buffalo_48_10" };
        foreach (var name in names)
        {
            var go = GameObject.Find(name);
            if (go == null) continue;
            go.isStatic = false;
            GameObjectUtility.SetStaticEditorFlags(go, 0);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) continue;
            mr.enabled = true;
            var lod = go.GetComponent<LODGroup>();
            if (lod != null) lod.ForceLOD(0);

            float gy = terrain != null
                ? terrain.SampleHeight(go.transform.position) + terrain.transform.position.y
                : 0f;
            float gap = mr.bounds.min.y - gy;
            go.transform.position += new Vector3(0f, -gap - 0.04f, 0f);
            mr = go.GetComponent<MeshRenderer>();
            log.AppendLine(string.Format("BUF {0} minY={1:F3} terr={2:F3} gap={3:F3}",
                name, mr.bounds.min.y, gy, mr.bounds.min.y - gy));
            EditorUtility.SetDirty(go);
        }
    }

    private static void ZeroEmissive(System.Text.StringBuilder log)
    {
        string[] paths =
        {
            "Assets/Models/MapComplete/Bush_Stealth_A.glb",
            "Assets/Models/MapComplete/Bush_Stealth_B.glb",
            "Assets/Models/Generated/LOD_UVSafe/Riverbank_Modular/Riverbank_Modular_LOD0.glb",
            "Assets/Models/Generated/LOD_UVSafe/Riverbank_Modular/Riverbank_Modular_LOD1.glb",
            "Assets/Models/Generated/LOD_UVSafe/Riverbank_Modular/Riverbank_Modular_LOD2.glb",
            "Assets/Models/Generated/LOD_UVSafe/Da/Da_LOD0.glb",
            "Assets/Models/Generated/LOD_UVSafe/Da/Da_LOD1.glb",
            "Assets/Models/Generated/LOD_UVSafe/Da/Da_LOD2.glb",
            "Assets/Models/Environment/Da.glb",
        };
        int n = 0;
        foreach (var path in paths)
        {
            foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                var m = obj as Material;
                if (m == null || !m.HasProperty("emissiveFactor")) continue;
                var e = m.GetColor("emissiveFactor");
                if (e.r > 0.01f || e.g > 0.01f || e.b > 0.01f)
                {
                    m.SetColor("emissiveFactor", Color.black);
                    EditorUtility.SetDirty(m);
                    n++;
                }
            }
        }
        log.AppendLine("EMIS_FIXED=" + n);
    }

    private static void DisableRiverJunk(System.Text.StringBuilder log)
    {
        int off = 0;
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (var t in all)
        {
            string n = t.name;
            bool kill = n == "Reed" || n == "TallGrass" || n == "ShortGrass" || n == "Moss" || n == "Twig"
                        || n.StartsWith("MCP_Bank") || n.StartsWith("Riverbank_Modular");
            if (n == "BR" || n == "Cau")
            {
                string path = GetPath(t);
                if (path.Contains("Zone3") || path.Contains("Zone4")) kill = true;
            }
            if (!kill) continue;
            t.gameObject.SetActive(false);
            off++;
        }
        log.AppendLine("JUNK_OFF=" + off);
    }

    private static void EnsureHideBush(Terrain terrain, System.Text.StringBuilder log)
    {
        var old = GameObject.Find("HideBush_NupBui");
        if (old != null) Object.DestroyImmediate(old);

        var marker = GameObject.Find("TUT_NupBui");
        float mx = 26f, mz = -2f;
        if (marker != null)
        {
            mx = marker.transform.position.x;
            mz = marker.transform.position.z;
        }

        float gy = GroundY(terrain, mx, mz);
        var prefA = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/MapComplete/Bush_Stealth_A.glb");
        var prefB = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/MapComplete/Bush_Stealth_B.glb");
        if (prefA == null || prefB == null)
        {
            log.AppendLine("HIDE FAIL missing GLB");
            return;
        }

        var group = new GameObject("HideBush_NupBui");
        group.transform.position = new Vector3(mx, gy, mz);

        float[] ox = { 0f, 1.15f, -1.05f, 0.55f, -0.7f, 1.35f, -0.2f };
        float[] oz = { 0f, 0.7f, 0.8f, -1.1f, -0.95f, -0.35f, 1.25f };
        float[] yaw = { 20f, 80f, 150f, 210f, 280f, 40f, 320f };

        for (int i = 0; i < ox.Length; i++)
        {
            var src = (i % 2 == 0) ? prefA : prefB;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            inst.name = "BR_HideCover";
            inst.transform.SetParent(group.transform, true);
            float x = mx + ox[i], z = mz + oz[i];
            float g = GroundY(terrain, x, z);
            inst.transform.rotation = Quaternion.Euler(0f, yaw[i], 0f);
            inst.transform.localScale = Vector3.one;
            inst.transform.position = new Vector3(x, g, z);

            var rs = inst.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                var b = rs[0].bounds;
                for (int r = 1; r < rs.Length; r++) b.Encapsulate(rs[r].bounds);
                if (b.size.y > 0.05f)
                    inst.transform.localScale = Vector3.one * (1.15f / b.size.y);
                b = rs[0].bounds;
                for (int r = 1; r < rs.Length; r++) b.Encapsulate(rs[r].bounds);
                inst.transform.position += Vector3.up * (g - b.min.y - 0.03f);
            }

            foreach (var r in rs) r.enabled = true;
            var lg = inst.GetComponentInChildren<LODGroup>(true);
            if (lg != null) lg.ForceLOD(0);
            foreach (var c in inst.GetComponentsInChildren<Collider>(true))
                c.isTrigger = true;
        }

        log.AppendLine("HIDE kids=" + group.transform.childCount + " at " + group.transform.position);
    }

    private static void DisableProximityStreamer(System.Text.StringBuilder log)
    {
        var ps = GameObject.Find("ProximityStreamer");
        if (ps == null) return;
        foreach (var mb in ps.GetComponents<MonoBehaviour>())
        {
            if (mb != null) mb.enabled = false;
        }
        log.AppendLine("ProximityStreamer disabled");
    }

    private static float GroundY(Terrain terrain, float x, float z)
    {
        return terrain != null
            ? terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y
            : 0f;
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
}

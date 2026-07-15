using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Đặt 1–2 bụi nấp (Bush_Stealth) sát bờ suối / bãi cát gần Guard_Stream + TUT_LoiSuoiXoaMui.
/// Batch: -executeMethod KimDongRiverBankHide.PlaceAndBuild
/// </summary>
public static class KimDongRiverBankHide
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "HideBush_StreamBank";
    private const string MeshA = "Assets/Models/MapComplete/Bush_Stealth_A.glb";
    private const string MeshB = "Assets/Models/MapComplete/Bush_Stealth_B.glb";
    private const float BushHeight = 1.35f;

    // Gần suối (58,0) và lính bờ cát Guard_Stream (60,10) — phía tây bãi cát để Kim Đồng nấp.
    private static readonly Vector2[] Spots =
    {
        new Vector2(54.2f, 4.8f),
        new Vector2(56.8f, 7.6f),
    };

    [MenuItem("Kim Đồng/🌿 Bụi nấp bờ suối", priority = 13)]
    public static void PlaceFromMenu()
    {
        Place(save: true);
    }

    public static void PlaceAndBuild()
    {
        Place(save: true);
        try
        {
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("KimDong"))
            {
                try { p.Kill(); p.WaitForExit(4000); } catch { /* ignore */ }
            }

            KimDongBuild.BuildWindows();
        }
        catch (System.Exception ex)
        {
            Debug.LogError("[RiverBankHide] BUILD FAIL: " + ex.Message);
        }

        EditorApplication.Exit(0);
    }

    public static void Place() => Place(save: true);

    public static void Place(bool save)
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        Mesh meshA = GetMesh(MeshA);
        Mesh meshB = GetMesh(MeshB);
        Material[] matsA = GetMats(MeshA);
        Material[] matsB = GetMats(MeshB);

        if (meshA == null && meshB == null)
        {
            // Fallback: clone một Bush_Stealth có sẵn trong scene.
            GameObject template = FindSceneStealthTemplate();
            if (template == null)
            {
                Debug.LogError("[RiverBankHide] Không tìm thấy mesh/template Bush_Stealth.");
                return;
            }

            var groupClone = new GameObject(GroupName);
            Terrain terr = Terrain.activeTerrain;
            for (int i = 0; i < Spots.Length; i++)
            {
                var bush = (GameObject)Object.Instantiate(template, groupClone.transform);
                bush.name = i == 0 ? "Bush_Stealth_A_StreamHide" : "Bush_Stealth_B_StreamHide";
                foreach (var c in bush.GetComponentsInChildren<Collider>(true))
                {
                    Object.DestroyImmediate(c);
                }

                float x = Spots[i].x;
                float z = Spots[i].y;
                float gy = GroundY(terr, x, z);
                bush.transform.position = new Vector3(x, gy, z);
                bush.transform.rotation = Quaternion.Euler(0f, i * 70f, 0f);
                SnapToGround(bush, terr, gy);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (save)
            {
                EditorSceneManager.SaveScene(scene);
            }

            Debug.Log($"<color=#7CFC00>[RiverBankHide] Clone {Spots.Length} bụi nấp bờ suối @ (~54–57, z~5–8). DONE</color>");
            return;
        }

        var group = new GameObject(GroupName);
        Terrain t = Terrain.activeTerrain;
        float cx = (Spots[0].x + Spots[1].x) * 0.5f;
        float cz = (Spots[0].y + Spots[1].y) * 0.5f;
        group.transform.position = new Vector3(cx, GroundY(t, cx, cz), cz);

        for (int i = 0; i < Spots.Length; i++)
        {
            bool useB = i % 2 == 1 && meshB != null;
            var go = new GameObject(useB ? "Bush_Stealth_B_StreamHide" : "Bush_Stealth_A_StreamHide");
            go.transform.SetParent(group.transform, true);

            float x = Spots[i].x;
            float z = Spots[i].y;
            float gy = GroundY(t, x, z);
            go.transform.position = new Vector3(x, gy, z);
            go.transform.rotation = Quaternion.Euler(0f, 35f + i * 55f, 0f);

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = useB ? meshB : meshA;
            mr.sharedMaterials = useB && matsB != null && matsB.Length > 0 ? matsB : matsA;

            ScaleToHeight(go.transform, mf, mr, BushHeight * (i == 0 ? 1.05f : 0.95f));
            SnapToGround(go, t, gy);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        if (save)
        {
            EditorSceneManager.SaveScene(scene);
        }

        string reportDir = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Assets", "Editor", "DeepAudit");
        Directory.CreateDirectory(reportDir);
        File.WriteAllText(
            Path.Combine(reportDir, "RiverBankHide_Report.txt"),
            $"HideBush_StreamBank\nspots=({Spots[0].x:F1},{Spots[0].y:F1}) ({Spots[1].x:F1},{Spots[1].y:F1})\nnear Guard_Stream(60,10) TUT_LoiSuoi(58,0)\nDONE\n");

        Debug.Log($"<color=#7CFC00>[RiverBankHide] Đặt {Spots.Length} bụi nấp bờ suối (~54.2,4.8) (~56.8,7.6). DONE</color>");
    }

    private static GameObject FindSceneStealthTemplate()
    {
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
        foreach (var rd in renderers)
        {
            Transform cur = rd.transform;
            while (cur != null)
            {
                string n = cur.name;
                if (n.IndexOf("Bush_Stealth", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                    n.IndexOf("StreamHide", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    n.IndexOf("LOD", System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return cur.gameObject;
                }

                cur = cur.parent;
            }
        }

        return null;
    }

    private static Mesh GetMesh(string assetPath)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(assetPath))
        {
            if (o is Mesh m)
            {
                return m;
            }
        }

        return null;
    }

    private static Material[] GetMats(string assetPath)
    {
        var list = new System.Collections.Generic.List<Material>();
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(assetPath))
        {
            if (o is Material mat)
            {
                list.Add(mat);
            }
        }

        return list.Count > 0 ? list.ToArray() : null;
    }

    private static void ScaleToHeight(Transform tr, MeshFilter mf, MeshRenderer mr, float targetH)
    {
        if (mf == null || mf.sharedMesh == null)
        {
            return;
        }

        float h = mr != null ? mr.bounds.size.y : mf.sharedMesh.bounds.size.y;
        if (h < 0.05f)
        {
            return;
        }

        float f = targetH / h;
        tr.localScale *= f;
    }

    private static void SnapToGround(GameObject go, Terrain terr, float gy)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0)
        {
            go.transform.position = new Vector3(go.transform.position.x, gy, go.transform.position.z);
            return;
        }

        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++)
        {
            b.Encapsulate(rs[i].bounds);
        }

        go.transform.position += Vector3.up * (gy - b.min.y);
    }

    private static float GroundY(Terrain t, float x, float z)
    {
        return t != null ? t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y : 0f;
    }
}

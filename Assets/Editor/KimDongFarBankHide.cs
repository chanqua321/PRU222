using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Đặt bụi nấp (Bush_Stealth A/B) bên kia bờ suối — hướng trạm gác ThapCanh /
/// đường tiến từ suối — để Kim Đồng cúi nấp sau khi lội qua.
/// Không đụng HideBush_StreamBank (bờ gần Guard_Stream).
/// Batch: -executeMethod KimDongFarBankHide.PlaceAndBuild
/// </summary>
public static class KimDongFarBankHide
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "HideBush_FarBank";
    private const string MeshA = "Assets/Models/MapComplete/Bush_Stealth_A.glb";
    private const string MeshB = "Assets/Models/MapComplete/Bush_Stealth_B.glb";
    private const float BushHeight = 1.35f;

    // Bên kia bờ (đông suối ~58,0) tiến về ThapCanh(~78,-6) / Guard_Outpost(80,-8).
    // Lệch trục đường (khe rào x≈71, z≈-2..3) — che tầm nhìn, không chắn lối.
    private static readonly Vector2[] Spots =
    {
        new Vector2(63.8f, -2.6f), // ra bờ xa, lệch phải đường
        new Vector2(66.2f, 2.4f),  // sườn bắc gần lối lên
        new Vector2(69.5f, -4.2f), // phía bao cát / tháp (trái đường)
        new Vector2(71.8f, 2.6f),  // trước khe rào, phải đường
        new Vector2(74.2f, -6.8f), // sát trạm gác, lệch bao cát
    };

    [MenuItem("Kim Đồng/🌿 Bụi nấp bên kia bờ", priority = 14)]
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
            Debug.LogError("[FarBankHide] BUILD FAIL: " + ex.Message);
        }

        EditorApplication.Exit(0);
    }

    public static void PlaceOnlyAndExit()
    {
        Place(save: true);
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
            GameObject template = FindSceneStealthTemplate();
            if (template == null)
            {
                Debug.LogError("[FarBankHide] Không tìm thấy mesh/template Bush_Stealth.");
                return;
            }

            var groupClone = new GameObject(GroupName);
            Terrain terr = Terrain.activeTerrain;
            for (int i = 0; i < Spots.Length; i++)
            {
                var bush = (GameObject)Object.Instantiate(template, groupClone.transform);
                bush.name = i % 2 == 0 ? "Bush_Stealth_A_FarHide" : "Bush_Stealth_B_FarHide";
                foreach (var c in bush.GetComponentsInChildren<Collider>(true))
                {
                    Object.DestroyImmediate(c);
                }

                float x = Spots[i].x;
                float z = Spots[i].y;
                float gy = GroundY(terr, x, z);
                bush.transform.position = new Vector3(x, gy, z);
                bush.transform.rotation = Quaternion.Euler(0f, i * 55f, 0f);
                SnapToGround(bush, terr, gy);
            }

            EditorSceneManager.MarkSceneDirty(scene);
            if (save)
            {
                EditorSceneManager.SaveScene(scene);
            }

            WriteReport();
            Debug.Log($"<color=#7CFC00>[FarBankHide] Clone {Spots.Length} bụi nấp bên kia bờ. DONE</color>");
            return;
        }

        var group = new GameObject(GroupName);
        Terrain t = Terrain.activeTerrain;
        float cx = 0f, cz = 0f;
        for (int i = 0; i < Spots.Length; i++)
        {
            cx += Spots[i].x;
            cz += Spots[i].y;
        }

        cx /= Spots.Length;
        cz /= Spots.Length;
        group.transform.position = new Vector3(cx, GroundY(t, cx, cz), cz);

        for (int i = 0; i < Spots.Length; i++)
        {
            bool useB = i % 2 == 1 && meshB != null;
            var go = new GameObject(useB ? "Bush_Stealth_B_FarHide" : "Bush_Stealth_A_FarHide");
            go.transform.SetParent(group.transform, true);

            float x = Spots[i].x;
            float z = Spots[i].y;
            float gy = GroundY(t, x, z);
            go.transform.position = new Vector3(x, gy, z);
            go.transform.rotation = Quaternion.Euler(0f, 20f + i * 48f, 0f);

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = useB ? meshB : meshA;
            mr.sharedMaterials = useB && matsB != null && matsB.Length > 0 ? matsB : matsA;

            float hMul = 0.92f + (i % 3) * 0.06f;
            ScaleToHeight(go.transform, mf, mr, BushHeight * hMul);
            SnapToGround(go, t, gy);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        if (save)
        {
            EditorSceneManager.SaveScene(scene);
        }

        WriteReport();
        Debug.Log($"<color=#7CFC00>[FarBankHide] Đặt {Spots.Length} bụi nấp HideBush_FarBank gần ThapCanh. DONE</color>");
    }

    private static void WriteReport()
    {
        string reportDir = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "Assets", "Editor", "DeepAudit");
        Directory.CreateDirectory(reportDir);
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("HideBush_FarBank");
        sb.Append("spots=");
        for (int i = 0; i < Spots.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append($"({Spots[i].x:F1},{Spots[i].y:F1})");
        }

        sb.AppendLine();
        sb.AppendLine("near ThapCanh(78,-6) Guard_Outpost(80,-8) Guard_Sentry(78,-6) DANGER_TramGac(85,0)");
        sb.AppendLine("keep HideBush_StreamBank intact");
        sb.AppendLine("DONE");
        File.WriteAllText(Path.Combine(reportDir, "FarBankHide_Report.txt"), sb.ToString());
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
                    n.IndexOf("FarHide", System.StringComparison.OrdinalIgnoreCase) < 0 &&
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

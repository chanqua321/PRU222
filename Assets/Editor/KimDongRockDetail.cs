using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Làm ĐÁ ("Da") đọc rõ là đá thay vì "cục đất sét chảy":
///  - Đá đã bị giảm poly (decimate) nhưng vẫn dùng normal MỀM (nội suy) -> bề mặt tròn ục,
///    trông như đất sét. Ta rebuild mesh với normal PHẲNG theo từng mặt (flat/faceted)
///    -> ra khối đá low-poly có cạnh, đọc ngay là "tảng đá" (đúng art hướng stylized).
///  - Gán vật liệu granite xám (2 biến thể sáng/tối) để phá đơn sắc + hết ngả vàng cát.
/// KHÔNG tăng số tam giác (chỉ tách đỉnh) -> không ảnh hưởng lag.
/// Batch: -executeMethod KimDongRockDetail.Enhance
/// </summary>
public static class KimDongRockDetail
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string FlatFolder = "Assets/Models/Generated/RockFlat";
    private const string FlatSuffix = "_ROCK";

    [MenuItem("Kim Đồng/🪨 Làm đá chi tiết (faceted)", priority = 9)]
    public static void EnhanceFromMenu()
    {
        Enhance();
        EditorSceneManager.SaveOpenScenes();
    }

    public static void Enhance()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        if (!AssetDatabase.IsValidFolder(FlatFolder))
        {
            System.IO.Directory.CreateDirectory(FlatFolder);
            AssetDatabase.Refresh();
        }

        Material[] granite = BuildGraniteMats();

        var meshCache = new Dictionary<Mesh, Mesh>();
        int rocks = 0;
        int flattened = 0;

        var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var mf in filters)
        {
            if (!IsRock(mf.transform) || mf.sharedMesh == null)
            {
                continue;
            }

            rocks++;

            // 1) Mesh phẳng-mặt (idempotent: bỏ qua nếu đã xử lý).
            Mesh src = mf.sharedMesh;
            if (!src.name.EndsWith(FlatSuffix))
            {
                if (!meshCache.TryGetValue(src, out Mesh flat))
                {
                    flat = BuildFlatMesh(src);
                    string safe = SanitizeName(string.IsNullOrEmpty(src.name) ? "Rock" : src.name);
                    string path = $"{FlatFolder}/{safe}{FlatSuffix}.asset";
                    var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (existing != null)
                    {
                        AssetDatabase.DeleteAsset(path);
                    }

                    AssetDatabase.CreateAsset(flat, path);
                    meshCache[src] = flat;
                    flattened++;
                }

                mf.sharedMesh = flat;

                var mc = mf.GetComponent<MeshCollider>();
                if (mc != null)
                {
                    mc.sharedMesh = flat;
                }
            }

            // 2) Vật liệu granite (biến thể theo vị trí -> phá đơn sắc).
            var r = mf.GetComponent<MeshRenderer>();
            if (r != null)
            {
                int pick = Mathf.Abs(Mathf.RoundToInt(mf.transform.position.x + mf.transform.position.z * 3f)) % granite.Length;
                Material gm = granite[pick];
                var slots = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int i = 0; i < slots.Length; i++)
                {
                    slots[i] = gm;
                }

                r.sharedMaterials = slots;
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"<color=#B0B0B0>[RockDetail] Da faceted: {rocks} tang, {flattened} mesh moi. DONE</color>");
    }

    // Đá = object tên "Da" hoặc có tổ tiên tên "Da" (clone prefab Da).
    private static bool IsRock(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            string n = cur.name;
            if (n == "Da" || n.StartsWith("Da "))
            {
                return true;
            }

            cur = cur.parent;
        }

        return false;
    }

    // Tách đỉnh theo tam giác + RecalculateNormals -> normal phẳng (faceted).
    private static Mesh BuildFlatMesh(Mesh src)
    {
        Vector3[] sv = src.vertices;
        Vector2[] su = src.uv;
        Color[] sc = src.colors;
        bool hasUV = su != null && su.Length == sv.Length;
        bool hasCol = sc != null && sc.Length == sv.Length;

        var nv = new List<Vector3>(sv.Length * 3);
        var nuv = hasUV ? new List<Vector2>(sv.Length * 3) : null;
        var ncol = hasCol ? new List<Color>(sv.Length * 3) : null;

        int subs = src.subMeshCount;
        var subTris = new List<int[]>(subs);
        int running = 0;

        for (int s = 0; s < subs; s++)
        {
            int[] tri = src.GetTriangles(s);
            int[] ntri = new int[tri.Length];
            for (int i = 0; i < tri.Length; i++)
            {
                int idx = tri[i];
                nv.Add(sv[idx]);
                if (hasUV) nuv.Add(su[idx]);
                if (hasCol) ncol.Add(sc[idx]);
                ntri[i] = running++;
            }

            subTris.Add(ntri);
        }

        var m = new Mesh { name = (string.IsNullOrEmpty(src.name) ? "Rock" : src.name) + FlatSuffix };
        m.indexFormat = nv.Count > 65000
            ? UnityEngine.Rendering.IndexFormat.UInt32
            : UnityEngine.Rendering.IndexFormat.UInt16;
        m.SetVertices(nv);
        if (hasUV) m.SetUVs(0, nuv);
        if (hasCol) m.SetColors(ncol);
        m.subMeshCount = subs;
        for (int s = 0; s < subs; s++)
        {
            m.SetTriangles(subTris[s], s);
        }

        m.RecalculateNormals();
        m.RecalculateTangents();
        m.RecalculateBounds();
        return m;
    }

    private static Material[] BuildGraniteMats()
    {
        return new[]
        {
            RockMat("Rock_Granite_A", new Color(0.36f, 0.35f, 0.34f), 0.10f),
            RockMat("Rock_Granite_B", new Color(0.30f, 0.30f, 0.31f), 0.12f),
            RockMat("Rock_Granite_C", new Color(0.42f, 0.40f, 0.37f), 0.08f),
        };
    }

    private static Material RockMat(string name, Color color, float smoothness)
    {
        string path = $"Assets/Materials/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (m == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            {
                System.IO.Directory.CreateDirectory("Assets/Materials");
                AssetDatabase.Refresh();
            }

            m = new Material(urpLit) { name = name };
            AssetDatabase.CreateAsset(m, path);
        }

        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", 0f);
        m.enableInstancing = true;
        return m;
    }

    private static string SanitizeName(string s)
    {
        foreach (char c in System.IO.Path.GetInvalidFileNameChars())
        {
            s = s.Replace(c, '_');
        }

        return s.Replace(' ', '_');
    }
}

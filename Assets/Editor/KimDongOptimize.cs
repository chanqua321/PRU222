using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Pass tối ưu hiệu năng (chống lag) — chạy TRÊN scene đang có, KHÔNG gen lại map:
///  - Hạ shadow distance / MSAA / shadow resolution ở URP asset.
///  - Tắt đổ bóng ở cây xa, rừng nền, núi, foliage, chi tiết nền (giữ bóng props gameplay + nhân vật).
///  - Bật static batching cho vật thể môi trường + GPU instancing cho material.
/// Menu: Kim Đồng / ⚡ Tối Ưu Hiệu Năng (Anti-Lag)
/// Batch: -executeMethod KimDongOptimize.Run
/// </summary>
public static class KimDongOptimize
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string UrpAssetPath = "Assets/Settings/KimDong_URP.asset";

    // Các nhóm ở xa / nhiều vật -> TẮT đổ bóng để giảm shadow pass.
    private static readonly string[] NoShadowGroups =
    {
        "Nen_NuiXa", "Bien_RungVaVachDa", "AAA_WorldDressing",
        "ThamThucVat_Foliage", "ChiTiet_NenRung", "Rung_Nen_Xa",
    };

    [MenuItem("Kim Đồng/⚡ Tối Ưu Hiệu Năng (Anti-Lag)", priority = 3)]
    public static void RunFromMenu()
    {
        Run();
    }

    private const string DecimFolder = "Assets/Models/Generated/Decimated";

    [MenuItem("Kim Đồng/⚡ Giảm Poly Cây/Đá (Decimate)", priority = 4)]
    public static void OptimizeMeshesFromMenu()
    {
        OptimizeMeshes();
    }

    /// <summary>
    /// Giảm poly các mesh nặng (cây/đá GLB ~1M tri) bằng vertex-clustering,
    /// bake ra asset và gán cho MỌI instance. Giữ submesh + material.
    /// </summary>
    public static void OptimizeMeshes()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        if (!AssetDatabase.IsValidFolder(DecimFolder))
        {
            System.IO.Directory.CreateDirectory(DecimFolder);
            AssetDatabase.Refresh();
        }

        var cache = new System.Collections.Generic.Dictionary<Mesh, Mesh>();
        var sb = new StringBuilder();
        sb.AppendLine("=== DECIMATE ===");
        int swapped = 0;
        long before = 0;
        long after = 0;

        var mfs = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
        foreach (var mf in mfs)
        {
            Mesh src = mf.sharedMesh;
            if (src == null)
            {
                continue;
            }

            long tris = src.triangles.Length / 3;
            if (tris < 40000)
            {
                continue; // chỉ xử lý mesh nặng
            }

            // Nhà cửa / công trình: GIỮ NGUYÊN NÉT (không vằm) vì streaming đã lo lag.
            if (IsStructure(mf.transform))
            {
                continue;
            }

            // Cây/đá: giảm poly NHẸ TAY (giữ dáng đẹp), streaming cull cái ở xa.
            int gridRes = 120;

            if (!cache.TryGetValue(src, out Mesh dec))
            {
                dec = Decimate(src, gridRes);
                string safe = string.IsNullOrEmpty(src.name) ? "mesh" : SanitizeName(src.name);
                string path = AssetDatabase.GenerateUniqueAssetPath($"{DecimFolder}/{safe}_LOD.asset");
                AssetDatabase.CreateAsset(dec, path);
                cache[src] = dec;
                sb.AppendLine($"  {safe}: {tris:N0} -> {dec.triangles.Length / 3:N0} tris");
            }

            before += tris;
            after += dec.triangles.Length / 3;
            mf.sharedMesh = dec;
            swapped++;
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        sb.AppendLine($"Swapped {swapped} instances | TRIS {before:N0} -> {after:N0}");
        sb.AppendLine("DONE");
        Debug.Log(sb.ToString());
    }

    // Nhận diện nhà cửa / công trình để KHÔNG giảm poly (giữ nét).
    internal static bool IsStructure(Transform t)
    {
        string[] keys =
        {
            "Home", "Hut", "Straw", "Hen", "Thatched", "House", "ThapCanh",
            "ChoiCanh", "Cau", "Bridge", "Tower", "Village", "Camp", "Tent", "Fence",
        };

        Transform cur = t;
        while (cur != null)
        {
            foreach (string k in keys)
            {
                if (cur.name.IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            cur = cur.parent;
        }

        return false;
    }

    internal static string SanitizeName(string n)
    {
        foreach (char c in System.IO.Path.GetInvalidFileNameChars())
        {
            n = n.Replace(c, '_');
        }

        return n.Replace("|", "_");
    }

    // Vertex-clustering decimation: gom đỉnh theo lưới, giữ submesh/material.
    internal static Mesh Decimate(Mesh src, int gridRes)
    {
        Vector3[] verts = src.vertices;
        Bounds b = src.bounds;
        float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        float cell = maxDim / Mathf.Max(4, gridRes);
        if (cell <= 1e-5f)
        {
            cell = 0.01f;
        }

        var cellToNew = new System.Collections.Generic.Dictionary<long, int>();
        var accum = new System.Collections.Generic.List<Vector3>();
        var counts = new System.Collections.Generic.List<int>();
        int[] remap = new int[verts.Length];

        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 v = verts[i];
            long cx = (long)Mathf.Floor((v.x - b.min.x) / cell);
            long cy = (long)Mathf.Floor((v.y - b.min.y) / cell);
            long cz = (long)Mathf.Floor((v.z - b.min.z) / cell);
            long key = (cx * 73856093L) ^ (cy * 19349663L) ^ (cz * 83492791L);

            if (!cellToNew.TryGetValue(key, out int ni))
            {
                ni = accum.Count;
                cellToNew[key] = ni;
                accum.Add(v);
                counts.Add(1);
            }
            else
            {
                accum[ni] += v;
                counts[ni] += 1;
            }

            remap[i] = ni;
        }

        var newVerts = new Vector3[accum.Count];
        for (int i = 0; i < accum.Count; i++)
        {
            newVerts[i] = accum[i] / counts[i];
        }

        var mesh = new Mesh { name = (string.IsNullOrEmpty(src.name) ? "mesh" : src.name) + "_LOD" };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices = newVerts;
        mesh.subMeshCount = src.subMeshCount;

        for (int s = 0; s < src.subMeshCount; s++)
        {
            int[] tris = src.GetTriangles(s);
            var newTris = new System.Collections.Generic.List<int>(tris.Length / 2);
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = remap[tris[t]];
                int c1 = remap[tris[t + 1]];
                int c2 = remap[tris[t + 2]];
                if (a != c1 && c1 != c2 && a != c2)
                {
                    newTris.Add(a);
                    newTris.Add(c1);
                    newTris.Add(c2);
                }
            }

            mesh.SetTriangles(newTris, s);
        }

        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    public static void Diagnose()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var sb = new StringBuilder();
        sb.AppendLine("=== DIAGNOSE ===");

        long totalTris = 0;
        int rendCount = 0;
        var skinned = Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None);
        foreach (var s in skinned)
        {
            if (s.sharedMesh != null)
            {
                long t = s.sharedMesh.triangles.Length / 3;
                sb.AppendLine($"SKINNED '{s.name}': {t} tris, verts={s.sharedMesh.vertexCount}, bones={s.bones.Length}");
                totalTris += t;
            }
        }

        var perMesh = new System.Collections.Generic.Dictionary<string, long>();
        var perMeshCount = new System.Collections.Generic.Dictionary<string, int>();
        var mfs = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
        foreach (var mf in mfs)
        {
            if (mf.sharedMesh != null)
            {
                long t = mf.sharedMesh.triangles.Length / 3;
                totalTris += t;
                rendCount++;
                string key = mf.sharedMesh.name;
                perMesh.TryGetValue(key, out long acc);
                perMesh[key] = acc + t;
                perMeshCount.TryGetValue(key, out int cnt);
                perMeshCount[key] = cnt + 1;
            }
        }

        sb.AppendLine("-- TOP MESH theo tổng tris --");
        var sorted = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, long>>(perMesh);
        sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
        for (int i = 0; i < sorted.Count && i < 12; i++)
        {
            string k = sorted[i].Key;
            sb.AppendLine($"  {k}: total={sorted[i].Value:N0} tris x{perMeshCount[k]} = mỗi cái {(sorted[i].Value / perMeshCount[k]):N0}");
        }

        var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        int shadowLights = 0;
        foreach (var l in lights)
        {
            if (l.shadows != LightShadows.None)
            {
                shadowLights++;
            }
        }

        var ps = Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None);

        sb.AppendLine($"MeshFilters={rendCount}, Skinned={skinned.Length}");
        sb.AppendLine($"TOTAL TRIS ≈ {totalTris:N0}");
        sb.AppendLine($"Lights={lights.Length} (shadow-casting={shadowLights})");
        sb.AppendLine($"ParticleSystems={ps.Length}");
        Debug.Log(sb.ToString());
    }

    public static void Run()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        var sb = new StringBuilder();
        sb.AppendLine("=== OPTIMIZE ===");

        TuneUrp(sb);

        int shadowOff = 0;
        foreach (string g in NoShadowGroups)
        {
            GameObject grp = GameObject.Find(g);
            if (grp == null)
            {
                continue;
            }

            foreach (var r in grp.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                shadowOff++;
            }
        }

        sb.AppendLine($"Shadow casting OFF: {shadowOff} renderers");

        // Static batching: mark toàn bộ vật thể môi trường tĩnh.
        int madeStatic = 0;
        GameObject mapRoot = GameObject.Find("=== MAP CHAN THAT (DOC) ===");
        if (mapRoot != null)
        {
            foreach (var r in mapRoot.GetComponentsInChildren<Renderer>(true))
            {
                // Bỏ qua vật thể động (nước, particle, VFX).
                if (r.GetComponent<ParticleSystemRenderer>() != null)
                {
                    continue;
                }

                if (r.GetComponent<KD_WaterFlow>() != null || r.transform.name.Contains("Water"))
                {
                    continue;
                }

                var flags = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
                GameObjectUtility.SetStaticEditorFlags(
                    r.gameObject,
                    flags | StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic
                        | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ContributeGI);
                madeStatic++;
            }
        }

        sb.AppendLine($"Static-marked: {madeStatic} objects");

        int inst = EnableInstancingOnMaterials();
        sb.AppendLine($"GPU instancing bật cho: {inst} materials");

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        sb.AppendLine("DONE");
        Debug.Log(sb.ToString());
    }

    private static void TuneUrp(StringBuilder sb)
    {
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
        if (urp == null)
        {
            sb.AppendLine("URP asset NULL - skip");
            return;
        }

        var so = new SerializedObject(urp);
        Set(so, "m_ShadowDistance", 50f);
        SetInt(so, "m_MainLightShadowmapResolution", 1024);
        SetInt(so, "m_AdditionalLightsShadowmapResolution", 512);
        SetInt(so, "m_ShadowCascadeCount", 2);
        SetInt(so, "m_MSAA", 2);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);
        sb.AppendLine("URP: shadowDist=50, MSAA=2, mainShadow=1024");
    }

    private static int EnableInstancingOnMaterials()
    {
        int n = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (m != null && !m.enableInstancing)
            {
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                n++;
            }
        }

        return n;
    }

    private static void Set(SerializedObject so, string name, float v)
    {
        var p = so.FindProperty(name);
        if (p != null)
        {
            p.floatValue = v;
        }
    }

    private static void SetInt(SerializedObject so, string name, int v)
    {
        var p = so.FindProperty(name);
        if (p != null)
        {
            p.intValue = v;
        }
    }
}

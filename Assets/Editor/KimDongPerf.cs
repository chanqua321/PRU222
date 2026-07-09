using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Pass tối ưu hiệu năng NÂNG CAO — GIỮ NGUYÊN hình ảnh & gameplay:
///  1) LOD Group 2 cấp cho cây/đá nặng (LOD1 thô chỉ hiện khi vật NHỎ trên màn hình + cull khi rất xa).
///  2) Bake Occlusion Culling (cây che nhau -> không vẽ vật bị khuất).
///  3) Tối ưu Terrain (pixel error, basemap distance, tree/detail/billboard distance).
///  4) Hạ chi phí bóng (shadow distance/cascade) + tắt bóng nhóm xa.
///  5) Static batching + GPU instancing.
///  6) Post-processing: tắt lọc bloom chất lượng cao (gần như không đổi hình).
/// Menu: Kim Đồng / ⚡⚡ Tối Ưu Nâng Cao (LOD+Occlusion)
/// Batch: -executeMethod KimDongPerf.OptimizeAll
/// </summary>
public static class KimDongPerf
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string UrpAssetPath = "Assets/Settings/KimDong_URP.asset";
    private const string LodFolder = "Assets/Models/Generated/LOD";
    private const string MapRootName = "=== MAP CHAN THAT (DOC) ===";

    // Chỉ tạo LOD cho mesh đủ nặng (cây/đá). Mesh nhẹ (cỏ, chi tiết) không cần.
    private const int LodMinTris = 4000;

    [MenuItem("Kim Đồng/⚡⚡ Tối Ưu Nâng Cao (LOD+Occlusion)", priority = 5)]
    public static void OptimizeAllFromMenu()
    {
        OptimizeAll();
    }

    public static void OptimizeAll()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        var sb = new StringBuilder();
        sb.AppendLine("=== PERF OPTIMIZE (giữ hình ảnh) ===");

        long trisBefore = CountTris();

        SetupLODGroups(sb);
        TuneTerrain(sb);
        TuneShadowsUrp(sb);
        MarkStaticAndInstancing(sb);
        TunePost(sb);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        BakeOcclusion(sb);

        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        sb.AppendLine($"TRIS tĩnh trong scene (LOD0): trước ≈ {trisBefore:N0}");
        sb.AppendLine("DONE");
        Debug.Log(sb.ToString());
    }

    // ------------------------------------------------------------------ LOD
    private static void SetupLODGroups(StringBuilder sb)
    {
        if (!AssetDatabase.IsValidFolder(LodFolder))
        {
            System.IO.Directory.CreateDirectory(LodFolder);
            AssetDatabase.Refresh();
        }

        var cache = new Dictionary<Mesh, Mesh>();
        int made = 0;
        int skippedExisting = 0;

        var mfs = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
        foreach (var mf in mfs)
        {
            Mesh mesh = mf.sharedMesh;
            if (mesh == null)
            {
                continue;
            }

            var mr = mf.GetComponent<MeshRenderer>();
            if (mr == null)
            {
                continue;
            }

            // Đã nằm trong LODGroup rồi -> bỏ qua (idempotent, chạy lại không nhân đôi).
            if (mf.GetComponentInParent<LODGroup>() != null)
            {
                skippedExisting++;
                continue;
            }

            long tris = mesh.triangles.Length / 3;
            if (tris < LodMinTris)
            {
                continue;
            }

            // Giữ NÉT nhà cửa/công trình: không tạo LOD thô cho chúng.
            if (KimDongOptimize.IsStructure(mf.transform))
            {
                continue;
            }

            if (!cache.TryGetValue(mesh, out Mesh coarse))
            {
                coarse = KimDongOptimize.Decimate(mesh, 24);
                string safe = KimDongOptimize.SanitizeName(string.IsNullOrEmpty(mesh.name) ? "mesh" : mesh.name);
                string path = AssetDatabase.GenerateUniqueAssetPath($"{LodFolder}/{safe}_LOD1.asset");
                AssetDatabase.CreateAsset(coarse, path);
                cache[mesh] = coarse;
            }

            // Tạo con LOD1 (mesh thô) dùng chung material.
            var lod1Go = new GameObject(mr.name + "_LOD1");
            lod1Go.transform.SetParent(mf.transform, false);
            lod1Go.transform.localPosition = Vector3.zero;
            lod1Go.transform.localRotation = Quaternion.identity;
            lod1Go.transform.localScale = Vector3.one;

            var lod1Mf = lod1Go.AddComponent<MeshFilter>();
            lod1Mf.sharedMesh = coarse;
            var lod1Mr = lod1Go.AddComponent<MeshRenderer>();
            lod1Mr.sharedMaterials = mr.sharedMaterials;
            lod1Mr.shadowCastingMode = ShadowCastingMode.Off;
            lod1Mr.receiveShadows = false;

            var lg = mf.gameObject.GetComponent<LODGroup>();
            if (lg == null)
            {
                lg = mf.gameObject.AddComponent<LODGroup>();
            }

            var lods = new[]
            {
                // LOD0 (mesh gốc): dùng khi cây chiếm >= 12% chiều cao màn hình (gần/vừa).
                new LOD(0.12f, new Renderer[] { mr }),
                // LOD1 (mesh thô): 12% -> 2%. Dưới 2% (rất xa) -> cull hẳn.
                new LOD(0.02f, new Renderer[] { lod1Mr }),
            };
            lg.SetLODs(lods);
            lg.fadeMode = LODFadeMode.CrossFade;
            lg.animateCrossFading = true;
            lg.RecalculateBounds();
            made++;
        }

        sb.AppendLine($"LOD Groups: tạo {made} (bỏ qua {skippedExisting} đã có). LOD0<->LOD1 tại 12%, cull <2% màn hình.");
    }

    // -------------------------------------------------------------- Terrain
    private static void TuneTerrain(StringBuilder sb)
    {
        var terr = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);
        foreach (var t in terr)
        {
            // Pixel error cao hơn -> ít tam giác terrain hơn. 2 -> 6: gần như không thấy khác ở đồi thoải.
            t.heightmapPixelError = 6f;
            // Basemap: xa hơn khoảng này terrain dùng texture gộp (rẻ) thay vì từng layer.
            t.basemapDistance = 120f;
            t.drawInstanced = true;
            // Các tham số cây/chi tiết của Terrain (map này cây là GameObject nên chủ yếu vô hại,
            // vẫn set để đúng chuẩn nếu sau này trồng cây/detail lên terrain).
            t.treeDistance = 120f;
            t.treeBillboardDistance = 60f;
            t.treeCrossFadeLength = 5f;
            t.detailObjectDistance = 60f;
            t.detailObjectDensity = 0.7f;
            EditorUtility.SetDirty(t);
        }

        sb.AppendLine($"Terrain: pixelError=6, basemapDist=120, treeDist=120, detailDist=60 ({terr.Length} terrain).");
    }

    // ----------------------------------------------------------- Shadow/URP
    private static void TuneShadowsUrp(StringBuilder sb)
    {
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
        if (urp == null)
        {
            sb.AppendLine("URP asset NULL - skip shadow tune");
            return;
        }

        var so = new SerializedObject(urp);
        SetFloat(so, "m_ShadowDistance", 45f);       // bóng chỉ tính trong 45m quanh camera
        SetInt(so, "m_ShadowCascadeCount", 2);
        SetInt(so, "m_MainLightShadowmapResolution", 1024);
        SetInt(so, "m_AdditionalLightsShadowmapResolution", 512);
        SetInt(so, "m_MSAA", 2);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);

        // Tắt bóng ở nhóm xa/nhiều vật (giữ bóng props gần + nhân vật).
        string[] noShadow =
        {
            "Nen_NuiXa", "Bien_RungVaVachDa", "AAA_WorldDressing",
            "ThamThucVat_Foliage", "ChiTiet_NenRung", "Rung_Nen_Xa",
        };
        int off = 0;
        foreach (string g in noShadow)
        {
            GameObject grp = GameObject.Find(g);
            if (grp == null)
            {
                continue;
            }

            foreach (var r in grp.GetComponentsInChildren<Renderer>(true))
            {
                if (r.shadowCastingMode != ShadowCastingMode.Off)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    off++;
                }
            }
        }

        sb.AppendLine($"URP: shadowDist=45, cascade=2, MSAA=2. Tắt đổ bóng thêm {off} renderer nhóm xa.");
    }

    // --------------------------------------------- Static batching + instancing
    private static void MarkStaticAndInstancing(StringBuilder sb)
    {
        int madeStatic = 0;
        GameObject mapRoot = GameObject.Find(MapRootName);
        if (mapRoot != null)
        {
            foreach (var r in mapRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer)
                {
                    continue;
                }

                if (r.GetComponent<KD_WaterFlow>() != null || r.transform.name.Contains("Water"))
                {
                    continue;
                }

                // LOD1 KHÔNG batch tĩnh (LODGroup cần bật/tắt renderer động).
                if (r.name.EndsWith("_LOD1") || r.GetComponentInParent<LODGroup>() != null)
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

        // Occludee cho cả LOD (để occlusion cull được), nhưng KHÔNG BatchingStatic.
        if (mapRoot != null)
        {
            foreach (var lg in mapRoot.GetComponentsInChildren<LODGroup>(true))
            {
                foreach (var r in lg.GetComponentsInChildren<Renderer>(true))
                {
                    var f = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
                    GameObjectUtility.SetStaticEditorFlags(
                        r.gameObject, f | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                }
            }
        }

        int inst = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Materials" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (m != null && !m.enableInstancing)
            {
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                inst++;
            }
        }

        sb.AppendLine($"Static-batch: {madeStatic} vật. GPU instancing bật thêm: {inst} material.");
    }

    // ------------------------------------------------------------------ Post
    private static void TunePost(StringBuilder sb)
    {
        int changed = 0;
        foreach (var vol in Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
        {
            if (vol.sharedProfile == null)
            {
                continue;
            }

            if (vol.sharedProfile.TryGet(out Bloom bloom))
            {
                // Tắt lọc chất lượng cao (đỡ tốn GPU, khác biệt rất nhỏ ở cảnh ngoài trời).
                bloom.highQualityFiltering.value = false;
                bloom.highQualityFiltering.overrideState = true;
                changed++;
            }

            EditorUtility.SetDirty(vol.sharedProfile);
        }

        sb.AppendLine($"Post: bloom high-quality filtering OFF ({changed} volume).");
    }

    // ------------------------------------------------------- Occlusion bake
    // Menu/batch riêng: bake occlusion mà không đụng các bước khác.
    [MenuItem("Kim Đồng/⚡ Bake Occlusion (thô, an toàn RAM)", priority = 6)]
    public static void BakeOcclusionOnlyFromMenu()
    {
        BakeOcclusionOnly();
    }

    public static void BakeOcclusionOnly()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        var sb = new StringBuilder();
        BakeOcclusion(sb);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log(sb.ToString() + "\nOCCLUSION BAKE DONE");
    }

    private static void BakeOcclusion(StringBuilder sb)
    {
        // Tham số THÔ để giảm mạnh số tile (tránh hết RAM trên map lớn).
        // smallestHole lớn -> ít tile hơn; smallestOccluder lớn -> chỉ vật to mới chặn.
        StaticOcclusionCulling.smallestOccluder = 12f;
        StaticOcclusionCulling.smallestHole = 1.25f;
        StaticOcclusionCulling.backfaceThreshold = 100f;

        StaticOcclusionCulling.Compute();

        sb.AppendLine("Occlusion Culling: đã bake (smallestOccluder=12, hole=1.25 — thô, an toàn RAM).");
    }

    // ------------------------------------------------------------- Helpers
    private static long CountTris()
    {
        long total = 0;
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            if (mf.sharedMesh != null && !mf.name.EndsWith("_LOD1"))
            {
                total += mf.sharedMesh.triangles.Length / 3;
            }
        }

        return total;
    }

    private static void SetFloat(SerializedObject so, string name, float v)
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

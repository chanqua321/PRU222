using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Biến khóm bụi nấp (mốc TUT_NupBui) từ 1 model lặp lại thành CỤM THỰC VẬT DÀY, tự nhiên,
/// đủ cao để che người chơi — mà KHÔNG đụng cơ chế ẩn nấp:
///  - Nhiều bụi (BR) nhiều cỡ/góc xoay xếp chồng thành hình móng ngựa, CHỪA lối vào.
///  - Xen cỏ cao, dương xỉ, đá nhỏ, lá rụng, cành khô, mảng rêu quanh gốc.
///  - Bám đất khít (không lơ lửng gốc), random scale/rotation/spacing chống lặp.
///  - Gắn KD_WindSway (đung đưa lá) + KD_BushRustle (xào xạc khi vào/ra).
///  - Tối ưu: tắt đổ bóng, static batching, bật GPU instancing cho vật liệu.
///
/// Bụi che vẫn mang tên "BR_HideCover" để KD_PlayerStatus nhận diện như cũ (giữ nguyên
/// collider/trigger/logic ẩn nấp). Idempotent: dựng lại group mỗi lần chạy.
/// Batch: -executeMethod KimDongBushDress.Run
/// </summary>
public static class KimDongBushDress
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "HideBush_NupBui";
    private const string MarkerName = "TUT_NupBui";

    private const string TallGrass = "Assets/Models/Foliage/TallGrass_Set.glb";
    private const string Ferns = "Assets/Models/Foliage/Ferns_Vines_Set.glb";
    private const string RocksSet = "Assets/Models/Foliage/Rocks_Set.glb";
    private const string Leaves = "Assets/Models/Foliage/Leaves_Debris_Ground_Set.glb";

    private static Terrain _terrain;
    private static readonly List<GameObject> _libs = new List<GameObject>();

    [MenuItem("Kim Đồng/🌿 Làm dày bụi nấp (stealth)", priority = 12)]
    public static void RunFromMenu()
    {
        Run();
        EditorSceneManager.SaveOpenScenes();
    }

    public static void Run()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        _terrain = Terrain.activeTerrain;

        GameObject marker = GameObject.Find(MarkerName);
        if (marker == null)
        {
            Debug.LogWarning("[BushDress] Khong thay moc TUT_NupBui.");
            return;
        }

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        GameObject bushTemplate = FindBushTemplate();
        if (bushTemplate == null)
        {
            Debug.LogWarning("[BushDress] Khong tim thay mau bui BR.");
            return;
        }

        Random.InitState(778);

        Vector3 m = marker.transform.position;
        m.y = GroundY(m.x, m.z);

        var group = new GameObject(GroupName);
        group.transform.position = m;

        // Lối vào mở về phía đường mòn (hướng -X, phía người chơi tới) -> chừa cung 135..225°.
        float openDir = 180f;
        BuildConcealRing(group.transform, bushTemplate, m, openDir);
        BuildFillBushes(group.transform, bushTemplate, m, openDir);
        BuildGroundBlend(group.transform, m);

        FinalizeCluster(group);

        var rustle = group.AddComponent<KD_BushRustle>();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("<color=#7CFC00>[BushDress] Da lam day khom bui nap tai TUT_NupBui. DONE</color>");
        CleanupLibs();
    }

    // Vòng bụi CAO che thân người (hình móng ngựa, chừa lối vào).
    private static void BuildConcealRing(Transform parent, GameObject template, Vector3 m, float openDir)
    {
        float[] angles = { openDir + 60f, openDir + 110f, openDir + 160f, openDir + 200f, openDir + 250f, openDir + 300f };
        foreach (float aDeg in angles)
        {
            float a = aDeg * Mathf.Deg2Rad;
            float r = Rand(1.15f, 1.5f);
            float x = m.x + Mathf.Cos(a) * r;
            float z = m.z + Mathf.Sin(a) * r;

            var bush = Clone(template, parent, "BR_HideCover");
            NormalizeFoliage(bush, x, z, Rand(1.9f, 2.35f), randomYaw: true, sway: 0.06f);
        }
    }

    // Bụi vừa/nhỏ lấp kẽ + vài bụi ngay tâm cho dày (vẫn chừa lối vào).
    private static void BuildFillBushes(Transform parent, GameObject template, Vector3 m, float openDir)
    {
        for (int i = 0; i < 7; i++)
        {
            float aDeg = Rand(0f, 360f);
            // né cung lối vào (openDir ± 45°) cho bụi thấp cạnh mép.
            if (Mathf.Abs(Mathf.DeltaAngle(aDeg, openDir)) < 45f && Random.value < 0.7f)
            {
                continue;
            }

            float a = aDeg * Mathf.Deg2Rad;
            float r = Rand(0.5f, 2.1f);
            float x = m.x + Mathf.Cos(a) * r;
            float z = m.z + Mathf.Sin(a) * r;

            var bush = Clone(template, parent, "BR_HideCover");
            NormalizeFoliage(bush, x, z, Rand(1.1f, 1.7f), randomYaw: true, sway: 0.08f);
        }
    }

    // Hòa gốc bụi với môi trường: cỏ cao, dương xỉ, đá nhỏ, lá rụng, cành khô, rêu.
    private static void BuildGroundBlend(Transform parent, Vector3 m)
    {
        List<GameObject> grass = LoadSet(TallGrass);
        List<GameObject> ferns = LoadSet(Ferns);
        List<GameObject> rocks = LoadSet(RocksSet);
        List<GameObject> leaves = LoadSet(Leaves);

        ScatterSet(parent, grass, m, 10, 0.4f, 2.6f, 0.45f, 0.8f, "Grass", sway: 0.12f);
        ScatterSet(parent, ferns, m, 3, 0.8f, 2.2f, 0.4f, 0.65f, "Fern", sway: 0.1f);
        ScatterSet(parent, rocks, m, 3, 0.9f, 2.4f, 0.2f, 0.45f, "Stone", sway: 0f);
        ScatterSet(parent, leaves, m, 4, 0.5f, 2.3f, 0.06f, 0.1f, "Leaves", sway: 0f);

        // Cành khô (1 thanh nhỏ nằm nghiêng).
        var twig = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        twig.name = "Twig";
        twig.transform.SetParent(parent, false);
        Object.DestroyImmediate(twig.GetComponent<Collider>());
        twig.transform.localScale = new Vector3(0.03f, 0.4f, 0.03f);
        Vector2 to = Random.insideUnitCircle * 1.6f;
        float tx = m.x + to.x;
        float tz = m.z + to.y;
        twig.transform.position = new Vector3(tx, GroundY(tx, tz) + 0.04f, tz);
        twig.transform.rotation = Quaternion.Euler(80f, Rand(0f, 360f), 0f);
        twig.GetComponent<MeshRenderer>().sharedMaterial = TwigMat();

        // Mảng rêu (đĩa dẹt xanh trầm dưới tâm bụi).
        var moss = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        moss.name = "Moss";
        moss.transform.SetParent(parent, false);
        Object.DestroyImmediate(moss.GetComponent<Collider>());
        moss.transform.localScale = new Vector3(1.8f, 0.01f, 1.6f);
        moss.transform.position = new Vector3(m.x, GroundY(m.x, m.z) + 0.02f, m.z);
        moss.GetComponent<MeshRenderer>().sharedMaterial = MossMat();
    }

    private static void ScatterSet(
        Transform parent, List<GameObject> set, Vector3 m, int count,
        float rMin, float rMax, float hMin, float hMax, string name, float sway)
    {
        if (set == null || set.Count == 0)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            float a = Rand(0f, 360f) * Mathf.Deg2Rad;
            float r = Rand(rMin, rMax);
            float x = m.x + Mathf.Cos(a) * r;
            float z = m.z + Mathf.Sin(a) * r;

            var g = Clone(set[Random.Range(0, set.Count)], parent, name);
            NormalizeFoliage(g, x, z, Rand(hMin, hMax), randomYaw: true, sway: sway);
        }
    }

    // ---------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------

    private static void FinalizeCluster(GameObject group)
    {
        foreach (var r in group.GetComponentsInChildren<MeshRenderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(
                r.gameObject,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);

            foreach (var mat in r.sharedMaterials)
            {
                if (mat != null)
                {
                    mat.enableInstancing = true;
                }
            }
        }
    }

    private static GameObject Clone(GameObject src, Transform parent, string name)
    {
        var go = (GameObject)Object.Instantiate(src, parent);
        go.name = name;
        go.hideFlags = HideFlags.None;
        go.SetActive(true);
        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c); // giữ nguyên: bụi nấp KHÔNG chắn đường
        }

        return go;
    }

    private static void NormalizeFoliage(GameObject go, float x, float z, float height, bool randomYaw, float sway)
    {
        if (randomYaw)
        {
            go.transform.rotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);
        }

        go.transform.localScale = Vector3.one;
        if (WorldBounds(go, out Bounds b) && b.size.y > 0.02f)
        {
            go.transform.localScale *= height / b.size.y;
        }

        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy, z);
        if (WorldBounds(go, out Bounds nb))
        {
            go.transform.position += Vector3.up * (gy - nb.min.y - 0.05f); // lún nhẹ 5cm cho khít đất
        }

        if (sway > 0f)
        {
            var w = go.GetComponent<KD_WindSway>();
            if (w == null)
            {
                w = go.AddComponent<KD_WindSway>();
            }

            w.swayAmount = sway;
            w.swaySpeed = Rand(0.45f, 0.7f);
            w.phaseOffset = Rand(0f, 6.28f);
        }
    }

    private static GameObject FindBushTemplate()
    {
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
        foreach (var rd in renderers)
        {
            Transform root = BushRoot(rd.transform);
            if (root != null && root.name != "BR_HideCover" && !root.name.StartsWith("Cover_"))
            {
                return root.gameObject;
            }
        }

        return null;
    }

    private static Transform BushRoot(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            string n = cur.name;
            if (n.StartsWith("BR") || n.StartsWith("Bui") || n.Contains("Bush"))
            {
                return cur;
            }

            cur = cur.parent;
        }

        return null;
    }

    private static List<GameObject> LoadSet(string path)
    {
        var glb = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (glb == null)
        {
            return null;
        }

        var lib = (GameObject)PrefabUtility.InstantiatePrefab(glb);
        lib.name = "__bushlib";
        lib.hideFlags = HideFlags.HideAndDontSave;
        _libs.Add(lib);

        var items = new List<GameObject>();
        foreach (Transform c in lib.transform)
        {
            if (c.GetComponentInChildren<MeshRenderer>() != null)
            {
                items.Add(c.gameObject);
            }
        }

        if (items.Count == 0 && lib.GetComponentInChildren<MeshRenderer>() != null)
        {
            items.Add(lib);
        }

        return items;
    }

    private static void CleanupLibs()
    {
        foreach (var l in _libs)
        {
            if (l != null)
            {
                Object.DestroyImmediate(l);
            }
        }

        _libs.Clear();
    }

    private static bool WorldBounds(GameObject go, out Bounds b)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0)
        {
            b = default;
            return false;
        }

        b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++)
        {
            b.Encapsulate(rs[i].bounds);
        }

        return true;
    }

    private static float GroundY(float x, float z)
    {
        return _terrain != null
            ? _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y
            : 0f;
    }

    private static float Rand(float a, float b)
    {
        return Random.Range(a, b);
    }

    private static Material _twig, _moss;

    private static Material TwigMat()
    {
        return _twig ??= MakeMat("Polish_Twig", new Color(0.28f, 0.20f, 0.12f), 0.05f);
    }

    private static Material MossMat()
    {
        return _moss ??= MakeMat("Polish_Moss", new Color(0.20f, 0.30f, 0.14f), 0.05f);
    }

    private static Material MakeMat(string name, Color color, float smooth)
    {
        string path = $"Assets/Materials/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            {
                System.IO.Directory.CreateDirectory("Assets/Materials");
                AssetDatabase.Refresh();
            }

            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            AssetDatabase.CreateAsset(m, path);
        }

        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", 0f);
        m.enableInstancing = true;
        return m;
    }
}

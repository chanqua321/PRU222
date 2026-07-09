using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Biến bụi BR ven đường từ "quả cầu đơn điệu" thành CỤM nhiều lớp (bụi lớn/nhỏ, cỏ, dương xỉ,
/// lá khô, đá, rêu) — KHÔNG xóa bụi gốc (giữ stealth/collider), chỉ BỔ SUNG quanh vị trí có sẵn.
/// Idempotent: nhóm "Road_BushClusters" dựng lại mỗi lần chạy.
/// </summary>
public static class KimDongRoadBushDress
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "Road_BushClusters";
    private const string HideGroup = "HideBush_NupBui";
    private const string RocksSet = "Assets/Models/Foliage/Rocks_Set.glb";

    private static readonly Vector2[] MainPath =
    {
        new Vector2(4f, 0f), new Vector2(16f, 2f), new Vector2(30f, -2f), new Vector2(44f, -4f),
        new Vector2(58f, 0f), new Vector2(74f, -2f), new Vector2(90f, 4f), new Vector2(104f, 0f),
    };

    private static Terrain _terrain;
    private static readonly List<GameObject> _libs = new List<GameObject>();

    public static void Run()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        _terrain = Terrain.activeTerrain;

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        GameObject bushTpl = FindBushTemplate();
        if (bushTpl == null)
        {
            Debug.LogWarning("[RoadBushDress] Khong tim thay mau BR.");
            return;
        }

        Mesh grassMesh = KimDongForestPolish.BuildGrassTuftMesh();
        Mesh fernMesh = KimDongForestPolish.BuildFernMesh();
        Material grassMat = MakeMat("RoadBush_Grass", new Color(0.36f, 0.48f, 0.22f));
        Material fernMat = MakeMat("RoadBush_Fern", new Color(0.26f, 0.40f, 0.18f));
        Material leafMat = MakeMat("RoadBush_Leaf", new Color(0.32f, 0.26f, 0.16f));
        Material mossMat = MakeMat("RoadBush_Moss", new Color(0.20f, 0.30f, 0.14f));
        List<GameObject> rocks = LoadSet(RocksSet);

        var group = new GameObject(GroupName);
        Transform hideRoot = GameObject.Find(HideGroup)?.transform;

        Random.InitState(20260710);
        int clusters = 0;

        foreach (Transform br in FindRoadBushes(hideRoot))
        {
            Vector3 c = br.position;
            if (DistanceToPath(c.x, c.z) > 9f)
            {
                continue; // chỉ bụi ven đường
            }

            // Cụm quanh bụi gốc — không đặt đều, jitter vị trí.
            Random.InitState(Hash(c));
            int layers = Random.Range(4, 8);
            for (int i = 0; i < layers; i++)
            {
                float ang = Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float r = Random.Range(0.35f, 1.6f);
                float x = c.x + Mathf.Cos(ang) * r;
                float z = c.z + Mathf.Sin(ang) * r;
                if (!SafeSpot(x, z))
                {
                    continue;
                }

                float pick = Random.value;
                if (pick < 0.38f)
                {
                    var b = Clone(bushTpl, group.transform, "BR_Cluster");
                    float h = Random.Range(0.9f, i < 2 ? 1.5f : 1.15f);
                    PlaceFoliage(b, x, z, h, Random.Range(0f, 360f));
                }
                else if (pick < 0.62f)
                {
                    PlaceProc(group.transform, grassMesh, grassMat, x, z, Random.Range(0.25f, 0.55f), "RB_Grass");
                }
                else if (pick < 0.78f)
                {
                    PlaceProc(group.transform, fernMesh, fernMat, x, z, Random.Range(0.4f, 0.75f), "RB_Fern");
                }
                else if (pick < 0.88f && rocks != null && rocks.Count > 0)
                {
                    var rock = Clone(rocks[Random.Range(0, rocks.Count)], group.transform, "RB_Rock");
                    PlaceFoliage(rock, x, z, Random.Range(0.15f, 0.35f), Random.Range(0f, 360f));
                }
                else if (pick < 0.94f)
                {
                    PlaceMossDisk(group.transform, mossMat, x, z);
                }
                else
                {
                    PlaceProc(group.transform, grassMesh, leafMat, x, z, Random.Range(0.06f, 0.12f), "RB_Leaf");
                }
            }

            clusters++;
        }

        Finalize(group);
        CleanupLibs();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"[RoadBushDress] DONE — {clusters} cum bui ven duong.");
    }

    private static IEnumerable<Transform> FindRoadBushes(Transform hideRoot)
    {
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
        foreach (Transform t in all)
        {
            if (!t.name.StartsWith("BR", System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (t.parent != null && t.parent.name.StartsWith("BR", System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (hideRoot != null && t.IsChildOf(hideRoot))
            {
                continue;
            }

            if (t.name.Contains("HideCover") || t.name.Contains("Cluster"))
            {
                continue;
            }

            if (t.GetComponentInChildren<MeshRenderer>() == null)
            {
                continue;
            }

            yield return t;
        }
    }

    private static void PlaceMossDisk(Transform parent, Material mat, float x, float z)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "RB_Moss";
        go.transform.SetParent(parent, false);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy + 0.02f, z);
        go.transform.localScale = new Vector3(Random.Range(0.5f, 0.9f), 0.03f, Random.Range(0.5f, 0.9f));
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
    }

    private static void PlaceProc(Transform parent, Mesh mesh, Material mat, float x, float z, float h, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy, z);
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        go.transform.localScale = Vector3.one * h;
        go.AddComponent<KD_WindSway>();
    }

    private static void PlaceFoliage(GameObject go, float x, float z, float height, float yaw)
    {
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.one;
        if (WorldBounds(go, out Bounds b) && b.size.y > 0.02f)
        {
            go.transform.localScale *= height / b.size.y;
        }

        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy, z);
        if (WorldBounds(go, out Bounds nb))
        {
            go.transform.position += Vector3.up * (gy - nb.min.y);
        }

        foreach (var c in go.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        go.AddComponent<KD_WindSway>();
    }

    private static GameObject FindBushTemplate()
    {
        var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include);
        foreach (var mf in filters)
        {
            Transform cur = mf.transform;
            while (cur != null)
            {
                if (cur.name.StartsWith("BR", System.StringComparison.OrdinalIgnoreCase) &&
                    cur.GetComponentInChildren<MeshRenderer>() != null)
                {
                    return cur.gameObject;
                }

                cur = cur.parent;
            }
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

        return items;
    }

    private static GameObject Clone(GameObject src, Transform parent, string name)
    {
        var go = (GameObject)Object.Instantiate(src, parent);
        go.name = name;
        return go;
    }

    private static void Finalize(GameObject group)
    {
        foreach (var r in group.GetComponentsInChildren<MeshRenderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bool sways = r.GetComponentInParent<KD_WindSway>() != null;
            GameObjectUtility.SetStaticEditorFlags(
                r.gameObject,
                sways ? StaticEditorFlags.OccludeeStatic
                    : StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            foreach (var m in r.sharedMaterials)
            {
                if (m != null)
                {
                    m.enableInstancing = true;
                }
            }
        }

        KimDongForestPolish.AddToChunkStreamer("Road_BushClusters");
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

    private static Material MakeMat(string name, Color c)
    {
        string path = $"Assets/Materials/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            AssetDatabase.CreateAsset(m, path);
        }

        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness"))
        {
            m.SetFloat("_Smoothness", 0.02f);
        }

        if (m.HasProperty("_Metallic"))
        {
            m.SetFloat("_Metallic", 0f);
        }

        if (m.HasProperty("_SpecularHighlights"))
        {
            m.SetFloat("_SpecularHighlights", 0f);
        }

        if (m.HasProperty("_EnvironmentReflections"))
        {
            m.SetFloat("_EnvironmentReflections", 0f);
        }

        m.enableInstancing = true;
        return m;
    }

    private static bool SafeSpot(float x, float z)
    {
        if (x < 2f || x > 108f || z < -25f || z > 25f)
        {
            return false;
        }

        return DistanceToPath(x, z) >= 1.8f;
    }

    private static float DistanceToPath(float x, float z)
    {
        var p = new Vector2(x, z);
        float min = float.MaxValue;
        for (int i = 0; i < MainPath.Length - 1; i++)
        {
            Vector2 a = MainPath[i];
            Vector2 b = MainPath[i + 1];
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            float d = Vector2.Distance(p, a + t * ab);
            if (d < min)
            {
                min = d;
            }
        }

        return min;
    }

    private static float GroundY(float x, float z)
    {
        return _terrain != null
            ? _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y
            : 0f;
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

    private static int Hash(Vector3 p)
    {
        int xi = Mathf.RoundToInt(p.x * 10f);
        int zi = Mathf.RoundToInt(p.z * 10f);
        unchecked
        {
            return (xi * 73856093) ^ (zi * 19349663);
        }
    }
}

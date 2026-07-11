using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// MAP UPGRADE — bổ sung prop môi trường mới từ D:\Model vào Level 1
/// (tre, nhà tranh, nhà Việt, rừng già nền, cuộn thư) mà không đụng layout/mission.
/// Idempotent: xoá nhóm MapUpgrade_NewAssets rồi dựng lại.
/// Menu: Kim Đồng / ★ Map Upgrade (prop mới từ D:\Model)
/// Batch: -executeMethod KimDongMapUpgrade.Run
/// </summary>
public static class KimDongMapUpgrade
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "MapUpgrade_NewAssets";
    private const string MapRoot = "=== MAP CHAN THAT (DOC) ===";

    private const string BambooPath = "Assets/Models/MapUpgrade/Bamboo_Grove_New.glb";
    private const string HenHousePath = "Assets/Models/MapUpgrade/Thatched_Hen_House_New.glb";
    private const string VietHousePath = "Assets/Models/MapUpgrade/Traditional_Vietnamese_House.glb";
    private const string ForestPath = "Assets/Models/MapUpgrade/Ancient_Forest_Backdrop.glb";
    private const string ScrollPath = "Assets/Models/MapUpgrade/Scroll_Vietnam.glb";

    private static readonly Vector2[] MainPath =
    {
        new Vector2(4f, 0f), new Vector2(16f, 2f), new Vector2(30f, -2f), new Vector2(44f, -4f),
        new Vector2(58f, 0f), new Vector2(74f, -2f), new Vector2(90f, 4f), new Vector2(104f, 0f),
    };

    private static Terrain _terrain;
    private static readonly List<GameObject> _libs = new List<GameObject>();

    [MenuItem("Kim Đồng/★ Map Upgrade (prop mới từ D:\\Model)", priority = 8)]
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

        AssetDatabase.Refresh();
        _terrain = Terrain.activeTerrain;

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        var group = new GameObject(GroupName);
        GameObject root = GameObject.Find(MapRoot);
        if (root != null)
        {
            group.transform.SetParent(root.transform, true);
        }

        Random.InitState(20260711);

        PlaceVillageDressing(group.transform);
        PlaceBambooCorridors(group.transform);
        PlaceForestBackdrop(group.transform);
        PlaceScrollLandmark(group.transform);

        FinalizeStatic(group);
        CleanupLibs();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("<color=#7CFC00>[MapUpgrade] Da bo sung prop moi tu D:\\Model vao Level1_Realistic. DONE</color>");
    }

    // Zone 1 — làng: nhà Việt + chuồng gà (né đường mòn)
    private static void PlaceVillageDressing(Transform parent)
    {
        Transform zone = NewChild(parent, "Zone1_Village_Upgrade");

        PlaceAsset(VietHousePath, zone, 0.5f, -8.5f, yaw: 25f, scale: 1.0f, minPathDist: 5f);
        PlaceAsset(VietHousePath, zone, 11f, 10f, yaw: -40f, scale: 0.85f, minPathDist: 5f);
        PlaceAsset(HenHousePath, zone, -2f, 6.5f, yaw: 110f, scale: 0.9f, minPathDist: 4.5f);
        PlaceAsset(HenHousePath, zone, 8f, -11f, yaw: -20f, scale: 0.75f, minPathDist: 4.5f);
    }

    // Zone 2 + biên — tre dày 2 bên hành lang stealth / biên rừng
    private static void PlaceBambooCorridors(Transform parent)
    {
        Transform zone = NewChild(parent, "Zone2_Bamboo_Upgrade");

        Vector2[] spots =
        {
            new Vector2(18f, 8f), new Vector2(20f, -9f),
            new Vector2(26f, 10f), new Vector2(28f, -11f),
            new Vector2(34f, 9f), new Vector2(36f, -10f),
            new Vector2(48f, 12f), new Vector2(50f, -13f),
            new Vector2(70f, 11f), new Vector2(72f, -12f),
            new Vector2(96f, 12f), new Vector2(100f, -11f),
        };

        for (int i = 0; i < spots.Length; i++)
        {
            float yaw = (i % 2 == 0) ? 15f + i * 7f : -25f - i * 5f;
            float sc = 0.55f + (i % 3) * 0.12f;
            PlaceAsset(BambooPath, zone, spots[i].x, spots[i].y, yaw: yaw, scale: sc, minPathDist: 4f);
        }
    }

    // Backdrop rừng già — xa path, 2 mép map
    private static void PlaceForestBackdrop(Transform parent)
    {
        Transform zone = NewChild(parent, "Backdrop_AncientForest");

        PlaceAsset(ForestPath, zone, 30f, 22f, yaw: 180f, scale: 1.4f, minPathDist: 14f, noCollider: true);
        PlaceAsset(ForestPath, zone, 55f, -24f, yaw: 0f, scale: 1.5f, minPathDist: 14f, noCollider: true);
        PlaceAsset(ForestPath, zone, 88f, 23f, yaw: 200f, scale: 1.35f, minPathDist: 14f, noCollider: true);
        PlaceAsset(ForestPath, zone, 105f, -22f, yaw: 20f, scale: 1.45f, minPathDist: 14f, noCollider: true);
    }

    // Landmark cuộn thư Việt — gần quest nhặt thư (không chắn path)
    private static void PlaceScrollLandmark(Transform parent)
    {
        Transform zone = NewChild(parent, "Landmark_Scroll");
        PlaceAsset(ScrollPath, zone, 2.5f, 3.2f, yaw: 45f, scale: 0.35f, minPathDist: 2.5f);
    }

    private static Transform NewChild(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static void PlaceAsset(
        string assetPath, Transform parent, float x, float z,
        float yaw = 0f, float scale = 1f, float minPathDist = 3.5f,
        bool noCollider = false)
    {
        if (DistanceToPath(x, z) < minPathDist)
        {
            Debug.LogWarning($"[MapUpgrade] Skip {assetPath} at ({x},{z}) — too close to path.");
            return;
        }

        GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (src == null)
        {
            Debug.LogWarning($"[MapUpgrade] Missing asset: {assetPath}");
            return;
        }

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
        if (inst == null)
        {
            inst = Object.Instantiate(src, parent);
        }

        inst.name = $"{src.name}_{x:0}_{z:0}";
        float y = GroundY(x, z);
        inst.transform.position = new Vector3(x, y, z);
        inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        inst.transform.localScale = Vector3.one * scale;

        SnapFeetToGround(inst);
        StripBlockingColliders(inst, noCollider);
        StripLightsAndCameras(inst);
    }

    private static void SnapFeetToGround(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return;
        }

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            b.Encapsulate(renderers[i].bounds);
        }

        Vector3 p = go.transform.position;
        float ground = GroundY(p.x, p.z);
        go.transform.position = new Vector3(p.x, ground + (p.y - b.min.y), p.z);
    }

    private static void StripBlockingColliders(GameObject go, bool stripAll)
    {
        foreach (var col in go.GetComponentsInChildren<Collider>(true))
        {
            if (stripAll || col is MeshCollider)
            {
                Object.DestroyImmediate(col);
            }
        }
    }

    private static void StripLightsAndCameras(GameObject go)
    {
        foreach (var light in go.GetComponentsInChildren<Light>(true))
        {
            Object.DestroyImmediate(light);
        }

        foreach (var cam in go.GetComponentsInChildren<Camera>(true))
        {
            Object.DestroyImmediate(cam);
        }
    }

    private static void FinalizeStatic(GameObject group)
    {
        foreach (var t in group.GetComponentsInChildren<Transform>(true))
        {
            GameObjectUtility.SetStaticEditorFlags(
                t.gameObject,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        foreach (var r in group.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            r.receiveShadows = true;
            if (r.sharedMaterial != null && r.sharedMaterial.enableInstancing == false)
            {
                // leave materials alone — just ensure renderers are sane
            }
        }
    }

    private static void CleanupLibs()
    {
        foreach (var lib in _libs)
        {
            if (lib != null)
            {
                Object.DestroyImmediate(lib);
            }
        }

        _libs.Clear();
    }

    private static float GroundY(float x, float z)
    {
        return _terrain != null
            ? _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y
            : 0f;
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
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Delete decorative props clearly outside Terrain_AAA, then add invisible MapBoundary_Walls.
/// Menu: Kim Đồng / Map Boundary Cleanup
/// Batch: -executeMethod MapBoundaryCleanup.Run
/// </summary>
public static class MapBoundaryCleanup
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string TerrainName = "Terrain_AAA";
    private const string WallsParentName = "MapBoundary_Walls";
    private const string ReportPath = "Assets/Editor/DeepAudit/MapBoundary_Cleanup_Report.txt";

    private const float OutsideMargin = 2f;
    private const float WallInset = 1.5f;
    private const float WallHeight = 16f;
    private const float WallThickness = 1f;
    private const float WallY = 8f;

    private static readonly string[] ProtectContains =
    {
        "Player", "KimDong", "CanBo", "Guard", "SPAWN", "EXTRACTION", "QUEST_", "TUT_",
        "DANGER_", "PatrolRoute", "Beacon", "WP_", "OpenWorldCamera", "Main Camera",
        "Directional Light", "NavMesh", "Playthrough", "EventSystem", "Global Volume",
        "PostProcess", "Audio", "Manager", "System", "Trigger", "Zone", "Collider_Path",
        "MapBoundary", "Terrain_AAA", "Water", "Stream", "River"
    };

    private static readonly string[] DecorativeContains =
    {
        "Bamboo", "Bush", "Tree", "Cay", "Stove", "Village_Prop", "Rock", "Da",
        "Prop", "Foliage", "Grass", "Fern", "Plant", "Stone", "Log", "Barrel",
        "Fence", "Pot", "Basket", "Torch", "Lamp", "Cart", "Crate", "Box",
        "Outpost_Prop", "OilDrum", "Backdrop", "Mountain",
        "Thu", "Ancient", "Dense", "Thick", "Highland", "Tangle",
        "Grove", "Forest", "LOD", "Stove", "Bep"
    };

    [MenuItem("Kim Đồng/Map Boundary Cleanup", priority = 15)]
    public static void RunFromMenu() => Run(exitWhenDone: false);

    /// <summary>Batch: -executeMethod MapBoundaryCleanup.BatchRun</summary>
    public static void BatchRun() => Run(exitWhenDone: true);

    /// <summary>Batch cleanup + Windows build. -executeMethod MapBoundaryCleanup.BatchRunAndBuild</summary>
    public static void BatchRunAndBuild()
    {
        Run(exitWhenDone: false);
        KimDongBuild.BuildWindows();
        EditorApplication.Exit(0);
    }

    public static void Run() => Run(exitWhenDone: false);

    public static void Run(bool exitWhenDone)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () => Run(exitWhenDone);
            return;
        }

        EnsureScene();

        var terrainGo = GameObject.Find(TerrainName);
        if (terrainGo == null)
        {
            Debug.LogError($"[MapBoundaryCleanup] {TerrainName} not found.");
            if (exitWhenDone) EditorApplication.Exit(1);
            return;
        }

        var terrain = terrainGo.GetComponent<Terrain>();
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("[MapBoundaryCleanup] Terrain component/data missing.");
            if (exitWhenDone) EditorApplication.Exit(1);
            return;
        }

        Vector3 tp = terrainGo.transform.position;
        Vector3 size = terrain.terrainData.size;
        float minX = tp.x;
        float maxX = tp.x + size.x;
        float minZ = tp.z;
        float maxZ = tp.z + size.z;

        var sb = new StringBuilder();
        sb.AppendLine("=== MapBoundary Cleanup Report ===");
        sb.AppendLine($"Terrain: {TerrainName}");
        sb.AppendLine($"Position: {tp}");
        sb.AppendLine($"Size: {size.x} x {size.y} x {size.z}");
        sb.AppendLine($"XZ AABB: X[{minX},{maxX}] Z[{minZ},{maxZ}]");
        sb.AppendLine($"Outside margin: {OutsideMargin}m");
        sb.AppendLine();

        int deleted = 0;
        int disabled = 0;
        int skippedGameplay = 0;
        int skippedInside = 0;
        var deletedNames = new List<string>();
        var disabledNames = new List<string>();

        var rootsToProcess = new HashSet<int>();
        var candidates = new List<GameObject>();

        var renderers = UnityEngine.Object.FindObjectsByType<Renderer>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (var r in renderers)
        {
            if (r == null || r.gameObject == null) continue;
            if (r is Terrain || r is TrailRenderer || r is LineRenderer || r is ParticleSystemRenderer)
                continue;

            Vector3 c = r.bounds.center;
            if (!IsClearlyOutside(c.x, c.z, minX, maxX, minZ, maxZ, OutsideMargin))
            {
                skippedInside++;
                continue;
            }

            var root = GetPropRoot(r.transform);
            if (root == null) continue;
            if (!rootsToProcess.Add(root.GetInstanceID())) continue;
            candidates.Add(root.gameObject);
        }

        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t == null || t.parent != null) continue;
            Vector3 p = t.position;
            if (!IsClearlyOutside(p.x, p.z, minX, maxX, minZ, maxZ, OutsideMargin + 5f))
                continue;
            if (!rootsToProcess.Add(t.GetInstanceID())) continue;
            if (IsProtected(t.name)) continue;
            if (!LooksDecorative(t.name)) continue;
            candidates.Add(t.gameObject);
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();

        foreach (var go in candidates)
        {
            if (go == null) continue;
            string name = go.name;

            if (IsProtected(name) || HasGameplayComponents(go))
            {
                skippedGameplay++;
                sb.AppendLine($"SKIP gameplay: {GetPath(go)}");
                continue;
            }

            if (go.GetComponent<Terrain>() != null
                || go.GetComponent<Camera>() != null
                || go.GetComponent<Light>() != null
                || name == WallsParentName
                || name == TerrainName)
            {
                skippedGameplay++;
                continue;
            }

            // Keep houses / stealth bushes if somehow outside — disable only
            bool keepSoft = name.IndexOf("Hen_House", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Nung_Stilt", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Bush_Stealth", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("NupBui", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("ThapCanh", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("ChoiCanh", StringComparison.OrdinalIgnoreCase) >= 0;

            if (keepSoft)
            {
                Undo.RecordObject(go, "Disable void soft-keep");
                go.SetActive(false);
                disabledNames.Add(GetPath(go));
                disabled++;
                continue;
            }

            if (LooksDecorative(name))
            {
                deletedNames.Add(GetPath(go));
                Undo.DestroyObjectImmediate(go);
                deleted++;
            }
            else
            {
                Undo.RecordObject(go, "Disable void prop");
                go.SetActive(false);
                disabledNames.Add(GetPath(go));
                disabled++;
            }
        }

        CreateOrReplaceWalls(minX, maxX, minZ, maxZ, tp.y);
        Undo.CollapseUndoOperations(undoGroup);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());

        sb.AppendLine();
        sb.AppendLine($"Deleted: {deleted}");
        foreach (var n in deletedNames) sb.AppendLine($"  DEL {n}");
        sb.AppendLine($"Disabled: {disabled}");
        foreach (var n in disabledNames) sb.AppendLine($"  OFF {n}");
        sb.AppendLine($"Skipped gameplay: {skippedGameplay}");
        sb.AppendLine($"Skipped inside/edge: {skippedInside}");
        sb.AppendLine("Walls: MapBoundary_Walls (4 BoxColliders, non-trigger)");
        sb.AppendLine("Scene saved.");

        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);
        File.WriteAllText(ReportPath, sb.ToString());
        AssetDatabase.Refresh();

        Debug.Log($"[MapBoundaryCleanup] deleted={deleted} disabled={disabled} walls=OK. Report: {ReportPath}");
        if (exitWhenDone) EditorApplication.Exit(0);
    }

    private static void EnsureScene()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path == null || !scene.path.Replace('\\', '/').EndsWith("Level1_Realistic.unity"))
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
    }

    private static bool IsClearlyOutside(float x, float z, float minX, float maxX, float minZ, float maxZ, float margin)
    {
        return x < minX - margin || x > maxX + margin || z < minZ - margin || z > maxZ + margin;
    }

    private static Transform GetPropRoot(Transform t)
    {
        // Prefer named prop instance under common env parents; else climb until near root
        Transform cur = t;
        while (cur.parent != null)
        {
            string pn = cur.parent.name;
            if (pn.StartsWith("Environment", StringComparison.OrdinalIgnoreCase)
                || pn.StartsWith("Props", StringComparison.OrdinalIgnoreCase)
                || pn.StartsWith("Village", StringComparison.OrdinalIgnoreCase)
                || pn.StartsWith("Forest", StringComparison.OrdinalIgnoreCase)
                || pn.StartsWith("Foliage", StringComparison.OrdinalIgnoreCase)
                || pn.StartsWith("MapComplete", StringComparison.OrdinalIgnoreCase)
                || pn == "Level1" || pn == "World" || pn == "SceneRoot")
            {
                return cur;
            }
            cur = cur.parent;
        }
        return cur;
    }

    private static bool IsProtected(string name)
    {
        if (string.IsNullOrEmpty(name)) return true;
        foreach (var p in ProtectContains)
        {
            if (name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static bool LooksDecorative(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        foreach (var d in DecorativeContains)
        {
            if (name.IndexOf(d, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        // Prefab instance clones often end with (Clone) or numbers
        return false;
    }

    private static bool HasGameplayComponents(GameObject go)
    {
        if (go.CompareTag("Player")) return true;
        if (go.GetComponentInChildren<NavMeshAgent>(true) != null) return true;
        if (go.GetComponentInChildren<CharacterController>(true) != null) return true;
        if (go.GetComponentInChildren<AudioListener>(true) != null) return true;

        // Common gameplay script name fragments via MonoBehaviour type names
        var behaviours = go.GetComponentsInChildren<MonoBehaviour>(true);
        foreach (var b in behaviours)
        {
            if (b == null) continue;
            string tn = b.GetType().Name;
            if (tn.IndexOf("Quest", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Guard", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("NPC", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Buffalo", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Stealth", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Hide", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Trigger", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Extraction", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Courier", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    private static void CreateOrReplaceWalls(float minX, float maxX, float minZ, float maxZ, float terrainY)
    {
        var existing = GameObject.Find(WallsParentName);
        if (existing != null)
            Undo.DestroyObjectImmediate(existing);

        var parent = new GameObject(WallsParentName);
        Undo.RegisterCreatedObjectUndo(parent, "Create MapBoundary_Walls");
        parent.layer = 0; // Default

        float inset = WallInset;
        float innerMinX = minX + inset;
        float innerMaxX = maxX - inset;
        float innerMinZ = minZ + inset;
        float innerMaxZ = maxZ - inset;
        float width = innerMaxX - innerMinX;
        float depth = innerMaxZ - innerMinZ;
        float midX = (innerMinX + innerMaxX) * 0.5f;
        float midZ = (innerMinZ + innerMaxZ) * 0.5f;
        float y = terrainY + WallY;

        // North (+Z), South (-Z), East (+X), West (-X)
        CreateWall(parent.transform, "Wall_North", new Vector3(midX, y, innerMaxZ), new Vector3(width + WallThickness, WallHeight, WallThickness));
        CreateWall(parent.transform, "Wall_South", new Vector3(midX, y, innerMinZ), new Vector3(width + WallThickness, WallHeight, WallThickness));
        CreateWall(parent.transform, "Wall_East", new Vector3(innerMaxX, y, midZ), new Vector3(WallThickness, WallHeight, depth + WallThickness));
        CreateWall(parent.transform, "Wall_West", new Vector3(innerMinX, y, midZ), new Vector3(WallThickness, WallHeight, depth + WallThickness));
    }

    private static void CreateWall(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Create wall");
        go.transform.SetParent(parent, true);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.identity;
        go.layer = 0;

        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = false;
        box.center = Vector3.zero;
        box.size = size;
        // No renderer — invisible
    }

    private static string GetPath(GameObject go)
    {
        var stack = new Stack<string>();
        var t = go.transform;
        while (t != null)
        {
            stack.Push(t.name);
            t = t.parent;
        }
        return string.Join("/", stack);
    }
}

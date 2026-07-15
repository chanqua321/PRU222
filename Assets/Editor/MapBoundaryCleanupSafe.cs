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
/// Safe map-boundary pass:
/// 1) Re-enable village parents wrongly disabled by aggressive cleanup
/// 2) Delete ONLY leaf decorative props whose transform.position is clearly outside Terrain_AAA
/// 3) Ensure MapBoundary_Walls exist
/// Batch: -executeMethod MapBoundaryCleanupSafe.BatchRunAndBuild
/// </summary>
public static class MapBoundaryCleanupSafe
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string TerrainName = "Terrain_AAA";
    private const string WallsParentName = "MapBoundary_Walls";
    private const string ReportPath = "Assets/Editor/DeepAudit/MapBoundary_Safe_Report.txt";

    private const float OutsideMargin = 2f;
    private const float WallInset = 1.5f;
    private const float WallHeight = 16f;
    private const float WallThickness = 1f;
    private const float WallY = 8f;

    private static readonly string[] ReenableExact =
    {
        "=== MAP CHAN THAT (DOC) ===",
        "MCP_VillageBelievable",
        "MCP_VillageFix",
        "MCP_Pass3_Story",
        "MCP_Pass4_VillageVariety",
        "House_Dressing",
        "Bridge_Dressing",
        "MCP_VillageBelievable",
    };

    private static readonly string[] ContainerProtect =
    {
        "MAP CHAN", "Dressing", "Pass", "Village", "EnvCompose", "MapComplete",
        "Z1_", "Z2_", "Z3_", "Z_", "World", "Level", "Root", "DOC",
        "StoryDress", "Believable", "Variety"
    };

    private static readonly string[] ProtectContains =
    {
        "Player", "KimDong", "CanBo", "Guard", "SPAWN", "EXTRACTION", "QUEST_", "TUT_",
        "DANGER_", "PatrolRoute", "Beacon", "WP_", "OpenWorldCamera", "Main Camera",
        "Directional Light", "NavMesh", "Playthrough", "EventSystem", "Global Volume",
        "PostProcess", "Audio", "Manager", "System", "Trigger", "Zone",
        "MapBoundary", "Terrain_AAA", "Water", "Stream", "River", "Bush_Stealth",
        "NupBui", "Hen_House", "Nung_Stilt", "ThapCanh", "ChoiCanh", "Buffalo", "Trau"
    };

    private static readonly string[] DecorativeLeaf =
    {
        "Bamboo_Grove", "Bamboo", "Bush_Dense", "Bush_Thick", "Bush_Highland", "Bush_Tangle",
        "Ancient_Tree", "Cay", "Rock", "Da", "Village_Prop", "Outpost_Prop", "OilDrum",
        "Forest_Backdrop", "Distant_Mountains", "Stove", "Bep", "Fence", "Pot",
        "Basket", "Torch", "Cart", "Crate", "Grass", "Fern", "Plant", "Log", "Barrel"
    };

    [MenuItem("Kim Đồng/Map Boundary Cleanup SAFE", priority = 16)]
    public static void RunFromMenu() => Run(false);

    public static void BatchRun() => Run(true);

    public static void BatchRunAndBuild()
    {
        Run(false);
        KimDongBuild.BuildWindows();
        EditorApplication.Exit(0);
    }

    public static void Run() => Run(false);

    public static void Run(bool exitWhenDone)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () => Run(exitWhenDone);
            return;
        }

        var scene = SceneManager.GetActiveScene();
        if (scene.path == null || !scene.path.Replace('\\', '/').EndsWith("Level1_Realistic.unity"))
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var terrainGo = GameObject.Find(TerrainName);
        if (terrainGo == null || terrainGo.GetComponent<Terrain>() == null)
        {
            Debug.LogError("[MapBoundaryCleanupSafe] Terrain_AAA missing");
            if (exitWhenDone) EditorApplication.Exit(1);
            return;
        }

        var terrain = terrainGo.GetComponent<Terrain>();
        Vector3 tp = terrainGo.transform.position;
        Vector3 size = terrain.terrainData.size;
        float minX = tp.x, maxX = tp.x + size.x, minZ = tp.z, maxZ = tp.z + size.z;

        var sb = new StringBuilder();
        sb.AppendLine("=== MapBoundary SAFE Report ===");
        sb.AppendLine($"Terrain AABB X[{minX},{maxX}] Z[{minZ},{maxZ}] margin={OutsideMargin}");

        int reenabled = 0;
        // Re-enable known parents + any inactive Firewood/FarmTool/Z1_Lang under map
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t == null) continue;
            string n = t.name;
            bool match = false;
            foreach (var exact in ReenableExact)
            {
                if (n == exact) { match = true; break; }
            }
            if (!match && (n == "Z1_Lang" || n == "Firewood" || n == "FarmTool"))
                match = true;

            if (!match) continue;
            if (!t.gameObject.activeSelf)
            {
                t.gameObject.SetActive(true);
                reenabled++;
                sb.AppendLine($"REENABLE {GetPath(t.gameObject)}");
            }
        }

        int deleted = 0;
        int disabled = 0;
        int skipped = 0;
        var deletedNames = new List<string>();

        // Collect leaf candidates by TRANSFORM position only (not renderer bounds)
        var seen = new HashSet<int>();
        var candidates = new List<Transform>();

        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (t == null) continue;
            string n = t.name;
            if (n.StartsWith("__FullOpt_LOD", StringComparison.OrdinalIgnoreCase))
                continue; // never touch LOD children alone
            if (!IsDecorativeLeafName(n)) continue;
            if (IsProtected(n) || IsContainerName(n)) continue;

            Vector3 p = t.position;
            if (!IsClearlyOutside(p.x, p.z, minX, maxX, minZ, maxZ, OutsideMargin))
            {
                skipped++;
                continue;
            }

            // Prefer the named decorative instance (self), not a deep mesh child
            var root = t;
            // If this is a mesh child under a decorative-named parent, use parent
            if (t.parent != null && IsDecorativeLeafName(t.parent.name))
                root = t.parent;

            if (!seen.Add(root.GetInstanceID())) continue;
            if (IsProtected(root.name) || HasGameplay(root.gameObject)) continue;
            if (IsContainerName(root.name)) continue;
            // Skip if parent is a container that lives ON map — still OK to delete this leaf if leaf pos outside
            candidates.Add(root);
        }

        foreach (var root in candidates)
        {
            if (root == null) continue;
            // Extra safety: child count of containers — if this object has >20 children and name looks like group, skip
            if (root.childCount > 25 && !IsDecorativeLeafName(root.name))
            {
                skipped++;
                continue;
            }

            deletedNames.Add(GetPath(root.gameObject));
            UnityEngine.Object.DestroyImmediate(root.gameObject);
            deleted++;
        }

        EnsureWalls(minX, maxX, minZ, maxZ, tp.y);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());

        sb.AppendLine($"Reenabled: {reenabled}");
        sb.AppendLine($"Deleted (void leaf props): {deleted}");
        foreach (var n in deletedNames) sb.AppendLine($"  DEL {n}");
        sb.AppendLine($"Disabled: {disabled}");
        sb.AppendLine($"Skipped inside/protected: {skipped}");
        sb.AppendLine("Walls: MapBoundary_Walls OK");
        sb.AppendLine("Scene saved.");

        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);
        File.WriteAllText(ReportPath, sb.ToString());
        Debug.Log($"[MapBoundaryCleanupSafe] reenabled={reenabled} deleted={deleted} walls=OK");

        if (exitWhenDone) EditorApplication.Exit(0);
    }

    private static bool IsDecorativeLeafName(string name)
    {
        foreach (var d in DecorativeLeaf)
        {
            if (name.IndexOf(d, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static bool IsContainerName(string name)
    {
        foreach (var c in ContainerProtect)
        {
            if (name.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0
                && !IsDecorativeLeafName(name))
                return true;
        }
        // Village_Prop_* is decorative leaf, not container — DecorativeLeaf wins above
        if (name.IndexOf("Village_Prop", StringComparison.OrdinalIgnoreCase) >= 0)
            return false;
        return false;
    }

    private static bool IsProtected(string name)
    {
        foreach (var p in ProtectContains)
        {
            if (name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static bool HasGameplay(GameObject go)
    {
        if (go.CompareTag("Player")) return true;
        if (go.GetComponentInChildren<NavMeshAgent>(true) != null) return true;
        if (go.GetComponentInChildren<CharacterController>(true) != null) return true;
        foreach (var b in go.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (b == null) continue;
            string tn = b.GetType().Name;
            if (tn.IndexOf("Quest", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Guard", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Stealth", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Hide", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Buffalo", StringComparison.OrdinalIgnoreCase) >= 0
                || tn.IndexOf("Trigger", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private static bool IsClearlyOutside(float x, float z, float minX, float maxX, float minZ, float maxZ, float margin)
    {
        return x < minX - margin || x > maxX + margin || z < minZ - margin || z > maxZ + margin;
    }

    private static void EnsureWalls(float minX, float maxX, float minZ, float maxZ, float terrainY)
    {
        var existing = GameObject.Find(WallsParentName);
        if (existing != null)
            UnityEngine.Object.DestroyImmediate(existing);

        var parent = new GameObject(WallsParentName);
        parent.layer = 0;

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

        MakeWall(parent.transform, "Wall_North", new Vector3(midX, y, innerMaxZ), new Vector3(width + WallThickness, WallHeight, WallThickness));
        MakeWall(parent.transform, "Wall_South", new Vector3(midX, y, innerMinZ), new Vector3(width + WallThickness, WallHeight, WallThickness));
        MakeWall(parent.transform, "Wall_East", new Vector3(innerMaxX, y, midZ), new Vector3(WallThickness, WallHeight, depth + WallThickness));
        MakeWall(parent.transform, "Wall_West", new Vector3(innerMinX, y, midZ), new Vector3(WallThickness, WallHeight, depth + WallThickness));
    }

    private static void MakeWall(Transform parent, string name, Vector3 pos, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, true);
        go.transform.position = pos;
        go.layer = 0;
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = false;
        box.size = size;
    }

    private static string GetPath(GameObject go)
    {
        var stack = new Stack<string>();
        var t = go.transform;
        while (t != null) { stack.Push(t.name); t = t.parent; }
        return string.Join("/", stack);
    }
}

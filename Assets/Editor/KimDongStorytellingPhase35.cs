using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Phase 3.5 — Environmental Storytelling (rare micro-scenes).
/// Visual only: spawns rare, non-repeating storytelling clusters around the forest.
/// - No gameplay changes, no layout changes, no asset replacement.
/// - Never blocks the main path; all spawned objects have NO colliders.
/// - Idempotent: rebuilds a single root group each run.
/// Report: Build/storytelling_phase35_report.txt
/// Batch: -executeMethod KimDongStorytellingPhase35.Run
/// </summary>
public static class KimDongStorytellingPhase35
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string RootName = "KD_Storytelling_Phase35";
    private const string ReportPath = "Build/storytelling_phase35_report.txt";

    // Rarity + budgets
    private const int TargetClusters = 28;               // rare overall
    private const int MaxClusters = 40;                  // hard cap
    private const int MaxObjectsPerCluster = 14;         // keeps draw calls reasonable

    // Safe placement
    private const float MinPathClear = 2.2f;
    private const float MinOtherClusterDist = 18f;

    private static readonly Vector2[] MainPath =
    {
        new Vector2(4f, 0f), new Vector2(16f, 2f), new Vector2(30f, -2f), new Vector2(44f, -4f),
        new Vector2(58f, 0f), new Vector2(74f, -2f), new Vector2(90f, 4f), new Vector2(104f, 0f),
    };

    private enum ClusterType
    {
        FallenLog,
        OldStump,
        MushroomColony,
        BirdNest,
        LeafPile,
        BrokenBranches,
        MossRock,
        Erosion,
        AnimalTrail,
        AbandonedCamp,
    }

    private static Terrain _terrain;
    private static Mesh _grassMesh;
    private static Mesh _fernMesh;

    // Reused materials (instancing forced on)
    private static Material _leafMat;
    private static Material _mossMat;
    private static Material _stoneMat;
    private static Material _twigMat;
    private static Material _dirtMat;
    private static Material _mushroomMat;

    [MenuItem("Kim Đồng/🪵 Phase 3.5 — Storytelling clusters (rare)", priority = 14)]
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
        WarmupAssets();

        // Idempotent rebuild root group.
        GameObject old = GameObject.Find(RootName);
        if (old != null)
        {
            Object.DestroyImmediate(old);
        }

        var root = new GameObject(RootName);
        GameObject mapRoot = GameObject.Find("=== MAP CHAN THAT (DOC) ===");
        if (mapRoot != null)
        {
            root.transform.SetParent(mapRoot.transform, true);
        }

        var report = new StringBuilder();
        report.AppendLine("=== ENVIRONMENTAL STORYTELLING — PHASE 3.5 ===");
        report.AppendLine($"Time: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        report.AppendLine($"Scene: {ScenePath}");
        report.AppendLine("Constraints: gameplay untouched, no colliders, rare clusters, no repeats.");
        report.AppendLine();

        int collidersBefore = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        int triggersBefore = CountTriggers();
        int baselineVeg = CountBaselineVegetationRenderers();

        // Anchors: prefer trees, fallback to bushes, then random points.
        List<Vector3> anchors = CollectAnchors();
        report.AppendLine($"Anchors: {anchors.Count}");
        report.AppendLine($"Baseline vegetation renderers (approx): {baselineVeg}");
        report.AppendLine();

        var usedSignatures = new HashSet<int>();
        var placedCenters = new List<Vector3>();
        var typeCounts = new Dictionary<ClusterType, int>();
        int clusters = 0;
        int objects = 0;
        int renderers = 0;

        // Deterministic shuffling for stable placements.
        var ordered = anchors
            .OrderBy(p => Mathf.PerlinNoise(p.x * 0.03f + 7.7f, p.z * 0.03f + 3.1f))
            .ToList();

        for (int i = 0; i < ordered.Count && clusters < MaxClusters; i++)
        {
            if (clusters >= TargetClusters && Random.value > 0.10f)
            {
                continue; // keep rare
            }

            Vector3 p = ordered[i];
            p.y = GroundY(p.x, p.z);

            if (!SafeSpot(p, placedCenters))
            {
                continue;
            }

            int seed = Hash(p) ^ 0x35A9D;
            Random.InitState(seed);

            ClusterType type = PickType(p);
            int signature = Signature(type, seed);
            if (usedSignatures.Contains(signature))
            {
                // Try a small variant; if still repeats, skip.
                signature = Signature(type, seed + 17);
                if (usedSignatures.Contains(signature))
                {
                    continue;
                }
            }

            // Build cluster
            var clusterGO = new GameObject($"P35_{type}_{clusters:00}");
            clusterGO.transform.SetParent(root.transform, false);
            clusterGO.transform.position = p;
            clusterGO.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            int made = BuildCluster(clusterGO.transform, type, p);
            if (made <= 0)
            {
                Object.DestroyImmediate(clusterGO);
                continue;
            }

            // Finalize (no colliders, no shadows, instancing on)
            int rCount = FinalizeCluster(clusterGO.transform);

            clusters++;
            objects += made;
            renderers += rCount;
            usedSignatures.Add(signature);
            placedCenters.Add(p);
            typeCounts[type] = typeCounts.TryGetValue(type, out int c) ? c + 1 : 1;

            report.AppendLine($"{clusterGO.name} @ ({p.x:F1},{p.z:F1})  type={type}  objects={made}  renderers={rCount}");
        }

        int collidersAfter = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        int triggersAfter = CountTriggers();
        bool colliderOk = collidersAfter == collidersBefore && triggersAfter == triggersBefore;

        report.AppendLine();
        report.AppendLine("=== REPORT ===");
        report.AppendLine($"Storytelling clusters: {clusters}");
        report.AppendLine($"Decor objects spawned: {objects}");
        report.AppendLine($"Estimated extra renderers: {renderers}");
        report.AppendLine("Cluster types:");
        foreach (var kv in typeCounts.OrderByDescending(k => k.Value))
        {
            report.AppendLine($"- {kv.Key}: {kv.Value}");
        }

        report.AppendLine();
        report.AppendLine("Performance impact (estimate):");
        report.AppendLine($"- Added renderers: +{renderers} over baseline ~{baselineVeg} (~{(baselineVeg > 0 ? (100f * renderers / baselineVeg) : 0f):F1}%)");
        report.AppendLine("- Shadows disabled; instancing forced ON; all spawned objects have no colliders.");

        report.AppendLine();
        report.AppendLine($"Collider changes: {(colliderOk ? "0 (OK)" : $"{collidersBefore}->{collidersAfter} triggers {triggersBefore}->{triggersAfter}")}");
        report.AppendLine($"Gameplay compatibility: {(colliderOk ? "PASS" : "FAIL")}");

        string absReport = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, ReportPath);
        Directory.CreateDirectory(Path.GetDirectoryName(absReport)!);
        File.WriteAllText(absReport, report.ToString());

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log($"[Storytelling Phase3.5] Done — {clusters} clusters, {objects} objects. Report: {ReportPath}");
    }

    // ---------------------------------------------------------------------
    // Placement + types
    // ---------------------------------------------------------------------

    private static ClusterType PickType(Vector3 p)
    {
        float road = DistanceToPath(p.x, p.z);
        float height01 = GetHeight01(p);

        // Rare camp traces: nearer to road but not on it.
        if (road < 10f && road > 4f && Random.value < 0.10f)
        {
            return ClusterType.AbandonedCamp;
        }

        // Animal trails: often near edge/roads.
        if (road < 14f && Random.value < 0.16f)
        {
            return ClusterType.AnimalTrail;
        }

        // Wet-ish lowlands: mushrooms, moss rocks.
        if (height01 < 0.35f && Random.value < 0.22f)
        {
            return Random.value < 0.6f ? ClusterType.MushroomColony : ClusterType.MossRock;
        }

        // General mix
        float u = Random.value;
        if (u < 0.18f) return ClusterType.FallenLog;
        if (u < 0.30f) return ClusterType.OldStump;
        if (u < 0.44f) return ClusterType.LeafPile;
        if (u < 0.58f) return ClusterType.BrokenBranches;
        if (u < 0.72f) return ClusterType.MossRock;
        if (u < 0.84f) return ClusterType.MushroomColony;
        if (u < 0.92f) return ClusterType.Erosion;
        return ClusterType.BirdNest;
    }

    private static int Signature(ClusterType type, int seed)
    {
        unchecked
        {
            // include a couple random-like bits to avoid identical compositions.
            int s = seed;
            s ^= (int)type * 73856093;
            s ^= (seed >> 3) * 19349663;
            return s;
        }
    }

    private static bool SafeSpot(Vector3 p, List<Vector3> placedCenters)
    {
        if (p.x < 2f || p.x > 118f || p.z < -38f || p.z > 38f)
        {
            return false;
        }

        if (DistanceToPath(p.x, p.z) < MinPathClear)
        {
            return false;
        }

        foreach (Vector3 c in placedCenters)
        {
            if (Vector2.Distance(new Vector2(c.x, c.z), new Vector2(p.x, p.z)) < MinOtherClusterDist)
            {
                return false;
            }
        }

        return true;
    }

    // ---------------------------------------------------------------------
    // Cluster builders (primitives only; no assets needed)
    // ---------------------------------------------------------------------

    private static int BuildCluster(Transform parent, ClusterType type, Vector3 center)
    {
        int made = 0;
        switch (type)
        {
            case ClusterType.FallenLog:
                made += AddLog(parent, center);
                made += AddMossPatch(parent, center, 0.9f, chance: 0.8f);
                made += AddLeafPile(parent, center, chance: 0.75f);
                made += AddMushrooms(parent, center, chance: 0.25f);
                break;

            case ClusterType.OldStump:
                made += AddStump(parent, center);
                made += AddMossPatch(parent, center, 0.75f, chance: 0.9f);
                made += AddTwigs(parent, center, count: Random.Range(1, 3));
                made += AddMushrooms(parent, center, chance: 0.30f);
                break;

            case ClusterType.MushroomColony:
                made += AddMushrooms(parent, center, chance: 1f, extra: Random.Range(6, 14));
                made += AddMossPatch(parent, center, 0.65f, chance: 0.85f);
                break;

            case ClusterType.BirdNest:
                made += AddNest(parent, center);
                made += AddBrokenBranch(parent, center, count: Random.Range(1, 2));
                break;

            case ClusterType.LeafPile:
                made += AddLeafPile(parent, center, chance: 1f);
                made += AddTwigs(parent, center, count: Random.Range(1, 3));
                break;

            case ClusterType.BrokenBranches:
                made += AddBrokenBranch(parent, center, count: Random.Range(2, 5));
                made += AddLeafPile(parent, center, chance: 0.55f);
                break;

            case ClusterType.MossRock:
                made += AddMossRock(parent, center, count: Random.Range(1, 3));
                made += AddMossPatch(parent, center, 0.8f, chance: 0.7f);
                break;

            case ClusterType.Erosion:
                made += AddErosionTrace(parent, center);
                break;

            case ClusterType.AnimalTrail:
                made += AddAnimalTrail(parent, center);
                break;

            case ClusterType.AbandonedCamp:
                made += AddCampTrace(parent, center);
                break;
        }

        return Mathf.Min(made, MaxObjectsPerCluster);
    }

    private static int AddLog(Transform parent, Vector3 c)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "Log";
        go.transform.SetParent(parent, false);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<MeshRenderer>().sharedMaterial = _twigMat;
        go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        float len = Random.Range(1.8f, 3.4f);
        float r = Random.Range(0.14f, 0.22f);
        Vector2 off = Random.insideUnitCircle * 0.6f;
        float yaw = Random.Range(0f, 360f);
        go.transform.position = new Vector3(c.x + off.x, GroundY(c.x + off.x, c.z + off.y) + 0.08f, c.z + off.y);
        go.transform.rotation = Quaternion.Euler(90f, yaw, Random.Range(-8f, 8f));
        go.transform.localScale = new Vector3(r, len * 0.5f, r);
        return 1;
    }

    private static int AddStump(Transform parent, Vector3 c)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "Stump";
        go.transform.SetParent(parent, false);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<MeshRenderer>().sharedMaterial = _twigMat;
        go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        float h = Random.Range(0.25f, 0.55f);
        float r = Random.Range(0.18f, 0.32f);
        Vector2 off = Random.insideUnitCircle * 0.35f;
        go.transform.position = new Vector3(c.x + off.x, GroundY(c.x + off.x, c.z + off.y) + h * 0.5f, c.z + off.y);
        go.transform.rotation = Quaternion.Euler(Random.Range(-6f, 6f), Random.Range(0f, 360f), Random.Range(-6f, 6f));
        go.transform.localScale = new Vector3(r, h * 0.5f, r);
        return 1;
    }

    private static int AddMushrooms(Transform parent, Vector3 c, float chance, int extra = 0)
    {
        if (Random.value > chance)
        {
            return 0;
        }

        int n = extra > 0 ? extra : Random.Range(4, 10);
        int made = 0;
        for (int i = 0; i < n && made < 10; i++)
        {
            Vector2 off = Random.insideUnitCircle * Random.Range(0.25f, 0.85f);
            float x = c.x + off.x;
            float z = c.z + off.y;
            float gy = GroundY(x, z);

            var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stem.name = "MushroomStem";
            stem.transform.SetParent(parent, false);
            Object.DestroyImmediate(stem.GetComponent<Collider>());
            stem.GetComponent<MeshRenderer>().sharedMaterial = _dirtMat;
            stem.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            float h = Random.Range(0.05f, 0.11f);
            float r = Random.Range(0.012f, 0.02f);
            stem.transform.position = new Vector3(x, gy + h * 0.5f, z);
            stem.transform.localScale = new Vector3(r, h * 0.5f, r);

            var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cap.name = "MushroomCap";
            cap.transform.SetParent(parent, false);
            Object.DestroyImmediate(cap.GetComponent<Collider>());
            cap.GetComponent<MeshRenderer>().sharedMaterial = _mushroomMat;
            cap.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            float cr = Random.Range(0.035f, 0.07f);
            cap.transform.position = new Vector3(x, gy + h + cr * 0.35f, z);
            cap.transform.localScale = new Vector3(cr * 1.2f, cr * 0.65f, cr * 1.2f);

            made += 2;
        }

        return made;
    }

    private static int AddNest(Transform parent, Vector3 c)
    {
        // Nest: small twig ring + leaf tufts.
        int made = 0;
        Vector2 off = Random.insideUnitCircle * 0.45f;
        Vector3 p = new Vector3(c.x + off.x, GroundY(c.x + off.x, c.z + off.y) + 0.10f, c.z + off.y);

        var bowl = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bowl.name = "NestBowl";
        bowl.transform.SetParent(parent, false);
        Object.DestroyImmediate(bowl.GetComponent<Collider>());
        bowl.GetComponent<MeshRenderer>().sharedMaterial = _twigMat;
        bowl.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        bowl.transform.position = p;
        bowl.transform.localScale = new Vector3(0.22f, 0.11f, 0.22f);
        made++;

        for (int i = 0; i < Random.Range(5, 9); i++)
        {
            made += AddSingleTwig(parent, p);
        }

        // A couple leaf tufts around
        if (_grassMesh != null && _leafMat != null)
        {
            for (int i = 0; i < Random.Range(2, 4); i++)
            {
                Vector2 o = Random.insideUnitCircle * 0.35f;
                AddProcedural(parent, _grassMesh, _leafMat, p.x + o.x, p.z + o.y, Random.Range(0.06f, 0.12f), sway: false, "NestLeaves");
                made++;
            }
        }

        return made;
    }

    private static int AddLeafPile(Transform parent, Vector3 c, float chance)
    {
        if (Random.value > chance || _grassMesh == null || _leafMat == null)
        {
            return 0;
        }

        Vector2 off = Random.insideUnitCircle * 0.55f;
        float x = c.x + off.x;
        float z = c.z + off.y;
        AddProcedural(parent, _grassMesh, _leafMat, x, z, Random.Range(0.09f, 0.18f), sway: false, "LeafPile");
        return 1;
    }

    private static int AddTwigs(Transform parent, Vector3 c, int count)
    {
        int made = 0;
        Vector3 p = new Vector3(c.x, GroundY(c.x, c.z) + 0.04f, c.z);
        for (int i = 0; i < count; i++)
        {
            made += AddSingleTwig(parent, p);
        }

        return made;
    }

    private static int AddSingleTwig(Transform parent, Vector3 p)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "Twig";
        go.transform.SetParent(parent, false);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = _twigMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        Vector2 off = Random.insideUnitCircle * 0.35f;
        float x = p.x + off.x;
        float z = p.z + off.y;
        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy + 0.04f, z);
        go.transform.localScale = new Vector3(0.02f, Random.Range(0.12f, 0.28f), 0.02f);
        go.transform.rotation = Quaternion.Euler(Random.Range(75f, 88f), Random.Range(0f, 360f), Random.Range(-20f, 20f));
        return 1;
    }

    private static int AddBrokenBranch(Transform parent, Vector3 c, int count)
    {
        int made = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 off = Random.insideUnitCircle * Random.Range(0.35f, 1.1f);
            Vector3 p = new Vector3(c.x + off.x, GroundY(c.x + off.x, c.z + off.y) + 0.05f, c.z + off.y);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "BrokenBranch";
            go.transform.SetParent(parent, false);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = _twigMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float len = Random.Range(0.35f, 0.85f);
            float rr = Random.Range(0.02f, 0.04f);
            go.transform.position = p;
            go.transform.rotation = Quaternion.Euler(Random.Range(75f, 88f), Random.Range(0f, 360f), Random.Range(-12f, 12f));
            go.transform.localScale = new Vector3(rr, len * 0.5f, rr);
            made++;
        }

        return made;
    }

    private static int AddMossPatch(Transform parent, Vector3 c, float radius, float chance)
    {
        if (Random.value > chance || _mossMat == null)
        {
            return 0;
        }

        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "MossPatch";
        go.transform.SetParent(parent, false);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = _mossMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Vector2 off = Random.insideUnitCircle * 0.45f;
        float x = c.x + off.x;
        float z = c.z + off.y;
        go.transform.position = new Vector3(x, GroundY(x, z) + 0.02f, z);
        go.transform.localScale = new Vector3(radius, 0.02f, radius * Random.Range(0.8f, 1.2f));
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        return 1;
    }

    private static int AddMossRock(Transform parent, Vector3 c, int count)
    {
        int made = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 off = Random.insideUnitCircle * Random.Range(0.4f, 1.2f);
            float x = c.x + off.x;
            float z = c.z + off.y;
            float gy = GroundY(x, z);

            var rock = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rock.name = "Rock";
            rock.transform.SetParent(parent, false);
            Object.DestroyImmediate(rock.GetComponent<Collider>());
            var r = rock.GetComponent<MeshRenderer>();
            r.sharedMaterial = _stoneMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            float s = Random.Range(0.18f, 0.42f);
            rock.transform.position = new Vector3(x, gy + s * 0.45f, z);
            rock.transform.localScale = new Vector3(s, s * Random.Range(0.7f, 1f), s);
            rock.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            made++;

            // Moss overlay as small disk on top
            if (_mossMat != null && Random.value < 0.75f)
            {
                var moss = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                moss.name = "RockMoss";
                moss.transform.SetParent(parent, false);
                Object.DestroyImmediate(moss.GetComponent<Collider>());
                moss.GetComponent<MeshRenderer>().sharedMaterial = _mossMat;
                moss.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                moss.transform.position = new Vector3(x, gy + s * 0.9f, z);
                moss.transform.localScale = new Vector3(s * 0.55f, 0.02f, s * 0.55f);
                moss.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                made++;
            }
        }

        return made;
    }

    private static int AddErosionTrace(Transform parent, Vector3 c)
    {
        // Visual-only: darker dirt strip + pebbles; no terrain deformation.
        int made = 0;
        Vector2 dir = Random.insideUnitCircle.normalized;
        float len = Random.Range(2.0f, 3.8f);
        int segs = Random.Range(4, 7);
        for (int i = 0; i < segs; i++)
        {
            float t = i / Mathf.Max(1f, segs - 1f);
            float x = c.x + dir.x * (t - 0.5f) * len + Random.Range(-0.15f, 0.15f);
            float z = c.z + dir.y * (t - 0.5f) * len + Random.Range(-0.15f, 0.15f);

            if (_grassMesh != null && _dirtMat != null && Random.value < 0.9f)
            {
                AddProcedural(parent, _grassMesh, _dirtMat, x, z, Random.Range(0.05f, 0.09f), sway: false, "ErosionDirt");
                made++;
            }

            if (_stoneMat != null && Random.value < 0.35f)
            {
                var peb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                peb.name = "ErosionPebble";
                peb.transform.SetParent(parent, false);
                Object.DestroyImmediate(peb.GetComponent<Collider>());
                peb.GetComponent<MeshRenderer>().sharedMaterial = _stoneMat;
                peb.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                float gy = GroundY(x, z);
                float s = Random.Range(0.06f, 0.12f);
                peb.transform.position = new Vector3(x, gy + s * 0.45f, z);
                peb.transform.localScale = Vector3.one * s;
                made++;
            }
        }

        return made;
    }

    private static int AddAnimalTrail(Transform parent, Vector3 c)
    {
        // Trail: a subtle line of flattened grass tufts.
        if (_grassMesh == null || _leafMat == null)
        {
            return 0;
        }

        int made = 0;
        Vector2 dir = Random.insideUnitCircle.normalized;
        float len = Random.Range(4.0f, 7.0f);
        int segs = Random.Range(7, 11);
        for (int i = 0; i < segs; i++)
        {
            float t = i / Mathf.Max(1f, segs - 1f);
            float x = c.x + dir.x * (t - 0.5f) * len + Random.Range(-0.18f, 0.18f);
            float z = c.z + dir.y * (t - 0.5f) * len + Random.Range(-0.18f, 0.18f);
            AddProcedural(parent, _grassMesh, _leafMat, x, z, Random.Range(0.05f, 0.10f), sway: false, "AnimalTrail");
            made++;
        }

        return made;
    }

    private static int AddCampTrace(Transform parent, Vector3 c)
    {
        // Camp trace: stone ring + ash/dirt patch + a couple broken sticks.
        int made = 0;
        float r0 = Random.Range(0.55f, 0.85f);

        // Ash patch
        if (_dirtMat != null)
        {
            var ash = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ash.name = "CampAsh";
            ash.transform.SetParent(parent, false);
            Object.DestroyImmediate(ash.GetComponent<Collider>());
            ash.GetComponent<MeshRenderer>().sharedMaterial = _dirtMat;
            ash.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ash.transform.position = new Vector3(c.x, GroundY(c.x, c.z) + 0.02f, c.z);
            ash.transform.localScale = new Vector3(r0 * 1.1f, 0.02f, r0 * 0.9f);
            ash.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            made++;
        }

        // Stone ring
        if (_stoneMat != null)
        {
            int stones = Random.Range(7, 12);
            for (int i = 0; i < stones; i++)
            {
                float a = (i / (float)stones) * Mathf.PI * 2f + Random.Range(-0.22f, 0.22f);
                float x = c.x + Mathf.Cos(a) * r0;
                float z = c.z + Mathf.Sin(a) * r0;
                float gy = GroundY(x, z);
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s.name = "CampStone";
                s.transform.SetParent(parent, false);
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.GetComponent<MeshRenderer>().sharedMaterial = _stoneMat;
                s.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                float ss = Random.Range(0.08f, 0.16f);
                s.transform.position = new Vector3(x, gy + ss * 0.45f, z);
                s.transform.localScale = new Vector3(ss, ss * Random.Range(0.7f, 1f), ss);
                made++;
            }
        }

        // A couple sticks
        made += AddBrokenBranch(parent, c, count: Random.Range(1, 3));
        return made;
    }

    private static void AddProcedural(Transform parent, Mesh mesh, Material mat, float x, float z, float scale, bool sway, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy + Random.Range(-0.01f, 0.02f), z);
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        go.transform.localScale = Vector3.one * scale * Random.Range(0.88f, 1.12f);

        if (sway)
        {
            var w = go.GetComponent<KD_WindSway>();
            if (w == null)
            {
                w = go.AddComponent<KD_WindSway>();
            }

            w.swayAmount = Random.Range(0.05f, 0.10f);
            w.swaySpeed = Random.Range(0.45f, 0.70f);
            w.phaseOffset = Random.Range(0f, 6.28f);
        }
    }

    private static int FinalizeCluster(Transform cluster)
    {
        // Ensure no colliders, shadows off, instancing on.
        foreach (Collider c in cluster.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        int rCount = 0;
        foreach (MeshRenderer r in cluster.GetComponentsInChildren<MeshRenderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bool sways = r.GetComponentInParent<KD_WindSway>() != null;
            GameObjectUtility.SetStaticEditorFlags(
                r.gameObject,
                sways ? StaticEditorFlags.OccludeeStatic
                    : StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);

            foreach (Material m in r.sharedMaterials)
            {
                if (m != null)
                {
                    m.enableInstancing = true;
                    EditorUtility.SetDirty(m);
                }
            }

            rCount++;
        }

        return rCount;
    }

    // ---------------------------------------------------------------------
    // Assets + utilities
    // ---------------------------------------------------------------------

    private static void WarmupAssets()
    {
        _grassMesh = KimDongForestPolish.BuildGrassTuftMesh();
        _fernMesh = KimDongForestPolish.BuildFernMesh();

        _leafMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Foliage_Leaves.mat")
                   ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/RoadBush_Leaf.mat");
        _mossMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Polish_Moss.mat")
                   ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/RoadBush_Moss.mat");
        _stoneMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Foliage_RockSmall.mat")
                    ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Env_Rock.mat");

        // Reuse existing twig/dirt if present; otherwise create lightweight URP/Lit mats.
        _twigMat = EnsureMat("Polish_Twig", new Color(0.28f, 0.20f, 0.12f));
        _dirtMat = EnsureMat("Polish_Dirt", new Color(0.18f, 0.16f, 0.13f));
        _mushroomMat = EnsureMat("Polish_Mushroom", new Color(0.72f, 0.66f, 0.54f));

        foreach (Material m in new[] { _leafMat, _mossMat, _stoneMat, _twigMat, _dirtMat, _mushroomMat })
        {
            if (m != null)
            {
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
            }
        }
    }

    private static Material EnsureMat(string name, Color baseColor)
    {
        string path = $"Assets/Materials/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            {
                AssetDatabase.CreateFolder("Assets", "Materials");
            }

            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            m = new Material(sh) { name = name };
            AssetDatabase.CreateAsset(m, path);
        }

        m.SetColor("_BaseColor", baseColor);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.02f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0f);
        if (m.HasProperty("_EnvironmentReflections")) m.SetFloat("_EnvironmentReflections", 0f);
        m.enableInstancing = true;
        return m;
    }

    private static List<Vector3> CollectAnchors()
    {
        var anchors = new List<Vector3>();

        // Trees (preferred)
        Transform[] all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (Transform t in all)
        {
            string n = t.name;
            if (n.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase))
            {
                // Root only (skip nested Cay children)
                if (t.parent != null && t.parent.name.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (t.GetComponentInChildren<MeshRenderer>(true) != null)
                {
                    anchors.Add(t.position);
                }
            }
        }

        // Bushes as extra anchors
        foreach (Transform t in all)
        {
            string n = t.name;
            if (n.StartsWith("BR", System.StringComparison.OrdinalIgnoreCase) || n.Contains("Bush") || n.StartsWith("Bui"))
            {
                if (t.parent != null && (t.parent.name.StartsWith("BR") || t.parent.name.StartsWith("Bui")))
                {
                    continue;
                }

                if (t.GetComponentInChildren<MeshRenderer>(true) != null)
                {
                    anchors.Add(t.position);
                }
            }
        }

        // Thin anchors for rarity (deterministic-ish) without LINQ DistinctBy (not available on older profiles).
        var result = new List<Vector3>();
        var seen = new HashSet<int>();
        foreach (Vector3 p in anchors)
        {
            if (DistanceToPath(p.x, p.z) <= 2.6f)
            {
                continue;
            }

            int h = Hash(new Vector3(p.x, 0f, p.z));
            if (seen.Add(h))
            {
                result.Add(p);
            }
        }

        return result;
    }

    private static int CountTriggers()
    {
        int n = 0;
        foreach (Collider c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c != null && c.isTrigger)
            {
                n++;
            }
        }

        return n;
    }

    private static int CountBaselineVegetationRenderers()
    {
        int count = 0;
        foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (r == null) continue;
            string n = r.gameObject.name;
            if (n.StartsWith("BR") || n.Contains("Understory") || n.Contains("Foliage") || n.Contains("Bush"))
            {
                count++;
                continue;
            }

            foreach (Material m in r.sharedMaterials)
            {
                if (m == null) continue;
                string mn = m.name;
                if (mn.Contains("Understory") || mn.Contains("Foliage") || mn.Contains("RoadBush"))
                {
                    count++;
                    break;
                }
            }
        }

        return Mathf.Max(1, count);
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
            if (d < min) min = d;
        }

        return min;
    }

    private static float GetHeight01(Vector3 worldPos)
    {
        if (_terrain == null || _terrain.terrainData == null)
        {
            return 0.5f;
        }

        Vector3 tp = _terrain.transform.position;
        Vector3 size = _terrain.terrainData.size;
        float nx = Mathf.InverseLerp(tp.x, tp.x + size.x, worldPos.x);
        float nz = Mathf.InverseLerp(tp.z, tp.z + size.z, worldPos.z);
        float h = _terrain.terrainData.GetInterpolatedHeight(nx, nz);
        return Mathf.Clamp01(h / Mathf.Max(0.0001f, size.y));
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


using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Phase 3 — Bush Layering & Vegetation Depth.
/// Visual polish only: adds layered decorative undergrowth around existing bushes while preserving gameplay.
/// - Does NOT replace assets or change layout.
/// - Keeps all existing colliders/triggers unchanged.
/// - Decorative meshes have NO colliders, shadows off, instancing on, and modest density budgets.
/// Report: Build/bush_layer_phase3_report.txt
/// Batch: -executeMethod KimDongBushLayerPhase3.Run
/// </summary>
public static class KimDongBushLayerPhase3
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string ReportPath = "Build/bush_layer_phase3_report.txt";

    private const string DecorRootName = "KD_BushDecor_Phase3";

    // Budget: max +30% objects compared to baseline vegetation renderers.
    private const float MaxExtraRatio = 0.30f;

    // Per-bush variability
    private const float MaxScaleJitter = 0.12f;

    // Zones (reuse path similar to other passes)
    private static readonly Vector2[] MainPath =
    {
        new Vector2(4f, 0f), new Vector2(16f, 2f), new Vector2(30f, -2f), new Vector2(44f, -4f),
        new Vector2(58f, 0f), new Vector2(74f, -2f), new Vector2(90f, 4f), new Vector2(104f, 0f),
    };

    private static Terrain _terrain;
    private static List<Bounds> _riverBoundsXZ;
    private static List<Bounds> _villageBoundsXZ;

    private static Mesh _grassMesh;
    private static Mesh _fernMesh;
    private static Mesh _flowerMesh;

    private static Material[] _grassMats;
    private static Material[] _fernMats;
    private static Material[] _flowerMats;
    private static Material _leafMat;
    private static Material _mossMat;
    private static Material _stoneMat;

    [MenuItem("Kim Đồng/🌿 Phase 3 — Bush layering (visual only)", priority = 13)]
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
        _riverBoundsXZ = CollectBoundsByMaterialName("Water_Stream");
        _villageBoundsXZ = CollectVillageBounds();

        WarmupAssets();

        var report = new StringBuilder();
        report.AppendLine("=== BUSH LAYER PHASE 3 — Layering & Vegetation Depth ===");
        report.AppendLine($"Time: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        report.AppendLine($"Scene: {ScenePath}");
        report.AppendLine("Constraints: gameplay untouched, no asset replacement, instancing preserved.");
        report.AppendLine();

        int collidersBefore = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        int triggersBefore = CountTriggers();
        int baselineVegRenderers = CountBaselineVegetationRenderers();
        int maxExtraObjects = Mathf.Max(1, Mathf.RoundToInt(baselineVegRenderers * MaxExtraRatio));

        List<Transform> bushes = CollectBushRoots();
        report.AppendLine($"Bush roots detected: {bushes.Count}");
        report.AppendLine($"Baseline vegetation renderers (approx): {baselineVegRenderers}");
        report.AppendLine($"Max extra objects budget (+{MaxExtraRatio:P0}): {maxExtraObjects}");
        report.AppendLine();

        int bushesProcessed = 0;
        int decorAdded = 0;
        int rendererAdded = 0;
        int instancingOffMats = 0;

        foreach (Transform bush in bushes)
        {
            if (decorAdded >= maxExtraObjects)
            {
                break;
            }

            // Idempotent per bush: rebuild only our child group.
            Transform decorRoot = EnsureDecorRoot(bush);
            ClearChildrenImmediate(decorRoot);

            Vector3 p = bush.position;
            p.y = GroundY(p.x, p.z);
            int seed = Hash(p);
            Random.InitState(seed);

            Zone z = ComputeZone(p);
            int target = TargetObjectsPerBush(z);
            target = Mathf.Min(target, maxExtraObjects - decorAdded);

            // Silhouette improvement: add 0-2 visual-only bush shells, asymmetric.
            int shells = z switch
            {
                Zone.Village => Random.value < 0.35f ? 0 : 1,
                Zone.Road => Random.value < 0.55f ? 0 : 1,
                _ => Random.value < 0.55f ? 1 : 2
            };
            shells = Mathf.Min(shells, Mathf.Max(0, target / 6));

            for (int i = 0; i < shells; i++)
            {
                if (decorAdded >= maxExtraObjects)
                {
                    break;
                }

                if (TryAddBushShell(decorRoot, bush, z))
                {
                    decorAdded++;
                    rendererAdded += CountRenderersInLastChild(decorRoot);
                }
            }

            // Ground blending: moss + leaf litter sometimes.
            if (decorAdded < maxExtraObjects && Random.value < 0.78f)
            {
                decorAdded += AddMossDisk(decorRoot, p, radius: Random.Range(0.45f, 0.95f));
                rendererAdded++;
            }

            if (decorAdded < maxExtraObjects && Random.value < 0.65f)
            {
                decorAdded += AddLeafLitter(decorRoot, p);
                rendererAdded++;
            }

            // Layered understory: not every element everywhere.
            int attempts = 0;
            int made = 0;
            while (made < target && decorAdded < maxExtraObjects && attempts < target * 3)
            {
                attempts++;

                float r = Random.Range(0.25f, ZoneRadius(z));
                float a = Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float x = p.x + Mathf.Cos(a) * r;
                float zz = p.z + Mathf.Sin(a) * r;

                if (!IsSafeDecorSpot(x, zz))
                {
                    continue;
                }

                float pick = Random.value;
                if (pick < FernChance(z))
                {
                    if (AddProcedural(decorRoot, _fernMesh, _fernMats[Random.Range(0, _fernMats.Length)], x, zz,
                            height: Random.Range(0.45f, z == Zone.River ? 1.05f : 0.85f),
                            sway: true,
                            name: "P3_Fern"))
                    {
                        made++;
                        decorAdded++;
                        rendererAdded++;
                    }
                }
                else if (pick < FernChance(z) + GrassChance(z))
                {
                    if (AddProcedural(decorRoot, _grassMesh, _grassMats[Random.Range(0, _grassMats.Length)], x, zz,
                            height: Random.Range(0.22f, z == Zone.River ? 0.70f : 0.55f),
                            sway: true,
                            name: "P3_Grass"))
                    {
                        made++;
                        decorAdded++;
                        rendererAdded++;
                    }
                }
                else if (pick < FernChance(z) + GrassChance(z) + 0.14f)
                {
                    // Tiny stones, twigs, roots (very sparse)
                    if (Random.value < 0.65f)
                    {
                        if (AddStone(decorRoot, x, zz))
                        {
                            made++;
                            decorAdded++;
                            rendererAdded++;
                        }
                    }
                    else
                    {
                        if (AddTwig(decorRoot, x, zz))
                        {
                            made++;
                            decorAdded++;
                            rendererAdded++;
                        }
                    }
                }
                else if (pick < FernChance(z) + GrassChance(z) + 0.14f + FlowerChance(z))
                {
                    // Small flowers (rare)
                    if (AddProcedural(decorRoot, _flowerMesh, _flowerMats[Random.Range(0, _flowerMats.Length)], x, zz,
                            height: Random.Range(0.14f, 0.26f),
                            sway: true,
                            name: "P3_Flower"))
                    {
                        made++;
                        decorAdded++;
                        rendererAdded++;
                    }
                }
                else
                {
                    // Low grass / leaf tufts as filler (sparse)
                    if (Random.value < 0.5f)
                    {
                        if (AddProcedural(decorRoot, _grassMesh, _leafMat, x, zz,
                                height: Random.Range(0.06f, 0.13f),
                                sway: false,
                                name: "P3_Leaves"))
                        {
                            made++;
                            decorAdded++;
                            rendererAdded++;
                        }
                    }
                    else
                    {
                        if (AddProcedural(decorRoot, _grassMesh, _mossMat, x, zz,
                                height: Random.Range(0.05f, 0.10f),
                                sway: false,
                                name: "P3_MossTuft"))
                        {
                            made++;
                            decorAdded++;
                            rendererAdded++;
                        }
                    }
                }
            }

            // Final polish on this bush decor.
            FinalizeDecor(decorRoot);
            instancingOffMats += EnsureInstancingOn(decorRoot);

            bushesProcessed++;
        }

        int collidersAfter = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        int triggersAfter = CountTriggers();

        bool colliderOk = collidersAfter == collidersBefore && triggersAfter == triggersBefore;

        report.AppendLine("=== SUMMARY ===");
        report.AppendLine($"Bushes processed: {bushesProcessed} / {bushes.Count}");
        report.AppendLine($"Decorative meshes added (objects): {decorAdded}");
        report.AppendLine($"Estimated extra renderers: {rendererAdded}");
        report.AppendLine($"Average objects per processed bush: {(bushesProcessed > 0 ? (decorAdded / (float)bushesProcessed) : 0f):F2}");
        report.AppendLine($"GPU Instancing: {(instancingOffMats == 0 ? "OK" : $"Some materials were forced ON ({instancingOffMats})")}");
        report.AppendLine($"Collider changes: {(colliderOk ? "0 (OK)" : $"{collidersBefore} -> {collidersAfter}, triggers {triggersBefore}->{triggersAfter}")}");
        report.AppendLine($"Gameplay compatibility: {(colliderOk ? "PASS" : "FAIL")}");
        report.AppendLine();
        report.AppendLine("Performance impact (estimate):");
        report.AppendLine($"- Added objects budget: {decorAdded}/{maxExtraObjects} ({(maxExtraObjects > 0 ? (100f * decorAdded / maxExtraObjects) : 0f):F1}%)");
        report.AppendLine("- Shadows disabled on decor; colliders removed from decor; instancing enabled.");

        string absReport = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, ReportPath);
        Directory.CreateDirectory(Path.GetDirectoryName(absReport)!);
        File.WriteAllText(absReport, report.ToString());

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        Debug.Log($"[BushLayer Phase3] Done — {bushesProcessed}/{bushes.Count} bushes, +{decorAdded} decor objects. Report: {ReportPath}");
    }

    // ---------------------------------------------------------------------
    // Bush detection (preserve gameplay)
    // ---------------------------------------------------------------------

    private static List<Transform> CollectBushRoots()
    {
        var roots = new HashSet<Transform>();
        MeshRenderer[] renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (MeshRenderer r in renderers)
        {
            Transform root = BushRoot(r.transform);
            if (root == null)
            {
                continue;
            }

            if (IsExcludedRoot(root))
            {
                continue;
            }

            roots.Add(root);
        }

        return roots.OrderBy(t => t.position.x).ThenBy(t => t.position.z).ToList();
    }

    private static Transform BushRoot(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            string n = cur.name;
            if (n.StartsWith("BR", System.StringComparison.OrdinalIgnoreCase) ||
                n.StartsWith("Bui", System.StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Bush"))
            {
                // Avoid catching tree roots.
                if (!n.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase))
                {
                    return cur;
                }
            }

            cur = cur.parent;
        }

        return null;
    }

    private static bool IsExcludedRoot(Transform root)
    {
        if (root == null)
        {
            return true;
        }

        // Exclude tutorial hide bush group (special gameplay) and previously generated groups.
        Transform p = root;
        while (p != null)
        {
            if (p.name == "HideBush_NupBui" || p.name == "Road_BushClusters" || p.name == "Forest_Understory")
            {
                return true;
            }

            p = p.parent;
        }

        return root.name == "BR_HideCover" || root.name.StartsWith("Cover_") || root.name.Contains(DecorRootName);
    }

    private static Transform EnsureDecorRoot(Transform bushRoot)
    {
        Transform existing = bushRoot.Find(DecorRootName);
        if (existing != null)
        {
            return existing;
        }

        var go = new GameObject(DecorRootName);
        go.transform.SetParent(bushRoot, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        return go.transform;
    }

    private static void ClearChildrenImmediate(Transform t)
    {
        for (int i = t.childCount - 1; i >= 0; i--)
        {
            Object.DestroyImmediate(t.GetChild(i).gameObject);
        }
    }

    // ---------------------------------------------------------------------
    // Zone logic (continuous, no borders)
    // ---------------------------------------------------------------------

    private enum Zone
    {
        Core,
        Edge,
        Road,
        Village,
        River,
        OpenField,
    }

    private static Zone ComputeZone(Vector3 p)
    {
        float road = DistanceToPath(p.x, p.z);
        float river = DistanceToBoundsXZ(p, _riverBoundsXZ);
        float village = DistanceToBoundsXZ(p, _villageBoundsXZ);

        // Weighted, continuous priority: village/road/river override densities.
        if (village < 18f)
        {
            return Zone.Village;
        }

        if (road < 7.5f)
        {
            return Zone.Road;
        }

        if (river < 10f)
        {
            return Zone.River;
        }

        // Open field proxy: smooth clearing noise.
        float n = Mathf.PerlinNoise(p.x * 0.012f + 17.3f, p.z * 0.012f + 9.1f);
        float clearing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.86f, n));
        if (clearing > 0.72f)
        {
            return Zone.OpenField;
        }

        // Core vs Edge: use approximate forest bounds from all bushes (cheap).
        // Since we don't have the full forest bounds cached here, approximate with map box.
        float edgeDist = DistanceToMapEdge(p.x, p.z);
        return edgeDist < 18f ? Zone.Edge : Zone.Core;
    }

    private static float DistanceToMapEdge(float x, float z)
    {
        // Level extents used elsewhere.
        float minX = 0f, maxX = 120f, minZ = -40f, maxZ = 40f;
        float dx = Mathf.Min(x - minX, maxX - x);
        float dz = Mathf.Min(z - minZ, maxZ - z);
        return Mathf.Min(dx, dz);
    }

    private static int TargetObjectsPerBush(Zone z)
    {
        // Base targets; overall budget will clamp.
        return z switch
        {
            Zone.Core => Random.Range(6, 11),       // dense
            Zone.Edge => Random.Range(4, 8),        // medium
            Zone.Road => Random.Range(2, 5),        // sparse
            Zone.Village => Random.Range(2, 4),     // trimmed/cleaner
            Zone.River => Random.Range(6, 12),      // more ferns/tall grass
            Zone.OpenField => Random.Range(3, 6),   // lighter
            _ => Random.Range(4, 8),
        };
    }

    private static float ZoneRadius(Zone z)
    {
        return z switch
        {
            Zone.Core => 2.6f,
            Zone.Edge => 2.2f,
            Zone.Road => 1.6f,
            Zone.Village => 1.4f,
            Zone.River => 2.8f,
            Zone.OpenField => 2.0f,
            _ => 2.2f,
        };
    }

    private static float FernChance(Zone z)
    {
        return z switch
        {
            Zone.River => 0.46f,
            Zone.Core => 0.28f,
            Zone.Edge => 0.24f,
            Zone.Road => 0.18f,
            Zone.Village => 0.14f,
            Zone.OpenField => 0.16f,
            _ => 0.22f,
        };
    }

    private static float GrassChance(Zone z)
    {
        return z switch
        {
            Zone.River => 0.34f,
            Zone.Core => 0.44f,
            Zone.Edge => 0.40f,
            Zone.Road => 0.38f,
            Zone.Village => 0.30f,
            Zone.OpenField => 0.46f,
            _ => 0.42f,
        };
    }

    private static float FlowerChance(Zone z)
    {
        return z switch
        {
            Zone.OpenField => 0.05f,
            Zone.Edge => 0.04f,
            Zone.Core => 0.02f,
            Zone.Road => 0.01f,
            Zone.Village => 0.01f,
            Zone.River => 0.02f,
            _ => 0.02f,
        };
    }

    // ---------------------------------------------------------------------
    // Decor placement
    // ---------------------------------------------------------------------

    private static bool TryAddBushShell(Transform parent, Transform bushRoot, Zone z)
    {
        // Clone the bush visuals only (remove colliders), to break spherical silhouette.
        var shell = Object.Instantiate(bushRoot.gameObject, parent);
        shell.name = "P3_BushShell";

        foreach (Collider c in shell.GetComponentsInChildren<Collider>(true))
        {
            Object.DestroyImmediate(c);
        }

        // Small asymmetric offsets/leans
        Vector2 off = Random.insideUnitCircle * (z == Zone.Village ? 0.35f : 0.55f);
        float lean = Random.Range(-7f, 7f);
        float yaw = Random.Range(0f, 360f);
        float sx = 1f + Random.Range(-MaxScaleJitter, MaxScaleJitter);
        float sy = 1f + Random.Range(-MaxScaleJitter, MaxScaleJitter);
        float sz = 1f + Random.Range(-MaxScaleJitter, MaxScaleJitter);

        shell.transform.localPosition = new Vector3(off.x, Random.Range(-0.06f, 0.03f), off.y);
        shell.transform.localRotation = Quaternion.Euler(lean, yaw, Random.Range(-4f, 4f));
        shell.transform.localScale = Vector3.Scale(shell.transform.localScale, new Vector3(sx, sy, sz));

        // Reduce density for some shells by disabling random child renderers (keeps organic open shapes).
        if (Random.value < 0.35f)
        {
            MeshRenderer[] rs = shell.GetComponentsInChildren<MeshRenderer>(true);
            foreach (MeshRenderer r in rs)
            {
                if (Random.value < 0.25f)
                {
                    r.enabled = false;
                }
            }
        }

        return shell.GetComponentInChildren<MeshRenderer>(true) != null;
    }

    private static int AddMossDisk(Transform parent, Vector3 center, float radius)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "P3_MossDisk";
        go.transform.SetParent(parent, false);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<MeshRenderer>().sharedMaterial = _mossMat;
        go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.transform.position = new Vector3(center.x, GroundY(center.x, center.z) + 0.02f, center.z);
        go.transform.localScale = new Vector3(radius, 0.02f, radius * Random.Range(0.85f, 1.15f));
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        return 1;
    }

    private static int AddLeafLitter(Transform parent, Vector3 center)
    {
        float x = center.x + Random.Range(-0.25f, 0.25f);
        float z = center.z + Random.Range(-0.25f, 0.25f);
        if (!IsSafeDecorSpot(x, z))
        {
            x = center.x;
            z = center.z;
        }

        if (AddProcedural(parent, _grassMesh, _leafMat, x, z, height: Random.Range(0.07f, 0.14f), sway: false, name: "P3_LeafLitter"))
        {
            return 1;
        }

        return 0;
    }

    private static bool AddStone(Transform parent, float x, float z)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "P3_Stone";
        go.transform.SetParent(parent, false);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = _stoneMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        float gy = GroundY(x, z);
        float s = Random.Range(0.08f, 0.18f) * (1f + Random.Range(-MaxScaleJitter, MaxScaleJitter));
        go.transform.position = new Vector3(x, gy + s * 0.45f, z);
        go.transform.localScale = new Vector3(s, s * Random.Range(0.7f, 1.0f), s);
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        return true;
    }

    private static bool AddTwig(Transform parent, float x, float z)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "P3_Twig";
        go.transform.SetParent(parent, false);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = _leafMat; // reuse leaf material (brown-ish) to avoid adding new shaders/materials
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy + 0.04f, z);
        go.transform.localScale = new Vector3(0.03f, Random.Range(0.18f, 0.34f), 0.03f);
        go.transform.rotation = Quaternion.Euler(Random.Range(70f, 88f), Random.Range(0f, 360f), Random.Range(-15f, 15f));
        return true;
    }

    private static bool AddProcedural(Transform parent, Mesh mesh, Material mat, float x, float z, float height, bool sway, string name)
    {
        if (mesh == null || mat == null)
        {
            return false;
        }

        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        float gy = GroundY(x, z);
        go.transform.position = new Vector3(x, gy + Random.Range(-0.02f, 0.02f), z);
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        float s = height * (1f + Random.Range(-MaxScaleJitter, MaxScaleJitter));
        go.transform.localScale = Vector3.one * s;

        if (sway)
        {
            var w = go.GetComponent<KD_WindSway>();
            if (w == null)
            {
                w = go.AddComponent<KD_WindSway>();
            }

            w.swayAmount = Random.Range(0.06f, 0.12f);
            w.swaySpeed = Random.Range(0.45f, 0.70f);
            w.phaseOffset = Random.Range(0f, 6.28f);
        }

        return true;
    }

    private static void FinalizeDecor(Transform decorRoot)
    {
        foreach (MeshRenderer r in decorRoot.GetComponentsInChildren<MeshRenderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            bool sways = r.GetComponentInParent<KD_WindSway>() != null;
            GameObjectUtility.SetStaticEditorFlags(
                r.gameObject,
                sways ? StaticEditorFlags.OccludeeStatic
                    : StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }
    }

    private static int EnsureInstancingOn(Transform decorRoot)
    {
        int forced = 0;
        foreach (MeshRenderer r in decorRoot.GetComponentsInChildren<MeshRenderer>(true))
        {
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null)
                {
                    continue;
                }

                if (!m.enableInstancing)
                {
                    m.enableInstancing = true;
                    EditorUtility.SetDirty(m);
                    forced++;
                }
            }
        }

        return forced;
    }

    // ---------------------------------------------------------------------
    // Asset warmup (reuse existing materials/meshes)
    // ---------------------------------------------------------------------

    private static void WarmupAssets()
    {
        _grassMesh = KimDongForestPolish.BuildGrassTuftMesh();
        _fernMesh = KimDongForestPolish.BuildFernMesh();
        _flowerMesh = KimDongForestPolish.BuildGrassTuftMesh();

        _grassMats = new[]
        {
            LoadMat("Assets/Materials/Understory_Grass0.mat"),
            LoadMat("Assets/Materials/Understory_Grass1.mat"),
            LoadMat("Assets/Materials/Understory_Grass2.mat"),
            LoadMat("Assets/Materials/Understory_GrassYellow.mat"),
        }.Where(m => m != null).ToArray();

        _fernMats = new[]
        {
            LoadMat("Assets/Materials/Understory_Fern0.mat"),
            LoadMat("Assets/Materials/Understory_Fern1.mat"),
        }.Where(m => m != null).ToArray();

        _flowerMats = new[]
        {
            LoadMat("Assets/Materials/Understory_FlowerWhite.mat"),
            LoadMat("Assets/Materials/Understory_FlowerYellow.mat"),
            LoadMat("Assets/Materials/Understory_FlowerRed.mat"),
        }.Where(m => m != null).ToArray();

        _leafMat = LoadMat("Assets/Materials/Foliage_Leaves.mat") ?? LoadMat("Assets/Materials/RoadBush_Leaf.mat");
        _mossMat = LoadMat("Assets/Materials/Polish_Moss.mat") ?? LoadMat("Assets/Materials/RoadBush_Moss.mat");
        _stoneMat = LoadMat("Assets/Materials/Foliage_RockSmall.mat") ?? LoadMat("Assets/Materials/Env_Rock.mat");

        // Ensure instancing stays enabled on reused mats.
        foreach (Material m in _grassMats.Concat(_fernMats).Concat(_flowerMats).Append(_leafMat).Append(_mossMat).Append(_stoneMat))
        {
            if (m != null)
            {
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
            }
        }
    }

    private static Material LoadMat(string path)
    {
        return AssetDatabase.LoadAssetAtPath<Material>(path);
    }

    // ---------------------------------------------------------------------
    // Reporting helpers
    // ---------------------------------------------------------------------

    private static int CountTriggers()
    {
        int n = 0;
        Collider[] all = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Collider c in all)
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
        // Approximate: renderers with foliage/understory/bush materials or bush-like names.
        int count = 0;
        MeshRenderer[] rs = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (MeshRenderer r in rs)
        {
            if (r == null)
            {
                continue;
            }

            string n = r.gameObject.name;
            if (n.StartsWith("BR") || n.Contains("Understory") || n.Contains("Foliage") || n.Contains("Bush"))
            {
                count++;
                continue;
            }

            foreach (Material m in r.sharedMaterials)
            {
                if (m == null)
                {
                    continue;
                }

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

    // ---------------------------------------------------------------------
    // World helpers
    // ---------------------------------------------------------------------

    private static float GroundY(float x, float z)
    {
        return _terrain != null
            ? _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y
            : 0f;
    }

    private static bool IsSafeDecorSpot(float x, float z)
    {
        // Avoid straight lines & roads: keep decor off main path centerline.
        if (x < 2f || x > 118f || z < -38f || z > 38f)
        {
            return false;
        }

        return DistanceToPath(x, z) >= 1.6f;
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

    private static List<Bounds> CollectBoundsByMaterialName(string contains)
    {
        var list = new List<Bounds>();
        MeshRenderer[] renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (MeshRenderer r in renderers)
        {
            if (r == null || r.sharedMaterials == null)
            {
                continue;
            }

            bool ok = false;
            foreach (Material m in r.sharedMaterials)
            {
                if (m != null && m.name.Contains(contains))
                {
                    ok = true;
                    break;
                }
            }

            if (ok)
            {
                list.Add(r.bounds);
            }
        }

        return list;
    }

    private static List<Bounds> CollectVillageBounds()
    {
        var list = new List<Bounds>();
        MeshRenderer[] renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (MeshRenderer r in renderers)
        {
            if (r == null)
            {
                continue;
            }

            string n = r.gameObject.name;
            if (!LooksLikeVillageObject(n))
            {
                continue;
            }

            list.Add(r.bounds);
        }

        return list;
    }

    private static bool LooksLikeVillageObject(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        return name.Contains("Home") ||
               name.Contains("Village") ||
               name.Contains("Hut") ||
               name.Contains("House") ||
               name.Contains("Lang") ||
               name.Contains("Nha") ||
               name.Contains("Thon") ||
               name.Contains("Market") ||
               name.Contains("Cho");
    }

    private static float DistanceToBoundsXZ(Vector3 worldPos, List<Bounds> bounds)
    {
        if (bounds == null || bounds.Count == 0)
        {
            return 999f;
        }

        float min = float.MaxValue;
        Vector2 p = new Vector2(worldPos.x, worldPos.z);
        foreach (Bounds b in bounds)
        {
            Vector3 c = b.center;
            Vector2 bc = new Vector2(c.x, c.z);
            float d = Vector2.Distance(p, bc) - Mathf.Max(b.extents.x, b.extents.z);
            if (d < min)
            {
                min = d;
            }
        }

        return Mathf.Max(0f, min);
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

    private static int CountRenderersInLastChild(Transform parent)
    {
        if (parent.childCount == 0)
        {
            return 0;
        }

        return parent.GetChild(parent.childCount - 1).GetComponentsInChildren<MeshRenderer>(true).Length;
    }
}


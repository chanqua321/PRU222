using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Phase 2 — tree color variation via weighted HSV palettes + spatial patches.
/// Batch: -executeMethod KimDongTreeColorPhase2.Run
/// Menu: Kim Đồng / Tree Color Phase 2 (HSV variants)
/// </summary>
public static class KimDongTreeColorPhase2
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string MatFolder = "Assets/Materials";
    private const string ReportPath = "Build/tree_color_phase2_report.txt";

    private const float AdjacentRadius = 10f;
    private const float DryClusterMinDist = 15f;
    private const float HueJitter = 3f / 360f;
    private const float SatJitter = 0.06f;
    private const float ValJitter = 0.06f;
    private const float ColorMatchEpsilon = 0.010f;
    private const float DryLeavesGlobalRatio = 0.02f;
    private const float ContextMax = 0.05f; // keep subtle <= 5%
    private const float RoadNear = 10f;
    private const float RiverNear = 12f;
    private const float ZoneMax = 0.03f; // Phase 2.5 max influence (3%)
    private const float EdgeBand = 22f; // meters from forest edge
    private const float VillageNear = 26f;

    private const int PalDarkForest = 0;
    private const int PalOlive = 1;
    private const int PalGrayGreen = 2;
    private const int PalWarmGreen = 3;
    private const int PalYellowGreen = 4;
    private const int PalDryLeaves = 5;

    private static readonly string[] PaletteNames =
    {
        "DarkForest",
        "Olive",
        "GrayGreen",
        "WarmGreen",
        "YellowGreen",
        "DryLeaves",
    };

    private static readonly (float h, float s, float v)[] PaletteHsv =
    {
        (125f / 360f, 0.52f, 0.30f),
        (85f / 360f, 0.38f, 0.38f),
        (115f / 360f, 0.22f, 0.40f),
        (108f / 360f, 0.46f, 0.44f),
        (95f / 360f, 0.48f, 0.50f),
        (45f / 360f, 0.36f, 0.42f),
    };

    // Related palettes for smooth transitions (hue-adjacent / natural blends).
    private static readonly int[][] RelatedPalettes =
    {
        new[] { PalOlive, PalWarmGreen, PalGrayGreen },
        new[] { PalDarkForest, PalWarmGreen, PalYellowGreen, PalDryLeaves },
        new[] { PalDarkForest, PalWarmGreen, PalOlive },
        new[] { PalDarkForest, PalOlive, PalYellowGreen, PalGrayGreen },
        new[] { PalOlive, PalWarmGreen, PalDryLeaves },
        new[] { PalOlive, PalYellowGreen },
    };

    private static readonly Vector2[] MainPath =
    {
        new Vector2(4f, 0f), new Vector2(16f, 2f), new Vector2(30f, -2f), new Vector2(44f, -4f),
        new Vector2(58f, 0f), new Vector2(74f, -2f), new Vector2(90f, 4f), new Vector2(104f, 0f),
    };

    private static Terrain _terrain;
    private static List<Bounds> _riverBoundsXZ;
    private static List<Bounds> _villageBoundsXZ;

    private struct TreeEntry
    {
        public Transform Transform;
        public Vector3 Position;
        public int Palette;
        public int Jitter;
        public Material InnerMat;
        public Material OuterMat;
        public Color BaseRgb;
        public float DryScore;
        public bool IsDryLeaves;
    }

    private struct ForestBounds
    {
        public float MinX, MaxX, MinZ, MaxZ;
    }

    [MenuItem("Kim Đồng/Tree Color Phase 2 (HSV variants)", priority = 7)]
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
        _riverBoundsXZ = CollectRiverBounds();
        _villageBoundsXZ = CollectVillageBounds();

        var report = new StringBuilder();
        report.AppendLine("=== TREE COLOR PHASE 2 (v2.5 — zones + weighted patches) ===");
        report.AppendLine($"Time: {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        report.AppendLine($"Scene: {ScenePath}");
        report.AppendLine();
        report.AppendLine("PALETTE WEIGHTS:");
        report.AppendLine("  Dark Forest Green 35% | Olive 25% | Warm Green 20%");
        report.AppendLine("  Yellow Green 12% | Gray Green 6% | Dry Leaves 2% (edge/road/isolated/old only)");
        report.AppendLine();
        report.AppendLine("JITTER: Hue ±3° | Sat ±6% | Value ±6%");
        report.AppendLine("PATCH: Perlin noise + neighbor palette blend (related hues)");
        report.AppendLine("RULE: No identical palette on directly adjacent trees");
        report.AppendLine("CONTEXT (subtle ≤5%): height + slope + river + road");
        report.AppendLine("ZONES (subtle ≤3%): ForestCore/Edge/OpenFields/NearVillages (continuous, no borders)");
        report.AppendLine();

        Material baseMat = AssetDatabase.LoadAssetAtPath<Material>($"{MatFolder}/Cay_Lit.mat");
        if (baseMat == null)
        {
            Debug.LogError("[TreeColor Phase2] Cay_Lit.mat not found.");
            return;
        }

        Dictionary<string, Material> pool = BuildMaterialPool(baseMat, report);
        List<TreeEntry> trees = CollectAndAssignTrees(pool, baseMat, report);

        int applied = ApplyMaterialsToTrees(trees);
        LogPaletteStats(trees, report);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        report.AppendLine();
        report.AppendLine($"SUMMARY: {pool.Count} variant materials, {trees.Count} trees, {applied} renderers updated.");

        string absReport = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, ReportPath);
        Directory.CreateDirectory(Path.GetDirectoryName(absReport)!);
        File.WriteAllText(absReport, report.ToString());

        Debug.Log($"[TreeColor Phase2] Done — {pool.Count} variants, {trees.Count} trees. Report: {ReportPath}");
    }

    private static Dictionary<string, Material> BuildMaterialPool(Material baseMat, StringBuilder report)
    {
        var pool = new Dictionary<string, Material>();
        report.AppendLine("=== GENERATED VARIANT MATERIALS ===");
        report.AppendLine();

        if (!AssetDatabase.IsValidFolder(MatFolder))
        {
            AssetDatabase.CreateFolder("Assets", "Materials");
        }

        for (int p = 0; p < PaletteHsv.Length; p++)
        {
            Color paletteRgb = Color.HSVToRGB(PaletteHsv[p].h, PaletteHsv[p].s, PaletteHsv[p].v);

            for (int j = 0; j < 3; j++)
            {
                var rng = new System.Random(p * 97 + j * 41 + 20260709);
                Color baseRgb = JitterHsv(paletteRgb, rng);

                CreateLayerMaterial(pool, baseMat, PaletteNames[p], j, "In", baseRgb, inner: true, report);
                CreateLayerMaterial(pool, baseMat, PaletteNames[p], j, "Out", baseRgb, inner: false, report);
            }
        }

        report.AppendLine();
        return pool;
    }

    private static void CreateLayerMaterial(
        Dictionary<string, Material> pool,
        Material baseMat,
        string paletteName,
        int jitterIndex,
        string layer,
        Color baseRgb,
        bool inner,
        StringBuilder report)
    {
        string matName = $"Cay_H2_{paletteName}_{jitterIndex}_{layer}";
        string path = $"{MatFolder}/{matName}.mat";

        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(baseMat) { name = matName };
            AssetDatabase.CreateAsset(m, path);
        }

        m.CopyPropertiesFromMaterial(baseMat);
        m.name = matName;

        Color c = inner ? AdjustInner(baseRgb) : AdjustOuter(baseRgb);
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color"))
        {
            m.SetColor("_Color", c);
        }

        ApplyDePlastic(m);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        pool[matName] = m;

        Color.RGBToHSV(c, out float h, out float s, out float v);
        report.AppendLine(path);
        report.AppendLine($"  Palette: {paletteName}  Jitter: {jitterIndex}  Layer: {layer}");
        report.AppendLine($"  HSV: H={h * 360f:F1}° S={s:P1} V={v:P1}");
        report.AppendLine($"  RGB: {ColorToHex(c)}");
        report.AppendLine();
    }

    private static List<TreeEntry> CollectAndAssignTrees(
        Dictionary<string, Material> pool,
        Material baseMat,
        StringBuilder report)
    {
        List<Transform> treeRoots = CollectForestTrees();
        var positions = treeRoots.Select(t => t.position).ToList();
        ForestBounds bounds = ComputeBounds(positions);

        var drySlots = PickDryLeavesSlots(treeRoots, bounds, report);

        report.AppendLine("=== TREE ASSIGNMENTS ===");
        report.AppendLine();

        var entries = new List<TreeEntry>();

        foreach (Transform t in treeRoots.OrderBy(tr => PatchNoise(tr.position.x, tr.position.z)))
        {
            Vector3 pos = t.position;
            var neighbors = GetAdjacentEntries(pos, entries);

            int palette = AssignPalette(pos, neighbors, bounds, drySlots.Contains(t), t);
            int jitter = MicroJitterIndex(pos, palette);

            Color baseRgb = ApplyZoneContext(ApplyTerrainContext(ColorFromPalette(palette, jitter), pos), pos, bounds);
            int attempt = 0;
            while (HasIdenticalColorNeighbor(pos, baseRgb, entries) && attempt < 24)
            {
                attempt++;
                jitter = (jitter + 1) % 3;
                baseRgb = ApplyZoneContext(ApplyTerrainContext(ColorFromPalette(palette, jitter), pos), pos, bounds);
                if (attempt > 8)
                {
                    baseRgb = JitterHsv(baseRgb, new System.Random(Hash(pos) + attempt * 53));
                }
            }

            Material inner;
            Material outer;
            string inKey = $"Cay_H2_{PaletteNames[palette]}_{jitter}_In";
            string outKey = $"Cay_H2_{PaletteNames[palette]}_{jitter}_Out";

            if (!pool.TryGetValue(inKey, out inner) || !pool.TryGetValue(outKey, out outer) ||
                (attempt >= 24 && HasIdenticalColorNeighbor(pos, baseRgb, entries)))
            {
                string uniqIn = $"Cay_H2_Uniq_{entries.Count}_In";
                string uniqOut = $"Cay_H2_Uniq_{entries.Count}_Out";
                inner = CreateUniqueMaterial(baseMat, uniqIn, AdjustInner(baseRgb), report);
                outer = CreateUniqueMaterial(baseMat, uniqOut, AdjustOuter(baseRgb), report);
                pool[uniqIn] = inner;
                pool[uniqOut] = outer;
                inKey = uniqIn;
                outKey = uniqOut;
            }

            var entry = new TreeEntry
            {
                Transform = t,
                Position = pos,
                Palette = palette,
                Jitter = jitter,
                InnerMat = inner,
                OuterMat = outer,
                BaseRgb = baseRgb,
                IsDryLeaves = palette == PalDryLeaves,
            };

            entries.Add(entry);
            LogTreeAssignment(report, t.name, entry, inKey, outKey, neighbors, attempt, bounds);
        }

        report.AppendLine();
        return entries;
    }

    private static int AssignPalette(
        Vector3 pos,
        List<TreeEntry> neighbors,
        ForestBounds bounds,
        bool forceDry,
        Transform tree)
    {
        if (forceDry)
        {
            return PalDryLeaves;
        }

        float patch = PatchNoise(pos.x, pos.z);
        float neighborBlend = 0f;
        if (neighbors.Count > 0)
        {
            neighborBlend = neighbors.Average(n => n.Palette / 5f);
            patch = Mathf.Lerp(patch, neighborBlend, 0.38f);
        }

        int preferred = WeightedPaletteFromUnit(patch);

        if (neighbors.Count == 0)
        {
            return preferred;
        }

        if (!neighbors.Any(n => n.Palette == preferred))
        {
            return preferred;
        }

        int[] related = RelatedPalettes[preferred];
        foreach (int candidate in related.OrderBy(c => PaletteDistance(c, preferred)))
        {
            if (neighbors.All(n => n.Palette != candidate))
            {
                return candidate;
            }
        }

        float avgPal = neighbors.Average(n => (float)n.Palette);
        int shifted = Mathf.RoundToInt(Mathf.Lerp(preferred, avgPal, 0.5f));
        shifted = Mathf.Clamp(shifted, 0, PaletteNames.Length - 1);

        for (int attempt = 0; attempt < PaletteNames.Length; attempt++)
        {
            int idx = (shifted + attempt) % PaletteNames.Length;
            if (idx == PalDryLeaves)
            {
                continue;
            }

            if (neighbors.All(n => n.Palette != idx))
            {
                return idx;
            }
        }

        foreach (int candidate in related)
        {
            if (candidate != PalDryLeaves)
            {
                return candidate;
            }
        }

        return PalOlive;
    }

    private static HashSet<Transform> PickDryLeavesSlots(
        List<Transform> trees,
        ForestBounds bounds,
        StringBuilder report)
    {
        var scored = new List<(Transform t, float score)>();
        var positions = trees.Select(t => t.position).ToList();

        foreach (Transform t in trees)
        {
            float score = ScoreDryLeavesCandidate(t, positions, bounds);
            if (score > 0.25f)
            {
                scored.Add((t, score));
            }
        }

        scored.Sort((a, b) => b.score.CompareTo(a.score));

        int maxDry = Mathf.Max(1, Mathf.RoundToInt(trees.Count * DryLeavesGlobalRatio));
        var chosen = new HashSet<Transform>();
        var chosenPositions = new List<Vector3>();

        report.AppendLine("=== DRY LEAVES CANDIDATES ===");
        foreach ((Transform t, float score) in scored)
        {
            if (chosen.Count >= maxDry)
            {
                break;
            }

            Vector3 p = t.position;
            if (chosenPositions.Any(cp => Vector3.Distance(cp, p) < DryClusterMinDist))
            {
                continue;
            }

            chosen.Add(t);
            chosenPositions.Add(p);
            report.AppendLine($"  {t.name} @ ({p.x:F1}, {p.z:F1}) score={score:F2}");
        }

        report.AppendLine($"  Selected {chosen.Count} / {trees.Count} trees ({100f * chosen.Count / Mathf.Max(1, trees.Count):F1}%)");
        report.AppendLine();
        return chosen;
    }

    private static float ScoreDryLeavesCandidate(Transform t, List<Vector3> allPositions, ForestBounds bounds)
    {
        Vector3 pos = t.position;
        float score = 0f;

        float pathDist = DistanceToPath(pos.x, pos.z);
        if (pathDist < 12f)
        {
            score += Mathf.Lerp(1f, 0f, pathDist / 12f) * 0.9f;
        }

        float edgeDist = DistanceToForestEdge(pos.x, pos.z, bounds);
        if (edgeDist < 20f)
        {
            score += Mathf.Lerp(0.85f, 0f, edgeDist / 20f);
        }

        float nearest = NearestTreeDistance(pos, allPositions, t);
        if (nearest > 11f)
        {
            score += Mathf.Clamp01((nearest - 11f) / 10f) * 0.75f;
        }

        if (IsOldTree(t))
        {
            score += 0.55f;
        }

        return score;
    }

    private static bool IsOldTree(Transform t)
    {
        Vector3 s = t.lossyScale;
        return s.y > 20f || (s.x + s.z) * 0.5f > 19f;
    }

    private static float NearestTreeDistance(Vector3 pos, List<Vector3> all, Transform self)
    {
        float min = float.MaxValue;
        foreach (Vector3 other in all)
        {
            if (Vector3.Distance(other, self.position) < 0.01f)
            {
                continue;
            }

            float d = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(other.x, other.z));
            if (d < min)
            {
                min = d;
            }
        }

        return min == float.MaxValue ? 999f : min;
    }

    private static float DistanceToForestEdge(float x, float z, ForestBounds b)
    {
        float dx = Mathf.Min(x - b.MinX, b.MaxX - x);
        float dz = Mathf.Min(z - b.MinZ, b.MaxZ - z);
        return Mathf.Min(dx, dz);
    }

    private static ForestBounds ComputeBounds(List<Vector3> positions)
    {
        if (positions.Count == 0)
        {
            return new ForestBounds { MinX = 0, MaxX = 120, MinZ = -40, MaxZ = 40 };
        }

        return new ForestBounds
        {
            MinX = positions.Min(p => p.x),
            MaxX = positions.Max(p => p.x),
            MinZ = positions.Min(p => p.z),
            MaxZ = positions.Max(p => p.z),
        };
    }

    private static float PatchNoise(float x, float z)
    {
        float n1 = Mathf.PerlinNoise(x * 0.028f + 12.7f, z * 0.028f + 4.3f);
        float n2 = Mathf.PerlinNoise(x * 0.065f + 31.1f, z * 0.065f + 18.9f) * 0.32f;
        return Mathf.Clamp01(n1 * 0.78f + n2);
    }

    private static int WeightedPaletteFromUnit(float u)
    {
        u = Mathf.Clamp01(u) * 0.98f;
        if (u < 0.35f)
        {
            return PalDarkForest;
        }

        if (u < 0.60f)
        {
            return PalOlive;
        }

        if (u < 0.80f)
        {
            return PalWarmGreen;
        }

        if (u < 0.92f)
        {
            return PalYellowGreen;
        }

        return PalGrayGreen;
    }

    private static int MicroJitterIndex(Vector3 pos, int palette)
    {
        float micro = Mathf.PerlinNoise(pos.x * 0.21f + palette * 1.7f, pos.z * 0.21f + palette * 2.3f);
        return Mathf.FloorToInt(micro * 2.999f);
    }

    private static int PaletteDistance(int a, int b)
    {
        return Mathf.Abs(a - b);
    }

    private static List<TreeEntry> GetAdjacentEntries(Vector3 pos, List<TreeEntry> assigned)
    {
        var result = new List<TreeEntry>();
        foreach (TreeEntry e in assigned)
        {
            if (Vector3.Distance(e.Position, pos) <= AdjacentRadius)
            {
                result.Add(e);
            }
        }

        return result;
    }

    private static bool HasIdenticalColorNeighbor(Vector3 pos, Color baseRgb, List<TreeEntry> assigned)
    {
        foreach (TreeEntry e in assigned)
        {
            if (Vector3.Distance(e.Position, pos) > AdjacentRadius)
            {
                continue;
            }

            if (ColorsMatch(baseRgb, e.BaseRgb))
            {
                return true;
            }
        }

        return false;
    }

    private static void LogTreeAssignment(
        StringBuilder report,
        string treeName,
        TreeEntry entry,
        string inKey,
        string outKey,
        List<TreeEntry> neighbors,
        int colorAttempts,
        ForestBounds bounds)
    {
        Vector3 pos = entry.Position;
        report.AppendLine($"{treeName} @ ({pos.x:F1}, {pos.y:F1}, {pos.z:F1})");
        report.AppendLine($"  Palette: {PaletteNames[entry.Palette]}  Jitter: {entry.Jitter}");
        if (entry.IsDryLeaves)
        {
            report.AppendLine("  Tag: DryLeaves (edge/road/isolated/old)");
        }

        report.AppendLine($"  Patch noise: {PatchNoise(pos.x, pos.z):F3}");
        report.AppendLine($"  Context: height={GetHeight01(pos):F2} slope={GetSlope01(pos):F2} edgeDist={DistanceToForestEdge(pos.x, pos.z, bounds):F1} roadDist={DistanceToPath(pos.x, pos.z):F1} riverDist={DistanceToRiver(pos):F1} villageDist={DistanceToVillage(pos):F1}");
        if (neighbors.Count > 0)
        {
            string neighborPal = string.Join(", ", neighbors.Select(n => PaletteNames[n.Palette]));
            report.AppendLine($"  Adjacent palettes: {neighborPal}");
        }

        report.AppendLine($"  Base RGB: {ColorToHex(entry.BaseRgb)}");
        report.AppendLine($"  Inner: {MatFolder}/{inKey}.mat");
        report.AppendLine($"  Outer: {MatFolder}/{outKey}.mat");
        if (colorAttempts > 0)
        {
            report.AppendLine($"  Color de-conflict attempts: {colorAttempts}");
        }

        report.AppendLine();
    }

    private static void LogPaletteStats(List<TreeEntry> trees, StringBuilder report)
    {
        report.AppendLine("=== PALETTE DISTRIBUTION ===");
        int total = trees.Count;
        for (int p = 0; p < PaletteNames.Length; p++)
        {
            int count = trees.Count(t => t.Palette == p);
            float pct = 100f * count / Mathf.Max(1, total);
            report.AppendLine($"  {PaletteNames[p]}: {count} ({pct:F1}%)");
        }

        report.AppendLine();
    }

    private static Material CreateUniqueMaterial(Material baseMat, string matName, Color c, StringBuilder report)
    {
        string path = $"{MatFolder}/{matName}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(baseMat) { name = matName };
            AssetDatabase.CreateAsset(m, path);
        }

        m.CopyPropertiesFromMaterial(baseMat);
        m.name = matName;
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color"))
        {
            m.SetColor("_Color", c);
        }

        ApplyDePlastic(m);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);

        Color.RGBToHSV(c, out float h, out float s, out float v);
        report.AppendLine(path);
        report.AppendLine($"  Palette: UNIQUE  Layer: {(matName.EndsWith("_In") ? "In" : "Out")}");
        report.AppendLine($"  HSV: H={h * 360f:F1}° S={s:P1} V={v:P1}");
        report.AppendLine($"  RGB: {ColorToHex(c)}");
        report.AppendLine();

        return m;
    }

    private static int ApplyMaterialsToTrees(List<TreeEntry> trees)
    {
        int rendererCount = 0;

        foreach (TreeEntry entry in trees)
        {
            if (entry.InnerMat == null || entry.OuterMat == null)
            {
                continue;
            }

            foreach (MeshRenderer r in entry.Transform.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!UsesCayMaterial(r))
                {
                    continue;
                }

                Material chosen = IsOuterRenderer(r) ? entry.OuterMat : entry.InnerMat;
                var slots = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int i = 0; i < slots.Length; i++)
                {
                    slots[i] = chosen;
                }

                r.sharedMaterials = slots;
                EditorUtility.SetDirty(r);
                rendererCount++;
            }
        }

        return rendererCount;
    }

    private static bool IsOuterRenderer(MeshRenderer r)
    {
        if (r.name.Contains("LOD1") || r.name.EndsWith("_LOD1"))
        {
            return true;
        }

        Transform p = r.transform.parent;
        while (p != null)
        {
            if (p.name.Contains("LOD1") || p.name.EndsWith("_LOD1"))
            {
                return true;
            }

            p = p.parent;
        }

        return false;
    }

    private static bool ColorsMatch(Color a, Color b)
    {
        return Mathf.Abs(a.r - b.r) < ColorMatchEpsilon &&
               Mathf.Abs(a.g - b.g) < ColorMatchEpsilon &&
               Mathf.Abs(a.b - b.b) < ColorMatchEpsilon;
    }

    private static Color ColorFromPalette(int palette, int jitter)
    {
        var rng = new System.Random(palette * 97 + jitter * 41 + 20260709);
        Color paletteRgb = Color.HSVToRGB(PaletteHsv[palette].h, PaletteHsv[palette].s, PaletteHsv[palette].v);
        return JitterHsv(paletteRgb, rng);
    }

    private static Color JitterHsv(Color rgb, System.Random rng)
    {
        Color.RGBToHSV(rgb, out float h, out float s, out float v);
        h = Mathf.Repeat(h + (float)(rng.NextDouble() * 2.0 - 1.0) * HueJitter, 1f);
        s = Mathf.Clamp01(s * (1f + (float)(rng.NextDouble() * 2.0 - 1.0) * SatJitter));
        v = Mathf.Clamp01(v * (1f + (float)(rng.NextDouble() * 2.0 - 1.0) * ValJitter));
        return Color.HSVToRGB(h, s, v);
    }

    private static Color ApplyTerrainContext(Color baseRgb, Vector3 worldPos)
    {
        Color.RGBToHSV(baseRgb, out float h, out float s, out float v);

        float height01 = GetHeight01(worldPos);
        float slope01 = GetSlope01(worldPos);

        float low = Mathf.Clamp01(1f - height01);
        float high = Mathf.Clamp01(height01);
        float steep = Mathf.Clamp01((slope01 - 0.35f) / 0.65f);

        float roadD = DistanceToPath(worldPos.x, worldPos.z);
        float nearRoad = Mathf.Clamp01(1f - (roadD / RoadNear));

        float riverD = DistanceToRiver(worldPos);
        float nearRiver = Mathf.Clamp01(1f - (riverD / RiverNear));

        // Lower: slightly darker + richer green.
        v *= 1f - ContextMax * 0.35f * low;
        s *= 1f + ContextMax * 0.55f * low;

        // Higher: slightly warmer + slightly less saturated.
        h = Mathf.Lerp(h, PaletteHsv[PalWarmGreen].h, ContextMax * 0.60f * high);
        s *= 1f - ContextMax * 0.40f * high;

        // Steep: a touch warmer + slightly less saturated.
        h = Mathf.Lerp(h, PaletteHsv[PalWarmGreen].h, ContextMax * 0.25f * steep);
        s *= 1f - ContextMax * 0.20f * steep;

        // Rivers: +sat. Roads: -sat + warm shift.
        s *= 1f + ContextMax * 0.35f * nearRiver;
        s *= 1f - ContextMax * 0.45f * nearRoad;
        h = Mathf.Lerp(h, PaletteHsv[PalWarmGreen].h, ContextMax * 0.35f * nearRoad);

        s = Mathf.Clamp01(s);
        v = Mathf.Clamp01(v);
        h = Mathf.Repeat(h, 1f);
        return Color.HSVToRGB(h, s, v);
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

    private static float GetSlope01(Vector3 worldPos)
    {
        if (_terrain == null || _terrain.terrainData == null)
        {
            return 0.2f;
        }

        Vector3 tp = _terrain.transform.position;
        Vector3 size = _terrain.terrainData.size;
        float nx = Mathf.InverseLerp(tp.x, tp.x + size.x, worldPos.x);
        float nz = Mathf.InverseLerp(tp.z, tp.z + size.z, worldPos.z);
        float steepDeg = _terrain.terrainData.GetSteepness(nx, nz);
        return Mathf.Clamp01(steepDeg / 60f);
    }

    private static List<Bounds> CollectRiverBounds()
    {
        var list = new List<Bounds>();
        MeshRenderer[] renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (MeshRenderer r in renderers)
        {
            if (r == null || r.sharedMaterials == null)
            {
                continue;
            }

            bool isRiver = false;
            foreach (Material m in r.sharedMaterials)
            {
                if (m != null && m.name.Contains("Water_Stream"))
                {
                    isRiver = true;
                    break;
                }
            }

            if (isRiver)
            {
                list.Add(r.bounds);
            }
        }

        return list;
    }

    private static float DistanceToRiver(Vector3 worldPos)
    {
        if (_riverBoundsXZ == null || _riverBoundsXZ.Count == 0)
        {
            return 999f;
        }

        float min = float.MaxValue;
        Vector2 p = new Vector2(worldPos.x, worldPos.z);
        foreach (Bounds b in _riverBoundsXZ)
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

    private static Color ApplyZoneContext(Color baseRgb, Vector3 worldPos, ForestBounds forestBounds)
    {
        // Phase 2.5 — extremely subtle ambient biome tints (max 3%), continuous transitions.
        Color.RGBToHSV(baseRgb, out float h, out float s, out float v);

        float edgeDist = DistanceToForestEdge(worldPos.x, worldPos.z, forestBounds);
        float edge01 = Mathf.Clamp01(1f - (edgeDist / EdgeBand)); // 0 core -> 1 edge
        float core01 = 1f - edge01;

        // Open-fields proxy: smooth “clearing” noise, stronger near edge.
        float n = Mathf.PerlinNoise(worldPos.x * 0.012f + 17.3f, worldPos.z * 0.012f + 9.1f);
        float clearing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.86f, n));
        float open01 = clearing * Mathf.Lerp(0.25f, 1f, edge01);

        // Villages: distance-to-settlements (cheap bounds list).
        float villageD = DistanceToVillage(worldPos);
        float village01 = Mathf.Clamp01(1f - (villageD / VillageNear));

        // Normalize blend so multiple influences never stack into visible shifts.
        float sum = core01 + edge01 + open01 + village01;
        float inv = sum > 0.0001f ? 1f / sum : 0f;
        core01 *= inv;
        edge01 *= inv;
        open01 *= inv;
        village01 *= inv;

        // Forest Core: slightly cooler, darker, richer green.
        h = Mathf.Lerp(h, PaletteHsv[PalDarkForest].h, ZoneMax * 0.65f * core01);
        v *= 1f - ZoneMax * 0.55f * core01;
        s *= 1f + ZoneMax * 0.70f * core01;

        // Forest Edge: warmer, brighter, slightly reduced saturation.
        h = Mathf.Lerp(h, PaletteHsv[PalWarmGreen].h, ZoneMax * 0.70f * edge01);
        v *= 1f + ZoneMax * 0.55f * edge01;
        s *= 1f - ZoneMax * 0.35f * edge01;

        // Open Fields: warmer sunlight, higher brightness, lighter foliage.
        h = Mathf.Lerp(h, PaletteHsv[PalWarmGreen].h, ZoneMax * 0.85f * open01);
        v *= 1f + ZoneMax * 0.80f * open01;
        s *= 1f - ZoneMax * 0.20f * open01;

        // Near Villages: dustier, slightly warm, lower saturation.
        h = Mathf.Lerp(h, PaletteHsv[PalWarmGreen].h, ZoneMax * 0.55f * village01);
        s *= 1f - ZoneMax * 0.95f * village01;
        v *= 1f + ZoneMax * 0.15f * village01;

        s = Mathf.Clamp01(s);
        v = Mathf.Clamp01(v);
        h = Mathf.Repeat(h, 1f);
        return Color.HSVToRGB(h, s, v);
    }

    private static List<Bounds> CollectVillageBounds()
    {
        // Heuristic: collect “settlement” bounds from common prefab/GO names. One-time scan per run.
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

        // Keep broad but cheap; avoids scanning materials or assets.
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

    private static float DistanceToVillage(Vector3 worldPos)
    {
        if (_villageBoundsXZ == null || _villageBoundsXZ.Count == 0)
        {
            return 999f;
        }

        float min = float.MaxValue;
        Vector2 p = new Vector2(worldPos.x, worldPos.z);
        foreach (Bounds b in _villageBoundsXZ)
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

    private static Color AdjustInner(Color baseRgb)
    {
        Color.RGBToHSV(baseRgb, out float h, out float s, out float v);
        s = Mathf.Clamp01(s * 0.95f);
        v = Mathf.Clamp01(v * 0.90f);
        return Color.HSVToRGB(h, s, v);
    }

    private static Color AdjustOuter(Color baseRgb)
    {
        Color.RGBToHSV(baseRgb, out float h, out float s, out float v);
        s = Mathf.Clamp01(s * 1.05f);
        v = Mathf.Clamp01(v * 1.10f);
        return Color.HSVToRGB(h, s, v);
    }

    private static void ApplyDePlastic(Material m)
    {
        if (m.HasProperty("_SpecularHighlights"))
        {
            m.SetFloat("_SpecularHighlights", 0f);
        }

        if (m.HasProperty("_EnvironmentReflections"))
        {
            m.SetFloat("_EnvironmentReflections", 0f);
        }

        if (m.HasProperty("_Smoothness"))
        {
            m.SetFloat("_Smoothness", 0.02f);
        }

        if (m.HasProperty("_Metallic"))
        {
            m.SetFloat("_Metallic", 0f);
        }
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

    private static List<Transform> CollectForestTrees()
    {
        var result = new List<Transform>();
        Transform[] all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (Transform t in all)
        {
            if (!t.name.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (t.parent != null &&
                t.parent.name.StartsWith("Cay", System.StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            bool usesCay = false;
            foreach (MeshRenderer r in t.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (UsesCayMaterial(r))
                {
                    usesCay = true;
                    break;
                }
            }

            if (usesCay)
            {
                result.Add(t);
            }
        }

        return result;
    }

    private static bool UsesCayMaterial(MeshRenderer r)
    {
        foreach (Material m in r.sharedMaterials)
        {
            if (m == null)
            {
                continue;
            }

            string n = m.name;
            if (n.StartsWith("Cay_Lit", System.StringComparison.Ordinal) ||
                n.StartsWith("Cay_Var", System.StringComparison.Ordinal) ||
                n.StartsWith("Cay_H2_", System.StringComparison.Ordinal) ||
                n.StartsWith("Cay_Silhouette", System.StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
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

    private static string ColorToHex(Color c)
    {
        return $"#{ColorUtility.ToHtmlStringRGB(c)}";
    }
}

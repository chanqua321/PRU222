using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Implementation QA — Environment Density Audit (READ-ONLY).
/// Generates Build/environment_density_audit.txt without modifying or saving the scene.
/// Batch: -executeMethod KimDongEnvironmentDensityAudit.Run
/// </summary>
public static class KimDongEnvironmentDensityAudit
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string ReportPath = "Build/environment_density_audit.txt";

    // Grid for density heatmap summaries
    private const int GridX = 12;
    private const int GridZ = 8;

    // Pattern detection tolerances
    private const float LineEps = 0.35f;        // meters
    private const float RotEpsDeg = 3.0f;
    private const float SpacingEps = 0.45f;

    private static readonly Vector2[] MainPath =
    {
        new Vector2(4f, 0f), new Vector2(16f, 2f), new Vector2(30f, -2f), new Vector2(44f, -4f),
        new Vector2(58f, 0f), new Vector2(74f, -2f), new Vector2(90f, 4f), new Vector2(104f, 0f),
    };

    private enum Kind
    {
        Tree,
        Bush,
        Rock,
        GroundDetail,
        Storytelling,
        Other,
    }

    private sealed class Item
    {
        public string Name;
        public string Path;
        public Vector3 Pos;
        public float Yaw;
        public Vector3 Scale;
        public Kind Kind;
    }

    [MenuItem("Kim Đồng/QA — Environment Density Audit (no changes)", priority = 30)]
    public static void RunFromMenu()
    {
        Run();
    }

    public static void Run()
    {
        // Open scene for analysis (do not save).
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        var report = new StringBuilder();
        report.AppendLine("=== IMPLEMENTATION QA — ENVIRONMENT DENSITY AUDIT ===");
        report.AppendLine($"Time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        report.AppendLine($"Scene: {ScenePath}");
        report.AppendLine("Rule: READ-ONLY — no scene modifications, no saving.");
        report.AppendLine();

        List<Item> items = CollectItems();
        if (items.Count == 0)
        {
            report.AppendLine("No items collected — audit aborted.");
            WriteReport(report);
            Debug.LogWarning("[EnvDensityAudit] No items collected.");
            return;
        }

        Bounds bounds = ComputeBounds(items.Select(i => i.Pos));
        report.AppendLine($"World bounds (XZ): min=({bounds.min.x:F1},{bounds.min.z:F1}) max=({bounds.max.x:F1},{bounds.max.z:F1})");
        report.AppendLine($"Total items sampled: {items.Count}");
        report.AppendLine();

        // Global density summaries
        AppendDensitySection(report, items, bounds);
        AppendRepetitionSection(report, items);
        AppendColorBalanceSection(report, items);
        AppendCompositionRhythmSection(report, items, bounds);
        AppendIssues(report, items, bounds);

        WriteReport(report);
        Debug.Log($"[EnvDensityAudit] Wrote report: {ReportPath}");
    }

    private static void AppendDensitySection(StringBuilder report, List<Item> items, Bounds bounds)
    {
        report.AppendLine("=== 1) DENSITY OVERVIEW ===");
        var byKind = items.GroupBy(i => i.Kind).ToDictionary(g => g.Key, g => g.Count());
        report.AppendLine($"Trees: {Get(byKind, Kind.Tree)} | Bushes: {Get(byKind, Kind.Bush)} | Rocks: {Get(byKind, Kind.Rock)}");
        report.AppendLine($"Ground detail: {Get(byKind, Kind.GroundDetail)} | Storytelling: {Get(byKind, Kind.Storytelling)} | Other: {Get(byKind, Kind.Other)}");
        report.AppendLine();

        // Grid heatmaps (ASCII)
        report.AppendLine("Vegetation density heatmap (trees+bushes) by grid cell:");
        report.AppendLine(RenderHeatmap(items.Where(i => i.Kind is Kind.Tree or Kind.Bush).ToList(), bounds));
        report.AppendLine("Ground detail density heatmap (understory+bush decor) by grid cell:");
        report.AppendLine(RenderHeatmap(items.Where(i => i.Kind == Kind.GroundDetail).ToList(), bounds));
        report.AppendLine("Storytelling density heatmap by grid cell:");
        report.AppendLine(RenderHeatmap(items.Where(i => i.Kind == Kind.Storytelling).ToList(), bounds));

        // Empty space ratio (approx): cells with no vegetation / total cells
        float emptyRatio = EmptyCellRatio(items.Where(i => i.Kind is Kind.Tree or Kind.Bush).ToList(), bounds);
        report.AppendLine($"Empty space ratio (approx, grid-based): {emptyRatio:P1}");
        report.AppendLine();
    }

    private static void AppendRepetitionSection(StringBuilder report, List<Item> items)
    {
        report.AppendLine("=== 2) ASSET REPETITION ===");
        AppendTopRepeats(report, "Vegetation (by root name)", items.Where(i => i.Kind is Kind.Tree or Kind.Bush));
        AppendTopRepeats(report, "Bush repetition (by root name)", items.Where(i => i.Kind == Kind.Bush));
        AppendTopRepeats(report, "Tree repetition (by root name)", items.Where(i => i.Kind == Kind.Tree));
        AppendTopRepeats(report, "Rock repetition (by root name)", items.Where(i => i.Kind == Kind.Rock));
        report.AppendLine();

        report.AppendLine("Rotation repetition (yaw buckets):");
        AppendYawBuckets(report, items.Where(i => i.Kind is Kind.Bush or Kind.Rock or Kind.GroundDetail).ToList());
        report.AppendLine();

        report.AppendLine("Spacing repetition (nearest-neighbor distance buckets, vegetation):");
        AppendSpacingBuckets(report, items.Where(i => i.Kind is Kind.Tree or Kind.Bush).ToList(), maxSamples: 2500);
        report.AppendLine();
    }

    private static void AppendColorBalanceSection(StringBuilder report, List<Item> items)
    {
        report.AppendLine("=== 3) COLOR BALANCE (heuristic) ===");
        report.AppendLine("Note: color balance is approximated via material base colors on sampled renderers.");
        var colors = SampleColors(items, maxRenderers: 5000);
        if (colors.Count == 0)
        {
            report.AppendLine("No renderer colors sampled.");
            report.AppendLine();
            return;
        }

        float avgH = 0, avgS = 0, avgV = 0;
        foreach (Color c in colors)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            avgH += h;
            avgS += s;
            avgV += v;
        }

        avgH /= colors.Count;
        avgS /= colors.Count;
        avgV /= colors.Count;
        report.AppendLine($"Sampled renderers: {colors.Count}");
        report.AppendLine($"Average HSV: H={avgH * 360f:F1}°  S={avgS:P1}  V={avgV:P1}");
        report.AppendLine("Flags:");
        report.AppendLine($"- If S is very tight (<~20% range), scene may feel uniform.");
        report.AppendLine($"- If V is too low on average, scene may feel muddy/dark; too high may feel washed.");
        report.AppendLine();
    }

    private static void AppendCompositionRhythmSection(StringBuilder report, List<Item> items, Bounds bounds)
    {
        report.AppendLine("=== 4) COMPOSITION RHYTHM (heuristic) ===");
        // Rhythm proxy: density variance across grid.
        float vegVar = GridVariance(items.Where(i => i.Kind is Kind.Tree or Kind.Bush).ToList(), bounds);
        float detailVar = GridVariance(items.Where(i => i.Kind == Kind.GroundDetail).ToList(), bounds);
        float storyVar = GridVariance(items.Where(i => i.Kind == Kind.Storytelling).ToList(), bounds);
        report.AppendLine($"Grid variance (higher = more rhythmic variation):");
        report.AppendLine($"- Vegetation variance: {vegVar:F2}");
        report.AppendLine($"- Ground detail variance: {detailVar:F2}");
        report.AppendLine($"- Storytelling variance: {storyVar:F2}");
        report.AppendLine();
    }

    private static void AppendIssues(StringBuilder report, List<Item> items, Bounds bounds)
    {
        report.AppendLine("=== 5) HIGHLIGHTED ISSUES (location, severity, recommendation) ===");

        var issues = new List<(string loc, string severity, string title, string rec)>();

        // Empty areas: vegetation sparse cells
        issues.AddRange(FindEmptyAreas(items, bounds));
        // Overcrowded areas: vegetation overly dense cells
        issues.AddRange(FindOvercrowdedAreas(items, bounds));
        // Straight lines / circles
        issues.AddRange(FindStraightLines(items));
        issues.AddRange(FindPerfectCircles(items));
        // Obvious repeats
        issues.AddRange(FindObviousRepeats(items));

        if (issues.Count == 0)
        {
            report.AppendLine("No major issues detected by heuristics.");
            return;
        }

        int idx = 1;
        foreach (var it in issues.Take(120))
        {
            report.AppendLine($"{idx}. [{it.severity}] {it.title}");
            report.AppendLine($"   Location: {it.loc}");
            report.AppendLine($"   Recommendation: {it.rec}");
            idx++;
        }
    }

    // ---------------------------------------------------------------------
    // Heuristic issue detectors
    // ---------------------------------------------------------------------

    private static IEnumerable<(string loc, string severity, string title, string rec)> FindEmptyAreas(List<Item> items, Bounds bounds)
    {
        var veg = items.Where(i => i.Kind is Kind.Tree or Kind.Bush).ToList();
        int[,] grid = BinCounts(veg, bounds);
        int total = GridX * GridZ;
        int threshold = 1; // 0-1 is "empty-ish" for this scale

        var results = new List<(string, string, string, string)>();
        for (int gx = 0; gx < GridX; gx++)
        for (int gz = 0; gz < GridZ; gz++)
        {
            if (grid[gx, gz] <= threshold)
            {
                Vector2 c = CellCenter(bounds, gx, gz);
                string sev = grid[gx, gz] == 0 ? "HIGH" : "MED";
                results.Add(($"XZ≈({c.x:F1},{c.y:F1})", sev, "Area feels empty (low vegetation density)",
                    "Add subtle understory/bush clusters (keep off path), or add a rare storytelling micro-scene to anchor the space."));
            }
        }

        return results;
    }

    private static IEnumerable<(string loc, string severity, string title, string rec)> FindOvercrowdedAreas(List<Item> items, Bounds bounds)
    {
        var veg = items.Where(i => i.Kind is Kind.Tree or Kind.Bush).ToList();
        int[,] grid = BinCounts(veg, bounds);
        var counts = new List<int>();
        for (int gx = 0; gx < GridX; gx++)
        for (int gz = 0; gz < GridZ; gz++)
            counts.Add(grid[gx, gz]);

        float mean = (float)counts.Average();
        float std = Mathf.Sqrt(counts.Select(c => (c - mean) * (c - mean)).Average());
        float hi = mean + 2.0f * std;

        var results = new List<(string, string, string, string)>();
        for (int gx = 0; gx < GridX; gx++)
        for (int gz = 0; gz < GridZ; gz++)
        {
            if (grid[gx, gz] > hi && grid[gx, gz] >= 18)
            {
                Vector2 c = CellCenter(bounds, gx, gz);
                results.Add(($"XZ≈({c.x:F1},{c.y:F1})", "MED",
                    "Area feels overcrowded (high vegetation density)",
                    "Reduce bush shells/understory density in this patch, or increase spacing/scale variance; ensure silhouettes don’t merge into blobs."));
            }
        }

        return results;
    }

    private static IEnumerable<(string loc, string severity, string title, string rec)> FindObviousRepeats(List<Item> items)
    {
        var results = new List<(string, string, string, string)>();

        // If a single bush name dominates too much
        var bushes = items.Where(i => i.Kind == Kind.Bush).ToList();
        if (bushes.Count >= 40)
        {
            var top = bushes.GroupBy(i => i.Name).OrderByDescending(g => g.Count()).First();
            float pct = 100f * top.Count() / bushes.Count;
            if (pct > 45f)
            {
                results.Add(($"Global", "HIGH",
                    "Obvious bush repetition (one bush asset dominates)",
                    $"Introduce more silhouette variance per bush (lean/scale/asymmetry) or mix in 1–2 additional bush visual variants; avoid uniform rotations."));
            }
        }

        // Repeated yaw buckets
        var yawBuckets = items.Where(i => i.Kind is Kind.Bush or Kind.Rock)
            .Select(i => Mathf.RoundToInt(i.Yaw / RotEpsDeg) * RotEpsDeg)
            .GroupBy(y => y)
            .OrderByDescending(g => g.Count())
            .Take(3)
            .ToList();

        if (yawBuckets.Count > 0 && yawBuckets[0].Count() > items.Count * 0.25f)
        {
            results.Add(("Global", "MED",
                "Repeated rotations detected (yaw clustering)",
                "Increase random yaw variance and avoid snapping rotations to common angles (0/90/180)."));
        }

        return results;
    }

    private static IEnumerable<(string loc, string severity, string title, string rec)> FindStraightLines(List<Item> items)
    {
        // Detect many points sharing near-constant X or Z (excluding trees to reduce false positives on forests).
        var targets = items.Where(i => i.Kind is Kind.Bush or Kind.Rock or Kind.GroundDetail).ToList();
        var results = new List<(string, string, string, string)>();

        if (targets.Count < 80)
        {
            return results;
        }

        // Bucket by X and Z
        var xBuckets = targets.GroupBy(i => Mathf.Round(i.Pos.x / LineEps) * LineEps)
            .OrderByDescending(g => g.Count()).Take(4);
        foreach (var b in xBuckets)
        {
            if (b.Count() >= 18)
            {
                float x = (float)b.Key;
                float z0 = b.Min(i => i.Pos.z);
                float z1 = b.Max(i => i.Pos.z);
                results.Add(($"X≈{x:F1}, Z∈[{z0:F1},{z1:F1}]", "MED",
                    "Unnatural straight line pattern (constant X)",
                    "Add lateral jitter, vary radius around anchors, and break the line with gaps; avoid procedural placements aligned to world axes."));
            }
        }

        var zBuckets = targets.GroupBy(i => Mathf.Round(i.Pos.z / LineEps) * LineEps)
            .OrderByDescending(g => g.Count()).Take(4);
        foreach (var b in zBuckets)
        {
            if (b.Count() >= 18)
            {
                float z = (float)b.Key;
                float x0 = b.Min(i => i.Pos.x);
                float x1 = b.Max(i => i.Pos.x);
                results.Add(($"Z≈{z:F1}, X∈[{x0:F1},{x1:F1}]", "MED",
                    "Unnatural straight line pattern (constant Z)",
                    "Add jitter/noise-based offsets and ensure placements are driven by local anchors rather than grid/axis alignment."));
            }
        }

        return results;
    }

    private static IEnumerable<(string loc, string severity, string title, string rec)> FindPerfectCircles(List<Item> items)
    {
        // Very heuristic: find clusters where many items are at similar radius from a local center (grid centers).
        var targets = items.Where(i => i.Kind == Kind.Bush).ToList();
        var results = new List<(string, string, string, string)>();
        if (targets.Count < 40)
        {
            return results;
        }

        // Sample candidate centers from a subset of bushes.
        foreach (var c in targets.Take(180).Where((_, idx) => idx % 7 == 0))
        {
            Vector2 center = new Vector2(c.Pos.x, c.Pos.z);
            var near = targets.Where(t => Vector2.Distance(center, new Vector2(t.Pos.x, t.Pos.z)) < 2.2f).ToList();
            if (near.Count < 10)
            {
                continue;
            }

            var radii = near.Select(t => Vector2.Distance(center, new Vector2(t.Pos.x, t.Pos.z))).ToList();
            float mean = radii.Average();
            float std = Mathf.Sqrt(radii.Select(r => (r - mean) * (r - mean)).Average());
            if (std < 0.18f && mean > 0.7f)
            {
                results.Add(($"XZ≈({center.x:F1},{center.y:F1}) r≈{mean:F1}", "LOW",
                    "Perfect-circle bush cluster detected (blob/ring silhouette)",
                    "Break symmetry: offset a few bushes, vary radii, and add asymmetrical shells or ground blend elements to destroy the ring."));
            }
        }

        return results;
    }

    // ---------------------------------------------------------------------
    // Sampling / aggregation
    // ---------------------------------------------------------------------

    private static List<Item> CollectItems()
    {
        var items = new List<Item>();
        Transform[] all = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (Transform t in all)
        {
            if (t == null)
            {
                continue;
            }

            // Only consider roots (avoid double-counting children)
            if (t.parent != null && t.parent.name == t.name)
            {
                continue;
            }

            // Must have a renderer somewhere to be considered part of visual density.
            MeshRenderer r = t.GetComponentInChildren<MeshRenderer>(true);
            if (r == null)
            {
                continue;
            }

            string n = t.name;
            Kind k = Classify(n, r);
            items.Add(new Item
            {
                Name = n,
                Path = TransformPath(t),
                Pos = t.position,
                Yaw = t.eulerAngles.y,
                Scale = t.lossyScale,
                Kind = k
            });
        }

        return items;
    }

    private static Kind Classify(string name, MeshRenderer r)
    {
        if (name.StartsWith("Cay", StringComparison.OrdinalIgnoreCase))
        {
            return Kind.Tree;
        }

        if (name.StartsWith("BR", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("Bui", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Bush", StringComparison.OrdinalIgnoreCase))
        {
            return Kind.Bush;
        }

        if (name.Contains("KD_Storytelling_Phase35") || name.StartsWith("P35_", StringComparison.Ordinal))
        {
            return Kind.Storytelling;
        }

        if (name.Contains("Understory") || name.Contains("RoadBush") || name.Contains("KD_BushDecor_Phase3"))
        {
            return Kind.GroundDetail;
        }

        foreach (Material m in r.sharedMaterials)
        {
            if (m == null) continue;
            string mn = m.name;
            if (mn.Contains("Understory") || mn.Contains("RoadBush") || mn.Contains("Foliage_"))
            {
                return Kind.GroundDetail;
            }

            if (mn.Contains("Rock") || mn.Contains("Stone"))
            {
                return Kind.Rock;
            }
        }

        if (name.Contains("Rock") || name.Contains("Stone") || name.Contains("Da"))
        {
            return Kind.Rock;
        }

        return Kind.Other;
    }

    private static List<Color> SampleColors(List<Item> items, int maxRenderers)
    {
        var colors = new List<Color>();
        int count = 0;
        foreach (Item it in items)
        {
            if (count >= maxRenderers)
            {
                break;
            }

            // Fallback: brute via all renderers of kind selection is expensive; keep safe.
            // We'll sample via renderer search by name.
            var rs = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(r => r != null && r.gameObject.name == it.Name)
                .Take(1)
                .ToList();
            foreach (MeshRenderer r in rs)
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null) continue;
                    if (m.HasProperty("_BaseColor"))
                    {
                        colors.Add(m.GetColor("_BaseColor"));
                        count++;
                        if (count >= maxRenderers) break;
                    }
                    else if (m.HasProperty("_Color"))
                    {
                        colors.Add(m.GetColor("_Color"));
                        count++;
                        if (count >= maxRenderers) break;
                    }
                }
            }
        }

        return colors;
    }

    private static Bounds ComputeBounds(IEnumerable<Vector3> pts)
    {
        var arr = pts.ToArray();
        if (arr.Length == 0)
        {
            return new Bounds(Vector3.zero, new Vector3(120, 1, 80));
        }

        var b = new Bounds(arr[0], Vector3.zero);
        for (int i = 1; i < arr.Length; i++)
        {
            b.Encapsulate(arr[i]);
        }

        // Expand a bit to avoid edge cells collapsing.
        b.Expand(new Vector3(2, 0, 2));
        return b;
    }

    private static int[,] BinCounts(List<Item> items, Bounds bounds)
    {
        var grid = new int[GridX, GridZ];
        foreach (Item it in items)
        {
            (int gx, int gz) = Cell(bounds, it.Pos);
            grid[gx, gz]++;
        }

        return grid;
    }

    private static (int gx, int gz) Cell(Bounds b, Vector3 p)
    {
        float nx = Mathf.InverseLerp(b.min.x, b.max.x, p.x);
        float nz = Mathf.InverseLerp(b.min.z, b.max.z, p.z);
        int gx = Mathf.Clamp(Mathf.FloorToInt(nx * GridX), 0, GridX - 1);
        int gz = Mathf.Clamp(Mathf.FloorToInt(nz * GridZ), 0, GridZ - 1);
        return (gx, gz);
    }

    private static Vector2 CellCenter(Bounds b, int gx, int gz)
    {
        float x = Mathf.Lerp(b.min.x, b.max.x, (gx + 0.5f) / GridX);
        float z = Mathf.Lerp(b.min.z, b.max.z, (gz + 0.5f) / GridZ);
        return new Vector2(x, z);
    }

    private static float EmptyCellRatio(List<Item> items, Bounds bounds)
    {
        int[,] grid = BinCounts(items, bounds);
        int empty = 0;
        for (int gx = 0; gx < GridX; gx++)
        for (int gz = 0; gz < GridZ; gz++)
            if (grid[gx, gz] == 0) empty++;
        return empty / (float)(GridX * GridZ);
    }

    private static float GridVariance(List<Item> items, Bounds bounds)
    {
        int[,] grid = BinCounts(items, bounds);
        var list = new List<float>();
        for (int gx = 0; gx < GridX; gx++)
        for (int gz = 0; gz < GridZ; gz++)
            list.Add(grid[gx, gz]);
        float mean = list.Average();
        return list.Select(v => (v - mean) * (v - mean)).Average();
    }

    private static string RenderHeatmap(List<Item> items, Bounds bounds)
    {
        int[,] grid = BinCounts(items, bounds);
        int max = 0;
        for (int gx = 0; gx < GridX; gx++)
        for (int gz = 0; gz < GridZ; gz++)
            max = Mathf.Max(max, grid[gx, gz]);

        string ramp = " .:-=+*#%@";
        var sb = new StringBuilder();
        for (int gz = GridZ - 1; gz >= 0; gz--)
        {
            for (int gx = 0; gx < GridX; gx++)
            {
                float t = max <= 0 ? 0f : grid[gx, gz] / (float)max;
                int idx = Mathf.Clamp(Mathf.RoundToInt(t * (ramp.Length - 1)), 0, ramp.Length - 1);
                sb.Append(ramp[idx]);
                sb.Append(' ');
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static void AppendTopRepeats(StringBuilder report, string title, IEnumerable<Item> items)
    {
        var list = items.ToList();
        if (list.Count == 0)
        {
            report.AppendLine($"{title}: (none)");
            return;
        }

        report.AppendLine($"{title}:");
        foreach (var g in list.GroupBy(i => i.Name).OrderByDescending(g => g.Count()).Take(10))
        {
            float pct = 100f * g.Count() / list.Count;
            report.AppendLine($"- {g.Key}: {g.Count()} ({pct:F1}%)");
        }
    }

    private static void AppendYawBuckets(StringBuilder report, List<Item> items)
    {
        if (items.Count == 0)
        {
            report.AppendLine("(none)");
            return;
        }

        var buckets = items
            .Select(i => Mathf.RoundToInt(i.Yaw / RotEpsDeg) * RotEpsDeg)
            .GroupBy(v => v)
            .OrderByDescending(g => g.Count())
            .Take(12)
            .ToList();

        foreach (var b in buckets)
        {
            report.AppendLine($"- yaw≈{b.Key:F0}°: {b.Count()}");
        }
    }

    private static void AppendSpacingBuckets(StringBuilder report, List<Item> items, int maxSamples)
    {
        if (items.Count < 3)
        {
            report.AppendLine("(too few items)");
            return;
        }

        // Sample nearest-neighbor distances (subset for speed).
        var pts = items.Select(i => new Vector2(i.Pos.x, i.Pos.z)).ToList();
        int step = Mathf.Max(1, pts.Count / maxSamples);
        var dists = new List<float>();
        for (int i = 0; i < pts.Count; i += step)
        {
            float best = float.MaxValue;
            for (int j = 0; j < pts.Count; j += step)
            {
                if (i == j) continue;
                float d = Vector2.Distance(pts[i], pts[j]);
                if (d < best) best = d;
            }

            if (best < float.MaxValue)
            {
                dists.Add(best);
            }
        }

        if (dists.Count == 0)
        {
            report.AppendLine("(no samples)");
            return;
        }

        float[] edges = { 0.5f, 1.0f, 1.6f, 2.4f, 3.5f, 5.0f, 8.0f };
        int[] bins = new int[edges.Length + 1];
        foreach (float d in dists)
        {
            int b = 0;
            while (b < edges.Length && d > edges[b]) b++;
            bins[b]++;
        }

        for (int i = 0; i < bins.Length; i++)
        {
            string label = i == 0 ? $"<= {edges[0]:F1}"
                : i == edges.Length ? $"> {edges[edges.Length - 1]:F1}"
                : $"{edges[i - 1]:F1}..{edges[i]:F1}";
            report.AppendLine($"- {label}m: {bins[i]}");
        }
    }

    // ---------------------------------------------------------------------
    // Utilities
    // ---------------------------------------------------------------------

    private static void WriteReport(StringBuilder report)
    {
        string abs = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, ReportPath);
        Directory.CreateDirectory(Path.GetDirectoryName(abs)!);
        File.WriteAllText(abs, report.ToString());
    }

    private static string TransformPath(Transform t)
    {
        var stack = new Stack<string>();
        Transform cur = t;
        while (cur != null)
        {
            stack.Push(cur.name);
            cur = cur.parent;
        }

        return string.Join("/", stack);
    }

    private static int Get(Dictionary<Kind, int> d, Kind k) => d.TryGetValue(k, out int v) ? v : 0;

    private static int CountTriggers()
    {
        int n = 0;
        foreach (Collider c in UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c != null && c.isTrigger) n++;
        }

        return n;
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
}


using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Brief: SỬA TOÀN BỘ LỖI MÔI TRƯỜNG KHU LÀNG (Level1_Realistic).
/// VERIFY first, FIX only gaps. Không đụng gameplay / terrain height / import mới.
/// Trigger: Assets/Editor/.run_brief_village_fix
/// Menu: Kim Đồng / ★ Brief Village Fix (verify+delta)
/// </summary>
[InitializeOnLoad]
public static class KimDongBriefVillageFix
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string TriggerPath = "Assets/Editor/.run_brief_village_fix";
    private const string ReportPath = "Assets/Editor/brief_village_report.txt";
    private const string GroupName = "MCP_BriefVillage";

    private static readonly string[] BushPaths =
    {
        "Assets/Models/MapComplete/Bush_Dense.glb",
        "Assets/Models/MapComplete/Bush_Highland.glb",
        "Assets/Models/MapComplete/Bush_Stealth_A.glb",
        "Assets/Models/MapComplete/Bush_Stealth_B.glb",
        "Assets/Models/MapComplete/Bush_Tangle.glb",
        "Assets/Models/MapComplete/Bush_Thick.glb",
    };

    private static readonly string[] BambooPaths =
    {
        "Assets/Models/MapComplete/Bamboo_Grove.glb",
    };

    private static readonly string[] RockPaths =
    {
        "Assets/Models/Environment/Da.glb",
        "Assets/Models/Environment_Extra/RockFormation.glb",
        "Assets/Models/Environment_Extra/RockyOutcrop.glb",
        "Assets/Models/Environment_Extra/StumpsRocksBamboo.glb",
    };

    private static readonly string[] VillagePropPaths =
    {
        "Assets/Models/MapComplete/Village_Prop_A.glb",
        "Assets/Models/MapComplete/Village_Prop_B.glb",
        "Assets/Models/MapComplete/Village_Prop_C.glb",
        "Assets/Models/MapComplete/Village_Prop_D.glb",
        "Assets/Models/MapComplete/Village_Prop_E.glb",
        "Assets/Models/MapComplete/Village_Prop_F.glb",
        "Assets/Models/MapComplete/Village_Prop_G.glb",
        "Assets/Models/MapComplete/Village_Prop_H.glb",
    };

    private static readonly HashSet<string> GameplayProtect = new HashSet<string>
    {
        "Player_KimDong", "CanBo_GiaoLien", "SPAWN_KimDong", "EXTRACTION_BiaRung",
        "QUEST_NhatThuMat", "TUT_NupBui", "TUT_NguyTrangTrau", "TUT_LoiSuoiXoaMui",
        "DANGER_TramGac", "PatrolRoute_Outpost", "PatrolRoute_Gate", "PatrolRoute_Stream",
        "PatrolRoute_Pasture", "Guards_Real", "OpenWorldCamera",
    };

    private static readonly Vector2[] PathKeepClear =
    {
        new Vector2(6f, 1f), new Vector2(15f, 2.5f), new Vector2(30f, 2f),
        new Vector2(46f, -1f), new Vector2(58f, 0f), new Vector2(72f, 1f),
        new Vector2(92f, 3f), new Vector2(104f, 0f),
    };

    private static Terrain _terrain;
    private static readonly StringBuilder _report = new StringBuilder();
    private static readonly List<GameObject> _libs = new List<GameObject>();

    static KimDongBriefVillageFix()
    {
        EditorApplication.delayCall += TryAutoRun;
    }

    private static void TryAutoRun()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        string full = Path.Combine(Application.dataPath, "Editor/.run_brief_village_fix");
        if (!File.Exists(full))
        {
            return;
        }

        try
        {
            File.Delete(full);
            AssetDatabase.Refresh();
        }
        catch
        {
            // ignore
        }

        Run();
    }

    [MenuItem("Kim Dong/Brief Village Fix", priority = 1)]
    public static void RunFromMenu() => Run();

    public static void Run()
    {
        if (EditorApplication.isPlaying)
        {
            EditorApplication.isPlaying = false;
            EditorApplication.delayCall += Run;
            return;
        }

        _report.Clear();
        _libs.Clear();
        Scene scene = EditorSceneManager.GetActiveScene();
        if (string.IsNullOrEmpty(scene.path) || scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        _terrain = Terrain.activeTerrain ?? GameObject.Find("Terrain_AAA")?.GetComponent<Terrain>();
        if (_terrain == null)
        {
            foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                _terrain = t;
                break;
            }
        }

        if (_terrain == null)
        {
            Debug.LogError("[BriefVillage] Khong thay Terrain.");
            WriteReport("FAIL: no terrain");
            return;
        }

        Random.InitState(20260711);
        Undo.IncrementCurrentGroup();
        int undo = Undo.GetCurrentGroup();

        _report.AppendLine("=== BRIEF VILLAGE FIX REPORT ===");
        _report.AppendLine("scene=" + scene.path);
        _report.AppendLine("beforeDirty=" + scene.isDirty);

        // --- 1 Scale ---
        string scaleMsg = VerifyAndFixScales();
        _report.AppendLine("SCALE: " + scaleMsg);

        // --- 3 Placeholders (disable green prims, replace clusters) ---
        GameObject group = EnsureGroup();
        int disabledPh = DisableGreenPlaceholders();
        int replaced = ReplacePlaceholderClusters(group.transform);
        _report.AppendLine("PLACEHOLDERS: disabled=" + disabledPh + " replacedClusters=" + replaced);

        // --- 2 Floating ---
        int snapped = SnapEnvToTerrain();
        _report.AppendLine("FLOATING: snapped=" + snapped);

        // --- 4 Watchtower visibility ---
        int cleared = ClearWatchtowerFoliage();
        _report.AppendLine("WATCHTOWER: clearedFoliageNear=" + cleared);

        // --- 5 + 9 Storytelling / stealth (fill gaps only) ---
        int story = EnsureHouseStoryDressing(group.transform);
        int stealth = EnsureStealthCover(group.transform);
        _report.AppendLine("STORY/STEALTH: storyAdded=" + story + " stealthAdded=" + stealth);

        // --- 6 Terrain paint (height untouched) ---
        bool painted = SoftPaintVillageTerrain();
        _report.AppendLine("TERRAIN_PAINT: " + (painted ? "touched alphamaps (height untouched)" : "skipped/insufficient layers"));

        // --- 7 Tree bases (gap fill) ---
        int treeBase = EnsureTreeBases(group.transform);
        _report.AppendLine("TREE_BASE: added=" + treeBase);

        // --- 10 Lighting: gentle torch only ---
        int torchTweaks = GentleTorchTweaks();
        _report.AppendLine("LIGHTING: torchTweaks=" + torchTweaks + " (sun/sky untouched)");

        // --- 11 Performance notes ---
        string perf = PerfPassNotes();
        _report.AppendLine("PERF: " + perf);

        // Final floating recount
        int floatLeft = CountFloating(0.4f);
        int phLeft = CountActiveGreenPlaceholders();
        _report.AppendLine("CHECK: floatingRemaining=" + floatLeft + " activeGreenPrims=" + phLeft);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        scene = EditorSceneManager.GetActiveScene();
        _report.AppendLine("afterSaveDirty=" + scene.isDirty);
        _report.AppendLine("activeScene=" + scene.path);
        _report.AppendLine("DONE");

        CleanupLibs();
        Undo.CollapseUndoOperations(undo);
        WriteReport(_report.ToString());
        Debug.Log("<color=#7CFC00>[BriefVillage] DONE — see " + ReportPath + "</color>\n" + _report);
    }

    private static GameObject EnsureGroup()
    {
        GameObject g = GameObject.Find(GroupName);
        if (g == null)
        {
            g = new GameObject(GroupName);
            Undo.RegisterCreatedObjectUndo(g, "MCP_BriefVillage");
        }

        return g;
    }

    // ------------------------------------------------------------------ Scale
    private static string VerifyAndFixScales()
    {
        var fixes = new List<string>();
        var ok = new List<string>();

        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (t == null || IsProtected(t))
            {
                continue;
            }

            string n = t.name.ToLowerInvariant();
            bool isStilt = n.Contains("nung") || n.Contains("stilt");
            bool isHut = (n.Contains("hen_house") || n.Contains("house_story") || n.Contains("hut")) && !isStilt;
            bool isTower = n.Contains("thap") || (n.Contains("tower") && !n.Contains("watch_proxy"));
            if (!isStilt && !isHut && !isTower)
            {
                continue;
            }

            // Prefer top-level named structures (parent not same family)
            if (t.parent != null)
            {
                string pn = t.parent.name.ToLowerInvariant();
                if (pn.Contains("nung") || pn.Contains("stilt") || pn.Contains("hen") || pn.Contains("thap") || pn.Contains("house"))
                {
                    continue;
                }
            }

            if (!TryBounds(t, out Bounds b) || b.size.y < 0.5f)
            {
                continue;
            }

            float h = b.size.y;
            float targetMin = 0f, targetMax = 999f, targetIdeal = h;
            if (isStilt)
            {
                targetMin = 6f;
                targetMax = 8f;
                targetIdeal = 6.5f;
            }
            else if (isHut)
            {
                targetMin = 3f;
                targetMax = 4f;
                targetIdeal = 3.4f;
            }
            else if (isTower)
            {
                targetMin = 8f;
                targetMax = 12f;
                targetIdeal = 10f;
            }

            if (h >= targetMin * 0.92f && h <= targetMax * 1.08f)
            {
                ok.Add(t.name + " h=" + h.ToString("F2"));
                continue;
            }

            // Outlier only
            float factor = targetIdeal / Mathf.Max(0.01f, h);
            factor = Mathf.Clamp(factor, 0.7f, 1.4f);
            Undo.RecordObject(t, "Brief scale");
            t.localScale *= factor;
            fixes.Add(t.name + " " + h.ToString("F2") + "->" + (h * factor).ToString("F2"));
        }

        return "ok=" + ok.Count + " fixed=" + fixes.Count +
               (fixes.Count > 0 ? (" [" + string.Join(", ", fixes) + "]") : "") +
               " samples=[" + string.Join("; ", ok.GetRange(0, Mathf.Min(ok.Count, 8))) + "]";
    }

    // ------------------------------------------------------------------ Placeholders
    private static int DisableGreenPlaceholders()
    {
        int n = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r == null || !r.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (IsProtected(r.transform))
            {
                continue;
            }

            // Keep player/NPC capsule bodies
            string path = FullPath(r.transform);
            if (path.Contains("PLAYTHROUGH") || path.Contains("Guards") || path.Contains("CanBo") || path.Contains("Player"))
            {
                continue;
            }

            if (!IsPrimitiveMesh(r))
            {
                continue;
            }

            if (!IsLikelyPlaceholder(r))
            {
                continue;
            }

            // Disable leaf object (or parent if it's a tiny dressing cluster named Grass_/Flower_/Jar_)
            GameObject target = r.gameObject;
            Transform p = r.transform.parent;
            if (p != null)
            {
                string pn = p.name.ToLowerInvariant();
                if (pn.StartsWith("grass_") || pn.StartsWith("flower_") || pn.StartsWith("jar_") ||
                    pn.StartsWith("basket_") || pn.StartsWith("firewood_") || pn.StartsWith("fence_") ||
                    pn.StartsWith("root_") || pn.StartsWith("mush_") || pn.StartsWith("leaf_") ||
                    pn.StartsWith("reed_") || pn.StartsWith("branch_") || pn.StartsWith("post_"))
                {
                    target = p.gameObject;
                }
            }

            if (target.activeSelf)
            {
                Undo.RecordObject(target, "Disable placeholder");
                target.SetActive(false);
                n++;
            }
        }

        return n;
    }

    private static bool IsPrimitiveMesh(Renderer r)
    {
        var mf = r.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null)
        {
            return false;
        }

        string mn = mf.sharedMesh.name.ToLowerInvariant();
        return mn.Contains("cylinder") || mn.Contains("cube") || mn.Contains("capsule") ||
               mn.Contains("sphere") || mn.Contains("quad") || mn.Contains("plane");
    }

    private static bool IsLikelyPlaceholder(Renderer r)
    {
        string nn = r.name.ToLowerInvariant();
        if (nn.Contains("placeholder") || nn.Contains("proxy") || nn.Contains("_ph"))
        {
            return true;
        }

        // Green-ish env dressing primitives
        Material mat = r.sharedMaterial;
        if (mat == null)
        {
            return true;
        }

        Color c = Color.magenta;
        if (mat.HasProperty("_BaseColor"))
        {
            c = mat.GetColor("_BaseColor");
        }
        else if (mat.HasProperty("_Color"))
        {
            c = mat.color;
        }

        bool green = c.g > 0.35f && c.g >= c.r - 0.05f && c.g >= c.b - 0.05f;
        bool brown = c.r > 0.25f && c.g > 0.15f && c.r >= c.b && c.g < 0.55f;
        // Env dressing: grass/flower/jar etc. from LiveEnvPass
        string path = FullPath(r.transform).ToLowerInvariant();
        bool dressing =
            path.Contains("liveenv") || path.Contains("dress") || path.Contains("scatter") ||
            path.Contains("grass") || path.Contains("flower") || path.Contains("jar") ||
            path.Contains("basket") || path.Contains("firewood") || path.Contains("fence") ||
            path.Contains("root_") || path.Contains("mush") || path.Contains("leaf") ||
            path.Contains("reed") || path.Contains("branch") || path.Contains("envcompose");

        return dressing && (green || brown || true);
    }

    private static int ReplacePlaceholderClusters(Transform parent)
    {
        List<GameObject> bushes = Load(BushPaths);
        List<GameObject> bamboo = Load(BambooPaths);
        List<GameObject> rocks = Load(RockPaths);
        if (bushes.Count == 0 && bamboo.Count == 0)
        {
            return 0;
        }

        // Village band empty patches near play
        var zone = new GameObject("Brief_ReplaceClusters").transform;
        zone.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(zone.gameObject, "Brief clusters");

        int placed = 0;
        Vector2[] seeds =
        {
            new Vector2(18f, 6f), new Vector2(22f, -5f), new Vector2(28f, 8f),
            new Vector2(34f, -7f), new Vector2(40f, 5f), new Vector2(48f, -6f),
            new Vector2(52f, 7f), new Vector2(62f, -5f), new Vector2(68f, 6f),
            new Vector2(12f, -8f), new Vector2(8f, 5f), new Vector2(75f, 8f),
        };

        for (int i = 0; i < seeds.Length; i++)
        {
            Vector2 s = seeds[i];
            if (DistToPath(s.x, s.y) < 2.2f || IsNearGameplay(s.x, s.y, 2.5f))
            {
                continue;
            }

            if (DensityAround(s.x, s.y, 3.5f) > 4)
            {
                continue;
            }

            float pick = Hash01(s.x, s.y);
            if (pick < 0.55f && bushes.Count > 0)
            {
                int count = 2 + (i % 3);
                for (int k = 0; k < count; k++)
                {
                    PlaceAsset(bushes[(i + k) % bushes.Count], zone,
                        s.x + Rand(-1.2f, 1.2f), s.y + Rand(-1.2f, 1.2f),
                        Rand(0.55f, 1.05f), yScale: Rand(0.55f, 1.0f), shadows: false);
                    placed++;
                }
            }
            else if (pick < 0.75f && bamboo.Count > 0)
            {
                PlaceAsset(bamboo[0], zone, s.x, s.y, Rand(0.35f, 0.7f), yScale: Rand(0.5f, 0.85f), shadows: false);
                placed++;
            }
            else if (rocks.Count > 0)
            {
                PlaceAsset(rocks[i % rocks.Count], zone, s.x, s.y, Rand(0.25f, 0.55f), yScale: 0.35f, shadows: true);
                placed++;
            }
        }

        return placed;
    }

    // ------------------------------------------------------------------ Floating
    private static int SnapEnvToTerrain()
    {
        int n = 0;
        string[] keywords =
        {
            "house", "stilt", "nung", "rock", "da", "bush", "bamboo", "prop",
            "jar", "basket", "fence", "firewood", "outpost", "hen", "tent",
            "village", "thap", "choi", "cay", "tree", "dress", "scatter", "brief",
        };

        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (t == null || IsProtected(t) || t.GetComponent<Terrain>() != null)
            {
                continue;
            }

            string nlow = t.name.ToLowerInvariant();
            bool match = false;
            for (int i = 0; i < keywords.Length; i++)
            {
                if (nlow.Contains(keywords[i]))
                {
                    match = true;
                    break;
                }
            }

            if (!match)
            {
                continue;
            }

            // Snap roots: parent not matching same keyword family OR is MCP/LiveEnv group child
            if (t.parent != null)
            {
                string pn = t.parent.name.ToLowerInvariant();
                bool parentIsGroup =
                    pn.Contains("mcp_") || pn.Contains("liveenv") || pn.Contains("dress") ||
                    pn.Contains("scatter") || pn.Contains("zone") || pn.Contains("brief") ||
                    pn.Contains("compose") || pn.Contains("pass");
                bool parentMatch = false;
                for (int i = 0; i < keywords.Length; i++)
                {
                    if (pn.Contains(keywords[i]))
                    {
                        parentMatch = true;
                        break;
                    }
                }

                if (parentMatch && !parentIsGroup)
                {
                    continue;
                }
            }

            Renderer[] rends = t.GetComponentsInChildren<Renderer>(false);
            if (rends.Length == 0)
            {
                continue;
            }

            float minY = float.MaxValue;
            foreach (var r in rends)
            {
                if (r.bounds.min.y < minY)
                {
                    minY = r.bounds.min.y;
                }
            }

            float ground = SampleGround(t.position);
            float gap = minY - ground;
            if (gap <= 0.35f && gap >= -1.2f)
            {
                continue;
            }

            // Don't pull stilts deep into ground — stilts sit ON posts; snap transform so minY ~ ground
            Undo.RecordObject(t, "Snap to terrain");
            Vector3 p = t.position;
            p.y += (ground - minY);
            t.position = p;
            n++;
        }

        return n;
    }

    private static int CountFloating(float threshold)
    {
        int n = 0;
        string[] keywords = { "house", "stilt", "nung", "rock", "bush", "bamboo", "prop", "hen", "thap", "village" };
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (t == null || IsProtected(t))
            {
                continue;
            }

            string nlow = t.name.ToLowerInvariant();
            bool match = false;
            for (int i = 0; i < keywords.Length; i++)
            {
                if (nlow.Contains(keywords[i]))
                {
                    match = true;
                    break;
                }
            }

            if (!match || t.parent != null)
            {
                // count only shallow roots under map groups
                if (t.parent == null)
                {
                    continue;
                }

                string pn = t.parent.name.ToLowerInvariant();
                if (!(pn.Contains("mcp_") || pn.Contains("zone") || pn.Contains("map") || pn.Contains("liveenv") || pn.Contains("brief")))
                {
                    continue;
                }
            }

            Renderer[] rends = t.GetComponentsInChildren<Renderer>(false);
            if (rends.Length == 0)
            {
                continue;
            }

            float minY = float.MaxValue;
            foreach (var r in rends)
            {
                if (r.bounds.min.y < minY)
                {
                    minY = r.bounds.min.y;
                }
            }

            float gap = minY - SampleGround(t.position);
            if (gap > threshold)
            {
                n++;
            }
        }

        return n;
    }

    private static int CountActiveGreenPlaceholders()
    {
        int n = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (r == null || IsProtected(r.transform))
            {
                continue;
            }

            string path = FullPath(r.transform);
            if (path.Contains("PLAYTHROUGH") || path.Contains("Guards") || path.Contains("CanBo") || path.Contains("Player"))
            {
                continue;
            }

            if (IsPrimitiveMesh(r) && IsLikelyPlaceholder(r) && r.gameObject.activeInHierarchy)
            {
                n++;
            }
        }

        return n;
    }

    // ------------------------------------------------------------------ Watchtower
    private static int ClearWatchtowerFoliage()
    {
        GameObject thap = GameObject.Find("ThapCanh");
        if (thap == null)
        {
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (t.name.IndexOf("ThapCanh", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    thap = t.gameObject;
                    break;
                }
            }
        }

        if (thap == null)
        {
            return 0;
        }

        Vector3 center = thap.transform.position;
        int n = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (t == null || t == thap.transform || IsProtected(t))
            {
                continue;
            }

            string nlow = t.name.ToLowerInvariant();
            bool foliage =
                nlow.Contains("bush") || nlow.Contains("bamboo") || nlow.Contains("cay") ||
                nlow.Contains("tree") || nlow.Contains("foliage") || nlow.Contains("grass") ||
                nlow.Contains("fern") || nlow.Contains("cluster");
            if (!foliage)
            {
                continue;
            }

            // Only disable objects that block LOS in a cone toward village (~ -X from tower at 78,-6)
            Vector3 p = t.position;
            float dx = p.x - center.x;
            float dz = p.z - center.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            if (dist < 2.5f || dist > 22f)
            {
                continue;
            }

            // Toward village (lower X, near path Z~0)
            if (dx > -1f)
            {
                continue; // not between tower and village
            }

            if (Mathf.Abs(dz) > 8f)
            {
                continue;
            }

            // Prefer disabling renderer on non-gameplay dressing only
            string path = FullPath(t).ToLowerInvariant();
            if (!(path.Contains("mcp_") || path.Contains("liveenv") || path.Contains("dress") ||
                  path.Contains("scatter") || path.Contains("foliage") || path.Contains("thamthucvat") ||
                  path.Contains("brief") || path.Contains("compose") || path.Contains("pass")))
            {
                continue;
            }

            if (t.gameObject.activeSelf)
            {
                Undo.RecordObject(t.gameObject, "Clear tower LOS");
                t.gameObject.SetActive(false);
                n++;
            }
        }

        return n;
    }

    // ------------------------------------------------------------------ Story / stealth
    private static int EnsureHouseStoryDressing(Transform parent)
    {
        List<GameObject> props = Load(VillagePropPaths);
        List<GameObject> bushes = Load(BushPaths);
        if (props.Count == 0)
        {
            return 0;
        }

        var houses = new List<Transform>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            string n = t.name.ToLowerInvariant();
            if (!(n.Contains("nung_stilt") || n.Contains("hen_house") || n.Contains("house_story")))
            {
                continue;
            }

            if (t.parent != null)
            {
                string pn = t.parent.name.ToLowerInvariant();
                if (pn.Contains("nung") || pn.Contains("hen") || pn.Contains("house"))
                {
                    continue;
                }
            }

            houses.Add(t);
        }

        var zone = new GameObject("Brief_HouseStory").transform;
        zone.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(zone.gameObject, "Brief story");

        int added = 0;
        for (int hi = 0; hi < houses.Count; hi++)
        {
            Transform h = houses[hi];
            Vector3 hp = h.position;
            // Count nearby story props
            int nearby = CountNamedNear(hp, 5f, "prop", "jar", "basket", "fence", "firewood", "village_prop");
            if (nearby >= 3)
            {
                continue;
            }

            int need = 3 - nearby;
            for (int k = 0; k < need; k++)
            {
                float ang = (hi * 40f + k * 70f) * Mathf.Deg2Rad;
                float r = 2.2f + (k * 0.55f);
                float x = hp.x + Mathf.Cos(ang) * r;
                float z = hp.z + Mathf.Sin(ang) * r;
                if (DistToPath(x, z) < 1.4f)
                {
                    continue;
                }

                PlaceAsset(props[(hi + k) % props.Count], zone, x, z, Rand(0.7f, 1.15f), yScale: Rand(0.7f, 1.1f), shadows: true);
                added++;
            }

            // Small stealth bush beside house (not on path)
            if (bushes.Count > 0)
            {
                float bx = hp.x + 3.2f;
                float bz = hp.z + ((hi % 2 == 0) ? 2.5f : -2.5f);
                if (DistToPath(bx, bz) >= 1.8f)
                {
                    PlaceAsset(bushes[hi % bushes.Count], zone, bx, bz, Rand(0.6f, 0.95f), yScale: Rand(0.55f, 0.9f), shadows: false);
                    added++;
                }
            }
        }

        return added;
    }

    private static int EnsureStealthCover(Transform parent)
    {
        List<GameObject> bushes = Load(BushPaths);
        if (bushes.Count == 0)
        {
            return 0;
        }

        var zone = new GameObject("Brief_StealthCover").transform;
        zone.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(zone.gameObject, "Brief stealth");

        int added = 0;
        // Along path edges
        for (int i = 0; i < PathKeepClear.Length - 1; i++)
        {
            Vector2 a = PathKeepClear[i];
            Vector2 b = PathKeepClear[i + 1];
            for (int s = 0; s < 3; s++)
            {
                float t = (s + 1) / 4f;
                Vector2 p = Vector2.Lerp(a, b, t);
                Vector2 dir = (b - a).normalized;
                Vector2 side = new Vector2(-dir.y, dir.x);
                float sideSign = (s % 2 == 0) ? 1f : -1f;
                float x = p.x + side.x * sideSign * Rand(2.4f, 3.6f);
                float z = p.y + side.y * sideSign * Rand(2.4f, 3.6f);
                if (DistToPath(x, z) < 2.0f || IsNearGameplay(x, z, 2f))
                {
                    continue;
                }

                if (DensityAround(x, z, 2.5f) > 3)
                {
                    continue;
                }

                // Height 0.6–1.2m via scale
                PlaceAsset(bushes[(i + s) % bushes.Count], zone, x, z, Rand(0.5f, 0.85f), yScale: Rand(0.45f, 0.85f), shadows: false);
                added++;
            }
        }

        return added;
    }

    // ------------------------------------------------------------------ Terrain paint
    private static bool SoftPaintVillageTerrain()
    {
        TerrainData td = _terrain.terrainData;
        if (td.terrainLayers == null || td.alphamapLayers < 2)
        {
            return false;
        }

        // Prefer existing stylize if available; otherwise light blend only.
        try
        {
            KimDongTerrainStylize.Run();
        }
        catch
        {
            // continue with local paint
        }

        td = _terrain.terrainData;
        if (td.alphamapLayers < 2)
        {
            return false;
        }

        Vector3 tpos = _terrain.transform.position;
        Vector3 size = td.size;
        int aRes = td.alphamapResolution;
        int layers = td.alphamapLayers;
        float[,,] alpha = td.GetAlphamaps(0, 0, aRes, aRes);

        int grass = 0;
        int dirt = Mathf.Min(1, layers - 1);
        int mud = Mathf.Min(2, layers - 1);
        int rock = Mathf.Min(3, layers - 1);

        List<Vector3> houses = new List<Vector3>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("nung_stilt") || n.Contains("hen_house") || n.Contains("thapcanh"))
            {
                houses.Add(t.position);
            }
        }

        for (int y = 0; y < aRes; y++)
        {
            float wz = tpos.z + (y / (float)(aRes - 1)) * size.z;
            for (int x = 0; x < aRes; x++)
            {
                float wx = tpos.x + (x / (float)(aRes - 1)) * size.x;
                // Village band only
                if (wx < 4f || wx > 100f || wz < -22f || wz > 22f)
                {
                    continue;
                }

                float n1 = Mathf.PerlinNoise(wx * 0.08f + 2f, wz * 0.08f + 5f);
                float dPath = DistToPath(wx, wz);
                float path = Mathf.Clamp01(1f - Mathf.InverseLerp(0.4f, 2.6f, dPath));

                float yard = 0f;
                for (int i = 0; i < houses.Count; i++)
                {
                    float d = Vector2.Distance(new Vector2(wx, wz), new Vector2(houses[i].x, houses[i].z));
                    yard = Mathf.Max(yard, Mathf.Clamp01(1f - Mathf.InverseLerp(2f, 7f, d)) * 0.4f);
                }

                float rockW = Mathf.Clamp01((n1 - 0.72f) * 3f) * 0.25f;
                float dirtW = Mathf.Clamp01(path * 0.85f + yard + n1 * 0.15f);
                float mudW = Mathf.Clamp01((1f - Mathf.InverseLerp(0.5f, 5f, Mathf.Abs(wz))) * 0.2f * (1f - path));
                float grassW = Mathf.Clamp01(1f - dirtW - mudW - rockW);

                // Soft normalize into existing
                float blend = 0.35f; // don't overwrite prior paint harshly
                float[] w = new float[layers];
                for (int l = 0; l < layers; l++)
                {
                    w[l] = alpha[y, x, l] * (1f - blend);
                }

                w[grass] += grassW * blend;
                w[dirt] += dirtW * blend;
                if (layers > 2)
                {
                    w[mud] += mudW * blend;
                }

                if (layers > 3)
                {
                    w[rock] += rockW * blend;
                }

                float sum = 0f;
                for (int l = 0; l < layers; l++)
                {
                    sum += w[l];
                }

                if (sum < 1e-5f)
                {
                    continue;
                }

                for (int l = 0; l < layers; l++)
                {
                    alpha[y, x, l] = w[l] / sum;
                }
            }
        }

        Undo.RegisterCompleteObjectUndo(td, "Brief terrain paint");
        td.SetAlphamaps(0, 0, alpha);
        return true;
    }

    // ------------------------------------------------------------------ Tree bases
    private static int EnsureTreeBases(Transform parent)
    {
        List<GameObject> bushes = Load(BushPaths);
        List<GameObject> rocks = Load(RockPaths);
        var trees = new List<Transform>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            string n = t.name.ToLowerInvariant();
            if (!(n.Contains("cay") || n.Contains("ancient_tree") || n.Contains("tree_")))
            {
                continue;
            }

            if (!TryBounds(t, out Bounds b) || b.size.y < 4f)
            {
                continue;
            }

            // near play strip
            if (t.position.x < 5f || t.position.x > 100f || Mathf.Abs(t.position.z) > 20f)
            {
                continue;
            }

            trees.Add(t);
        }

        var zone = new GameObject("Brief_TreeBase").transform;
        zone.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(zone.gameObject, "Brief treebase");

        int added = 0;
        for (int i = 0; i < trees.Count; i++)
        {
            Vector3 tp = trees[i].position;
            int near = CountNamedNear(tp, 3f, "bush", "rock", "da", "root", "mush", "leaf");
            if (near >= 2)
            {
                continue;
            }

            if (bushes.Count > 0)
            {
                PlaceAsset(bushes[i % bushes.Count], zone, tp.x + Rand(-1.5f, 1.5f), tp.z + Rand(-1.5f, 1.5f),
                    Rand(0.4f, 0.75f), yScale: Rand(0.4f, 0.7f), shadows: false);
                added++;
            }

            if (rocks.Count > 0)
            {
                PlaceAsset(rocks[i % rocks.Count], zone, tp.x + Rand(-1.2f, 1.2f), tp.z + Rand(-1.2f, 1.2f),
                    Rand(0.2f, 0.45f), yScale: 0.3f, shadows: true);
                added++;
            }
        }

        return added;
    }

    // ------------------------------------------------------------------ Lighting
    private static int GentleTorchTweaks()
    {
        int n = 0;
        foreach (var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (light == null || (light.type != LightType.Point && light.type != LightType.Spot))
            {
                continue;
            }

            string nlow = light.name.ToLowerInvariant();
            bool torch = nlow.Contains("torch") || nlow.Contains("fire") || nlow.Contains("lamp") ||
                         nlow.Contains("den") || nlow.Contains("lua");
            if (!torch)
            {
                continue;
            }

            // Only if blowing out (too strong / too far)
            bool blow = light.intensity > 4.5f || light.range > 18f;
            if (!blow)
            {
                continue;
            }

            Undo.RecordObject(light, "Torch tweak");
            if (light.intensity > 4.5f)
            {
                light.intensity = Mathf.Clamp(light.intensity * 0.7f, 1.2f, 3.5f);
            }

            if (light.range > 18f)
            {
                light.range = Mathf.Clamp(light.range * 0.75f, 6f, 14f);
            }

            n++;
        }

        return n;
    }

    // ------------------------------------------------------------------ Perf
    private static string PerfPassNotes()
    {
        int lod = Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        int inst = 0;
        int heavy = 0;
        int culled = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (r.sharedMaterial != null && r.sharedMaterial.enableInstancing)
            {
                inst++;
            }

            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                int tris = mf.sharedMesh.triangles.Length / 3;
                if (tris > 80000 && r.gameObject.activeInHierarchy)
                {
                    heavy++;
                    // Cull distant non-gameplay heavy
                    if (!IsProtected(r.transform) && (r.transform.position.x > 110f || Mathf.Abs(r.transform.position.z) > 35f))
                    {
                        string path = FullPath(r.transform).ToLowerInvariant();
                        if (path.Contains("backdrop") || path.Contains("distant") || path.Contains("forest_backdrop"))
                        {
                            // keep but disable shadow
                            r.shadowCastingMode = ShadowCastingMode.Off;
                            culled++;
                        }
                    }
                }
            }
        }

        // Enable instancing on shared mats used by bushes/rocks if possible
        int matsEnabled = 0;
        var seen = new HashSet<Material>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            Material m = r.sharedMaterial;
            if (m == null || seen.Contains(m))
            {
                continue;
            }

            seen.Add(m);
            string path = AssetDatabase.GetAssetPath(m);
            if (string.IsNullOrEmpty(path))
            {
                continue;
            }

            string n = m.name.ToLowerInvariant();
            if (!(n.Contains("bush") || n.Contains("leaf") || n.Contains("bark") || n.Contains("rock") ||
                  n.Contains("da") || n.Contains("grass") || n.Contains("prop") || n.Contains("bamboo")))
            {
                continue;
            }

            if (!m.enableInstancing)
            {
                Undo.RecordObject(m, "Enable instancing");
                m.enableInstancing = true;
                matsEnabled++;
            }
        }

        return "lodGroups=" + lod + " instancedMatHits=" + inst + " heavyActive=" + heavy +
               " matsInstEnabled=" + matsEnabled + " distantShadowOff=" + culled +
               " (kept Decimated_Pass2 / light meshes)";
    }

    // ------------------------------------------------------------------ helpers
    private static List<GameObject> Load(string[] paths)
    {
        var list = new List<GameObject>();
        for (int i = 0; i < paths.Length; i++)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
            if (go != null)
            {
                list.Add(go);
            }
        }

        return list;
    }

    private static void PlaceAsset(GameObject prefab, Transform parent, float x, float z, float scale, float yScale, bool shadows)
    {
        if (prefab == null)
        {
            return;
        }

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        if (inst == null)
        {
            inst = Object.Instantiate(prefab);
        }

        Undo.RegisterCreatedObjectUndo(inst, "Brief place");
        inst.name = prefab.name + "_Brief";
        inst.transform.SetParent(parent, true);
        float y = SampleGround(new Vector3(x, 0f, z));
        inst.transform.position = new Vector3(x, y, z);
        inst.transform.rotation = Quaternion.Euler(0f, Rand(0f, 360f), 0f);
        inst.transform.localScale = new Vector3(scale, scale * yScale, scale);

        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            if (!shadows)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // Prefer Decimated LOD assets if present on instance — leave as-is
        _libs.Add(inst);
    }

    private static float SampleGround(Vector3 world)
    {
        if (_terrain != null)
        {
            return _terrain.SampleHeight(world) + _terrain.transform.position.y;
        }

        return world.y;
    }

    private static bool TryBounds(Transform t, out Bounds b)
    {
        Renderer[] rends = t.GetComponentsInChildren<Renderer>(true);
        if (rends.Length == 0)
        {
            b = default;
            return false;
        }

        b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++)
        {
            b.Encapsulate(rends[i].bounds);
        }

        return true;
    }

    private static bool IsProtected(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            if (GameplayProtect.Contains(cur.name))
            {
                return true;
            }

            string n = cur.name;
            if (n.StartsWith("QUEST_") || n.StartsWith("TUT_") || n.StartsWith("DANGER_") ||
                n.StartsWith("PatrolRoute_") || n.StartsWith("SPAWN_") || n.StartsWith("EXTRACTION_"))
            {
                return true;
            }

            cur = cur.parent;
        }

        return false;
    }

    private static string FullPath(Transform t)
    {
        string p = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            p = t.name + "/" + p;
        }

        return p;
    }

    private static float DistToPath(float x, float z)
    {
        float best = float.MaxValue;
        for (int i = 0; i < PathKeepClear.Length - 1; i++)
        {
            Vector2 a = PathKeepClear[i];
            Vector2 b = PathKeepClear[i + 1];
            float d = DistPointSegment(new Vector2(x, z), a, b);
            if (d < best)
            {
                best = d;
            }
        }

        return best;
    }

    private static float DistPointSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Vector2.Dot(p - a, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude);
        t = Mathf.Clamp01(t);
        return Vector2.Distance(p, a + ab * t);
    }

    private static bool IsNearGameplay(float x, float z, float radius)
    {
        foreach (string name in GameplayProtect)
        {
            GameObject go = GameObject.Find(name);
            if (go == null)
            {
                continue;
            }

            Vector3 p = go.transform.position;
            if (Vector2.Distance(new Vector2(x, z), new Vector2(p.x, p.z)) < radius)
            {
                return true;
            }
        }

        return false;
    }

    private static int DensityAround(float x, float z, float radius)
    {
        int n = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            Vector3 p = r.bounds.center;
            if (Vector2.Distance(new Vector2(x, z), new Vector2(p.x, p.z)) < radius)
            {
                n++;
            }
        }

        return n;
    }

    private static int CountNamedNear(Vector3 center, float radius, params string[] keys)
    {
        int n = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (Vector3.Distance(t.position, center) > radius)
            {
                continue;
            }

            string nlow = t.name.ToLowerInvariant();
            for (int i = 0; i < keys.Length; i++)
            {
                if (nlow.Contains(keys[i]))
                {
                    n++;
                    break;
                }
            }
        }

        return n;
    }

    private static float Rand(float a, float b) => Random.Range(a, b);

    private static float Hash01(float x, float y)
    {
        return Mathf.Repeat(Mathf.Sin(x * 12.9898f + y * 78.233f) * 43758.5453f, 1f);
    }

    private static void CleanupLibs()
    {
        _libs.Clear();
    }

    private static void WriteReport(string text)
    {
        string full = Path.Combine(Application.dataPath, "Editor/brief_village_report.txt");
        File.WriteAllText(full, text);
        AssetDatabase.Refresh();
    }
}

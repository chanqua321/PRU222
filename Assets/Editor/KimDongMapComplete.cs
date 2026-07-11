using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Hoàn thiện Level 1 từ toàn bộ GLB trong Assets/Models/MapComplete.
/// Idempotent — xoá nhóm MapComplete_Dressing rồi dựng lại.
/// Chống lag: giới hạn instance mesh nặng, tắt shadow backdrop,
/// bỏ MeshCollider trang trí, static batching, gọi KimDongOptimize.
/// Menu: Kim Đồng / ★★ Hoàn Thiện Map (MapComplete + Anti-Lag)
/// Batch: -executeMethod KimDongMapComplete.Run
/// </summary>
public static class KimDongMapComplete
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string GroupName = "MapComplete_Dressing";
    private const string MapRoot = "=== MAP CHAN THAT (DOC) ===";
    private const string Folder = "Assets/Models/MapComplete";
    private const string Sentinel = "Assets/Editor/.run_map_complete";

    private static readonly Vector2[] MainPath =
    {
        new Vector2(4f, 0f), new Vector2(16f, 2f), new Vector2(30f, -2f), new Vector2(44f, -4f),
        new Vector2(58f, 0f), new Vector2(74f, -2f), new Vector2(90f, 4f), new Vector2(104f, 0f),
    };

    private static Terrain _terrain;

    private static bool _watching;

    [InitializeOnLoadMethod]
    private static void WatchSentinel()
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        EditorApplication.update += PollSentinel;
    }

    private static void PollSentinel()
    {
        if (!File.Exists(Sentinel))
        {
            return;
        }

        if (!KimDongEditorSceneGuard.IsEditMode())
        {
            return;
        }

        try
        {
            File.Delete(Sentinel);
            if (File.Exists(Sentinel + ".meta"))
            {
                File.Delete(Sentinel + ".meta");
            }
        }
        catch
        {
            return;
        }

        EditorApplication.delayCall += Run;
    }

    [MenuItem("Kim Đồng/★★ Hoàn Thiện Map (MapComplete + Anti-Lag)", priority = 0)]
    public static void RunFromMenu()
    {
        Run();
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

        // Xoá dressing cũ (MapUpgrade + MapComplete) để tránh chồng lớp nặng.
        DestroyByName("MapUpgrade_NewAssets");
        DestroyByName(GroupName);
        // Nhà/thư cũ từ map DOC — gây lún + cuộn thư khổng lồ.
        DestroyByName("Thatched_Hen_House");
        DestroyByName("Scroll_Vietnam");
        DestroyByName("Landmark_Scroll");
        DestroyObjectsContaining("Village_Landmark");
        DestroyObjectsContaining("Scroll_Vietnam");
        DestroyObjectsContaining("Thatched_Hen");
        DestroyLetterWorldMarkers();
        DestroyOldSunkenVillageBuildings(); // Home / Straw_Hut cũ đang lún
        ClearVillageCanopy(); // làng mở — không bị cây/bụi che nhà
        FlattenVillageGround(); // san phẳng mặt đất làng — hết hố đen / nhà bay trên vách
        BuildVillageGroundCarpet();

        var group = new GameObject(GroupName);
        GameObject root = GameObject.Find(MapRoot);
        if (root != null)
        {
            group.transform.SetParent(root.transform, true);
        }

        Random.InitState(20260711);

        BuildVillage(group.transform);
        BuildStealthTrail(group.transform);
        BuildPasture(group.transform);
        BuildStream(group.transform);
        BuildOutpost(group.transform);
        BuildBackdrop(group.transform);
        BuildPathTiles(group.transform);

        // Sau khi dựng: dọn cây, san đất, thảm mặt đất làng LIỀN, nhấc nhà đúng đất.
        ClearVillageCanopy();
        FlattenVillageGround();
        BuildVillageGroundCarpet();
        ReliftVillageHouses();
        DestroyLetterWorldMarkers();
        DestroyOldSunkenVillageBuildings();

        FinalizeAntiLag(group);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // Pass tối ưu URP + tắt shadow nhóm xa (đã có sẵn).
        try
        {
            KimDongOptimize.Run();
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("[MapComplete] Optimize skipped: " + ex.Message);
        }

        EditorSceneManager.SaveOpenScenes();
        Debug.Log("<color=#7CFC00>[MapComplete] Map Level1 hoan thien + anti-lag. DONE</color>");

        // Sau map: dựng lại player + cán bộ, rồi dọn cây làng LẦN CUỐI (tránh pass khác để lại).
        try
        {
            KimDongPlaythroughSetup.Setup();
            KimDongCourierSetup.Setup();
            DestroyOldSunkenVillageBuildings();
            FlattenVillageGround();
            ClearVillageCanopy();
            BuildVillageGroundCarpet();
            ReliftVillageHouses();
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("<color=#7CFC00>[MapComplete] Player + CanBo dua thu da cap nhat.</color>");
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("[MapComplete] Playthrough/Courier skipped: " + ex.Message);
        }
    }

    // ------------------------------------------------------------------ Zone 1 — Làng Tây Bắc mở (ít cây)
    private static void BuildVillage(Transform parent)
    {
        Transform z = NewChild(parent, "Z1_Lang");

        // Nhà sàn: bỏ đế mesh ảo (gây bay), lót tấm mặt đất thật dưới chân cột.
        Place(P("Nung_Stilt_House"), z, 1f, -9f, 20f, scale: 1f, minPathDist: 4f,
            colliders: true, targetHeight: 6.5f, yLift: 0.02f, stripPlates: true, groundPad: true);
        Place(P("Nung_Stilt_House"), z, 12f, 11f, -35f, scale: 1f, minPathDist: 4f,
            colliders: true, targetHeight: 6.2f, yLift: 0.02f, stripPlates: true, groundPad: true);
        Place(P("Nung_Stilt_House"), z, -6f, 2f, 55f, scale: 1f, minPathDist: 4f,
            colliders: true, targetHeight: 6.0f, yLift: 0.02f, stripPlates: true, groundPad: true);

        // Chuồng gà nhỏ + tấm đất.
        Place(P("Hen_House"), z, -3f, 7f, 100f, scale: 1f, minPathDist: 4f,
            colliders: true, targetHeight: 1.5f, yLift: 0.02f, stripPlates: true, groundPad: true);
        Place(P("Hen_House"), z, 9f, -12f, -15f, scale: 1f, minPathDist: 4f,
            colliders: true, targetHeight: 1.45f, yLift: 0.02f, stripPlates: true, groundPad: true);

        // Chỉ prop làng nhỏ (giỏ/cũi…) — KHÔNG đặt cuộn thư / landmark thư.
        string[] props = { "Village_Prop_B", "Village_Prop_C", "Village_Prop_E",
            "Village_Handmade", "Village_Prop_H" };
        Vector2[] spots =
        {
            new Vector2(6f, 8f), new Vector2(8f, -8f), new Vector2(-4f, -5f),
            new Vector2(14f, 2f), new Vector2(3f, 12f), new Vector2(10f, -5f),
        };
        for (int i = 0; i < spots.Length; i++)
        {
            Place(P(props[i % props.Length]), z, spots[i].x, spots[i].y,
                yaw: i * 37f, scale: 1f, minPathDist: 3f, colliders: false,
                targetHeight: 1.0f + (i % 3) * 0.2f, yLift: 0.05f);
        }

        // Không đặt Ancient_Tree trong làng — rừng bắt đầu từ zone stealth.
    }

    // ------------------------------------------------------------------ Zone 2 — Rừng / bụi nấp (SAU làng, x >= 24)
    private static void BuildStealthTrail(Transform parent)
    {
        Transform z = NewChild(parent, "Z2_AnNap");

        string[] lightBush = { "Bush_Highland", "Bush_Dense", "Bush_Tangle" };
        // Stealth/rừng bắt đầu ngoài bán kính 20m làng (spawn ~6 → x>=28).
        Vector2[] spots =
        {
            new Vector2(28f, 7.5f), new Vector2(29f, -8.5f),
            new Vector2(34f, 9f), new Vector2(35f, -10f),
            new Vector2(40f, 8f), new Vector2(42f, -9f),
            new Vector2(46f, 10f), new Vector2(47f, -11f),
        };
        for (int i = 0; i < spots.Length; i++)
        {
            Place(P(lightBush[i % lightBush.Length]), z, spots[i].x, spots[i].y,
                yaw: i * 25f, scale: 0.35f + (i % 3) * 0.05f, minPathDist: 3.8f,
                colliders: false, shadows: false);
        }

        Place(P("Bush_Stealth_A"), z, 30f, 5.5f, 15f, 0.28f, 3.2f, colliders: false, shadows: false);
        Place(P("Bush_Stealth_B"), z, 36f, -6f, -20f, 0.26f, 3.2f, colliders: false, shadows: false);

        Place(P("Bamboo_Grove"), z, 32f, 11f, 5f, 0.45f, 5f, colliders: false, shadows: false);
        Place(P("Bamboo_Grove"), z, 42f, -12f, 180f, 0.4f, 5f, colliders: false, shadows: false);
        Place(P("Ancient_Tree"), z, 38f, -14f, 10f, scale: 1f, minPathDist: 6f,
            colliders: false, shadows: true, targetHeight: 12f, yLift: 0.02f);
    }

    // ------------------------------------------------------------------ Zone 3
    private static void BuildPasture(Transform parent)
    {
        Transform z = NewChild(parent, "Z3_DongCo");
        Place(P("Buffalo"), z, 44f, -11f, 20f, 1.0f, 0f, colliders: true, shadows: true);
        Place(P("Buffalo"), z, 48f, 10f, -40f, 0.95f, 0f, colliders: true, shadows: true);
        Place(P("Village_Prop_F"), z, 40f, 8f, 30f, 0.5f, 4f, colliders: false, shadows: false);
        Place(P("Bush_Highland"), z, 50f, 10f, 0f, 0.4f, 5f, colliders: false, shadows: false);
        Place(P("Bush_Highland"), z, 49f, -12f, 90f, 0.38f, 5f, colliders: false, shadows: false);
    }

    // ------------------------------------------------------------------ Zone 4
    private static void BuildStream(Transform parent)
    {
        Transform z = NewChild(parent, "Z4_Suoi");

        Place(P("Stream_Water"), z, 58f, 0f, 0f, 1.1f, 2f, colliders: false, shadows: false);
        Place(P("Riverbank_Modular"), z, 55f, 6f, 0f, 0.7f, 3f, colliders: false, shadows: false);
        Place(P("Riverbank_Modular"), z, 61f, -6f, 180f, 0.7f, 3f, colliders: false, shadows: false);
        Place(P("Riverbank_Curved"), z, 52f, -4f, 90f, 0.65f, 3f, colliders: false, shadows: false);
        Place(P("Riverbank_Curved"), z, 64f, 5f, -90f, 0.65f, 3f, colliders: false, shadows: false);

        // Dùng prop Việt làm “cầu” tạm nếu không có bridge riêng — scale hợp lý.
        Place(P("Village_Prop_G"), z, 58f, 1.5f, 0f, 0.8f, 0f, colliders: true, shadows: true);
        Place(P("Village_Prop_H"), z, 58.5f, -1.2f, 15f, 0.6f, 0f, colliders: false, shadows: false);
        Place(P("Bush_Thick"), z, 54f, 12f, 20f, 0.22f, 5f, colliders: false, shadows: false);
    }

    // ------------------------------------------------------------------ Zone 5
    private static void BuildOutpost(Transform parent)
    {
        Transform z = NewChild(parent, "Z5_TramGac");

        Place(P("Outpost_Tent"), z, 82f, -9f, 40f, 0.7f, 5f, colliders: true, shadows: true);
        Place(P("Outpost_Prop_A"), z, 84f, 11f, -20f, 0.55f, 0f, colliders: false, shadows: false);
        Place(P("Outpost_Prop_B"), z, 94f, -4f, 70f, 0.5f, 4f, colliders: false, shadows: false);
        Place(P("Outpost_Prop_C"), z, 90f, 10f, 10f, 0.45f, 5f, colliders: false, shadows: false);
        Place(P("Outpost_OilDrum"), z, 85f, -3f, 0f, 0.7f, 3.5f, colliders: true, shadows: true);
        Place(P("Outpost_OilDrum"), z, 86.5f, -4.2f, 45f, 0.65f, 3.5f, colliders: true, shadows: false);
        Place(P("Guard_Dog"), z, 86f, 9f, 200f, 1.0f, 0f, colliders: true, shadows: true);

        Place(P("Bush_Dense"), z, 80f, 8f, 0f, 0.35f, 5f, colliders: false, shadows: false);
        Place(P("Bush_Dense"), z, 98f, -8f, 90f, 0.35f, 5f, colliders: false, shadows: false);
    }

    // ------------------------------------------------------------------ Backdrop
    private static void BuildBackdrop(Transform parent)
    {
        Transform z = NewChild(parent, "Z_Backdrop");

        Place(P("Distant_Mountains"), z, 55f, 28f, 180f, 1.6f, 18f, colliders: false, shadows: false);
        Place(P("Distant_Mountains"), z, 70f, -30f, 0f, 1.5f, 18f, colliders: false, shadows: false);
        Place(P("Forest_Backdrop"), z, 25f, 24f, 180f, 1.2f, 16f, colliders: false, shadows: false);
        Place(P("Forest_Backdrop"), z, 95f, -25f, 10f, 1.15f, 16f, colliders: false, shadows: false);
        Place(P("Ancient_Tree"), z, 105f, 14f, 30f, 0.9f, 10f, colliders: false, shadows: false);

        // Biên tre — ít cái, scale nhỏ.
        Place(P("Bamboo_Grove"), z, 70f, 14f, 0f, 0.5f, 8f, colliders: false, shadows: false);
        Place(P("Bamboo_Grove"), z, 100f, -14f, 160f, 0.48f, 8f, colliders: false, shadows: false);
    }

    // ------------------------------------------------------------------ Path tiles (thưa)
    private static void BuildPathTiles(Transform parent)
    {
        Transform z = NewChild(parent, "Z_Path");
        // Chỉ vài tile mốc — tránh phủ kín path bằng mesh nặng.
        float[] xs = { 10f, 26f, 42f, 70f, 88f };
        foreach (float x in xs)
        {
            Vector2 p = PointOnPath(x);
            Place(P("Ground_Path_Tile"), z, p.x, p.y, 0f, 0.45f, 0f, colliders: false, shadows: false);
        }
    }

    // ================================================================== helpers
    private static string P(string name) => $"{Folder}/{name}.glb";

    private static Transform NewChild(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static void DestroyByName(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go != null)
        {
            Object.DestroyImmediate(go);
        }
    }

    private static void DestroyObjectsContaining(string part)
    {
        var all = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
        for (int i = all.Length - 1; i >= 0; i--)
        {
            Transform t = all[i];
            if (t == null || t.gameObject == null)
            {
                continue;
            }

            if (t.name.IndexOf(part, System.StringComparison.OrdinalIgnoreCase) < 0)
            {
                continue;
            }

            Object.DestroyImmediate(t.gameObject);
        }
    }

    /// <summary>Gỡ mọi cuộn thư / beacon quest thư trên thế giới (Cán bộ đã cầm thư).</summary>
    private static void DestroyLetterWorldMarkers()
    {
        string[] exact =
        {
            "WP_QUEST_NhatThuMat", "Scroll_Vietnam", "Landmark_Scroll", "Thu",
            "Village_Landmark", "Village_Prop_A", "Village_Prop_D",
        };
        foreach (string n in exact)
        {
            DestroyByName(n);
            DestroyObjectsContaining(n);
        }

        DestroyObjectsContaining("Scroll");
        // Giữ ThuMat trên tay CanBo — chỉ xoá ThuMat không thuộc CanBo.
        var all = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
        for (int i = all.Length - 1; i >= 0; i--)
        {
            Transform t = all[i];
            if (t == null || t.name != "ThuMat")
            {
                continue;
            }

            if (t.GetComponentInParent<KimDong.Gameplay.KD_LetterCourier>() != null)
            {
                continue;
            }

            Object.DestroyImmediate(t.gameObject);
        }
    }

    /// <summary>
    /// Làng Tây Bắc: trong bán kính 20m quanh spawn — KHÔNG còn cây/bụi/tre.
    /// </summary>
    private static void ClearVillageCanopy()
    {
        Vector3 center = GetVillageCenter();
        const float radius = 20f;
        float r2 = radius * radius;
        int killed = 0;

        var victims = new HashSet<GameObject>();

        foreach (var rend in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (rend == null)
            {
                continue;
            }

            Vector3 p = rend.bounds.center;
            float dx = p.x - center.x;
            float dz = p.z - center.z;
            if (dx * dx + dz * dz > r2)
            {
                continue;
            }

            Transform t = rend.transform;
            if (IsVillageProtected(t))
            {
                continue;
            }

            if (!LooksLikeFoliage(t, rend))
            {
                continue;
            }

            GameObject root = FoliageInstanceRoot(t);
            if (root != null && !IsVillageProtected(root.transform))
            {
                victims.Add(root);
            }
        }

        foreach (GameObject go in victims)
        {
            if (go != null)
            {
                Object.DestroyImmediate(go);
                killed++;
            }
        }

        Debug.Log($"[MapComplete] ClearVillageCanopy — ban kinh {radius}m quanh ({center.x:0},{center.z:0}): go {killed} cay/bui.");
    }

    private static Vector3 GetVillageCenter()
    {
        GameObject spawn = GameObject.Find("SPAWN_KimDong");
        if (spawn != null)
        {
            Vector3 p = spawn.transform.position;
            return new Vector3(p.x, 0f, p.z);
        }

        return new Vector3(6f, 0f, 1f);
    }

    private static bool IsVillageProtected(Transform t)
    {
        while (t != null)
        {
            string n = t.name;
            if (n.IndexOf("Nung_Stilt", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Hen_House", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("House", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Village_Prop", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Village_Handmade", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Player", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("CanBo", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Model_KimDong", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Model_CanBo", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Terrain", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("SPAWN", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("QUEST", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("TUT_", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("EXTRACTION", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Camera", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Light", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Directional", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Path_Tile", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Ground_Path", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Buffalo", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Trau", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("ThuMat", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("GroundCarpet", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("GroundPatch", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("GroundPad", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Z1_Lang", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("PLAYTHROUGH", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("GAMEPLAY", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            t = t.parent;
        }

        return false;
    }

    private static bool LooksLikeFoliage(Transform t, Renderer rend)
    {
        string n = t.name;
        string[] hints =
        {
            "Bush", "Bamboo", "Tree", "Cay", "Fern", "Grass", "BR_", "Ancient",
            "Foliage", "Grove", "Forest", "HideBush", "Leaf", "Vine", "ThamThuc",
            "Understory", "Tuft", "Plant", "Shrub",
        };
        for (int i = 0; i < hints.Length; i++)
        {
            if (n.IndexOf(hints[i], System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        // Blob xanh cao (cây Meshy không tên rõ) trong làng.
        float h = rend.bounds.size.y;
        if (h > 1.6f)
        {
            string path = GetPath(t);
            if (path.IndexOf("ThamThuc", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Foliage", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Landmark", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("ChiTiet", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Rung", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Dress", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("Z2_AnNap", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("MapComplete", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static string GetPath(Transform t)
    {
        var sb = new System.Text.StringBuilder(t.name);
        while (t.parent != null)
        {
            t = t.parent;
            sb.Insert(0, t.name + "/");
        }

        return sb.ToString();
    }

    private static GameObject FoliageInstanceRoot(Transform t)
    {
        Transform cur = t;
        while (cur.parent != null)
        {
            string pn = cur.parent.name;
            if (pn == "ThamThucVat_Foliage" || pn == "HideBush_NupBui" ||
                pn == "ChiTiet_NenRung" || pn == "Road_BushClusters" ||
                pn == "Landmark" || pn == "Rung_Nen_Xa" ||
                pn == "Z2_AnNap" || pn == "MapComplete_Dressing" ||
                pn.StartsWith("===", System.StringComparison.Ordinal) ||
                pn.StartsWith("Zone", System.StringComparison.OrdinalIgnoreCase))
            {
                return cur.gameObject;
            }

            // Sub-folder dưới foliage (vd. Bamboo / Cay)
            if (cur.parent.childCount >= 3 && cur.parent.GetComponent<Renderer>() == null &&
                (pn.IndexOf("Bush", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 pn.IndexOf("Cay", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 pn.IndexOf("Tree", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 pn.IndexOf("Bamboo", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 pn.IndexOf("Fern", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 pn.IndexOf("Grass", System.StringComparison.OrdinalIgnoreCase) >= 0))
            {
                cur = cur.parent;
                continue;
            }

            cur = cur.parent;
        }

        return t.gameObject;
    }

    /// <summary>
    /// Xóa nhà cũ từ map DOC (Home / Straw_Hut) — đang lún chỉ còn nóc.
    /// </summary>
    private static void DestroyOldSunkenVillageBuildings()
    {
        DestroyByName("Home");
        DestroyByName("Lang_NaMa");
        DestroyObjectsContaining("Straw_Hut");
        DestroyObjectsContaining("Village_Huts");
        DestroyObjectsContaining("Thatched_Hen");
        // Prefab Home đôi khi đổi tên có hậu tố
        DestroyObjectsContaining("Home_");
    }

    /// <summary>
    /// San phẳng Terrain trong bán kính làng quanh spawn — giữ mặt đất cỏ liền lạc,
    /// hết khoảng trống tối / nhà ngồi trên mỏm cao nhìn như bay.
    /// </summary>
    private static void FlattenVillageGround()
    {
        Terrain terrain = _terrain != null ? _terrain : Terrain.activeTerrain;
        if (terrain == null || terrain.terrainData == null)
        {
            return;
        }

        TerrainData td = terrain.terrainData;
        Vector3 tpos = terrain.transform.position;
        Vector3 size = td.size;
        int res = td.heightmapResolution;
        Vector3 center = GetVillageCenter();
        float targetWorldY = GroundY(center.x, center.z);
        float targetNorm = Mathf.Clamp01((targetWorldY - tpos.y) / Mathf.Max(0.01f, size.y));

        // Chỉ san nhẹ nền nhà (~12m) — giữ đồi thoải quanh làng (EnvCompose).
        const float radius = 12f;
        float[,] heights = td.GetHeights(0, 0, res, res);
        int changed = 0;

        for (int hz = 0; hz < res; hz++)
        {
            float wz = tpos.z + (hz / (float)(res - 1)) * size.z;
            for (int hx = 0; hx < res; hx++)
            {
                float wx = tpos.x + (hx / (float)(res - 1)) * size.x;
                float dx = wx - center.x;
                float dz = wz - center.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > radius)
                {
                    continue;
                }

                // Mép mềm để không tạo vách đứng.
                float blend = 1f - Mathf.SmoothStep(radius * 0.65f, radius, d);
                float before = heights[hz, hx];
                heights[hz, hx] = Mathf.Lerp(before, targetNorm, blend);
                if (Mathf.Abs(heights[hz, hx] - before) > 0.00001f)
                {
                    changed++;
                }
            }
        }

        td.SetHeights(0, 0, heights);
        Debug.Log($"[MapComplete] FlattenVillageGround — ban kinh {radius}m, sua {changed} o cao do → Y={targetWorldY:F2}.");
    }

    private static void Place(
        string assetPath, Transform parent, float x, float z,
        float yaw, float scale, float minPathDist,
        bool colliders, bool shadows = true,
        float targetHeight = 0f, float yLift = 0.02f, bool stripPlates = false,
        bool groundPad = false)
    {
        if (minPathDist > 0f && DistanceToPath(x, z) < minPathDist)
        {
            return;
        }

        GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (src == null)
        {
            Debug.LogWarning("[MapComplete] Missing: " + assetPath);
            return;
        }

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
        if (inst == null)
        {
            inst = Object.Instantiate(src, parent);
        }

        inst.name = $"{Path.GetFileNameWithoutExtension(assetPath)}_{x:0}_{z:0}";
        inst.transform.SetPositionAndRotation(new Vector3(x, GroundY(x, z), z), Quaternion.Euler(0f, yaw, 0f));
        inst.transform.localScale = Vector3.one * Mathf.Max(0.001f, scale);

        if (stripPlates)
        {
            KimDongMapDesigner.StripFlatPlates(inst);
        }

        // Auto scale theo chiều cao thế giới mong muốn (nhà / thư / prop).
        if (targetHeight > 0.01f)
        {
            Bounds raw = CalcBounds(inst);
            float h = raw.size.y;
            if (h > 0.01f)
            {
                float s = targetHeight / h;
                inst.transform.localScale = Vector3.one * s;
            }
        }

        SnapFeetToTerrain(inst, yLift, trimBottom: stripPlates);

        if (groundPad)
        {
            PlaceGroundPad(inst, parent);
        }

        foreach (var col in inst.GetComponentsInChildren<Collider>(true))
        {
            if (!colliders || col is MeshCollider)
            {
                Object.DestroyImmediate(col);
            }
        }

        foreach (var light in inst.GetComponentsInChildren<Light>(true))
        {
            Object.DestroyImmediate(light);
        }

        foreach (var cam in inst.GetComponentsInChildren<Camera>(true))
        {
            Object.DestroyImmediate(cam);
        }

        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shadows;
            if (r.sharedMaterials == null)
            {
                continue;
            }

            foreach (var mat in r.sharedMaterials)
            {
                if (mat != null)
                {
                    mat.enableInstancing = true;
                }
            }
        }
    }

    private static Bounds CalcBounds(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return new Bounds(go.transform.position, Vector3.one * 0.01f);
        }

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            b.Encapsulate(renderers[i].bounds);
        }

        return b;
    }

    /// <summary>
    /// Snap chân nhà xuống Terrain. trimBottom: bỏ ~15–20% đáy bounds (đế ảo Meshy)
    /// để chân cột thật chạm đất, không bị nâng lên trời.
    /// </summary>
    private static void SnapFeetToTerrain(GameObject go, float yLift = 0.02f, bool trimBottom = false)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            Bounds b = CalcBoundsRobust(go);
            float foot = b.min.y;
            if (trimBottom)
            {
                // Nhà sàn Meshy: phần dưới pivot thường là đế ảo — bỏ 18% chiều cao đáy.
                float trim = Mathf.Clamp(b.size.y * 0.18f, 0.35f, 1.6f);
                foot = b.min.y + trim;
            }

            Vector3 p = go.transform.position;
            float ground = GroundY(p.x, p.z);
            float delta = (ground + yLift) - foot;
            go.transform.position = new Vector3(p.x, p.y + delta, p.z);
        }
    }

    private static void SnapFeet(GameObject go, float yLift = 0.02f) => SnapFeetToTerrain(go, yLift, trimBottom: false);

    private static Bounds CalcBoundsRobust(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return new Bounds(go.transform.position, Vector3.one * 0.01f);
        }

        // Bỏ renderer phẳng-rộng nằm đáy (đế ảo còn sót) khỏi tính đáy chân.
        Bounds whole = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            whole.Encapsulate(renderers[i].bounds);
        }

        float cut = whole.min.y + whole.size.y * 0.12f;
        bool any = false;
        Bounds b = default;
        foreach (var r in renderers)
        {
            Bounds rb = r.bounds;
            float footprint = rb.size.x * rb.size.z;
            float thickness = rb.size.y;
            bool flatWide = thickness < Mathf.Max(0.25f, Mathf.Max(rb.size.x, rb.size.z) * 0.1f) && footprint > 2f;
            if (flatWide && rb.center.y <= cut)
            {
                continue;
            }

            if (!any)
            {
                b = rb;
                any = true;
            }
            else
            {
                b.Encapsulate(rb);
            }
        }

        return any ? b : whole;
    }

    /// <summary>
    /// Đã chuyển sang AAA Env Compose (sơn Terrain tự nhiên).
    /// Không còn tạo tấm xanh phẳng — giữ Terrain làm mặt đất duy nhất.
    /// </summary>
    private static void BuildVillageGroundCarpet()
    {
        DestroyByName("Village_GroundCarpet");
        DestroyObjectsContaining("Village_GroundPatch");
        DestroyObjectsContaining("GroundPad_");
        Debug.Log("[MapComplete] Village_GroundCarpet disabled — dung Terrain that.");
    }

    private static void PlaceGroundPad(GameObject house, Transform parent)
    {
        // Không dùng pad lẻ — chỉ 1 Village_GroundCarpet.
    }

    private static float VillageFloorY()
    {
        Vector3 c = GetVillageCenter();
        return GroundY(c.x, c.z) + 0.04f; // mặt trên thảm
    }

    private static void ReliftVillageHouses()
    {
        float floor = VillageFloorY();
        var houses = new List<GameObject>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (t == null)
            {
                continue;
            }

            string n = t.name;
            if (n.IndexOf("Nung_Stilt", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Hen_House", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Village_Handmade", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Village_Prop", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // Chỉ nhấc root instance (không child xương).
                if (t.parent != null &&
                    (t.parent.name == "Z1_Lang" || t.parent.name.Contains("MapComplete") ||
                     t.parent.name.StartsWith("Z1")))
                {
                    houses.Add(t.gameObject);
                }
                else if (n.StartsWith("Nung_Stilt") || n.StartsWith("Hen_House") ||
                         n.StartsWith("Village_"))
                {
                    houses.Add(t.gameObject);
                }
            }
        }

        foreach (GameObject go in houses)
        {
            if (go == null)
            {
                continue;
            }

            try
            {
                SnapFeetToFloor(go, floor, trimBottom: true);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[MapComplete] Relift house skipped: " + ex.Message);
            }
        }
    }

    private static void SnapFeetToFloor(GameObject go, float floorY, bool trimBottom)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            Bounds b = CalcBoundsRobust(go);
            float foot = b.min.y;
            if (trimBottom)
            {
                float trim = Mathf.Clamp(b.size.y * 0.18f, 0.35f, 1.6f);
                foot = b.min.y + trim;
            }

            Vector3 p = go.transform.position;
            go.transform.position = new Vector3(p.x, p.y + (floorY - foot), p.z);
        }
    }

    private static void FinalizeAntiLag(GameObject group)
    {
        int count = 0;
        foreach (var t in group.GetComponentsInChildren<Transform>(true))
        {
            GameObjectUtility.SetStaticEditorFlags(
                t.gameObject,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            count++;
        }

        // Backdrop / bush: chắc chắn tắt shadow.
        string[] noShadow = { "Z_Backdrop", "Z2_AnNap", "Z_Path" };
        foreach (string n in noShadow)
        {
            Transform child = group.transform.Find(n);
            if (child == null)
            {
                continue;
            }

            foreach (var r in child.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        Debug.Log($"[MapComplete] Dressing objects: {count}. Heavy bush instances limited. Shadows off on backdrop/stealth.");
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

    private static Vector2 PointOnPath(float approxX)
    {
        for (int i = 0; i < MainPath.Length - 1; i++)
        {
            if (approxX >= MainPath[i].x && approxX <= MainPath[i + 1].x)
            {
                float u = (approxX - MainPath[i].x) / Mathf.Max(0.01f, MainPath[i + 1].x - MainPath[i].x);
                return Vector2.Lerp(MainPath[i], MainPath[i + 1], u);
            }
        }

        return new Vector2(approxX, 0f);
    }
}

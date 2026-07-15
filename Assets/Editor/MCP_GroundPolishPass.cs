using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Performance-safe ground coverage polish for Level1_Realistic.
/// Parent group: MCP_GroundPolish. Hard caps: +100 renderers, +2M tris. No height/lighting/gameplay edits.
/// </summary>
public static class MCP_GroundPolishPass
{
    private const string GroupName = "MCP_GroundPolish";
    private const int MaxRenderers = 100;
    private const long MaxTris = 2000000L;

    private static Terrain _terrain;
    private static int _rendererBudget;
    private static long _triBudget;
    private static readonly System.Random _rng = new System.Random(20260712);

    private static Material _matGrass0;
    private static Material _matGrass1;
    private static Material _matFern;
    private static Material _matMoss;
    private static Material _matDirt;
    private static Material _matMud;
    private static Material _matTwig;
    private static Material _matCap;
    private static Material _matStem;
    private static Material _matAsh;

    [MenuItem("Kim Đồng/MCP Ground Polish (perf-safe)", priority = 42)]
    public static void RunFromMenu()
    {
        var report = Run();
        Debug.Log("<color=#7CFC00>[MCP_GroundPolish] " + report + "</color>");
    }

    public static string Run()
    {
        _terrain = Terrain.activeTerrain;
        if (_terrain == null)
        {
            Terrain[] found = Object.FindObjectsByType<Terrain>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (found.Length > 0)
            {
                found[0].gameObject.SetActive(true);
                _terrain = found[0];
            }
        }
        if (_terrain == null)
            return "FAIL: no terrain";

        LoadMaterials();

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
            Object.DestroyImmediate(old);

        var group = new GameObject(GroupName);
        GameObject mapRoot = GameObject.Find("=== MAP CHAN THAT (DOC) ===");
        if (mapRoot != null)
            group.transform.SetParent(mapRoot.transform, true);

        _rendererBudget = 0;
        _triBudget = 0;

        // Baseline counts for delta report
        int baseR = CountRenderers();
        long baseT = CountTris();

        FixBuffalosIfNeeded();
        PaintTerrainGround();

        // Soft budgets so village/open dirt still get coverage within the hard +100 renderer cap.
        var trees = CollectLargeTrees(8);
        BuildTreeBases(group.transform, trees, 42);
        BuildWaterEdges(group.transform, 30);
        BuildOpenWeeds(group.transform, 10);
        BuildVillageWear(group.transform, 18);

        FinalizeGroup(group);

        int afterR = CountRenderers();
        long afterT = CountTris();
        int addedR = afterR - baseR;
        long addedT = afterT - baseT;

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

        return "addedObjects≈" + group.transform.childCount
            + " groupChildren=" + CountDescendants(group.transform)
            + " rendererDelta=" + addedR
            + " triDelta=" + addedT
            + " budgetUsedR=" + _rendererBudget
            + "/" + MaxRenderers
            + " budgetUsedT=" + _triBudget
            + "/" + MaxTris;
    }

    private static void LoadMaterials()
    {
        _matGrass0 = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Understory_Grass0.mat");
        _matGrass1 = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Understory_Grass1.mat");
        _matFern = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Understory_Fern0.mat");
        _matMoss = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Polish_Moss.mat");
        _matDirt = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Polish_Dirt.mat");
        _matMud = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Polish_Mud.mat");
        _matTwig = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Polish_Twig.mat");
        _matCap = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Polish_MushCapA.mat");
        _matStem = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Polish_MushStem.mat");
        _matAsh = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Polish_Ash.mat");
    }

    private static void FixBuffalosIfNeeded()
    {
        if (_terrain == null) return;
        Transform[] all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            string n = all[i].name;
            if (n != "Trau" && !n.StartsWith("Buffalo_")) continue;
            Renderer[] rs = all[i].GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) continue;
            Bounds b = rs[0].bounds;
            for (int r = 1; r < rs.Length; r++) b.Encapsulate(rs[r].bounds);
            float th = _terrain.SampleHeight(all[i].position) + _terrain.transform.position.y;
            float gap = b.min.y - th;
            // Only fix clear floaters (>15cm air gap)
            if (gap > 0.15f)
            {
                Vector3 p = all[i].position;
                p.y -= gap - 0.02f;
                all[i].position = p;
            }
        }
    }

    /// <summary>Alphamap only — dirt/mud near stream + subtle open-dirt noise. No height.</summary>
    private static void PaintTerrainGround()
    {
        TerrainData td = _terrain.terrainData;
        if (td.terrainLayers == null || td.terrainLayers.Length < 3) return;

        int w = td.alphamapWidth;
        int h = td.alphamapHeight;
        float[,,] maps = td.GetAlphamaps(0, 0, w, h);
        int layers = maps.GetLength(2);
        int dirt = 2; // Stylized_Dirt
        int pebble = layers > 3 ? 3 : -1;
        int grassL = 0;
        int grassD = layers > 1 ? 1 : 0;

        Vector3 tpos = _terrain.transform.position;
        Vector3 tsize = td.size;

        // Stream center ~x=58, z from -28..28 in world; terrain z origin -28
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float wx = tpos.x + (x / (float)(w - 1)) * tsize.x;
                float wz = tpos.z + (y / (float)(h - 1)) * tsize.z;

                // Distance to stream corridor (x≈58, wide band)
                float dx = Mathf.Abs(wx - 58f);
                float streamMud = 0f;
                if (dx < 9f)
                {
                    // Irregular muddy edge — noise so border isn't straight
                    float n = Mathf.PerlinNoise(wx * 0.17f, wz * 0.21f);
                    float edge = 3.2f + n * 3.5f;
                    if (dx < edge)
                    {
                        streamMud = Mathf.Clamp01(1f - dx / edge);
                        streamMud *= 0.35f + 0.45f * Mathf.PerlinNoise(wx * 0.09f + 3f, wz * 0.11f);
                    }
                }

                // Open terrain dirt speckles (break flat grass)
                float speck = Mathf.PerlinNoise(wx * 0.06f + 9f, wz * 0.05f + 2f);
                float dirtSpeck = 0f;
                if (speck > 0.62f && dx > 10f)
                    dirtSpeck = (speck - 0.62f) / 0.38f * 0.28f;

                // Soft worn path hints near village houses (x 0..15)
                float villageWear = 0f;
                if (wx > 0f && wx < 16f && Mathf.Abs(wz) < 14f)
                {
                    float pn = Mathf.PerlinNoise(wx * 0.22f, wz * 0.18f);
                    if (pn > 0.55f) villageWear = (pn - 0.55f) * 0.5f;
                }

                float addDirt = Mathf.Clamp01(streamMud * 0.85f + dirtSpeck + villageWear);
                float addPebble = streamMud > 0.2f ? streamMud * 0.15f * Mathf.PerlinNoise(wx * 0.4f, wz * 0.4f) : 0f;

                if (addDirt < 0.02f && addPebble < 0.01f) continue;

                // Reduce grass proportionally, boost dirt (and light pebble near water)
                float sumOther = 0f;
                for (int l = 0; l < layers; l++)
                {
                    if (l == dirt) continue;
                    if (pebble >= 0 && l == pebble) continue;
                    sumOther += maps[y, x, l];
                }

                float keep = Mathf.Clamp01(1f - addDirt - addPebble);
                if (sumOther > 0.0001f)
                {
                    for (int l = 0; l < layers; l++)
                    {
                        if (l == dirt) continue;
                        if (pebble >= 0 && l == pebble) continue;
                        maps[y, x, l] *= keep;
                    }
                }

                maps[y, x, dirt] = Mathf.Clamp01(maps[y, x, dirt] + addDirt);
                if (pebble >= 0)
                    maps[y, x, pebble] = Mathf.Clamp01(maps[y, x, pebble] + addPebble);

                // Renormalize
                float sum = 0f;
                for (int l = 0; l < layers; l++) sum += maps[y, x, l];
                if (sum > 0.0001f)
                {
                    for (int l = 0; l < layers; l++) maps[y, x, l] /= sum;
                }
            }
        }

        td.SetAlphamaps(0, 0, maps);
        EditorUtility.SetDirty(td);
    }

    private static List<Vector3> CollectLargeTrees(int max)
    {
        var list = new List<Vector3>();
        Transform[] all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            string n = all[i].name;
            if (n.Contains("LOD")) continue;
            bool isTree = n.IndexOf("Ancient_Tree", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n == "Cay"
                || (n.StartsWith("Cay") && !n.Contains("LOD"));
            if (!isTree) continue;
            if (all[i].GetComponentInChildren<Renderer>() == null) continue;
            // Skip tiny / child transforms
            if (all[i].localScale.x < 4f && n == "Cay") { /* still ok */ }
            Vector3 p = all[i].position;
            // Dedup nearby
            bool near = false;
            for (int j = 0; j < list.Count; j++)
            {
                if ((list[j] - p).sqrMagnitude < 25f) { near = true; break; }
            }
            if (near) continue;
            list.Add(p);
            if (list.Count >= max) break;
        }
        return list;
    }

    private static void BuildTreeBases(Transform parent, List<Vector3> trees, int softCap)
    {
        var folder = new GameObject("TreeBases");
        folder.transform.SetParent(parent, false);
        int start = _rendererBudget;

        for (int i = 0; i < trees.Count; i++)
        {
            if (_rendererBudget - start >= softCap) break;
            if (!HasBudget(4)) break;
            Vector3 t = trees[i];
            float baseX = t.x;
            float baseZ = t.z;

            // Usually 1 leaf cluster (varied) — keep sparse
            if (_rng.NextDouble() < 0.85 && HasBudget(2) && _rendererBudget - start < softCap)
            {
                float ang = (float)_rng.NextDouble() * Mathf.PI * 2f;
                float dist = 0.9f + (float)_rng.NextDouble() * 1.4f;
                PlaceLeafCluster(folder.transform, baseX + Mathf.Cos(ang) * dist, baseZ + Mathf.Sin(ang) * dist);
            }

            // 1 root sometimes
            if (_rng.NextDouble() < 0.55 && HasBudget(1) && _rendererBudget - start < softCap)
            {
                float ang = (float)_rng.NextDouble() * Mathf.PI * 2f;
                PlaceRoot(folder.transform, baseX + Mathf.Cos(ang) * 0.7f, baseZ + Mathf.Sin(ang) * 0.7f, ang * Mathf.Rad2Deg);
            }

            // 1 small stone
            if (_rng.NextDouble() < 0.65 && HasBudget(1) && _rendererBudget - start < softCap)
            {
                float ang = (float)_rng.NextDouble() * Mathf.PI * 2f;
                float dist = 0.6f + (float)_rng.NextDouble() * 1.2f;
                PlaceStone(folder.transform, baseX + Mathf.Cos(ang) * dist, baseZ + Mathf.Sin(ang) * dist, 0.12f + (float)_rng.NextDouble() * 0.18f);
            }

            // tiny bush billboard (NOT Bush_Dense)
            if (_rng.NextDouble() < 0.35 && HasBudget(2) && _rendererBudget - start < softCap - 1)
            {
                float ang = (float)_rng.NextDouble() * Mathf.PI * 2f;
                float dist = 1.2f + (float)_rng.NextDouble() * 1.0f;
                PlaceTinyBush(folder.transform, baseX + Mathf.Cos(ang) * dist, baseZ + Mathf.Sin(ang) * dist);
            }

            // sparse mushroom
            if (_rng.NextDouble() < 0.3 && HasBudget(2) && _rendererBudget - start < softCap - 1)
            {
                float ang = (float)_rng.NextDouble() * Mathf.PI * 2f;
                float dist = 0.5f + (float)_rng.NextDouble() * 1.0f;
                PlaceMushroom(folder.transform, baseX + Mathf.Cos(ang) * dist, baseZ + Mathf.Sin(ang) * dist);
            }
        }
    }

    private static void BuildWaterEdges(Transform parent, int softCap)
    {
        var folder = new GameObject("WaterEdges");
        folder.transform.SetParent(parent, false);
        int start = _rendererBudget;

        // Stream along x≈58 — irregular reed clumps + stones (no straight border)
        float[] zs = { -18f, -12f, -6f, 1f, 8f, 15f };
        for (int i = 0; i < zs.Length; i++)
        {
            if (_rendererBudget - start >= softCap) break;
            if (!HasBudget(4)) break;
            float side = (i % 2 == 0) ? -1f : 1f;
            float n = (float)_rng.NextDouble();
            float x = 58f + side * (3.5f + n * 2.8f + Mathf.PerlinNoise(zs[i] * 0.1f, 1.7f) * 1.5f);
            float z = zs[i] + ((float)_rng.NextDouble() - 0.5f) * 1.8f;

            PlaceReedClump(folder.transform, x, z, 3);

            if (_rng.NextDouble() < 0.65 && HasBudget(1) && _rendererBudget - start < softCap)
            {
                float sx = x + ((float)_rng.NextDouble() - 0.5f) * 1.2f;
                float sz = z + ((float)_rng.NextDouble() - 0.5f) * 1.2f;
                PlaceStone(folder.transform, sx, sz, 0.1f + (float)_rng.NextDouble() * 0.2f);
            }
        }

        for (int i = 0; i < 4; i++)
        {
            if (_rendererBudget - start >= softCap) break;
            if (!HasBudget(1)) break;
            float z = -20f + (float)_rng.NextDouble() * 40f;
            float side = _rng.NextDouble() < 0.5 ? -1f : 1f;
            float x = 58f + side * (4.5f + (float)_rng.NextDouble() * 2.5f);
            PlaceStone(folder.transform, x, z, 0.08f + (float)_rng.NextDouble() * 0.16f);
        }
    }

    private static void BuildOpenWeeds(Transform parent, int softCap)
    {
        var folder = new GameObject("OpenWeeds");
        folder.transform.SetParent(parent, false);
        int start = _rendererBudget;

        Vector2[] spots =
        {
            new Vector2(22f, 8f), new Vector2(28f, -12f), new Vector2(36f, 6f),
            new Vector2(42f, -8f), new Vector2(50f, 14f), new Vector2(68f, -14f),
            new Vector2(76f, 8f), new Vector2(88f, -10f), new Vector2(96f, 6f),
            new Vector2(30f, 0f),
        };

        for (int i = 0; i < spots.Length; i++)
        {
            if (_rendererBudget - start >= softCap) break;
            if (!HasBudget(1)) break;
            if (_rng.NextDouble() > 0.85) continue;
            float x = spots[i].x + ((float)_rng.NextDouble() - 0.5f) * 3f;
            float z = spots[i].y + ((float)_rng.NextDouble() - 0.5f) * 3f;
            if (Mathf.Abs(x - 58f) < 8f) continue;
            PlaceWeed(folder.transform, x, z);
        }
    }

    private static void BuildVillageWear(Transform parent, int softCap)
    {
        var folder = new GameObject("VillageWear");
        folder.transform.SetParent(parent, false);
        int start = _rendererBudget;

        // Between stilts — keep central walk clear
        Vector2[] wear =
        {
            new Vector2(3.2f, 6.5f), new Vector2(6.5f, 8.0f), new Vector2(9.5f, 9.5f),
            new Vector2(4.5f, 2.0f), new Vector2(8.0f, -2.5f), new Vector2(3.0f, -6.0f),
            new Vector2(10.5f, 6.0f), new Vector2(7.0f, 12.0f),
            new Vector2(11.5f, 8.5f), new Vector2(2.5f, 10.0f),
            new Vector2(5.5f, -7.5f), new Vector2(9.0f, 3.5f),
            new Vector2(13.0f, 10.0f), new Vector2(1.5f, 5.0f),
            new Vector2(6.0f, 5.5f), new Vector2(4.0f, 11.5f),
            new Vector2(12.5f, 7.0f), new Vector2(8.5f, 1.0f),
        };

        for (int i = 0; i < wear.Length; i++)
        {
            if (_rendererBudget - start >= softCap) break;
            if (!HasBudget(1)) break;
            float x = wear[i].x + ((float)_rng.NextDouble() - 0.5f) * 0.8f;
            float z = wear[i].y + ((float)_rng.NextDouble() - 0.5f) * 0.8f;

            // Avoid exact path spine near (4,0)-(12,0)
            if (Mathf.Abs(z) < 1.2f && x > 2f && x < 14f) continue;

            double roll = _rng.NextDouble();
            if (roll < 0.22)
                PlaceFootprint(folder.transform, x, z);
            else if (roll < 0.42)
                PlaceHay(folder.transform, x, z);
            else if (roll < 0.62)
                PlaceBasket(folder.transform, x, z);
            else if (roll < 0.82)
                PlaceChoppedWood(folder.transform, x, z);
            else
                PlaceStone(folder.transform, x, z, 0.1f + (float)_rng.NextDouble() * 0.12f);
        }
    }

    // ---- placers (all ultra-light) ----

    private static void PlaceLeafCluster(Transform parent, float x, float z)
    {
        var root = new GameObject("LeafCluster");
        root.transform.SetParent(parent, false);
        SnapToGround(root.transform, x, z);

        Material mat = _rng.NextDouble() < 0.5 ? _matMoss : _matFern;
        for (int i = 0; i < 2; i++)
        {
            if (!HasBudget(1)) break;
            var quad = MakeBillboard("Leaf", mat, 0.35f + (float)_rng.NextDouble() * 0.25f, 0.08f);
            quad.transform.SetParent(root.transform, false);
            quad.transform.localPosition = new Vector3(((float)_rng.NextDouble() - 0.5f) * 0.3f, 0.02f, ((float)_rng.NextDouble() - 0.5f) * 0.3f);
            quad.transform.localRotation = Quaternion.Euler(85f + (float)_rng.NextDouble() * 10f, (float)_rng.NextDouble() * 360f, 0f);
            Track(quad);
        }
    }

    private static void PlaceRoot(Transform parent, float x, float z, float yaw)
    {
        if (!HasBudget(1)) return;
        var root = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        root.name = "Root";
        root.transform.SetParent(parent, false);
        Object.DestroyImmediate(root.GetComponent<Collider>());
        root.transform.localScale = new Vector3(0.06f, 0.45f, 0.06f);
        root.transform.rotation = Quaternion.Euler(75f + (float)_rng.NextDouble() * 15f, yaw, (float)_rng.NextDouble() * 20f - 10f);
        ApplyMat(root, _matTwig);
        SnapToGround(root.transform, x, z);
        // lift slightly along up after snap
        root.transform.position += Vector3.up * 0.05f;
        Track(root);
    }

    private static void PlaceStone(Transform parent, float x, float z, float size)
    {
        if (!HasBudget(1)) return;
        var stone = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        stone.name = "Stone";
        stone.transform.SetParent(parent, false);
        Object.DestroyImmediate(stone.GetComponent<Collider>());
        float sx = size * (0.8f + (float)_rng.NextDouble() * 0.5f);
        float sy = size * (0.45f + (float)_rng.NextDouble() * 0.35f);
        float sz = size * (0.8f + (float)_rng.NextDouble() * 0.5f);
        stone.transform.localScale = new Vector3(sx, sy, sz);
        stone.transform.rotation = Quaternion.Euler((float)_rng.NextDouble() * 30f, (float)_rng.NextDouble() * 360f, (float)_rng.NextDouble() * 30f);
        ApplyMat(stone, _rng.NextDouble() < 0.4 ? _matMoss : _matDirt);
        SnapToGround(stone.transform, x, z);
        SinkToGround(stone);
        Track(stone);
    }

    private static void PlaceTinyBush(Transform parent, float x, float z)
    {
        var root = new GameObject("TinyBush");
        root.transform.SetParent(parent, false);
        SnapToGround(root.transform, x, z);
        Material mat = _rng.NextDouble() < 0.5 ? _matFern : _matGrass1;
        float h = 0.35f + (float)_rng.NextDouble() * 0.25f;
        float w = 0.28f + (float)_rng.NextDouble() * 0.2f;
        for (int i = 0; i < 2; i++)
        {
            if (!HasBudget(1)) break;
            var q = MakeBillboard("BushLeaf", mat, w, h);
            q.transform.SetParent(root.transform, false);
            q.transform.localPosition = new Vector3(0f, h * 0.5f, 0f);
            q.transform.localRotation = Quaternion.Euler(0f, i * 90f + (float)_rng.NextDouble() * 20f, 0f);
            Track(q);
        }
    }

    private static void PlaceMushroom(Transform parent, float x, float z)
    {
        if (!HasBudget(2)) return;
        float scale = 0.7f + (float)_rng.NextDouble() * 0.6f;
        var root = new GameObject("Mushroom");
        root.transform.SetParent(parent, false);

        var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stem.name = "Stem";
        stem.transform.SetParent(root.transform, false);
        Object.DestroyImmediate(stem.GetComponent<Collider>());
        stem.transform.localScale = new Vector3(0.04f, 0.06f, 0.04f) * scale;
        stem.transform.localPosition = new Vector3(0f, 0.06f * scale, 0f);
        ApplyMat(stem, _matStem);
        Track(stem);

        var cap = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        cap.name = "Cap";
        cap.transform.SetParent(root.transform, false);
        Object.DestroyImmediate(cap.GetComponent<Collider>());
        cap.transform.localScale = new Vector3(0.16f, 0.09f, 0.16f) * scale;
        cap.transform.localPosition = new Vector3(0f, 0.13f * scale, 0f);
        ApplyMat(cap, _matCap);
        Track(cap);

        SnapToGround(root.transform, x, z);
    }

    private static void PlaceReedClump(Transform parent, float x, float z, int blades)
    {
        var root = new GameObject("ReedClump");
        root.transform.SetParent(parent, false);
        SnapToGround(root.transform, x, z);

        for (int i = 0; i < blades; i++)
        {
            if (!HasBudget(1)) break;
            Material mat = (i % 2 == 0) ? _matGrass0 : _matGrass1;
            float h = 0.85f + (float)_rng.NextDouble() * 0.55f;
            float w = 0.28f + (float)_rng.NextDouble() * 0.18f;
            var blade = MakeBillboard("Reed", mat, w, h);
            blade.transform.SetParent(root.transform, false);
            blade.transform.localPosition = new Vector3(
                ((float)_rng.NextDouble() - 0.5f) * 0.35f,
                h * 0.5f,
                ((float)_rng.NextDouble() - 0.5f) * 0.35f);
            blade.transform.localRotation = Quaternion.Euler(
                ((float)_rng.NextDouble() - 0.5f) * 8f,
                (float)_rng.NextDouble() * 360f,
                ((float)_rng.NextDouble() - 0.5f) * 10f);
            Track(blade);
        }
    }

    private static void PlaceWeed(Transform parent, float x, float z)
    {
        if (!HasBudget(1)) return;
        var weed = MakeBillboard("Weed", _matGrass1, 0.12f + (float)_rng.NextDouble() * 0.1f, 0.25f + (float)_rng.NextDouble() * 0.2f);
        weed.transform.SetParent(parent, false);
        SnapToGround(weed.transform, x, z);
        weed.transform.position += Vector3.up * (weed.transform.localScale.y * 0.5f);
        weed.transform.rotation = Quaternion.Euler(0f, (float)_rng.NextDouble() * 360f, 0f);
        Track(weed);
    }

    private static void PlaceFootprint(Transform parent, float x, float z)
    {
        if (!HasBudget(1)) return;
        var fp = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        fp.name = "Footprint";
        fp.transform.SetParent(parent, false);
        Object.DestroyImmediate(fp.GetComponent<Collider>());
        fp.transform.localScale = new Vector3(0.18f, 0.008f, 0.28f);
        ApplyMat(fp, _matDirt);
        SnapToGround(fp.transform, x, z);
        fp.transform.rotation = Quaternion.Euler(0f, (float)_rng.NextDouble() * 360f, 0f);
        Track(fp);
    }

    private static void PlaceHay(Transform parent, float x, float z)
    {
        if (!HasBudget(1)) return;
        var hay = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        hay.name = "Hay";
        hay.transform.SetParent(parent, false);
        Object.DestroyImmediate(hay.GetComponent<Collider>());
        hay.transform.localScale = new Vector3(0.22f, 0.08f, 0.22f);
        ApplyMat(hay, _matAsh != null ? _matAsh : _matDirt);
        // Tint via material already ash-colored; scale small
        SnapToGround(hay.transform, x, z);
        hay.transform.rotation = Quaternion.Euler(0f, (float)_rng.NextDouble() * 360f, 0f);
        Track(hay);
    }

    private static void PlaceBasket(Transform parent, float x, float z)
    {
        if (!HasBudget(1)) return;
        var basket = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        basket.name = "Basket";
        basket.transform.SetParent(parent, false);
        Object.DestroyImmediate(basket.GetComponent<Collider>());
        basket.transform.localScale = new Vector3(0.16f, 0.1f, 0.16f);
        ApplyMat(basket, _matTwig);
        SnapToGround(basket.transform, x, z);
        Track(basket);
    }

    private static void PlaceChoppedWood(Transform parent, float x, float z)
    {
        if (!HasBudget(1)) return;
        var wood = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        wood.name = "ChoppedWood";
        wood.transform.SetParent(parent, false);
        Object.DestroyImmediate(wood.GetComponent<Collider>());
        wood.transform.localScale = new Vector3(0.08f, 0.28f, 0.08f);
        wood.transform.rotation = Quaternion.Euler(90f, (float)_rng.NextDouble() * 360f, 0f);
        ApplyMat(wood, _matTwig);
        SnapToGround(wood.transform, x, z);
        wood.transform.position += Vector3.up * 0.04f;
        Track(wood);
    }

    private static GameObject MakeBillboard(string name, Material mat, float width, float height)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.localScale = new Vector3(width, height, 1f);
        ApplyMat(go, mat);
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null)
        {
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            if (mr.sharedMaterial != null)
            {
                // Local double-sided copy so quads read from both sides
                var m = new Material(mr.sharedMaterial);
                m.name = mr.sharedMaterial.name + "_DS";
                m.SetFloat("_Cull", 0f);
                m.enableInstancing = true;
                m.doubleSidedGI = true;
                mr.sharedMaterial = m;
            }
        }
        return go;
    }

    private static void ApplyMat(GameObject go, Material mat)
    {
        var mr = go.GetComponent<MeshRenderer>();
        if (mr == null || mat == null) return;
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mat.enableInstancing = true;
    }

    private static void SnapToGround(Transform t, float x, float z)
    {
        float y = GroundY(x, z);
        t.position = new Vector3(x, y, z);
    }

    private static void SinkToGround(GameObject go)
    {
        var r = go.GetComponent<Renderer>();
        if (r == null || _terrain == null) return;
        float th = GroundY(go.transform.position.x, go.transform.position.z);
        float dy = r.bounds.min.y - th;
        go.transform.position += Vector3.up * (-dy + 0.01f);
    }

    private static float GroundY(float x, float z)
    {
        if (_terrain == null) return 0f;
        return _terrain.SampleHeight(new Vector3(x, 0f, z)) + _terrain.transform.position.y;
    }

    private static bool HasBudget(int renderersNeeded)
    {
        return _rendererBudget + renderersNeeded <= MaxRenderers && _triBudget < MaxTris;
    }

    private static void Track(GameObject go)
    {
        var mf = go.GetComponent<MeshFilter>();
        int tris = 0;
        if (mf != null && mf.sharedMesh != null)
            tris = mf.sharedMesh.triangles.Length / 3;
        _rendererBudget++;
        _triBudget += tris;
        go.isStatic = true;
    }

    private static void FinalizeGroup(GameObject group)
    {
        var renderers = group.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderers[i].receiveShadows = false;
            renderers[i].lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderers[i].reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            if (renderers[i].sharedMaterial != null)
                renderers[i].sharedMaterial.enableInstancing = true;
        }

        // Strip any leftover colliders
        var cols = group.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
            Object.DestroyImmediate(cols[i]);
    }

    private static int CountRenderers()
    {
        return Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length;
    }

    private static long CountTris()
    {
        long tris = 0;
        MeshFilter[] mfs = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < mfs.Length; i++)
        {
            if (mfs[i].sharedMesh != null)
                tris += mfs[i].sharedMesh.triangles.Length / 3;
        }
        return tris;
    }

    private static int CountDescendants(Transform t)
    {
        int n = t.childCount;
        for (int i = 0; i < t.childCount; i++)
            n += CountDescendants(t.GetChild(i));
        return n;
    }
}

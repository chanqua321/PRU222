using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Distance-based env streaming for Iris Xe emergency GPU budget:
/// enable ~22m / disable ~28m, renderer.enabled only (no SetActive thrash).
/// Keeps Terrain, lights, player, cameras, UI, water, NPCs/agents always active.
/// OnDisable skips heavy restore when exiting Play Mode (avoids ExitPlayMode hang).
/// </summary>
[DefaultExecutionOrder(-50)]
public class PlayerProximityStreamer : MonoBehaviour
{
    [Header("Player")]
    [SerializeField] private Transform player;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private string playerName = "Player_KimDong";

    [Header("Renderer band (Iris Xe emergency 22/28m)")]
    [SerializeField] private float enableRadius = 22f;
    [SerializeField] private float disableRadius = 28f;
    [SerializeField] private float scanInterval = 0.5f;
    [Tooltip("Cap how many renderers can turn ON per scan tick (disables are unlimited). 0 = uncapped.")]
    [SerializeField] private int maxEnablesPerTick = 48;

    [Header("Heavy leaf deactivate (optional — avoid SetActive for exit lag)")]
    [Tooltip("When true, toggles GameObject.activeSelf on dressing leaves. Prefer false: renderer.enabled only is much cheaper when leaving Play Mode.")]
    [SerializeField] private bool deactivateHeavyLeaves = false;
    [SerializeField] private float leafEnableRadius = 20f;
    [SerializeField] private float leafDisableRadius = 30f;

    [Header("Distant backdrop (mountains)")]
    [SerializeField] private float mountainCullRadius = 40f;

    [Header("Scan roots (by name)")]
    [SerializeField]
    private string[] cullRootNames =
    {
        "Forest_Clusters",
        "EnvCompose_Dressing",
        "LiveEnvPass_Dressing",
        "MapComplete_Dressing",
        "ChiTiet_NenRung",
        "BoiCanh_Props",
        "AAA_WorldDressing",
        "ThamThucVat_Foliage",
        "Polish_Detail",
        "Zone1_LangNaMa",
        "Zone2_DuongMonAnNap",
        "Zone3_DongCoNguyTrang",
        "Zone4_ConSuoiCauGo",
        "Zone5_TramGacDich",
        "Landmark",
        "MCP_Pass2_Scatter",
        "MCP_Pass3_Story",
        "MCP_VisiblePatch_Dress",
        "MCP_Story_FillEmpty",
        "MCP_Pass4_TreeBase",
        "MCP_Pass4_VillageVariety",
        "MCP_VillageBelievable",
        "MCP_VillageFix",
        "MCP_BriefVillage",
    };

    [Header("Mountain / backdrop roots")]
    [SerializeField]
    private string[] mountainRootNames =
    {
        "Nen_NuiXa",
        "Distant_Mountains",
        "Forest_Backdrop",
    };

    [Header("Never cull (name contains)")]
    [SerializeField]
    private string[] alwaysOnNameHints =
    {
        "Terrain",
        "Player",
        "Camera",
        "Sun_",
        "Fill_",
        "Rim_",
        "Directional",
        "Global Volume",
        "Stream_Water",
        "Lake_Small",
        "HUD",
        "Canvas",
        "Gameplay_Markers",
        "EXTRACTION",
        "PatrolRoute",
        "Guards_Real",
        "CanBo_",
        "KD_Alert",
        "KD_Audio",
        "NavMesh",
    };

    private struct RendEntry
    {
        public Renderer renderer;
        public Vector3 pos;
        public bool visible;
        public bool isMountain;
    }

    private struct LeafEntry
    {
        public GameObject go;
        public Vector3 pos;
        public bool active;
        public bool isMountain;
    }

    private RendEntry[] _rends = System.Array.Empty<RendEntry>();
    private LeafEntry[] _leaves = System.Array.Empty<LeafEntry>();
    private float _timer;
    private bool _running;
    private static bool _suppressChunkStreamer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Object.FindFirstObjectByType<PlayerProximityStreamer>() != null)
        {
            return;
        }

        // Prefer scene-placed ProximityStreamer; only auto-create if missing.
        var go = new GameObject("ProximityStreamer (auto)");
        go.AddComponent<PlayerProximityStreamer>();
    }

    private void Awake()
    {
        SuppressLegacyChunkStreamer();
    }

    private void OnEnable()
    {
        _running = true;
        _timer = 0f;
        // Re-collect if caches were cleared (e.g. mid-play disable/enable).
        if (Application.isPlaying && _rends.Length == 0)
        {
            ResolvePlayer();
            CollectTargets();
        }
    }

    private void OnDisable()
    {
        _running = false;

#if UNITY_EDITOR
        // Exiting Play Mode: Unity restores the edit-mode scene snapshot.
        // Do NOT sync-enable thousands of renderers / SetActive leaves here —
        // that blocks "Hold on → Application.ExitPlayMode".
        if (IsExitingPlayMode())
        {
            ReleaseCaches();
            return;
        }
#endif

        // Mid-play disable: stop scanning; keep caches so re-enable is cheap.
        // Only clear if we are being destroyed with the play session.
    }

    private void OnDestroy()
    {
        _running = false;
#if UNITY_EDITOR
        if (IsExitingPlayMode())
        {
            ReleaseCaches();
            return;
        }
#endif
        ReleaseCaches();
    }

    private void Start()
    {
        ResolvePlayer();
        CollectTargets();
        ApplyImmediate(true);
    }

    private void Update()
    {
        if (!_running)
        {
            return;
        }

        if (player == null)
        {
            ResolvePlayer();
            if (player == null)
            {
                return;
            }
        }

        _timer += Time.deltaTime;
        if (_timer < scanInterval)
        {
            return;
        }

        _timer = 0f;
        Scan();
    }

    private void ReleaseCaches()
    {
        _rends = System.Array.Empty<RendEntry>();
        _leaves = System.Array.Empty<LeafEntry>();
    }

#if UNITY_EDITOR
    /// <summary>
    /// True while Unity is leaving Play Mode (isPlaying still true, but will-change is false).
    /// </summary>
    private static bool IsExitingPlayMode()
    {
        return Application.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode;
    }
#endif

    private void ResolvePlayer()
    {
        if (player != null)
        {
            return;
        }

        GameObject tagged = null;
        try
        {
            tagged = GameObject.FindGameObjectWithTag(playerTag);
        }
        catch (UnityException)
        {
            // Tag may not exist in project.
        }

        if (tagged != null)
        {
            player = tagged.transform;
            return;
        }

        var named = GameObject.Find(playerName);
        if (named != null)
        {
            player = named.transform;
        }
    }

    private static void SuppressLegacyChunkStreamer()
    {
        if (_suppressChunkStreamer)
        {
            return;
        }

        _suppressChunkStreamer = true;
        var legacy = Object.FindObjectsByType<KD_ChunkStreamer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < legacy.Length; i++)
        {
            if (legacy[i] != null)
            {
                legacy[i].enabled = false;
            }
        }
    }

    private void CollectTargets()
    {
        var rendList = new List<RendEntry>(2048);
        var leafList = deactivateHeavyLeaves ? new List<LeafEntry>(512) : new List<LeafEntry>(0);
        var seenRends = new HashSet<int>();
        var seenLeaves = deactivateHeavyLeaves ? new HashSet<int>() : null;

        CollectFromNames(cullRootNames, mountainCull: false, rendList, leafList, seenRends, seenLeaves);
        CollectFromNames(mountainRootNames, mountainCull: true, rendList, leafList, seenRends, seenLeaves);

        // Direct children of House_Dressing (far props) — parent may be under LiveEnv.
        var houseDress = GameObject.Find("House_Dressing");
        if (houseDress != null)
        {
            if (deactivateHeavyLeaves)
            {
                CollectLeafChildren(houseDress.transform, false, leafList, seenLeaves);
            }

            CollectRenderersUnder(houseDress.transform, false, rendList, seenRends);
        }

        _rends = rendList.ToArray();
        _leaves = leafList.ToArray();
    }

    private void CollectFromNames(
        string[] names,
        bool mountainCull,
        List<RendEntry> rendList,
        List<LeafEntry> leafList,
        HashSet<int> seenRends,
        HashSet<int> seenLeaves)
    {
        if (names == null)
        {
            return;
        }

        for (int i = 0; i < names.Length; i++)
        {
            var root = GameObject.Find(names[i]);
            if (root == null || IsAlwaysOn(root.transform))
            {
                continue;
            }

            CollectRenderersUnder(root.transform, mountainCull, rendList, seenRends);
            if (deactivateHeavyLeaves)
            {
                CollectStreamingLeaves(root.transform, mountainCull, 0, leafList, seenLeaves);
            }
        }
    }

    private void CollectRenderersUnder(
        Transform root,
        bool mountainCull,
        List<RendEntry> rendList,
        HashSet<int> seenRends)
    {
        var rends = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            var r = rends[i];
            if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
            {
                continue;
            }

            if (IsAlwaysOn(r.transform) || IsSystemProtected(r.transform))
            {
                continue;
            }

            int id = r.GetInstanceID();
            if (!seenRends.Add(id))
            {
                continue;
            }

            rendList.Add(new RendEntry
            {
                renderer = r,
                pos = r.bounds.center,
                visible = r.enabled,
                isMountain = mountainCull,
            });
        }
    }

    private void CollectLeafChildren(
        Transform root,
        bool mountainCull,
        List<LeafEntry> leafList,
        HashSet<int> seenLeaves)
    {
        CollectStreamingLeaves(root, mountainCull, 0, leafList, seenLeaves);
    }

    /// <summary>
    /// Register deactivate targets at prop/cluster granularity.
    /// Descends through thin container groups (e.g. Scatter_Details) so a whole
    /// map-wide folder is not toggled from a single center point.
    /// </summary>
    private void CollectStreamingLeaves(
        Transform root,
        bool mountainCull,
        int depth,
        List<LeafEntry> leafList,
        HashSet<int> seenLeaves)
    {
        for (int i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            if (child == null || IsAlwaysOn(child) || IsSystemProtected(child))
            {
                continue;
            }

            if (child.GetComponentInChildren<NavMeshAgent>(true) != null)
            {
                continue;
            }

            if (child.GetComponentInChildren<Camera>(true) != null)
            {
                continue;
            }

            bool lightOnly = child.GetComponentInChildren<Light>(true) != null
                             && child.GetComponentInChildren<MeshRenderer>(true) == null
                             && child.GetComponentInChildren<SkinnedMeshRenderer>(true) == null;
            if (lightOnly)
            {
                continue;
            }

            bool hasOwnRenderer = child.GetComponent<Renderer>() != null;
            int kids = child.childCount;
            bool looksLikeContainer = !hasOwnRenderer && kids >= 4 && depth < 2;

            if (looksLikeContainer)
            {
                CollectStreamingLeaves(child, mountainCull, depth + 1, leafList, seenLeaves);
                continue;
            }

            int id = child.gameObject.GetInstanceID();
            if (!seenLeaves.Add(id))
            {
                continue;
            }

            Vector3 pos = child.position;
            var rend = child.GetComponentInChildren<Renderer>(true);
            if (rend != null)
            {
                pos = rend.bounds.center;
            }

            leafList.Add(new LeafEntry
            {
                go = child.gameObject,
                pos = pos,
                active = child.gameObject.activeSelf,
                isMountain = mountainCull,
            });
        }
    }

    private bool IsAlwaysOn(Transform t)
    {
        while (t != null)
        {
            string n = t.name;
            for (int i = 0; i < alwaysOnNameHints.Length; i++)
            {
                if (n.IndexOf(alwaysOnNameHints[i], System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    // Terrain / water / player / lights / UI — keep.
                    // Exception: "House_Dressing" is dressing, not always-on.
                    if (n.IndexOf("House_Dressing", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        break;
                    }

                    return true;
                }
            }

            t = t.parent;
        }

        return false;
    }

    private static bool IsSystemProtected(Transform t)
    {
        if (t.CompareTag("Player"))
        {
            return true;
        }

        if (t.GetComponentInParent<Terrain>() != null)
        {
            return true;
        }

        // Keep NPC/guard/agent hierarchies fully active (quests / AI).
        if (t.GetComponentInParent<NavMeshAgent>() != null)
        {
            return true;
        }

        var p = t;
        while (p != null)
        {
            string n = p.name;
            if (n.StartsWith("Guard_", System.StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("CanBo", System.StringComparison.OrdinalIgnoreCase)
                || n.IndexOf("Guards_Real", System.StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Player_KimDong", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            p = p.parent;
        }

        return false;
    }

    private void ApplyImmediate(bool force)
    {
        if (player == null || !_running)
        {
            return;
        }

        Scan(force);
    }

    private void Scan(bool force = false)
    {
        if (!_running || player == null)
        {
            return;
        }

        Vector3 pp = player.position;
        float enableSq = enableRadius * enableRadius;
        float disableSq = disableRadius * disableRadius;
        float leafEnSq = leafEnableRadius * leafEnableRadius;
        float leafDisSq = leafDisableRadius * leafDisableRadius;
        float mountainSq = mountainCullRadius * mountainCullRadius;
        int enablesLeft = (force || maxEnablesPerTick <= 0) ? int.MaxValue : maxEnablesPerTick;

        for (int i = 0; i < _rends.Length; i++)
        {
            var e = _rends[i];
            if (e.renderer == null)
            {
                continue;
            }

            Vector3 d = e.pos - pp;
            d.y = 0f;
            float sq = d.sqrMagnitude;

            bool want = e.visible;
            if (e.isMountain)
            {
                // Iris Xe: mountains off beyond cull; only near silhouette stays.
                float mountainEnableSq = mountainSq * 0.49f; // ~0.7^2 — tight silhouette band
                if (sq <= mountainEnableSq)
                {
                    want = true;
                }
                else if (sq >= mountainSq)
                {
                    want = false;
                }
                else
                {
                    want = false; // mid band: keep disabled to save iGPU
                }
            }
            else if (sq <= enableSq)
            {
                want = true;
            }
            else if (sq >= disableSq)
            {
                want = false;
            }

            if (!force && want == e.visible)
            {
                continue;
            }

            // Prefer cheap disables; throttle enables to avoid one-frame GPU spikes.
            if (want && !e.visible)
            {
                if (enablesLeft <= 0)
                {
                    continue;
                }

                enablesLeft--;
            }

            e.renderer.enabled = want;
            e.visible = want;
            _rends[i] = e;
        }

        if (!deactivateHeavyLeaves)
        {
            return;
        }

        for (int i = 0; i < _leaves.Length; i++)
        {
            var e = _leaves[i];
            if (e.go == null)
            {
                continue;
            }

            Vector3 d = e.pos - pp;
            d.y = 0f;
            float sq = d.sqrMagnitude;

            bool want = e.active;
            if (e.isMountain)
            {
                want = sq <= mountainSq;
            }
            else if (sq <= leafEnSq)
            {
                want = true;
            }
            else if (sq >= leafDisSq)
            {
                want = false;
            }

            if (!force && want == e.active)
            {
                continue;
            }

            if (e.go.activeSelf != want)
            {
                e.go.SetActive(want);
            }

            e.active = want;
            _leaves[i] = e;
        }
    }

#if UNITY_EDITOR
    /// <summary>Debug helpers for MCP verification.</summary>
    public int RendererCount => _rends.Length;
    public int LeafCount => _leaves.Length;

    public int CountVisibleRenderers()
    {
        int n = 0;
        for (int i = 0; i < _rends.Length; i++)
        {
            if (_rends[i].renderer != null && _rends[i].renderer.enabled)
            {
                n++;
            }
        }

        return n;
    }

    public int CountActiveLeaves()
    {
        int n = 0;
        for (int i = 0; i < _leaves.Length; i++)
        {
            if (_leaves[i].go != null && _leaves[i].go.activeInHierarchy)
            {
                n++;
            }
        }

        return n;
    }

    public void EditorForceScan()
    {
        if (!_running)
        {
            return;
        }

        ResolvePlayer();
        if (_rends.Length == 0)
        {
            CollectTargets();
        }

        ApplyImmediate(true);
    }
#endif
}

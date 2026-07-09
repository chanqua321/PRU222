using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Chẩn đoán: liệt kê collider quanh điểm spawn (tường vô hình chặn player) và
/// đo độ lún của nhà so với mặt đất. Chỉ đọc, không sửa.
/// Batch: -executeMethod KimDongDiagnose.Run
/// </summary>
public static class KimDongDiagnose
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";

    public static void Run()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject spawn = GameObject.Find("SPAWN_KimDong");
        GameObject player = GameObject.Find("Player_KimDong");
        Vector3 origin = spawn != null ? spawn.transform.position :
            (player != null ? player.transform.position : Vector3.zero);

        Debug.Log($"[DIAG] SPAWN={Fmt(spawn)} PLAYER={Fmt(player)} terrainY@spawn={GroundY(origin.x, origin.z):F2}");

        // Colliders quanh spawn.
        var all = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None);
        Debug.Log($"[DIAG] Tong collider scene = {all.Length}. Quet ban kinh 6m quanh spawn:");
        foreach (var c in all)
        {
            if (c is TerrainCollider)
            {
                continue;
            }

            Vector3 cp = c.bounds.center;
            float dist = Vector2.Distance(new Vector2(cp.x, cp.z), new Vector2(origin.x, origin.z));
            if (dist <= 6f)
            {
                string path = GetPath(c.transform);
                Debug.Log($"[DIAG][NEAR d={dist:F2}] {c.GetType().Name} '{path}' " +
                          $"trigger={c.isTrigger} boundsY=[{c.bounds.min.y:F2}..{c.bounds.max.y:F2}] size={c.bounds.size}");
            }
        }

        // Nhà lún? Kiem tra cac object co ten Home/Nha/House/hut.
        Debug.Log("[DIAG] === DO LUN NHA ===");
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        foreach (var r in renderers)
        {
            string n = r.transform.name.ToLower();
            string root = RootName(r.transform).ToLower();
            bool isHouse = n.Contains("home") || n.Contains("nha") || n.Contains("house") ||
                           root.Contains("lang") || root.Contains("hamlet") || n.Contains("hut");
            if (!isHouse)
            {
                continue;
            }

            Bounds b = r.bounds;
            float gY = GroundY(b.center.x, b.center.z);
            float sink = gY - b.min.y;
            if (sink > 0.3f)
            {
                Debug.Log($"[DIAG][LUN {sink:F2}m] '{GetPath(r.transform)}' baseY={b.min.y:F2} groundY={gY:F2}");
            }
        }

        // Quét quanh NHÀ + bắn tia từ player tới nhà tìm vật chặn.
        GameObject home = GameObject.Find("Home");
        if (home != null)
        {
            Bounds hb = HouseBounds(home.transform);
            Vector3 hc = hb.center;
            Debug.Log($"[DIAG] === QUANH NHA (center={hc:F1}) ===");
            foreach (var c in all)
            {
                if (c is TerrainCollider)
                {
                    continue;
                }

                float d = Vector2.Distance(new Vector2(c.bounds.center.x, c.bounds.center.z), new Vector2(hc.x, hc.z));
                if (d <= 9f)
                {
                    Debug.Log($"[DIAG][NHA d={d:F2}] {c.GetType().Name} '{GetPath(c.transform)}' " +
                              $"trigger={c.isTrigger} boundsY=[{c.bounds.min.y:F2}..{c.bounds.max.y:F2}] size={c.bounds.size:F2}");
                }
            }

            if (player != null)
            {
                Vector3 from = player.transform.position + Vector3.up * 1.0f;
                Vector3 to = new Vector3(hc.x, from.y, hc.z);
                Vector3 dir = (to - from).normalized;
                float maxd = Vector3.Distance(from, to);
                var hits = Physics.RaycastAll(from, dir, maxd, ~0, QueryTriggerInteraction.Ignore);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                Debug.Log($"[DIAG] === TIA player->nha ({maxd:F1}m), {hits.Length} vat can ===");
                foreach (var h in hits)
                {
                    Debug.Log($"[DIAG][TIA d={h.distance:F2}] '{GetPath(h.transform)}'");
                }
            }
        }

        Debug.Log("[DIAG] DONE");
    }

    private static Bounds HouseBounds(Transform t)
    {
        var rs = t.GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(t.position, Vector3.one);
        for (int i = 1; i < rs.Length; i++)
        {
            b.Encapsulate(rs[i].bounds);
        }

        return b;
    }

    private static string Fmt(GameObject go) => go != null ? go.transform.position.ToString("F2") : "NULL";

    private static float GroundY(float x, float z)
    {
        Terrain t = Terrain.activeTerrain;
        return t != null ? t.SampleHeight(new Vector3(x, 0f, z)) + t.transform.position.y : 0f;
    }

    private static string RootName(Transform t)
    {
        while (t.parent != null)
        {
            t = t.parent;
        }

        return t.name;
    }

    private static string GetPath(Transform t)
    {
        string p = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            p = t.name + "/" + p;
        }

        return p;
    }
}

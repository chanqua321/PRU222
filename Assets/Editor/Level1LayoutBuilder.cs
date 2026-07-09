using UnityEditor;
using UnityEngine;

/// <summary>
/// Shared Level 1 layout logic used by Scene Builder and Bootstrap.
/// Map footprint: 80m (X) × 30m (Z), ground Y = 0.
/// </summary>
public static class Level1LayoutBuilder
{
    public const string EnvironmentRootName = "--- LEVEL 1 ENVIRONMENT ---";

    public struct PrefabSet
    {
        public GameObject home;
        public GameObject thu;
        public GameObject cay;
        public GameObject br;
        public GameObject trau;
        public GameObject sao;
        public GameObject cau;
        public GameObject da;
        public GameObject thapCanh;
        public GameObject choiCanh;
        public GameObject dog;

        public bool IsComplete =>
            home != null && thu != null && cay != null && br != null &&
            trau != null && sao != null && cau != null && da != null &&
            thapCanh != null && choiCanh != null && dog != null;
    }

    public static GameObject Build(PrefabSet prefabs, string undoLabel = "Build Level 1 Map")
    {
        if (!prefabs.IsComplete)
        {
            Debug.LogError("[Level1LayoutBuilder] Missing prefab references.");
            return null;
        }

        ClearExisting();

        GameObject root = new GameObject(EnvironmentRootName);
        Undo.RegisterCreatedObjectUndo(root, undoLabel);

        BuildZone1(root.transform, prefabs, undoLabel);
        BuildZone2(root.transform, prefabs, undoLabel);
        BuildZone3(root.transform, prefabs, undoLabel);
        BuildZone4(root.transform, prefabs, undoLabel);

        return root;
    }

    public static void ClearExisting()
    {
        GameObject existing = GameObject.Find(EnvironmentRootName);
        if (existing != null)
        {
            Undo.DestroyObjectImmediate(existing);
        }
    }

    private static void BuildZone1(Transform root, PrefabSet p, string undoLabel)
    {
        Transform zone = CreateZone(root, "Zone1_SafeVillage", undoLabel);

        GameObject home = Place(p.home, new Vector3(0f, 0f, 0f), Quaternion.identity, zone, undoLabel);
        PlaceLocal(p.thu, new Vector3(0f, 0.8f, 0f), Quaternion.identity, home.transform, undoLabel);

        Place(p.cay, new Vector3(8f, 0f, 5f), NaturalYRotation(), zone, undoLabel);
        Place(p.cay, new Vector3(12f, 0f, -6f), NaturalYRotation(), zone, undoLabel);

        Place(p.br, new Vector3(6f, 0f, 2f), NaturalYRotation(), zone, undoLabel);
        Place(p.br, new Vector3(10f, 0f, -2f), NaturalYRotation(), zone, undoLabel);
        Place(p.br, new Vector3(14f, 0f, 3f), NaturalYRotation(), zone, undoLabel);
    }

    private static void BuildZone2(Transform root, PrefabSet p, string undoLabel)
    {
        Transform zone = CreateZone(root, "Zone2_DisguisePasture", undoLabel);

        Place(p.trau, new Vector3(22f, 0f, -4f), Quaternion.identity, zone, undoLabel);
        Place(p.sao, new Vector3(22.5f, 0f, -3.5f), Quaternion.identity, zone, undoLabel);
        Place(p.br, new Vector3(18f, 0f, -4f), NaturalYRotation(), zone, undoLabel);
    }

    private static void BuildZone3(Transform root, PrefabSet p, string undoLabel)
    {
        Transform zone = CreateZone(root, "Zone3_RiverCrossing", undoLabel);

        Place(p.cau, new Vector3(40f, 0f, 0f), Quaternion.identity, zone, undoLabel);
        Place(p.da, new Vector3(40f, 0f, 12f), NaturalYRotation(), zone, undoLabel);
        Place(p.da, new Vector3(40f, 0f, -12f), NaturalYRotation(), zone, undoLabel);
    }

    private static void BuildZone4(Transform root, PrefabSet p, string undoLabel)
    {
        Transform zone = CreateZone(root, "Zone4_EnemyOutpost", undoLabel);

        Place(p.thapCanh, new Vector3(48f, 0f, -4f), Quaternion.identity, zone, undoLabel);
        Place(p.choiCanh, new Vector3(58f, 0f, 6f), Quaternion.identity, zone, undoLabel);
        Place(p.dog, new Vector3(55f, 0f, 4f), Quaternion.identity, zone, undoLabel);
    }

    private static Transform CreateZone(Transform parent, string name, string undoLabel)
    {
        var zoneObject = new GameObject(name);
        zoneObject.transform.SetParent(parent, false);
        Undo.RegisterCreatedObjectUndo(zoneObject, undoLabel);
        return zoneObject.transform;
    }

    private static GameObject Place(
        GameObject prefab,
        Vector3 worldPosition,
        Quaternion rotation,
        Transform parent,
        string undoLabel)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.transform.SetPositionAndRotation(worldPosition, rotation);
        Undo.RegisterCreatedObjectUndo(instance, undoLabel);
        return instance;
    }

    private static void PlaceLocal(
        GameObject prefab,
        Vector3 localPosition,
        Quaternion localRotation,
        Transform parent,
        string undoLabel)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.transform.localPosition = localPosition;
        instance.transform.localRotation = localRotation;
        Undo.RegisterCreatedObjectUndo(instance, undoLabel);
    }

    private static Quaternion NaturalYRotation()
    {
        return Quaternion.Euler(0f, Random.Range(-15f, 15f), 0f);
    }
}

using UnityEditor;
using UnityEngine;

/// <summary>
/// Manual Level 1 builder — assign prefabs yourself, then build layout.
/// For full automation use: Kim Đồng / ★ Setup A-Z (Full Auto)
/// </summary>
public class Level1SceneBuilder : EditorWindow
{
    [SerializeField] private GameObject homePrefab;
    [SerializeField] private GameObject thuPrefab;
    [SerializeField] private GameObject cayPrefab;
    [SerializeField] private GameObject brPrefab;
    [SerializeField] private GameObject trauPrefab;
    [SerializeField] private GameObject saoPrefab;
    [SerializeField] private GameObject cauPrefab;
    [SerializeField] private GameObject daPrefab;
    [SerializeField] private GameObject thapCanhPrefab;
    [SerializeField] private GameObject choiCanhPrefab;
    [SerializeField] private GameObject dogPrefab;

    private Vector2 scrollPosition;

    [MenuItem("Kim Đồng/Level 1 Scene Builder")]
    public static void ShowWindow()
    {
        var window = GetWindow<Level1SceneBuilder>("Level 1 Scene Builder");
        window.minSize = new Vector2(400f, 560f);
    }

    [MenuItem("Kim Đồng/Auto-Load Prefabs From Folder")]
    public static void AutoLoadPrefabs()
    {
        var window = GetWindow<Level1SceneBuilder>("Level 1 Scene Builder");
        window.homePrefab = LoadPrefab("Home");
        window.thuPrefab = LoadPrefab("Thu");
        window.cayPrefab = LoadPrefab("Cay");
        window.brPrefab = LoadPrefab("BR");
        window.trauPrefab = LoadPrefab("Trau");
        window.saoPrefab = LoadPrefab("Sao");
        window.cauPrefab = LoadPrefab("Cau");
        window.daPrefab = LoadPrefab("Da");
        window.thapCanhPrefab = LoadPrefab("ThapCanh");
        window.choiCanhPrefab = LoadPrefab("ChoiCanh");
        window.dogPrefab = LoadPrefab("Dog");
    }

    private static GameObject LoadPrefab(string name)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Level1/{name}.prefab");
    }

    private void OnGUI()
    {
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

        EditorGUILayout.LabelField("Level 1 Scene Builder (Manual)", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Chưa có prefab? Dùng menu: Kim Đồng → ★ Setup A-Z (Full Auto)",
            MessageType.Info);

        DrawField(ref homePrefab, "Home");
        DrawField(ref thuPrefab, "Thu");
        DrawField(ref cayPrefab, "Cay");
        DrawField(ref brPrefab, "BR");
        DrawField(ref trauPrefab, "Trau");
        DrawField(ref saoPrefab, "Sao");
        DrawField(ref cauPrefab, "Cau");
        DrawField(ref daPrefab, "Da");
        DrawField(ref thapCanhPrefab, "ThapCanh");
        DrawField(ref choiCanhPrefab, "ChoiCanh");
        DrawField(ref dogPrefab, "Dog");

        EditorGUILayout.Space(12f);

        if (GUILayout.Button("Build Level 1 Map", GUILayout.Height(36f)))
        {
            BuildMap();
        }

        EditorGUILayout.Space(4f);

        if (GUILayout.Button("Clear Level 1 Map", GUILayout.Height(28f)))
        {
            Level1LayoutBuilder.ClearExisting();
        }

        EditorGUILayout.EndScrollView();
    }

    private static void DrawField(ref GameObject field, string label)
    {
        field = (GameObject)EditorGUILayout.ObjectField(label, field, typeof(GameObject), false);
    }

    private void BuildMap()
    {
        var set = new Level1LayoutBuilder.PrefabSet
        {
            home = homePrefab,
            thu = thuPrefab,
            cay = cayPrefab,
            br = brPrefab,
            trau = trauPrefab,
            sao = saoPrefab,
            cau = cauPrefab,
            da = daPrefab,
            thapCanh = thapCanhPrefab,
            choiCanh = choiCanhPrefab,
            dog = dogPrefab,
        };

        if (!set.IsComplete)
        {
            EditorUtility.DisplayDialog("Thiếu Prefab", "Gán đủ 11 prefab hoặc chạy Setup A-Z trước.", "OK");
            return;
        }

        GameObject root = Level1LayoutBuilder.Build(set);
        if (root != null)
        {
            Selection.activeGameObject = root;
            SceneView.lastActiveSceneView?.Frame(
                new Bounds(new Vector3(40f, 0f, 0f), new Vector3(80f, 10f, 30f)),
                false);
        }
    }
}

using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Sửa lỗi VirtualArtifacts / import GLB bị hỏng cache.
/// Menu: Kim Đồng / Fix GLB Import Errors
/// </summary>
public static class KimDongFixImports
{
    private static readonly string[] ModelPaths =
    {
        "Assets/Models/Environment/Home.glb",
        "Assets/Models/Environment/BR.glb",
        "Assets/Models/Environment/CAU.glb",
        "Assets/Models/Environment/Cay.glb",
        "Assets/Models/Environment/ChoiCanh.glb",
        "Assets/Models/Environment/Da.glb",
        "Assets/Models/Environment/ThapCanh.glb",
        "Assets/Models/Props/Thu.glb",
        "Assets/Models/Props/Sao.glb",
        "Assets/Models/Props/Trau.glb",
        "Assets/Models/Characters/Dog.glb",
    };

    [MenuItem("Kim Đồng/Fix GLB Import Errors")]
    public static void FixFromMenu()
    {
        if (!EditorUtility.DisplayDialog(
                "Fix GLB Import",
                "Re-import tất cả GLB và rebuild prefab Level 1?\n(Có thể mất 1-2 phút)",
                "Sửa ngay",
                "Hủy"))
        {
            return;
        }

        FixAll();
        KimDongAutoOpen.OpenLevel1ForPreview();
    }

    public static void FixAll()
    {
        Debug.Log("[KimDongFixImports] Starting GLB reimport...");

        foreach (string path in ModelPaths)
        {
            if (!File.Exists(Path.GetFullPath(Path.Combine(Application.dataPath, "..", path))))
            {
                Debug.LogWarning($"[KimDongFixImports] Missing file: {path}");
                continue;
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[KimDongFixImports] Reimported: {path}");
        }

        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        // Rebuild prefabs from fixed models
        KimDongBootstrap.RunFullSetup();

        Debug.Log("[KimDongFixImports] Done.");
    }
}

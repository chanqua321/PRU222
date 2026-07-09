using UnityEditor;
using UnityEngine;

/// <summary>
/// Chạy TOÀN BỘ pipeline trong 1 phiên: gen map (full-res + ánh sáng mới)
/// -> giảm poly nhẹ (giữ nét nhà cửa) -> tối ưu -> dựng player + streamer.
/// Batch: -executeMethod KimDongRebuild.All
/// </summary>
public static class KimDongRebuild
{
    [MenuItem("Kim Đồng/★★ Rebuild Tất Cả (Gen+Optimize+Play)", priority = 0)]
    public static void AllFromMenu()
    {
        All();
    }

    public static void All()
    {
        Debug.Log("=== REBUILD ALL: START ===");

        KimDongMapDesigner.Generate();
        KimDongOptimize.OptimizeMeshes();
        KimDongOptimize.Run();
        KimDongPlaythroughSetup.Setup();

        AssetDatabase.SaveAssets();
        Debug.Log("=== REBUILD ALL: DONE ===");
    }
}

using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Bật SSAO (Screen Space Ambient Occlusion) cho renderer URP có sẵn để tăng CHIỀU SÂU:
/// gốc cây/đá/bụi có bóng tiếp xúc mềm nơi chạm đất, khe kẽ tối tự nhiên -> cảnh "ăn nhập"
/// hơn, gần chất lượng demo indie thương mại.
///
/// KHÔNG đụng gameplay/asset/map/scene. Chỉ thêm 1 renderer feature vào
/// KimDong_URP_Renderer.asset. Cấu hình NHẸ để giữ FPS (downsample nửa phân giải, cường độ
/// vừa) và KHÔNG làm scene tối (intensity vừa, direct-lighting strength thấp).
///
/// Idempotent: đã có SSAO thì chỉ chỉnh lại thông số, không nhân đôi.
/// Batch: -executeMethod KimDongSSAO.Enable
/// </summary>
public static class KimDongSSAO
{
    private const string RendererPath = "Assets/Settings/KimDong_URP_Renderer.asset";

    [MenuItem("Kim Đồng/🌑 Bật SSAO (chiều sâu)", priority = 22)]
    public static void EnableFromMenu()
    {
        Enable();
    }

    public static void Enable()
    {
        var rendererData = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(RendererPath);
        if (rendererData == null)
        {
            Debug.LogError($"[SSAO] Khong tim thay renderer: {RendererPath}");
            return;
        }

        // Tìm SSAO đã có (idempotent).
        ScreenSpaceAmbientOcclusion ssao = null;
        foreach (var f in rendererData.rendererFeatures)
        {
            if (f is ScreenSpaceAmbientOcclusion existing)
            {
                ssao = existing;
                break;
            }
        }

        if (ssao == null)
        {
            ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
            ssao.name = "SSAO";
            ssao.hideFlags = HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(ssao, rendererData);

            var so = new SerializedObject(rendererData);
            SerializedProperty features = so.FindProperty("m_RendererFeatures");
            SerializedProperty map = so.FindProperty("m_RendererFeatureMap");

            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = ssao;

            if (map != null)
            {
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = ssao.GetInstanceID();
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        ConfigureSsao(ssao);
        ssao.SetActive(true);

        EditorUtility.SetDirty(ssao);
        EditorUtility.SetDirty(rendererData);
        AssetDatabase.SaveAssets();
        Debug.Log("<color=#7CFC00>[SSAO] Da bat SSAO nhe (downsample, intensity vua). DONE</color>");
    }

    // Cấu hình qua SerializedObject để không phụ thuộc tên field public đổi theo phiên bản URP.
    private static void ConfigureSsao(ScreenSpaceAmbientOcclusion ssao)
    {
        var so = new SerializedObject(ssao);
        SerializedProperty s = so.FindProperty("m_Settings");
        if (s == null)
        {
            so.ApplyModifiedPropertiesWithoutUndo();
            return;
        }

        SetFloat(s, "Intensity", 0.55f);            // vừa phải -> không tối om
        SetFloat(s, "Radius", 0.35f);               // bóng tiếp xúc sát gốc/khe
        SetFloat(s, "DirectLightingStrength", 0.22f); // giữ vùng nắng, chỉ tối khe kẽ
        SetFloat(s, "Falloff", 120f);
        SetBool(s, "Downsample", true);             // nửa phân giải -> giữ FPS
        SetBool(s, "AfterOpaque", false);

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetFloat(SerializedProperty parent, string name, float v)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null && p.propertyType == SerializedPropertyType.Float)
        {
            p.floatValue = v;
        }
    }

    private static void SetBool(SerializedProperty parent, string name, bool v)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null && p.propertyType == SerializedPropertyType.Boolean)
        {
            p.boolValue = v;
        }
    }
}

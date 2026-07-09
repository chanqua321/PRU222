using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Nâng cấp đồ họa chi tiết hơn cho bản build (không đổi bố cục/asset):
///  - Nâng ambient + fill để tán lá/bóng tối không bị "đen thui", lộ chi tiết.
///  - Chỉnh màu (bloom bớt cháy nắng, tương phản dịu, tăng sắc, cân bằng trắng ấm,
///    nâng vùng tối) cho ảnh giàu chi tiết hơn.
///  - Shadow mềm + độ phân giải cao hơn + MSAA 4 (chấp nhận vì chạy exe).
/// Batch: -executeMethod KimDongGraphicsPolish.Polish
/// </summary>
public static class KimDongGraphicsPolish
{
    private const string ScenePath = "Assets/Scenes/Level1_Realistic.unity";
    private const string VolumeProfilePath = "Assets/Settings/KimDong_PostFX.asset";
    private const string UrpAssetPath = "Assets/Settings/KimDong_URP.asset";

    [MenuItem("Kim Đồng/✨ Nâng cấp đồ họa", priority = 21)]
    public static void PolishFromMenu()
    {
        Polish();
        EditorSceneManager.SaveOpenScenes();
    }

    public static void Polish()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        TuneAmbientAndLights();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        TunePostFx();
        TuneUrp();
        AssetDatabase.SaveAssets();

        Debug.Log("<color=#7CFC00>[GfxPolish] Da nang ambient + mau + shadow. DONE</color>");
    }

    private static void TuneAmbientAndLights()
    {
        // Ambient: nền tối hơn -> tán dưới tối; trời sáng -> highlight phía nắng rõ.
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.58f, 0.62f, 0.68f);
        RenderSettings.ambientEquatorColor = new Color(0.48f, 0.50f, 0.44f);
        RenderSettings.ambientGroundColor = new Color(0.16f, 0.15f, 0.13f);
        RenderSettings.reflectionIntensity = 0.85f;

        // Bù sáng vùng khuất — GIẢM để mặt dưới tán tối hơn (directional contrast).
        Light fill = FindLight("Fill_SkyAmbient");
        if (fill != null)
        {
            fill.intensity = 0.32f;
            fill.color = new Color(0.50f, 0.58f, 0.72f);
        }

        // Nắng: tăng nhẹ cường độ + bóng đậm hơn -> highlight tán rõ, bụng tán tối.
        Light sun = FindLight("Sun_GoldenHour");
        if (sun != null)
        {
            sun.intensity = 1.22f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.86f;
            sun.shadowBias = 0.12f;
            sun.shadowNormalBias = 1.1f;
            sun.shadowNearPlane = 0.2f;
        }

        DynamicGI.UpdateEnvironment();
    }

    private static void TunePostFx()
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
        if (profile == null)
        {
            Debug.LogWarning("[GfxPolish] Khong thay PostFX profile.");
            return;
        }

        var bloom = GetOrAdd<Bloom>(profile);
        bloom.intensity.Override(0.22f);
        bloom.threshold.Override(1.3f);   // bớt cháy quanh mặt trời
        bloom.scatter.Override(0.68f);
        bloom.tint.Override(new Color(1f, 0.95f, 0.85f));

        var color = GetOrAdd<ColorAdjustments>(profile);
        color.postExposure.Override(0.02f);
        color.contrast.Override(12f);     // dịu bớt để không mất chi tiết vùng tối
        color.saturation.Override(8f);    // màu tươi hơn chút
        color.colorFilter.Override(new Color(1f, 0.97f, 0.9f));

        var wb = GetOrAdd<WhiteBalance>(profile);
        wb.temperature.Override(8f);      // ấm áp buổi chiều
        wb.tint.Override(0f);

        var smh = GetOrAdd<ShadowsMidtonesHighlights>(profile);
        smh.shadows.Override(new Vector4(0.96f, 0.96f, 1.0f, 0f)); // ít nâng vùng tối -> bụng tán giữ độ tối
        smh.highlights.Override(new Vector4(1.02f, 1.01f, 0.98f, 0f)); // highlight tán hướng nắng nhẹ

        EditorUtility.SetDirty(profile);
    }

    private static void TuneUrp()
    {
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
        if (urp == null)
        {
            Debug.LogWarning("[GfxPolish] Khong thay URP asset.");
            return;
        }

        var so = new SerializedObject(urp);
        SetFloat(so, "m_ShadowDistance", 55f);
        SetInt(so, "m_ShadowCascadeCount", 4);
        SetInt(so, "m_MainLightShadowmapResolution", 2048);
        SetInt(so, "m_AdditionalLightsShadowmapResolution", 1024);
        SetInt(so, "m_MSAA", 4);
        SetBool(so, "m_SoftShadowsSupported", true);
        SetBool(so, "m_SupportsHDR", true);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);
    }

    private static T GetOrAdd<T>(VolumeProfile p) where T : VolumeComponent
    {
        return p.TryGet<T>(out T c) ? c : p.Add<T>(true);
    }

    private static Light FindLight(string name)
    {
        GameObject go = GameObject.Find(name);
        return go != null ? go.GetComponent<Light>() : null;
    }

    private static void SetFloat(SerializedObject so, string name, float v)
    {
        var p = so.FindProperty(name);
        if (p != null)
        {
            p.floatValue = v;
        }
    }

    private static void SetInt(SerializedObject so, string name, int v)
    {
        var p = so.FindProperty(name);
        if (p != null)
        {
            p.intValue = v;
        }
    }

    private static void SetBool(SerializedObject so, string name, bool v)
    {
        var p = so.FindProperty(name);
        if (p != null)
        {
            p.boolValue = v;
        }
    }
}

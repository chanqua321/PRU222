using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Dựng nhân vật từ gói Animations mới (model đã rig + skin) và gán Animator Controller
/// đi kèm (đều dùng tham số "Speed"). Tự đo chiều cao model để scale về đúng tầm người,
/// canh chân chạm đất, tạo Generic Avatar riêng cho từng rig.
/// </summary>
public static class KimDongCharacterBuilder
{
    /// <summary>
    /// Tạo model con dưới parent. Trả về Animator đã gắn controller (có thể null nếu lỗi).
    /// </summary>
    public static Animator Build(
        Transform parent, string modelName, string glbPath, string controllerPath,
        string avatarPath, float targetHeight)
    {
        var glb = AssetDatabase.LoadAssetAtPath<GameObject>(glbPath);
        if (glb == null)
        {
            Debug.LogWarning($"[CharBuilder] Khong thay model: {glbPath}");
            return null;
        }

        var model = (GameObject)PrefabUtility.InstantiatePrefab(glb, parent);
        model.name = modelName;
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.identity;
        model.transform.localScale = Vector3.one;

        var smr = model.GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr != null)
        {
            smr.updateWhenOffscreen = true;

            // Scale về đúng chiều cao mục tiêu.
            float rawH = smr.bounds.size.y;
            if (rawH > 0.05f)
            {
                model.transform.localScale = Vector3.one * (targetHeight / rawH);
            }

            // Canh chân chạm gốc parent (không lơ lửng/lún).
            float foot = smr.bounds.min.y;
            Vector3 wp = model.transform.position;
            wp.y += parent.position.y - foot;
            model.transform.position = wp;
        }

        // Generic Avatar riêng cho rig này.
        Avatar av = AssetDatabase.LoadAssetAtPath<Avatar>(avatarPath);
        if (av == null)
        {
            av = AvatarBuilder.BuildGenericAvatar(model, "");
            if (av != null && av.isValid)
            {
                av.name = System.IO.Path.GetFileNameWithoutExtension(avatarPath);
                AssetDatabase.CreateAsset(av, avatarPath);
            }
        }

        Animator animator = model.GetComponent<Animator>() ?? model.AddComponent<Animator>();
        animator.avatar = av;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller != null)
        {
            animator.runtimeAnimatorController = controller;
        }
        else
        {
            Debug.LogWarning($"[CharBuilder] Khong thay controller: {controllerPath}");
        }

        return animator;
    }
}

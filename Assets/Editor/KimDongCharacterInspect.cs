using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class KimDongCharacterInspect
{
    private const string Folder = "Assets/Models/Characters/KimDong";

    public static void CapturePlayer()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Level1_Realistic.unity", OpenSceneMode.Single);
        GameObject player = GameObject.Find("Player_KimDong");
        if (player == null)
        {
            Debug.LogError("[CapturePlayer] Không thấy Player_KimDong.");
            return;
        }

        Vector3 p = player.transform.position;
        var camGo = new GameObject("TempCapCam");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.fieldOfView = 40f;
        cam.transform.position = p + new Vector3(2.2f, 1.4f, 2.6f);
        cam.transform.LookAt(p + Vector3.up * 0.9f);

        const int w = 1080;
        const int h = 1080;
        var rt = new RenderTexture(w, h, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        string outPath = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "player_check.png");
        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(camGo);
        Debug.Log($"[CapturePlayer] Saved: {outPath}");
    }

    public static void Inspect()
    {
        string[] files =
        {
            "KimDong_Idle", "KimDong_Walk", "KimDong_Run", "KimDong_CrouchWalk",
        };

        var sb = new StringBuilder();
        sb.AppendLine("=== KIMDONG CHAR INSPECT ===");

        foreach (string f in files)
        {
            string path = $"{Folder}/{f}.glb";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            sb.AppendLine($"\n[{f}] prefab={(go != null ? go.name : "NULL")}");

            if (go != null)
            {
                var smr = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var mr = go.GetComponentsInChildren<MeshRenderer>(true);
                var anim = go.GetComponentInChildren<Animator>(true);
                var bounds = go.GetComponentInChildren<Renderer>(true);
                sb.AppendLine($"  SkinnedMesh={smr.Length} MeshRenderer={mr.Length} Animator={(anim != null)}");
                if (anim != null)
                {
                    sb.AppendLine($"  Animator.avatar={(anim.avatar != null ? anim.avatar.name : "NULL")} " +
                                  $"isHuman={(anim.avatar != null && anim.avatar.isHuman)}");
                }

                sb.Append("  topChildren=");
                foreach (Transform c in go.transform)
                {
                    sb.Append(c.name + ", ");
                }

                sb.AppendLine();
                if (bounds != null)
                {
                    sb.AppendLine($"  bounds.size={bounds.bounds.size}");
                }
            }

            Object[] subs = AssetDatabase.LoadAllAssetsAtPath(path);
            foreach (var s in subs)
            {
                if (s is AnimationClip clip)
                {
                    sb.AppendLine($"  CLIP: '{clip.name}' len={clip.length:F2}s legacy={clip.legacy}");
                }
                else if (s is Avatar av)
                {
                    sb.AppendLine($"  AVATAR: '{av.name}' human={av.isHuman} valid={av.isValid}");
                }
            }
        }

        Debug.Log(sb.ToString());
    }
}

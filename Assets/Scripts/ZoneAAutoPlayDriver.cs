using System.Collections;
using UnityEngine;

/// <summary>
/// Automated Play Mode verification for Zone A tutorial (spawned when auto-run is queued).
/// </summary>
public sealed class ZoneAAutoPlayDriver : MonoBehaviour
{
    private const string PlayerPrefsKey = "KD_ZoneA_AutoPlay";

    private static bool AutoRunActive { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (PlayerPrefs.GetInt(PlayerPrefsKey, 0) != 1)
        {
            return;
        }

        PlayerPrefs.DeleteKey(PlayerPrefsKey);
        PlayerPrefs.Save();
        AutoRunActive = true;

        var host = new GameObject("ZoneA_AutoPlayDriver");
        host.AddComponent<ZoneAAutoPlayDriver>();
    }

    private IEnumerator Start()
    {
        Debug.Log("[ZoneAAutoPlayDriver] Automated Play Mode test started.");

        yield return null;
        yield return new WaitForSeconds(0.25f);

        ZoneAChoreographer choreographer = FindAnyObjectByType<ZoneAChoreographer>();
        if (choreographer == null)
        {
            // Scene preview (Level1_Realistic) không có Zone A choreographer — không Exit Play.
            Debug.LogWarning("[ZoneAAutoPlayDriver] ZoneAChoreographer not found — skip auto-test, keep Play Mode.");
            Destroy(gameObject);
            yield break;
        }

        Transform kd = FindChildByNames(choreographer.transform, "KD_AtDoor", "KD");
        Transform cb = FindChildByNames(choreographer.transform, "CB_Inside", "CB");
        Transform thu = FindChildByNames(choreographer.transform, "Thu_Inside", "Thu");

        float timeout = 20f;
        float elapsed = 0f;

        while (elapsed < timeout && !choreographer.LetterPickedUp)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (choreographer.LetterPickedUp)
        {
            Pass("Quest trigger fired — Zone A tutorial OK.");
        }
        else
        {
            Fail("Quest did not start — KD did not pick up Thu.");
        }
    }

    private static Transform FindChildByNames(Transform root, params string[] names)
    {
        if (root == null)
        {
            return null;
        }

        foreach (string name in names)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform t in all)
            {
                if (t.name == name)
                {
                    return t;
                }
            }
        }

        return null;
    }

    private static void Pass(string message)
    {
        Debug.Log($"[ZoneAAutoPlayDriver] PASS — {message}");
        ShutdownEditor();
    }

    private static void Fail(string message)
    {
        Debug.LogError($"[ZoneAAutoPlayDriver] FAIL — {message}");
        ShutdownEditor();
    }

    private static void ShutdownEditor()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (UnityEditor.EditorApplication.isPlaying)
            {
                UnityEditor.EditorApplication.ExitPlaymode();
            }

            if (AutoRunActive)
            {
                AutoRunActive = false;
                UnityEditor.EditorApplication.Exit(0);
            }
        };
#endif
    }
}

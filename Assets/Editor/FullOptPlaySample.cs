using System.Collections;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;

/// <summary>
/// Enter play mode, sample FPS for N seconds, write report, exit play.
/// Menu: Kim Dong/FullOpt/PlayMode Sample
/// </summary>
public static class FullOptPlaySample
{
    const float SampleSeconds = 8f;

    [MenuItem("Kim Dong/FullOpt/PlayMode Sample")]
    public static void Run()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("Already playing");
            return;
        }
        EditorApplication.playModeStateChanged += OnPlayMode;
        EditorApplication.isPlaying = true;
    }

    public static void RunCli()
    {
        // CLI: open scene then request play sample via delayCall after load
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/Level1_Realistic.unity");
        EditorApplication.delayCall += Run;
    }

    static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            var go = new GameObject("__FullOpt_PlaySampler");
            go.AddComponent<FullOptPlaySamplerBehaviour>().seconds = SampleSeconds;
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorApplication.playModeStateChanged -= OnPlayMode;
        }
    }
}

public class FullOptPlaySamplerBehaviour : MonoBehaviour
{
    public float seconds = 8f;
    float _t;
    int _frames;
    float _minDt = 999f;
    float _maxDt;
    float _sumDt;
    readonly StringBuilder _sb = new StringBuilder();

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;
        _frames++;
        _sumDt += dt;
        if (dt < _minDt) _minDt = dt;
        if (dt > _maxDt) _maxDt = dt;
        _t += dt;
        if (_t >= seconds)
        {
            float avg = _sumDt / Mathf.Max(1, _frames);
            float fps = 1f / avg;
            _sb.AppendLine("FullOpt PlayMode Sample " + System.DateTime.Now.ToString("o"));
            _sb.AppendLine($"frames={_frames} seconds={_t:F2}");
            _sb.AppendLine($"avgFPS={fps:F2} avgMs={avg * 1000f:F2}");
            _sb.AppendLine($"minFPS={(1f / _maxDt):F2} maxFPS={(1f / _minDt):F2}");
            _sb.AppendLine($"allocatedMB={Profiler.GetTotalAllocatedMemoryLong() / (1024f * 1024f):F1}");
            _sb.AppendLine($"reservedMB={Profiler.GetTotalReservedMemoryLong() / (1024f * 1024f):F1}");
            try
            {
                _sb.AppendLine($"UnityStats.triangles={UnityEditor.UnityStats.triangles}");
                _sb.AppendLine($"UnityStats.vertices={UnityEditor.UnityStats.vertices}");
                _sb.AppendLine($"UnityStats.drawCalls={UnityEditor.UnityStats.drawCalls}");
                _sb.AppendLine($"UnityStats.setPassCalls={UnityEditor.UnityStats.setPassCalls}");
                _sb.AppendLine($"UnityStats.frameTime={UnityEditor.UnityStats.frameTime}");
                _sb.AppendLine($"UnityStats.renderTime={UnityEditor.UnityStats.renderTime}");
            }
            catch (System.Exception ex) { _sb.AppendLine("statsErr=" + ex.Message); }
            Directory.CreateDirectory("Assets/Editor/DeepAudit");
            File.WriteAllText("Assets/Editor/DeepAudit/FullOpt_Phase7_PlayMode.txt", _sb.ToString());
            Debug.Log("[FullOptPlaySample]\n" + _sb);
            EditorApplication.isPlaying = false;
            Destroy(gameObject);
        }
    }
}

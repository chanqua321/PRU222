using System;
using System.Threading.Tasks;
using MCPForUnity.Editor.Services;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Connects MCP HTTP/WebSocket bridge to Cursor hub at 127.0.0.1:8080.
/// Uses EditorApplication.update (main thread) — avoids Task.Delay hangs at startup.
/// Menu: Kim Dong/MCP/Force Connect
/// executeMethod: KimDongMcpConnect.EnableAndConnect
/// </summary>
[InitializeOnLoad]
public static class KimDongMcpConnect
{
    const string AutoStartKey = "MCPForUnity.AutoStartOnLoad";
    const string UseHttpKey = "MCPForUnity.UseHttpTransport";

    static bool _hooked;
    static bool _startInFlight;
    static int _frames;
    static int _attempts;
    static double _nextAttemptTime;

    static KimDongMcpConnect()
    {
        EditorPrefs.SetBool(AutoStartKey, true);
        EditorPrefs.SetBool(UseHttpKey, true);
        // Clear stale locks from older script versions.
        SessionState.EraseBool("KimDongMcpConnect.Connecting");
        SessionState.EraseBool("KimDongMcpConnect.AttemptedThisDomain");
        SessionState.SetBool("KimDongMcpConnect.WantConnect", true);
        Hook("InitializeOnLoad");
    }

    [MenuItem("Kim Dong/MCP/Force Connect")]
    public static void EnableAndConnect()
    {
        EditorPrefs.SetBool(AutoStartKey, true);
        EditorPrefs.SetBool(UseHttpKey, true);
        SessionState.EraseBool("KimDongMcpConnect.Connecting");
        SessionState.SetBool("KimDongMcpConnect.WantConnect", true);
        _attempts = 0;
        _startInFlight = false;
        _nextAttemptTime = 0;
        Debug.Log("[KimDongMcpConnect] Force Connect requested.");
        Hook("EnableAndConnect");
    }

    static void Hook(string reason)
    {
        if (_hooked)
            return;
        _hooked = true;
        _frames = 0;
        Debug.Log($"[KimDongMcpConnect] Hooked update loop ({reason}).");
        EditorApplication.update += OnUpdate;
    }

    static void OnUpdate()
    {
        _frames++;
        // Wait ~2s of editor updates for services to come up.
        if (_frames < 120)
            return;

        if (!SessionState.GetBool("KimDongMcpConnect.WantConnect", false))
        {
            Unhook(null);
            return;
        }

        if (_startInFlight)
            return;

        if (EditorApplication.timeSinceStartup < _nextAttemptTime)
            return;

        try
        {
            var bridge = MCPServiceLocator.Bridge;
            if (bridge == null)
            {
                if (_frames % 300 == 0)
                    Debug.LogWarning("[KimDongMcpConnect] Bridge locator still null…");
                return;
            }

            if (bridge.IsRunning)
            {
                Debug.Log("[KimDongMcpConnect] Bridge running — MCP connected.");
                SessionState.SetBool("KimDongMcpConnect.WantConnect", false);
                Unhook(null);
                return;
            }

            if (_attempts >= 8)
            {
                Unhook("StartAsync failed 8 times. Manual: Window > MCP for Unity > Connect");
                return;
            }

            _attempts++;
            _startInFlight = true;
            _nextAttemptTime = EditorApplication.timeSinceStartup + 5.0;
            Debug.Log($"[KimDongMcpConnect] Bridge.StartAsync attempt {_attempts}…");
            _ = RunStartAsync(bridge);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[KimDongMcpConnect] OnUpdate error: {ex.Message}");
            _startInFlight = false;
        }
    }

    static async Task RunStartAsync(IBridgeControlService bridge)
    {
        try
        {
            bool ok = await bridge.StartAsync().ConfigureAwait(true);
            Debug.Log(ok
                ? "[KimDongMcpConnect] MCP session connected."
                : "[KimDongMcpConnect] Bridge.StartAsync returned false.");
            if (ok)
            {
                SessionState.SetBool("KimDongMcpConnect.WantConnect", false);
                Unhook(null);
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[KimDongMcpConnect] StartAsync exception: {ex}");
        }
        finally
        {
            _startInFlight = false;
        }
    }

    static void Unhook(string error)
    {
        if (!_hooked)
            return;
        EditorApplication.update -= OnUpdate;
        _hooked = false;
        if (!string.IsNullOrEmpty(error))
            Debug.LogError($"[KimDongMcpConnect] {error}");
    }
}

using EnemySyncRevamped.Core;
using GlobalEnums;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>Watches for this game freezing in the middle of play, and gets it going again if time was left stopped.</summary>
internal static class GamePace {
    private const float StuckSeconds = 6f;
    private const float Stopped = 0.05f;

    private static readonly StallDetector Detector = new();

    /// <summary>This game cannot run enemies right now: teammates should.</summary>
    public static bool Stalled => Detector.Stalled;

    public static void Update() {
        var gm = GameManager.instance;
        if (gm == null || gm.isPaused || gm.GameState != GameState.PLAYING || !Net.IsConnected) {
            Detector.Reset();
            return;
        }
        Detector.Tick(Time.unscaledDeltaTime, Time.deltaTime);
        if (Detector.SlowSeconds >= StuckSeconds) RestartTime(gm);
    }

    /// <summary>The game stops time for a moment on big hits. This long means that such a moment never ended.</summary>
    private static void RestartTime(GameManager gm) {
        bool stuck = false;
        foreach (var control in TimeManager._timeControlInstances.ToArray()) {
            if (control.TimeScale > Stopped) continue;
            control.Release();
            stuck = true;
        }
        if (TimeManager.CameraShakeTimeScale <= Stopped) {
            TimeManager.CameraShakeTimeScale = 1f;
            stuck = true;
        }
        if (TimeManager.TimeScale <= Stopped) {
            TimeManager.TimeScale = 1f;
            stuck = true;
        }
        if (!stuck) return;
        gm.timeSlowedCount = 0;
        Log.Warn("The game's time was stuck; started it again");
    }
}

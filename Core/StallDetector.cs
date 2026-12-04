using System;

namespace EnemySyncRevamped.Core;

/// <summary>Notices when this game barely moves: time stands still, or only a few frames a second.</summary>
public sealed class StallDetector {
    /// <summary>Longer than the game's own freezes and slow motion (hits, boss deaths).</summary>
    public const float StallSeconds = 2.5f;

    /// <summary>Running normally for this long ends a stall.</summary>
    private const float RecoverSeconds = 0.25f;

    private float _normal;

    /// <summary>How long the game has barely moved.</summary>
    public float SlowSeconds { get; private set; }

    public bool Stalled => SlowSeconds >= StallSeconds;

    /// <param name="real">Real seconds since the last frame.</param>
    /// <param name="game">Seconds the game moved on in that time.</param>
    public void Tick(float real, float game) {
        bool moving = game >= real * 0.4f;
        real = Math.Min(real, 0.5f); // one long frame is loading, not a stall
        if (moving) {
            _normal += real;
            if (_normal >= RecoverSeconds) SlowSeconds = 0;
        } else {
            _normal = 0;
            SlowSeconds += real;
        }
    }

    public void Reset() {
        SlowSeconds = 0;
        _normal = 0;
    }
}

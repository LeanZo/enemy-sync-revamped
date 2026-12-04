using EnemySyncRevamped.Core;
using Xunit;

namespace EnemySyncRevamped.Tests;

public class StallDetectorTests {
    private readonly StallDetector _pace = new();
    private bool _stalled;

    /// <summary>Runs frames for some real seconds, with the game at this speed.</summary>
    private void Play(float seconds, float speed, float frame = 1f / 60f) {
        for (float t = 0; t < seconds; t += frame) {
            _pace.Tick(frame, frame * speed);
            _stalled |= _pace.Stalled;
        }
    }

    [Fact]
    public void HitFreezes_SlowMotion_AndLoading_AreNotAStall() {
        for (int hit = 0; hit < 20; hit++) {
            Play(0.39f, 0); // the longest freeze on a hit
            Play(0.3f, 1);
        }
        Play(1.4f, 0.05f); // a boss dies in slow motion
        Play(0.3f, 1);
        _pace.Tick(8f, 0.1f); // loading a room
        Assert.False(_stalled || _pace.Stalled);
    }

    [Theory]
    [InlineData(0f, 1f / 60f)]
    [InlineData(0.3f, 1f)] // one frame a second
    public void AFrozenGame_IsAStall_UntilItRunsAgain(float speed, float frame) {
        Play(8, speed, frame);
        Assert.True(_pace.Stalled);
        Play(0.3f, 1);
        Assert.False(_pace.Stalled);
    }

    [Fact]
    public void ABriefMovementNowAndThen_IsStillAStall() {
        for (int i = 0; i < 4; i++) {
            Play(1, 0);
            Play(0.1f, 1);
        }
        Assert.True(_pace.Stalled);
    }
}

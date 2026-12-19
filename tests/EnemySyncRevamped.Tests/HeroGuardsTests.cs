using System.Linq;
using EnemySyncRevamped.Core;
using Xunit;

namespace EnemySyncRevamped.Tests;

/// <summary>
/// Which FSMs run in each game for its own player (see <see cref="HeroGuards"/>). The action lists
/// are the game's own (Silksong 1.0.30000), state by state.
/// </summary>
public class HeroGuardsTests {
    private static (string, string?) Do(string action) => (action, null);
    private static (string, string?) Send(string call) => ("SendMessage", call);

    [Fact]
    public void TheRoachkeepersProtectFromBelow_IsAGuard() {
        Assert.True(HeroGuards.IsHeroGuard(new[] {
            Do("Wait"),
            Send("SetImmuneToNailAttacks"), Do("CheckTargetDirection"),
            Send("SetImmuneToNailAttacks"), Do("CheckTargetDirection")
        }));
    }

    [Fact]
    public void TheSkullKingsProtectFromBelow_IsAGuard() {
        Assert.True(HeroGuards.IsHeroGuard(new[] {
            Send("SetImmuneToNailAttacks"), Do("CheckAlertRangeByName"),
            Send("SetImmuneToNailAttacks"), Do("CheckAlertRangeByName")
        }));
    }

    [Fact]
    public void TheWhiteCloverstagsProtectFromUnderneath_IsAGuard() {
        Assert.True(HeroGuards.IsHeroGuard(new[] {
            Do("GetParent"), Do("FindAlertRange"),
            Send("SetImmuneToNailAttacks"), Do("CheckAlertRange"), Do("GetPosition2D"), Do("FloatTestToBool"), Do("BoolTestMulti"),
            Send("SetImmuneToNailAttacks"), Do("CheckAlertRange"), Do("GetPosition2D"), Do("FloatTestToBool"), Do("BoolTestMulti")
        }));
    }

    [Fact]
    public void AGuardUsingTheRangeCheckAddedInGame11_IsAGuard() {
        Assert.True(HeroGuards.IsHeroGuard(new[] {
            Send("SetImmuneToNailAttacks"), Do("CheckAlertRangeByNameV2"),
            Send("SetImmuneToNailAttacks"), Do("CheckAlertRangeByNameV2")
        }));
    }

    [Fact]
    public void AnFsmThatDoesAnythingElse_IsNotAGuard() {
        var guard = new[] { Send("SetImmuneToNailAttacks"), Do("CheckTargetDirection") };
        // Moves, animates, sends events or calls something else: its effects must stay the same for everyone.
        Assert.False(HeroGuards.IsHeroGuard(guard.Append(Do("SetVelocity2d"))));
        Assert.False(HeroGuards.IsHeroGuard(guard.Append(Do("SendEvent"))));
        Assert.False(HeroGuards.IsHeroGuard(guard.Append(Do("Tk2dPlayAnimation"))));
        Assert.False(HeroGuards.IsHeroGuard(guard.Append(Send("StartFight"))));
        Assert.False(HeroGuards.IsHeroGuard(guard.Append(Send(null!))));
        // Immunity on a timer, not by where the hero is.
        Assert.False(HeroGuards.IsHeroGuard(new[] { Send("SetImmuneToNailAttacks"), Do("Wait") }));
        // Looks at the hero but changes nothing.
        Assert.False(HeroGuards.IsHeroGuard(new[] { Do("CheckTargetDirection"), Do("Wait") }));
        Assert.False(HeroGuards.IsHeroGuard(Enumerable.Empty<(string, string?)>()));
    }

    [Fact]
    public void TheRoachkeepersControlFsm_IsNotAGuard() {
        // Its first states (Init, Patrol): it also turns invincible, but among everything else it does.
        Assert.False(HeroGuards.IsHeroGuard(new[] {
            Do("FindAlertRange"), Do("SetParent"), Do("GetDefaultTk2dClipName"), Do("StringCompare"), Do("CheckAlertRangeByName"),
            Do("SetPolygonCollider"), Do("ActivateGameObject"),
            Do("CheckHeroPerformanceRegion"), Do("StartWalker"), Do("CheckAlertRangeByName"), Do("AudioPlayInState"), Do("SetInvincible")
        }));
    }
}

using System.Linq;
using EnemySyncRevamped.Core;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// Reported from play: in the Phantom fight, the player who was not being chased could not hurt
/// the boss. Its FSM checks its phase often, and leaves that check at once until the final phase.
/// A copy cannot leave a state by itself (it waits for the owner's next state), so the copy went
/// on with the rest of the check, which turns the boss invincible for its final roar. Only on
/// that copy, and nothing there turned it back.
/// </summary>
public class BossPhaseScenarioTests {
    private const string Boss = "Phantom";

    private static RoomTemplate Arena() => new() {
        Name = "Phantom_Arena",
        Enemies = { new EnemySpec { Key = Boss, Kind = EnemyKind.Boss, X = 30, Hp = 400, FinalPhaseAt = 0.3f } }
    };

    private static (SimWorld World, SimClient Host, SimClient Friend) Fight(NetProfile network) {
        var world = new SimWorld(network, 2);
        world.Settings.BossTargetRotation = false; // the host runs the boss the whole fight
        var host = world.AddClient(1, "Host", isHost: true);
        var friend = world.AddClient(2, "Friend");
        host.BenchRoom = friend.BenchRoom = Bench();
        host.EnterRoom(Arena(), 0);
        friend.EnterRoom(Arena(), -2);
        world.Run(1.0);
        host.Hero.SetMaxHealth(100000);
        friend.Hero.SetMaxHealth(100000);
        host.Brain.MoveTo = 25;
        friend.Brain.MoveTo = 26;
        Assert.True(world.RunUntil(() => host.Enemy(Boss).Core!.Role == GroupRole.Owner && host.Enemy(Boss).State != "Sleep", 10), Describe(host, friend));
        return (world, host, friend);
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void ThePlayerNotRunningTheBoss_CanHurtItTheWholeFight(NetProfile network) {
        var (world, host, friend) = Fight(network);
        var boss = host.Enemy(Boss);
        var copy = friend.Enemy(Boss);

        // Only the friend attacks.
        friend.Brain.Target = Boss;
        Assert.True(world.RunUntil(() => boss.Hp <= boss.Spec.Hp * 0.3f, 90),
            $"the boss is at {boss.Hp}, {copy.BlockedHits} of the friend's hits bounced off\n" + Describe(host, friend));
        Assert.Equal(GroupRole.Owner, boss.Core!.Role);
        Assert.True(boss.Fsm.History.Count(s => s == "Phase?") >= 3, string.Join(" > ", boss.Fsm.History));
        Assert.True(copy.Fsm.History.Count(s => s == "Phase?") >= 3, string.Join(" > ", copy.Fsm.History));
        // The copy never ran the final phase's part of the check.
        Assert.Equal(0, copy.BlockedHits);
        Assert.False(copy.FinalPhase);

        // The final phase: both screens show the roar, invincible, and the fight goes on after it.
        Assert.True(world.RunUntil(() => boss.FinalPhase && copy.Fsm.ActiveState == "FinalRoar", 10), Describe(host, friend));
        Assert.True(copy.Invincible);
        Assert.True(world.RunUntil(() => boss.Dead, 60), $"the boss is at {boss.Hp}\n" + Describe(host, friend));
        Assert.True(copy.Dead || world.RunUntil(() => copy.Dead, 3), Describe(host, friend));
    }

    [Fact]
    public void InTheFinalPhase_TheCopyRunsTheWholeCheckLikeTheOwner() {
        // The final phase check passes: the owner runs the whole state, and so does the copy.
        var (world, host, friend) = Fight(NetProfile.Lan);
        var boss = host.Enemy(Boss);
        var copy = friend.Enemy(Boss);
        boss.Hp = (int)(boss.Spec.Hp * 0.2f);
        Assert.True(world.RunUntil(() => copy.FinalPhase, 10), Describe(host, friend));
        Assert.Contains("FinalRoar", copy.Fsm.History);
    }
}

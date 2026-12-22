using EnemySyncRevamped.Core;
using EnemySyncRevamped.Protocol;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// The cocoon reports: wrong health after a revive, players stuck as cocoons after a team wipe,
/// and no feedback when striking a cocoon.
/// </summary>
public class CocoonScenarioTests {
    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void DownedPlayer_IsRevivedByStrikes_WithHealthThatMatchesTheDisplay(NetProfile network) {
        var (world, host, friend) = TwoPlayers(network, Bench());
        friend.Hero.SetHealth(2);

        friend.Hero.TakeDamage(3);
        world.Run(0.1);

        // Down, but the lethal hit took no health: display and real health agree.
        Assert.True(friend.Cocoon.IsCocooned);
        Assert.Equal(2, friend.Hero.Health);
        Assert.Equal(friend.Hero.Health, friend.Hero.DisplayedHealth);
        Assert.True(friend.Hero.CocoonVisible && friend.Hero.SpriteHidden && !friend.Hero.AcceptingInput);
        Assert.True(world.RunUntil(() => host.Statuses.TryGetCocoon(friend.Id, out _, out _), 2), "host never saw the cocoon");

        // The host strikes the cocoon until it breaks (25 health, 8 per strike).
        host.Brain.Revive = friend;
        Assert.True(world.RunUntil(() => !friend.Cocoon.IsDown, 10), Describe(host, friend));
        world.Run(1);

        Assert.Equal(1, friend.Hero.Health); // ReviveHealth default
        Assert.Equal(friend.Hero.Health, friend.Hero.DisplayedHealth);
        Assert.True(friend.Hero.AcceptingInput && !friend.Hero.SpriteHidden && !friend.Hero.CocoonVisible);
        Assert.True(friend.Hero.StrikeFeedbackCount >= 3, "no strike feedback on the downed player's side");
        Assert.Equal(1, friend.Hero.BreakFeedbackCount);
        Assert.Equal(CocoonStatus.Standing, host.Statuses.GetStatus(friend.Id));

        // Two seconds of protection after the revive.
        friend.Hero.TakeDamage(1);
        Assert.Equal(1, friend.Hero.Health);
        Assert.False(friend.Cocoon.IsDown);
    }

    [Fact]
    public void HitDuringInvulnerabilityFrames_DoesNotDownThePlayer() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.SetHealth(2);

        friend.Hero.TakeDamage(1);
        friend.Hero.TakeDamage(1); // still in the invulnerability frames of the first hit
        world.Run(0.2);

        Assert.False(friend.Cocoon.IsDown);
        Assert.Equal(1, friend.Hero.Health);
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void TeamWipe_BothDie_AndNobodyStaysACocoonAfterRespawning(NetProfile network) {
        var (world, host, friend) = TwoPlayers(network, Bench());
        var arena = BossArena();
        host.EnterRoom(arena, 0);
        friend.EnterRoom(arena, -2);
        world.Run(1);

        friend.Hero.SetHealth(1);
        friend.Hero.TakeDamage(1);
        Assert.True(world.RunUntil(() => host.Statuses.TryGetCocoon(friend.Id, out _, out _), 2));

        // The last player standing takes a lethal hit: nobody can revive, so they die for real,
        // and the cocooned teammate follows shortly after.
        host.Hero.SetHealth(1);
        host.Hero.TakeDamage(1);
        Assert.False(host.Cocoon.IsDown);
        Assert.True(world.RunUntil(() => host.Room!.Name == "Bellshrine" && friend.Room!.Name == "Bellshrine", 10),
            "both should respawn at the bench\n" + Describe(host, friend));
        world.Run(2);

        Assert.Equal(1, host.Count("hero-died"));
        Assert.Equal(1, friend.Count("hero-died"));
        foreach (var (me, mate) in new[] { (host, friend), (friend, host) }) {
            Assert.False(me.Cocoon.IsDown);
            Assert.False(me.Hero.Dead);
            Assert.False(me.Hero.CocoonVisible);
            Assert.Equal(CocoonStatus.Standing, me.Statuses.GetStatus(mate.Id));
        }

        // Meeting again in another room: still nobody shown as a cocoon.
        host.EnterRoom(arena, 0);
        friend.EnterRoom(arena, -2);
        world.Run(2);
        Assert.Equal(CocoonStatus.Standing, host.Statuses.GetStatus(friend.Id));
        Assert.Equal(CocoonStatus.Standing, friend.Statuses.GetStatus(host.Id));
    }

    [Fact]
    public void GivingUp_KillsTheDownedPlayer_AndTheirCocoonDisappearsForTheOthers() {
        var (world, host, friend) = TwoPlayers(NetProfile.Bad, Bench());
        friend.Hero.SetHealth(1);
        friend.Hero.TakeDamage(1);
        Assert.True(world.RunUntil(() => host.Statuses.TryGetCocoon(friend.Id, out _, out _), 3));

        friend.GiveUpHeld = true;
        Assert.True(world.RunUntil(() => friend.Hero.Dead, 3), Describe(host, friend));
        Assert.True(world.RunUntil(() => !host.Statuses.TryGetCocoon(friend.Id, out _, out _), 3),
            "the host still sees a cocoon\n" + Describe(host, friend));
    }

    /// <summary>
    /// Game 1.1 changed the hero's damage function, so the addon's normal death call failed. Giving
    /// up must still kill the player, at once and only once, through the direct death sequence.
    /// </summary>
    [Fact]
    public void GivingUp_WhenTheGameRefusesTheNormalDeath_StillKillsAtOnce() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.KillRefused = true;
        friend.Hero.SetHealth(1);
        friend.Hero.TakeDamage(1);
        world.Run(0.2);
        Assert.True(friend.Cocoon.IsCocooned);

        friend.GiveUpHeld = true;
        Assert.True(world.RunUntil(() => !friend.Cocoon.IsDown, 3), Describe(host, friend));
        // No waiting for a hit that cannot land: the direct death runs in the same frame.
        Assert.True(friend.Hero.Dead, "the player gave up but is still alive\n" + Describe(host, friend));
        Assert.Equal(1, friend.Hero.ForceDeathCalls);
        Assert.Equal(1, friend.Count("hero-died"));
        Assert.True(world.RunUntil(() => !host.Statuses.TryGetCocoon(friend.Id, out _, out _), 3),
            "the host still sees a cocoon\n" + Describe(host, friend));
    }

    /// <summary>
    /// If the game refuses every way to die, the player is left standing and in control, and the
    /// give-up does not repeat by itself: it must never leave the player stuck or looping.
    /// </summary>
    [Fact]
    public void GivingUp_WhenTheGameRefusesEveryDeath_LeavesThePlayerStandingAndInControl() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.KillRefused = true;
        friend.Hero.ForceDeathRefused = true;
        friend.Hero.SetHealth(1);
        friend.Hero.TakeDamage(1);
        world.Run(0.2);
        Assert.True(friend.Cocoon.IsCocooned);

        friend.GiveUpHeld = true;
        Assert.True(world.RunUntil(() => !friend.Cocoon.IsDown, 3), Describe(host, friend));
        // Both ways were tried in the same frame: no waiting for a hit that cannot land.
        Assert.Equal(1, friend.Hero.ForceDeathCalls);
        Assert.False(friend.Cocoon.KillInProgress);
        world.Run(3);

        Assert.False(friend.Cocoon.IsDown);
        Assert.False(friend.Cocoon.KillInProgress);
        Assert.False(friend.Hero.Dead);
        Assert.Equal(1, friend.Hero.ForceDeathCalls);
        Assert.True(friend.Hero.AcceptingInput && !friend.Hero.SpriteHidden && !friend.Hero.CocoonVisible && !friend.Hero.Frozen);
        Assert.Equal(CocoonStatus.Standing, host.Statuses.GetStatus(friend.Id));

        // Later hits work as usual again: the next lethal one downs the player.
        friend.Hero.InvulnerableUntil = -1;
        friend.Hero.TakeDamage(1);
        world.Run(0.2);
        Assert.True(friend.Cocoon.IsCocooned);
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void BossOwnerGoingDown_HandsTheBossToTheStandingPlayer(NetProfile network) {
        var (world, host, friend) = TwoPlayers(network, BossArena());
        Tough(host, friend);
        host.Brain.MoveTo = 24;
        friend.Brain.MoveTo = 14;
        Assert.True(world.RunUntil(() => host.Enemy("BellBeast").Core!.Role == GroupRole.Owner && host.Enemy("BellBeast").State != "Sleep", 10),
            Describe(host, friend));

        host.Hero.SetHealth(1);
        host.Hero.InvulnerableUntil = -1;
        host.Hero.TakeDamage(1);
        world.Run(0.1);
        Assert.True(host.Cocoon.IsCocooned, Describe(host, friend));

        friend.Brain.MoveTo = 26;
        Assert.True(world.RunUntil(() => friend.Enemy("BellBeast").Core!.Role == GroupRole.Owner, 5),
            "the standing player never took the boss\n" + Describe(host, friend));
        Assert.NotEqual(GroupRole.Owner, host.Enemy("BellBeast").Core!.Role);
    }
}

using System.Collections.Generic;
using System.Linq;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Core.Client;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// Reported from play: a boss (the Phantom) chased one player for the whole fight, and only turned
/// to the other when the first one went down. A boss's game only sees its own hero, so a boss
/// chases whoever runs it: players now take turns running it.
/// </summary>
public class BossTurnScenarioTests {
    private static (SimWorld World, SimClient Host, SimClient Friend, SimEnemy Boss) Fight(NetProfile network, float friendAt = 26, bool turns = true) {
        // The host's settings reach the players when they join.
        var world = new SimWorld(network, 1);
        world.Settings.BossTargetRotation = turns;
        var host = world.AddClient(1, "Host", isHost: true);
        var friend = world.AddClient(2, "Friend");
        host.BenchRoom = friend.BenchRoom = Bench();
        host.EnterRoom(BossArena(), 0);
        friend.EnterRoom(BossArena(), -2);
        world.Run(1.0);
        // Long fights: nobody goes down.
        host.Hero.SetMaxHealth(100000);
        friend.Hero.SetMaxHealth(100000);
        host.Brain.MoveTo = 24;
        friend.Brain.MoveTo = friendAt;
        var boss = host.Enemy("BellBeast");
        Assert.True(world.RunUntil(() => boss.Core!.Role == GroupRole.Owner && boss.State != "Sleep", 10), Describe(host, friend));
        return (world, host, friend, boss);
    }

    /// <summary>
    /// Who runs the boss, every quarter second for a while (as the host sees it), and when the
    /// runner's current turn ends.
    /// </summary>
    private static List<(double Time, ushort Owner, double TurnEndsAt)> Watch(SimWorld world, SimClient host, SimClient friend, double seconds) {
        var seen = new List<(double, ushort, double)>();
        for (double t = 0; t < seconds; t += 0.25) {
            world.Run(0.25);
            ushort owner = OwnerSeenBy(host, host.Enemy("BellBeast"));
            var runner = owner == host.Id ? host : owner == friend.Id ? friend : null;
            seen.Add((world.Now, owner, runner?.Enemy("BellBeast").Core!.Root.TurnEndsAt ?? 0));
        }
        return seen;
    }

    /// <summary>
    /// Each turn in a row: who was chased, for how long (the first and last are cut by the watch),
    /// and whether the boss kept chasing the same player instead of turning to the other one.
    /// While it changes hands, the one who gave it up waits for the server to name the next owner:
    /// those short gaps are left out.
    /// </summary>
    private static List<(ushort Owner, double Seconds, bool Kept)> Turns(List<(double Time, ushort Owner, double TurnEndsAt)> seen, params ushort[] players) {
        double gap = 0;
        foreach (var (time, owner, _) in seen) {
            if (players.Contains(owner)) {
                gap = 0;
                continue;
            }
            gap += 0.25;
            Assert.True(gap <= 1.0, $"nobody ran the boss for {gap}s at {time:F2}");
        }
        seen = seen.Where(s => players.Contains(s.Owner)).ToList();
        var turns = new List<(ushort, double, bool)>();
        int start = 0;
        double ends = seen.Count > 0 ? seen[0].TurnEndsAt : 0;
        bool kept = false;
        for (int i = 1; i <= seen.Count; i++) {
            if (i < seen.Count && seen[i].Owner == seen[start].Owner) {
                // A new turn for the same player: its end moved to another time (0 = not set yet).
                if (seen[i].TurnEndsAt <= 0 || ends <= 0 || seen[i].TurnEndsAt == ends) {
                    if (seen[i].TurnEndsAt > 0) ends = seen[i].TurnEndsAt;
                    continue;
                }
            }
            turns.Add((seen[start].Owner, seen[i - 1].Time - seen[start].Time, kept));
            kept = i < seen.Count && seen[i].Owner == seen[start].Owner;
            start = i;
            if (i < seen.Count) ends = seen[i].TurnEndsAt;
        }
        return turns;
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void TwoPlayersNearTheBoss_TakeTurnsBeingChased(NetProfile network) {
        var (world, host, friend, boss) = Fight(network);
        var turns = Turns(Watch(world, host, friend, 130), host.Id, friend.Id);
        string story = string.Join(", ", turns.Select(t => $"{t.Owner}:{t.Seconds:F1}s{(t.Kept ? " (kept)" : "")}")) + "\n" + Describe(host, friend);

        // Nobody else ever runs it, and it is never left to run on its own.
        Assert.All(turns, t => Assert.Contains(t.Owner, new[] { host.Id, friend.Id }));
        Assert.True(turns.Count >= 4, story);
        // Whole turns (not cut by the watch) last 12 to 30 seconds, give or take the network.
        foreach (var turn in turns.Skip(1).Take(turns.Count - 2)) Assert.InRange(turn.Seconds, 11, 32);
        // A turn either goes to the other player, or is kept by the same one.
        for (int i = 1; i < turns.Count; i++) Assert.Equal(turns[i].Kept, turns[i - 1].Owner == turns[i].Owner);
        Assert.True(turns.Count(t => !t.Kept) >= 3, story);

        // Everyone shows who is chased: the player running it.
        world.Run(1);
        ushort owner = OwnerSeenBy(host, boss);
        var runner = owner == host.Id ? host : friend;
        var other = owner == host.Id ? friend : host;
        Assert.Equal(owner, runner.Enemy("BellBeast").Core!.Root.TargetId);
        Assert.True(world.RunUntil(() => other.Enemy("BellBeast").Core!.Root.RemoteTargetId == owner, 2), story);
    }

    [Fact]
    public void TurnLengthsVary_From12To30Seconds() {
        var (world, host, friend, _) = Fight(NetProfile.Lan);
        var whole = Turns(Watch(world, host, friend, 420), host.Id, friend.Id).Skip(1).SkipLast(1).Select(t => t.Seconds).ToList();
        Assert.True(whole.Count >= 12, string.Join(", ", whole));
        Assert.All(whole, s => Assert.InRange(s, 11, 32));
        Assert.Contains(whole, s => s < 17);
        Assert.Contains(whole, s => s > 25);
    }

    [Fact]
    public void WhenATurnEnds_TheBossSometimesKeepsChasingTheSamePlayer() {
        var (world, host, friend, _) = Fight(NetProfile.Lan);
        var turns = Turns(Watch(world, host, friend, 1000), host.Id, friend.Id).Skip(1).ToList();
        string story = string.Join(", ", turns.Select(t => $"{t.Owner}:{t.Seconds:F1}s{(t.Kept ? " (kept)" : "")}"));
        Assert.True(turns.Count >= 40, story);
        // About one turn in four is kept (25%), the rest go to the other player.
        double kept = turns.Count(t => t.Kept) / (double)turns.Count;
        Assert.InRange(kept, 0.10, 0.40);
        // Kept turns are whole new turns, not a short extension.
        foreach (var turn in turns.Where(t => t.Kept).SkipLast(1)) Assert.InRange(turn.Seconds, 11, 32);
        // Both players are chased about as often.
        double hostTime = turns.Where(t => t.Owner == host.Id).Sum(t => t.Seconds);
        double friendTime = turns.Where(t => t.Owner == friend.Id).Sum(t => t.Seconds);
        Assert.InRange(hostTime / (hostTime + friendTime), 0.3, 0.7);
    }

    [Fact]
    public void WithTurnsOff_TheBossStaysWithItsOwner() {
        var (world, host, friend, boss) = Fight(NetProfile.Lan, turns: false);
        var turns = Turns(Watch(world, host, friend, 45), host.Id, friend.Id);
        Assert.Single(turns);
        Assert.Equal(host.Id, turns[0].Owner);
    }

    [Fact]
    public void WhenTheOtherPlayerIsFarFromTheBoss_ItStaysWithItsOwner() {
        var (world, host, friend, boss) = Fight(NetProfile.Lan, friendAt: -20);
        var turns = Turns(Watch(world, host, friend, 45), host.Id, friend.Id);
        Assert.Single(turns);
        Assert.Equal(host.Id, turns[0].Owner);
        Assert.Equal(Protocol.ProtocolInfo.NoPlayer, boss.Core!.Root.TargetId);
    }

    [Fact]
    public void WhileTheOwnerIsHeld_TheTurnWaits() {
        var (world, host, friend, boss) = Fight(NetProfile.Lan);
        host.Hero.Grab();
        var held = Turns(Watch(world, host, friend, 35), host.Id, friend.Id);
        Assert.Single(held);
        Assert.Equal(host.Id, held[0].Owner);
        double waited = boss.Core!.Root.TurnEndsAt;
        Assert.True(waited < world.Now, "the turn was over during the hold");

        // Once free, the turn ends at once: the boss turns to the friend, or starts a new turn on the host.
        host.Hero.Release();
        Assert.True(world.RunUntil(() => OwnerSeenBy(host, boss) == friend.Id || boss.Core!.Root.TurnEndsAt > world.Now + 10, 3), Describe(host, friend));
    }
}

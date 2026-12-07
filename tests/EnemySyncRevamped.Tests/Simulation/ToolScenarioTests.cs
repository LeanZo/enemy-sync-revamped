using System;
using System.Linq;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Core.Client;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// Reported from play: a tool used by one player (pins, Pimpillo...) could not be seen by the others, and
/// neither could the poison it left on enemies.
/// </summary>
public class ToolScenarioTests {
    private const string Boss = "BellBeast";

    private static (SimWorld World, SimClient[] Players) ThreePlayers(NetProfile network, int seed = 1) {
        var world = new SimWorld(network, seed) { Settings = { ExtraEnemyHealthPerPlayer = 0 } };
        var players = new[] { world.AddClient(1, "Host", isHost: true), world.AddClient(2, "Friend"), world.AddClient(3, "Third") };
        Tough(players);
        var arena = BossArena();
        foreach (var player in players) player.EnterRoom(arena, 20);
        Assert.True(world.RunUntil(() => players.Count(p => p.Enemy(Boss).Core!.Role == GroupRole.Owner) == 1
                                         && players.Count(p => p.Enemy(Boss).Core!.Role == GroupRole.Puppet) == 2, 15), Describe(players));
        return (world, players);
    }

    private static SimTool Pin() => new() { X = 0, VX = 60, WallX = 18, Lifetime = 1.5 };

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void TeammatesSeeAThrownPinFlyHitAndVanish(NetProfile network) {
        for (int seed = 1; seed <= 20; seed++) {
            var (world, players) = ThreePlayers(network, seed);
            var thrower = players[seed % 3];
            thrower.Throw(Pin(), poisoned: true);
            world.Run(1.4);

            foreach (var other in players.Where(p => p != thrower)) {
                var copy = Assert.Single(other.ToolCopies);
                Assert.Equal(Fnv1a.Hash("Tool Pin"), copy.Prefab);
                Assert.Equal(thrower.Id, copy.Player);
                Assert.True(copy.Poisoned);
                // It flew there: one way, without jumping back, and it got stuck in the wall, not in the air.
                Assert.True(copy.Path.Zip(copy.Path.Skip(1), (a, b) => b - a).All(step => step >= 0), string.Join(" ", copy.Path));
                Assert.True(copy.Path.Count(x => x > 0.5f && x < 17.5f) >= 4, string.Join(" ", copy.Path));
                Assert.Equal(18, copy.X, 2);
                Assert.Equal((2, 18f), (copy.Looks.Last().Look, MathF.Round(copy.Looks.Last().X, 1)));
                Assert.False(copy.Removed);
            }
            Assert.Empty(thrower.ToolCopies);

            world.Run(ToolSync.CopyTimeout + 1);
            foreach (var other in players.Where(p => p != thrower)) {
                // Late packets never brought it back.
                Assert.True(Assert.Single(other.ToolCopies).Removed);
            }
        }
    }

    [Fact]
    public void ATeammateWhoArrivesLater_SeesWhatWasPlaced_UntilItsOwnerLeaves() {
        var world = new SimWorld(NetProfile.Bad);
        var host = world.AddClient(1, "Host", isHost: true);
        var friend = world.AddClient(2, "Friend");
        host.EnterRoom(BossArena(), 0);
        friend.EnterRoom(Bench(), 0);
        world.Run(1);
        host.Throw(new SimTool { Name = "Silk Snare", X = 7, Lifetime = 100 });
        world.Run(2);
        Assert.Empty(friend.ToolCopies);

        friend.EnterRoom(BossArena(), -2);
        world.Run(5);
        var copy = Assert.Single(friend.ToolCopies);
        Assert.Equal(7, copy.X);
        Assert.False(copy.Removed);

        host.EnterRoom(Bench(), 0);
        world.Run(0.5);
        Assert.True(copy.Removed);
    }

    [Fact]
    public void TeammatesHearATool_Once_AndOnlyInTheSameRoom() {
        var (world, players) = ThreePlayers(NetProfile.Lan);
        players[2].EnterRoom(Bench(), 0);
        world.Run(1);
        players[0].Sync.Tools.SendSound(Fnv1a.Hash("pin_hit"), 3, 4, 1.1f, 0.8f);
        world.Run(1);
        var heard = Assert.Single(players[1].ToolSounds);
        Assert.Equal((Fnv1a.Hash("pin_hit"), 3f, 4f, 1.1f, 0.8f), (heard.Clip, heard.X, heard.Y, heard.Pitch, heard.Volume));
        Assert.Empty(players[0].ToolSounds);
        Assert.Empty(players[2].ToolSounds);
    }

    [Fact]
    public void ManySoundsAtOnce_AreLimited() {
        var (world, players) = ThreePlayers(NetProfile.Lan);
        for (int frame = 0; frame < 120; frame++) {
            for (int i = 0; i < 5; i++) players[0].Sync.Tools.SendSound(1, 0, 0, 1, 1);
            world.Step();
        }
        world.Run(1);
        Assert.InRange(players[1].ToolSounds.Count, 40, 2 * ToolSync.SoundsPerSecond + ToolSync.SoundsAtOnce + 1);
    }

    [Fact]
    public void ManyFlyingTools_LeaveRoomForTheEnemies() {
        var (world, players) = ThreePlayers(NetProfile.Lan);
        var owner = players.Single(p => p.Enemy(Boss).Core!.Role == GroupRole.Owner);
        for (int i = 0; i < 40; i++) owner.Throw(new SimTool { X = i, VX = 3, Lifetime = 4 });
        int sent = world.Net.Sent;
        double worst = 0;
        double end = world.Now + 3.5;
        while (world.Now < end) {
            world.Step();
            foreach (var other in players.Where(p => p != owner)) worst = Math.Max(worst, Math.Abs(other.Enemy(Boss).X - owner.Enemy(Boss).X));
        }
        Assert.True(world.Net.LargestMessage < 1200, $"{world.Net.LargestMessage} bytes in one message");
        Assert.True(worst < 4, $"A copy of the boss was {worst:F1} away from it");
        Assert.All(players.Where(p => p != owner), p => Assert.Equal(40, p.ToolCopies.Count));
    }

    [Theory]
    [InlineData(0.02, 0)]
    [InlineData(0.12, 0.15)]
    public void PoisonShowsForEveryone_AndHurtsOnce(double latency, double loss) {
        // SSMP itself drops messages that arrive twice.
        var network = new NetProfile { Name = "Poison", Latency = latency, Jitter = latency / 2, ReliableLoss = loss, UnreliableLoss = loss };
        var (world, players) = ThreePlayers(network);
        foreach (var attacker in players) {
            // Gas: this player never hit the boss in any other way.
            foreach (var player in players) player.Brain.AutoTarget = false;
            world.Run(11);
            Assert.True(world.RunUntil(() => players.Count(p => p.Enemy(Boss).Core!.Role == GroupRole.Owner) == 1, 3), Describe(players));
            int hp = players.Single(p => p.Enemy(Boss).Core!.Role == GroupRole.Owner).Enemy(Boss).Hp;
            var shown = players.Select(p => p.Enemy(Boss).ShownPoison).ToArray();

            attacker.Enemy(Boss).GamePoison(ticks: 3, damage: 4);
            world.Run(6);

            foreach (var (player, before) in players.Zip(shown)) {
                Assert.Equal(player == attacker ? 0 : 3, player.Enemy(Boss).ShownPoison - before);
            }
            Assert.All(players, p => Assert.Equal(hp - 12, p.Enemy(Boss).Hp));
        }
    }
}

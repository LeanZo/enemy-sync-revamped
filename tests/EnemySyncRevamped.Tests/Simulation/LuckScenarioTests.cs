using System;
using System.Collections.Generic;
using System.Linq;
using EnemySyncRevamped.Protocol;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// Reported from play: the Skull Tyrant attacked Bone Bottom in one player's game and never in the
/// other's. The game rolls this separately for each player, and so it does for some rooms' enemies.
/// </summary>
public class LuckScenarioTests {
    private static RoomTemplate BoneBottom() => new() { Name = SimVisitor.HisRoom };

    private static (SimWorld World, SimClient[] Players) ThreePlayers(NetProfile network, int seed = 1) {
        var world = new SimWorld(network, seed);
        var players = new[] { world.AddClient(1, "Host", isHost: true), world.AddClient(2, "Friend"), world.AddClient(3, "Third") };
        foreach (var player in players) player.EnterRoom(Bench(), 0);
        Assert.True(world.RunUntil(() => players.All(p => p.Sync.Active), 15));
        return (world, players);
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void TheTyrantIsThereForEveryone_OrForNoOne(NetProfile network) {
        int withHim = 0;
        for (int seed = 1; seed <= 60; seed++) {
            var (world, players) = ThreePlayers(network, seed);
            for (int i = 0; i < 3; i++) {
                foreach (var player in players) {
                    player.Tyrant.Rest();
                    world.Run(world.Random.NextDouble());
                }
            }
            world.Run(3);
            foreach (var player in players) {
                player.EnterRoom(BoneBottom(), 0);
                world.Run(world.Random.NextDouble() * 2);
            }
            bool there = players[0].Tyrant.Visits.Single();
            Assert.All(players, p => Assert.Equal(there, p.Tyrant.Visits.Single()));
            if (there) withHim++;
        }
        // At least one of three lucky rolls: about two in three.
        Assert.InRange(withHim, 25, 55);
    }

    [Fact]
    public void OnceTheyBeatHim_HeStaysAway_AndWhoMissedItStillMeetsHim() {
        var (world, players) = ThreePlayers(NetProfile.Bad);
        players[0].Tyrant.Rest(lucky: true);
        world.Run(3);
        foreach (var player in players.Take(2)) player.EnterRoom(BoneBottom(), 0);
        foreach (var player in players.Take(2)) player.Tyrant.StartFight();
        world.Run(2);
        // One of them loses the fight, rests and comes back. He is still there.
        players[1].EnterRoom(Bench(), 0);
        players[1].Tyrant.Rest(lucky: false);
        players[1].EnterRoom(BoneBottom(), 0);
        Assert.Equal(new[] { true, true }, players[1].Tyrant.Visits);
        foreach (var player in players.Take(2)) player.Tyrant.Beat();
        world.Run(3);

        // The third player has only heard of him, so he does not turn up there alone.
        players[2].EnterRoom(BoneBottom(), 0);
        Assert.False(players[2].Tyrant.Visits.Single());
        players[2].EnterRoom(Bench(), 0);

        // Their own luck brings him later, and the winners do not have to fight him again.
        players[2].Tyrant.Rest(lucky: true);
        world.Run(3);
        foreach (var player in players) player.EnterRoom(BoneBottom(), 0);
        Assert.Equal(new[] { false, false, true }, players.Select(p => p.Tyrant.Visits.Last()));
    }

    [Fact]
    public void HeNeverComesBeforeTheFirstFight() {
        var (world, players) = ThreePlayers(NetProfile.Lan);
        players[1].Tyrant.FirstFightWon = false;
        players[0].Tyrant.Rest(lucky: true);
        world.Run(3);
        foreach (var player in players) player.EnterRoom(BoneBottom(), 0);
        Assert.Equal(new[] { true, false, true }, players.Select(p => p.Tyrant.Visits.Single()));
    }

    [Fact]
    public void PlayersDoNotKeepHimComingForEachOther() {
        var (world, players) = ThreePlayers(NetProfile.Bad);
        players[0].Tyrant.Rest(lucky: true);
        world.Run(3);
        Assert.All(players, p => Assert.True(p.Tyrant.Coming));
        // The player whose luck it was rests again, without luck. It is over for all of them.
        players[0].Tyrant.Rest(lucky: false);
        world.Run(3);
        Assert.All(players, p => Assert.False(p.Tyrant.Coming));
    }

    [Fact]
    public void WhenHisPlansChangeQuickly_TheLastNewsCounts() {
        for (int seed = 1; seed <= 40; seed++) {
            var (world, players) = ThreePlayers(NetProfile.Bad, seed);
            bool comes = false;
            for (int i = 0; i < 12; i++) {
                comes = !comes || seed % 2 == 0 && i == 11;
                players[0].Tyrant.Rest(lucky: comes);
                world.Run(0.05);
            }
            world.Run(4);
            Assert.All(players, p => Assert.Equal(comes, p.Tyrant.Coming));
        }
    }

    [Fact]
    public void WhoJoinsLater_LearnsThatHeComes() {
        var world = new SimWorld(NetProfile.Bad);
        var host = world.AddClient(1, "Host", isHost: true);
        host.EnterRoom(Bench(), 0);
        world.Run(2);
        host.Tyrant.Rest(lucky: true);
        world.Run(2);
        var friend = world.AddClient(2, "Friend");
        friend.EnterRoom(Bench(), 0);
        world.Run(3);
        Assert.True(friend.Tyrant.Coming);

        // Everyone else left: the host's luck is their own business again.
        world.Disconnect(host);
        world.Run(3);
        Assert.False(friend.Tyrant.Coming);
    }

    /// <summary>Like the game: something in the room picks one of its groups of enemies.</summary>
    private static int PickGroup(SimClient player, string what, int turn, int groups) {
        player.Sync.Random.BeginEntry(null, player.Sync.Luck.Seed(what, turn));
        int pick = player.GameRandomSource.Next(0, groups);
        player.Sync.Random.EndEntry();
        return pick;
    }

    [Fact]
    public void RoomsPickTheSameEnemiesForEveryone() {
        var groups = new HashSet<string>();
        for (int seed = 1; seed <= 10; seed++) {
            var (_, players) = ThreePlayers(NetProfile.Lan, seed);
            Assert.All(players, p => Assert.True(p.Sync.Luck.Active));
            var rooms = new List<int>();
            for (int room = 0; room < 8; room++) {
                for (int turn = 0; turn < 4; turn++) {
                    var picks = players.Select(p => PickGroup(p, "room" + room, turn, 5)).ToList();
                    Assert.Single(picks.Distinct());
                    rooms.Add(picks[0]);
                }
                // A script that does not like its pick tries again: it must not get the same one forever.
                Assert.True(Enumerable.Range(0, 300).Select(turn => PickGroup(players[0], "room" + room, turn, 5)).Distinct().Count() == 5);
            }
            groups.Add(string.Concat(rooms));
        }
        // Every session has its own luck.
        Assert.Equal(10, groups.Count);
    }

    [Fact]
    public void WithoutTheSetting_EveryGameHasItsOwnLuck() {
        var world = new SimWorld(NetProfile.Lan) { Settings = { RandomSync = false } };
        var host = world.AddClient(1, "Host", isHost: true);
        world.Run(1);
        Assert.True(host.Sync.Active);
        Assert.False(host.Sync.Luck.Active);
    }

    [Fact]
    public void PicksAreAsLikelyAsInTheGame() {
        var luck = new Core.Client.SharedLuck();
        var counts = new int[4];
        for (uint session = 1; session <= 6000; session++) {
            luck.Set(session * 2654435761u | 1);
            counts[luck.Pick("enemyGroupAnt04", 1, 3)]++;
        }
        Assert.Equal(0, counts[0]);
        Assert.All(counts.Skip(1), c => Assert.InRange(c, 1800, 2200));
    }
}

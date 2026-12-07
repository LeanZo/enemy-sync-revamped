using System;
using System.Collections.Generic;
using System.Linq;
using EnemySyncRevamped.Core.Client;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// Reported from play: in the Mist, the rooms behind each door were different for each player,
/// even with random sync on. The game links a maze room's doors with its general random numbers
/// each time the room loads, and picks room layouts with one shared sequence per room.
/// </summary>
public class MazeScenarioTests {
    private const string Start = "Dust_Maze_09_entrance";
    private static readonly string[] Rooms = Enumerable.Range(1, 8).Select(i => "Dust_Maze_0" + i).ToArray();
    private static readonly string[] Doors = { "left1", "left2", "right1", "top1", "bot1" };

    private static SimClient[] Players(int seed, bool randomSync = true) {
        var world = new SimWorld(NetProfile.Lan, seed) { Settings = { RandomSync = randomSync } };
        var players = new[] { world.AddClient(1, "Host", isHost: true), world.AddClient(2, "Friend") };
        foreach (var player in players) player.EnterRoom(Bench(), 0);
        Assert.True(world.RunUntil(() => players.All(p => p.Sync.Active), 15));
        return players;
    }

    /// <summary>One player's way through the maze, as the game saves it.</summary>
    private sealed class Walker {
        public readonly SimClient Player;
        public string Room = Start;
        public string? CameFrom, LeftBy, EnteredBy;

        public Walker(SimClient player) {
            Player = player;
        }

        public void Go((string Room, string Door) link, string door) {
            CameFrom = Room;
            LeftBy = door;
            Room = link.Room;
            EnteredBy = link.Door;
        }
    }

    private static string Opposite(string door) => door.StartsWith("left") ? "right1" : door.StartsWith("right") ? "left1" : door.StartsWith("top") ? "bot1" : "top1";

    private static void Shuffle<T>(IList<T> list, SimGameRandom random) {
        for (int i = list.Count - 1; i > 0; i--) {
            int j = random.Next(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    /// <summary>
    /// Like the game's MazeController.Activate with the mod's patch: the right door, then a room
    /// for each door, drawn from the game's random numbers. The way back always leads back.
    /// </summary>
    private static (Dictionary<string, (string Room, string Door)> Links, string Right) LinkDoors(Walker walker) {
        var random = walker.Player.GameRandomSource;
        uint seed = MazeLuck.Seed(walker.Player.Sync.Luck, walker.Room, walker.Room == Start, walker.CameFrom, walker.LeftBy, walker.EnteredBy);
        if (seed != 0) walker.Player.Sync.Random.BeginEntry(null, seed);
        try {
            var doors = Doors.ToList();
            int right = random.Next(0, doors.Count);
            Shuffle(doors, random);
            var links = new Dictionary<string, (string, string)>();
            foreach (string door in doors) {
                if (walker.Room != Start && door == walker.EnteredBy) {
                    links[door] = (walker.CameFrom!, walker.LeftBy!);
                    continue;
                }
                var rooms = Rooms.Where(r => r != walker.Room).ToList();
                Shuffle(rooms, random);
                links[door] = (rooms[0], Opposite(door));
            }
            while (doors[right] == walker.EnteredBy && walker.Room != Start) right = random.Next(0, doors.Count);
            return (links, doors[right]);
        } finally {
            if (seed != 0) walker.Player.Sync.Random.EndEntry();
        }
    }

    /// <summary>Everything else in a player's game that uses the same random numbers.</summary>
    private static void Elsewhere(SimClient player, Random amount) {
        for (int i = amount.Next(1, 20); i > 0; i--) player.GameRandomSource.NextUInt();
    }

    [Fact]
    public void PlayersWhoWalkTogether_SeeTheSameRoomsBehindEveryDoor() {
        for (int seed = 1; seed <= 20; seed++) {
            var players = Players(seed);
            var others = new Random(seed);
            var walkers = players.Select(p => new Walker(p)).ToArray();
            for (int step = 0; step < 12; step++) {
                foreach (var player in players) Elsewhere(player, others);
                var linked = walkers.Select(LinkDoors).ToArray();
                Assert.Equal(linked[0].Right, linked[1].Right);
                Assert.Equal(linked[0].Links.OrderBy(l => l.Key), linked[1].Links.OrderBy(l => l.Key));

                // Mostly the right door, sometimes another one or the way back.
                string door = others.Next(3) == 0 ? Doors[others.Next(Doors.Length)] : linked[0].Right;
                foreach (var (walker, links) in walkers.Zip(linked, (w, l) => (w, l.Links))) walker.Go(links[door], door);
            }
        }
    }

    [Fact]
    public void WhoFollowsLater_TheSameWay_SeesTheSameRooms() {
        var players = Players(5);
        var others = new Random(5);
        var first = new Walker(players[0]);
        var path = new List<(string Door, Dictionary<string, (string, string)> Links)>();
        for (int step = 0; step < 10; step++) {
            Elsewhere(players[0], others);
            var (links, right) = LinkDoors(first);
            path.Add((right, links));
            first.Go(links[right], right);
        }

        var later = new Walker(players[1]);
        foreach (var (door, links) in path) {
            Elsewhere(players[1], others);
            var (seen, _) = LinkDoors(later);
            Assert.Equal(links.OrderBy(l => l.Key), seen.OrderBy(l => l.Key));
            later.Go(seen[door], door);
        }
    }

    [Fact]
    public void AnOldWalkDoesNotChangeTheFirstRoom() {
        var players = Players(3);
        // The game clears the walk in the first room only after linking its doors: one player still
        // has the end of an older walk saved.
        var walkers = new[] {
            new Walker(players[0]) { CameFrom = "Dust_Maze_04", LeftBy = "left1", EnteredBy = "right1" },
            new Walker(players[1])
        };
        var linked = walkers.Select(LinkDoors).ToArray();
        Assert.Equal(linked[0].Right, linked[1].Right);
        Assert.Equal(linked[0].Links.OrderBy(l => l.Key), linked[1].Links.OrderBy(l => l.Key));
    }

    [Fact]
    public void TheMazeIsDifferentInEachSession_AndWithoutTheSetting_EachGameHasItsOwn() {
        var firstRooms = new HashSet<string>();
        for (int seed = 1; seed <= 10; seed++) {
            var walker = new Walker(Players(seed)[0]);
            var (links, _) = LinkDoors(walker);
            firstRooms.Add(string.Join(",", links.OrderBy(l => l.Key).Select(l => l.Value.Room)));
        }
        Assert.True(firstRooms.Count >= 8);

        var alone = Players(1, randomSync: false);
        Assert.Equal(0u, MazeLuck.Seed(alone[0].Sync.Luck, "Dust_Maze_01", false, Start, "right1", "left1"));
        Assert.Null(alone[0].Sync.SceneLuck.For(new object(), "Dust_Maze_01", "Level Set"));
    }

    /// <summary>Like the game: one object of a room picks one of its children.</summary>
    private static int Pick(SimClient player, object picker, string place, int children) {
        var random = player.Sync.SceneLuck.For(picker, "Dust_Maze_01", place);
        Assert.NotNull(random);
        return random!.Next(children);
    }

    [Fact]
    public void RoomLayouts_DoNotDependOnOrder_OrOnAnExtraPick() {
        for (int seed = 1; seed <= 10; seed++) {
            var players = Players(seed);
            // The same objects in each game (each game loads its own copy of the room).
            var traps = new[] { new object(), new object() };
            var wraiths = new[] { new object(), new object() };

            // The host's room sets its traps first. The friend's starts with the spawn points and
            // has one more trap (its counters are different).
            var hostTraps = Enumerable.Range(0, 3).Select(_ => Pick(players[0], traps[0], "Traps", 6)).ToList();
            var hostWraiths = Enumerable.Range(0, 4).Select(_ => Pick(players[0], wraiths[0], "Wraith Spawns", 6)).ToList();
            var friendWraiths = Enumerable.Range(0, 4).Select(_ => Pick(players[1], wraiths[1], "Wraith Spawns", 6)).ToList();
            var friendTraps = Enumerable.Range(0, 4).Select(_ => Pick(players[1], traps[1], "Traps", 6)).ToList();

            Assert.Equal(hostWraiths, friendWraiths);
            Assert.Equal(hostTraps, friendTraps.Take(3));
        }
    }

    [Fact]
    public void ARoomObjectThatPicksAgain_DoesNotGetTheSamePickForever() {
        var player = Players(2)[0];
        var picker = new object();
        var picks = Enumerable.Range(0, 300).Select(_ => Pick(player, picker, "Traps", 6)).Distinct().Count();
        Assert.Equal(6, picks);
        // Other places in the room pick on their own.
        var places = Enumerable.Range(0, 40).Select(i => Pick(player, new object(), "Level Set (" + i + ")", 6)).Distinct().Count();
        Assert.True(places >= 5);
    }
}

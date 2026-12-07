using EnemySyncRevamped.Core;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// Reported from play: when a Muckroach grabbed one player, the other player was sometimes pulled
/// to the grab, and once thrown and left stuck in the air. An enemy can change hands in the middle
/// of a grab (its runner pauses, goes down, walks off...): the copy that was only replaying the
/// grab then runs it for real, on its own player.
/// </summary>
public class GrabScenarioTests {
    private const string Roach = "Muckroach";

    private static RoomTemplate Room() => new() {
        Name = "Dust_02",
        Enemies = { new EnemySpec { Key = Roach, Kind = EnemyKind.Grunt, X = 30, Hp = 60, Grabs = true } }
    };

    /// <summary><paramref name="runner"/> runs the roach; the other player waits out of its reach.</summary>
    private static (SimWorld World, SimClient Runner, SimClient Other) Setup(NetProfile network, bool hostRuns) {
        var world = new SimWorld(network, 7);
        var host = world.AddClient(1, "Host", isHost: true);
        var friend = world.AddClient(2, "Friend");
        host.BenchRoom = friend.BenchRoom = Bench();
        Tough(host, friend);
        var (runner, other) = hostRuns ? (host, friend) : (friend, host);

        runner.EnterRoom(Room(), 18);
        Assert.True(world.RunUntil(() => runner.Enemy(Roach).Core!.Role == GroupRole.Owner, 10), Describe(host, friend));
        other.EnterRoom(Room(), 12);
        world.Run(1.0);
        Assert.Equal(GroupRole.Puppet, other.Enemy(Roach).Core!.Role);
        Assert.Equal("Idle", runner.Enemy(Roach).State);
        return (world, runner, other);
    }

    /// <summary>The runner walks up to the roach and is grabbed; the other copy replays the grab.</summary>
    private static void GrabRunner(SimWorld world, SimClient runner, SimClient other) {
        runner.Hero.Teleport(26, 0);
        Assert.True(world.RunUntil(() => runner.Hero.Grabbed && other.Enemy(Roach).State == "Grab", 6), Describe(runner, other));
        world.Run(0.2);
        Assert.True(runner.Hero.Grabbed);
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void WhenTheGrabChangesHands_TheOtherPlayerIsNotPulledIn(NetProfile network) {
        var (world, friend, host) = Setup(network, hostRuns: false);
        GrabRunner(world, friend, host);
        var copy = host.Enemy(Roach);
        Assert.Equal(0, copy.Carried);
        float x = host.Hero.X, y = host.Hero.Y;
        int health = host.Hero.Health;

        friend.Sync.ReleaseGroup(friend.Enemy(Roach).Core!.Root);

        // The host's copy takes over in the middle of the grab and finishes it.
        bool tookOverMidGrab = false;
        double end = world.Now + 3.0;
        while (world.Now < end) {
            world.Step();
            if (copy.Core!.Role == GroupRole.Owner && copy.State == "Grab") tookOverMidGrab = true;
            Assert.False(host.Hero.Grabbed, "the host was grabbed\n" + Describe(host, friend));
            Assert.True(host.Hero.X == x && host.Hero.Y == y,
                $"the host was pulled from ({x}, {y}) to ({host.Hero.X:F1}, {host.Hero.Y:F1})\n" + Describe(host, friend));
        }
        Assert.True(tookOverMidGrab, "the host's copy never took over during the grab\n" + Describe(host, friend));
        Assert.Equal(0, copy.Carried);
        Assert.Equal(health, host.Hero.Health);
        Assert.Equal(0, host.Count("thrown:" + Roach));

        // The friend is not left held by a grab nobody runs for them anymore.
        Assert.False(friend.Hero.Grabbed, Describe(host, friend));
        Assert.True(friend.Hero.Gravity && friend.Hero.Visible);

        // The roach the host now runs still grabs and throws the host for real.
        Assert.True(world.RunUntil(() => host.Hero.Grabbed, 10), Describe(host, friend));
        Assert.True(world.RunUntil(() => host.Count("thrown:" + Roach) == 1, 4), Describe(host, friend));
        Assert.False(host.Hero.Grabbed);
        Assert.Equal(health - 1, host.Hero.Health);
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void WhenTheGrabChangesHands_TheHeldPlayerIsLetGo(NetProfile network) {
        var (world, host, friend) = Setup(network, hostRuns: true);
        GrabRunner(world, host, friend);
        int health = host.Hero.Health;

        host.Sync.ReleaseGroup(host.Enemy(Roach).Core!.Root);

        // The friend's game finishes the grab on nobody: the host must not wait for it (or for
        // anything else the friend's game may never do) to get free.
        Assert.True(world.RunUntil(() => !host.Hero.Grabbed, 3), Describe(host, friend));
        Assert.True(host.Enemy(Roach).State == "Grab", "only let go once the friend's game ended the grab\n" + Describe(host, friend));
        Assert.True(host.Hero.Gravity && host.Hero.Visible && host.Hero.AcceptingInput);
        Assert.Equal(GroupRole.Owner, friend.Enemy(Roach).Core!.Role);

        world.Run(3);
        Assert.Equal(health, host.Hero.Health);
        Assert.Equal(0, host.Count("thrown:" + Roach));
        Assert.False(friend.Hero.Grabbed);
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void AGrabByTheRoachThisGameRuns_LastsUntilTheThrow(NetProfile network) {
        var (world, host, friend) = Setup(network, hostRuns: true);
        host.Hero.Teleport(26, 0);
        Assert.True(world.RunUntil(() => host.Hero.Grabbed, 6), Describe(host, friend));
        double grabbedAt = world.Now;
        int health = host.Hero.Health;

        Assert.True(world.RunUntil(() => !host.Hero.Grabbed, 4), Describe(host, friend));
        Assert.True(world.Now - grabbedAt >= 1.9, $"let go after {world.Now - grabbedAt:F2} s\n" + Describe(host, friend));
        Assert.Equal(1, host.Count("thrown:" + Roach));
        Assert.Equal(health - 1, host.Hero.Health);
        Assert.Equal(GroupRole.Owner, host.Enemy(Roach).Core!.Role);
        Assert.False(friend.Hero.Grabbed);
    }
}

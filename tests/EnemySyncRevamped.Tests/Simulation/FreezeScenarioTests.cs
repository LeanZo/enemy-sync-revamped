using System.Linq;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Protocol;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// The double Moss Mother fight froze for everyone. A busy room made messages so large that SSMP cut
/// them up, which can break a connection for good; and a frozen player kept the bosses frozen.
/// </summary>
public class FreezeScenarioTests {
    private const string Boss = "BellBeast";

    /// <summary>SSMP cuts messages over 1200 bytes. Its own data needs some of that.</summary>
    private const int Limit = 1000;

    private static int Dead(SimClient client) => client.Room!.Enemies.Values.Count(e => e.Core!.IsDeadNet);

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void Messages_AreNeverLargeEnoughToBeCut(NetProfile network) {
        var room = new RoomTemplate { Name = "Crowded" };
        for (int i = 0; i < 60; i++) room.Enemies.Add(new EnemySpec { Key = "ant" + i, Kind = EnemyKind.Grunt, X = 5 + i * 0.5f, Hp = 60 });
        var (world, host, friend) = TwoPlayers(network, room);
        Tough(host, friend);
        FightEverything(host, friend);
        world.Run(20);
        // Joining a room brings everything about it at once.
        friend.EnterRoom(Bench(), 0);
        world.Run(2);
        friend.EnterRoom(room, 0);
        world.Run(10);

        Assert.True(world.Net.LargestMessage <= Limit, $"{world.Net.LargestMessage} bytes in one message");
        Assert.True(Dead(host) > 0);
        Assert.Equal(Dead(host), Dead(friend));
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void WhenAPlayersGameFreezes_ItsTeammateKeepsFighting_AndItCatchesUp(NetProfile network) {
        var (world, host, friend) = TwoPlayers(network, BossArena());
        Tough(host, friend);
        friend.Brain.MoveTo = 26;
        Assert.True(world.RunUntil(() => friend.Enemy(Boss).Core!.Role == GroupRole.Owner, 15), Describe(host, friend));
        host.Brain.MoveTo = 26;
        world.Run(4);

        friend.Frozen = true;
        world.Run(5);
        int before = host.Enemy(Boss).Fsm.History.Count;
        world.Run(4);
        Assert.True(host.Enemy(Boss).Fsm.History.Count - before >= 2, "the boss froze with its owner\n" + Describe(host, friend));

        host.Brain.Target = Boss;
        Assert.True(world.RunUntil(() => host.Enemy(Boss).Dead, 60), Describe(host, friend));
        friend.Frozen = false;
        Assert.True(world.RunUntil(() => friend.Enemy(Boss).Dead, 5), Describe(host, friend));
    }
}

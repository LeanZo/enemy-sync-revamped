using EnemySyncRevamped.Core;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// Reported from play: while the Roachkeeper chased a player standing on a platform below it,
/// it ignored everyone else's hits, until that player came up to its level. It shrugs off nail
/// hits from below, and that check used the chased player's place for every hit.
/// </summary>
public class GuardScenarioTests {
    private const string Enemy = "Roachkeeper";

    /// <summary>The host runs the enemy; who stands on the ledge with it and who below is up to the test.</summary>
    private static (SimWorld World, SimClient Host, SimClient Friend, SimEnemy Copy) Setup(NetProfile network, bool hostBelow) {
        var room = new RoomTemplate {
            Name = "Dust_05",
            Enemies = { new EnemySpec { Key = Enemy, Kind = EnemyKind.Grunt, X = 30, Hp = 120, GuardsBelow = true, GroundY = 8 } }
        };
        var world = new SimWorld(network, 4);
        var host = world.AddClient(1, "Host", isHost: true);
        var friend = world.AddClient(2, "Friend");
        host.BenchRoom = friend.BenchRoom = Bench();
        Tough(host, friend);
        host.Hero.Floor = hostBelow ? 0 : 8;
        friend.Hero.Floor = hostBelow ? 8 : 0;

        host.EnterRoom(room, 29);
        host.Hero.Teleport(29, host.Hero.Floor);
        Assert.True(world.RunUntil(() => host.Enemy(Enemy).Core!.Role == GroupRole.Owner, 10), Describe(host, friend));
        friend.EnterRoom(room, 31);
        friend.Hero.Teleport(31, friend.Hero.Floor);
        world.Run(1.0);
        Assert.Equal(GroupRole.Puppet, friend.Enemy(Enemy).Core!.Role);
        return (world, host, friend, friend.Enemy(Enemy));
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void WhileItsRunnerIsBelowIt_APlayerAtItsLevelCanStillHurtIt(NetProfile network) {
        var (world, host, friend, copy) = Setup(network, hostBelow: true);
        var enemy = host.Enemy(Enemy);
        Assert.True(enemy.NailImmune, "the host stands below it");
        Assert.False(copy.NailImmune, "the friend stands at its level");

        friend.Brain.Target = Enemy;
        Assert.True(world.RunUntil(() => enemy.Dead, 40), $"it is at {enemy.Hp} for its runner\n" + Describe(host, friend));
        Assert.Equal(0, copy.BlockedHits);
        Assert.Equal(GroupRole.Owner, enemy.Core!.Role);
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void APlayerBelowItCannotHurtIt_EvenIfItsRunnerIsAtItsLevel(NetProfile network) {
        var (world, host, friend, copy) = Setup(network, hostBelow: false);
        var enemy = host.Enemy(Enemy);
        Assert.False(enemy.NailImmune);
        Assert.True(copy.NailImmune);

        friend.Brain.Target = Enemy;
        world.Run(8);
        Assert.True(copy.BlockedHits >= 5, Describe(host, friend));
        Assert.Equal(enemy.Spec.Hp, enemy.Hp);
        Assert.Equal(enemy.Spec.Hp, copy.Hp);

        // Once up on the ledge, the friend's hits land.
        friend.Hero.Floor = 8;
        friend.Hero.Teleport(friend.Hero.X, 8);
        Assert.True(world.RunUntil(() => enemy.Dead, 40), $"it is at {enemy.Hp} for its runner\n" + Describe(host, friend));
    }
}

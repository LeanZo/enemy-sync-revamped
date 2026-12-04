using System.Linq;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Protocol;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// Reported from play: for some player and enemy pairs, only the player who hit saw the enemy flash.
/// Those were the hits by the player whose game runs the enemy.
/// </summary>
public class HitEffectScenarioTests {
    private const string Boss = "BellBeast";

    private static (SimWorld World, SimClient[] Players) ThreePlayers(NetProfile network) {
        var world = new SimWorld(network);
        var players = new[] { world.AddClient(1, "Host", isHost: true), world.AddClient(2, "Friend"), world.AddClient(3, "Third") };
        Tough(players);
        var arena = BossArena();
        foreach (var player in players) player.EnterRoom(arena, 20);
        Assert.True(world.RunUntil(() => players.Count(p => p.Enemy(Boss).Core!.Role == GroupRole.Owner) == 1
                                         && players.Count(p => p.Enemy(Boss).Core!.Role == GroupRole.Puppet) == 2, 15), Describe(players));
        return (world, players);
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void EveryPlayerSeesEveryHit_WhoeverHits(NetProfile network) {
        var (world, players) = ThreePlayers(network);
        foreach (var attacker in players) {
            var before = players.Select(p => p.Enemy(Boss).Flashes).ToArray();
            for (int hit = 0; hit < 3; hit++) {
                attacker.Enemy(Boss).GameTakeDamage(5, 1f, heroHit: true);
                world.Run(0.4);
            }
            world.Run(2);
            var seen = players.Select((p, i) => p.Enemy(Boss).Flashes - before[i]).ToArray();
            // A repeated network message may show one hit twice, but never hides one.
            Assert.True(seen.All(n => network == NetProfile.Lan ? n == 3 : n >= 3), $"{attacker} hit 3 times, seen: {string.Join(", ", seen)}\n" + Describe(players));
        }
    }

    [Fact]
    public void SeeingATeammatesHit_DoesNotMakeThisPlayersCopyReact() {
        var (world, players) = ThreePlayers(NetProfile.Lan);
        world.Run(3);
        var copy = players.First(p => p.Enemy(Boss).Core!.Role == GroupRole.Puppet).Enemy(Boss);
        copy.FlashEvent = "ALERT";
        copy.Fsm.Slot.RefusedEvent = null;
        int flashes = copy.Flashes;

        copy.Client.Sync.OnHitEffect(new HitEffectPacket { EntityId = copy.Core!.Id, GroupId = copy.Core.Root.Id });

        // Otherwise it would ask to take the enemy over, and replay the event after doing so.
        Assert.Equal(flashes + 1, copy.Flashes);
        Assert.Null(copy.Fsm.Slot.RefusedEvent);
    }
}

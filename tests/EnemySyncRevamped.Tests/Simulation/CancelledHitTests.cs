using EnemySyncRevamped.Core;
using EnemySyncRevamped.Core.Client;
using EnemySyncRevamped.Protocol;
using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// Reported from play: a player downed by the sand worms of the Sands of Karak was revived with the
/// camera stuck where they went down, until the next room. The cocoon cancels the lethal hit, so
/// what the game does after such a hit never happens: freeing the camera, starting the hazard
/// again, clearing the salt. And where the game does bring the hero back itself, the cocoon must not
/// get in its way.
/// </summary>
public class CancelledHitTests {
    private static void Revive(SimWorld world, SimClient host, SimClient friend) {
        host.Brain.Revive = friend;
        Assert.True(world.RunUntil(() => !friend.Cocoon.IsDown, 15), Describe(host, friend));
        host.Brain.Revive = null;
    }

    private static void AssertUpAndWell(SimClient friend) {
        Assert.False(friend.Cocoon.IsDown);
        Assert.False(friend.Hero.Dead);
        Assert.False(friend.Hero.CameraHeld, "the camera stayed behind");
        Assert.True(friend.Hero.Visible && friend.Hero.AcceptingInput && !friend.Hero.Frozen && !friend.Hero.CocoonVisible);
    }

    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void DraggedAwayByAWorm_TheCameraFollowsAgain_WhileDownAndAfterTheRevive(NetProfile network) {
        var (world, host, friend) = TwoPlayers(network, Bench());
        friend.Hero.SetHealth(1);

        friend.Hero.DraggedAway();
        world.Run(0.3);
        Assert.True(friend.Cocoon.IsCocooned);
        Assert.True(friend.Hero.CameraHeld, "the worm is still dragging: nothing to test otherwise");
        world.Run(0.7);

        // Still down: the player can watch their friend come, and the hazard is not stuck.
        Assert.True(friend.Cocoon.IsCocooned);
        Assert.False(friend.Hero.CameraHeld, "the camera stayed behind while down");
        Assert.False(friend.Hero.HazardWaiting, "the hazard stopped for good");

        Revive(world, host, friend);
        AssertUpAndWell(friend);
    }

    /// <summary>The bite and the hazard hit in the same frame, before the cocoon exists.</summary>
    [Fact]
    public void AHazardHitRightAfterTheLethalOne_StillMovesTheCocoonToSafety() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        world.Run(0.2);
        float safe = friend.Hero.X;
        friend.Hero.SetHealth(1);
        friend.Hero.InHazard = true;
        friend.Hero.Teleport(safe + 9, 0);

        friend.Hero.DraggedAway(seconds: 0);
        world.Run(0.1);

        Assert.True(friend.Cocoon.IsLocked);
        Assert.Equal(safe, friend.Hero.X);
        Assert.False(friend.Hero.CameraHeld);
        Assert.False(friend.Hero.HazardWaiting);
    }

    /// <summary>The Swamp Barnacle takes the camera too, but deals no hazard hit.</summary>
    [Fact]
    public void ACameraTakenByAnEnemy_IsGivenBackByTheRevive() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.SetHealth(1);
        friend.Hero.CameraHeld = true;
        friend.Hero.TakeQuickDamage(1);
        world.Run(0.5);
        Assert.True(friend.Cocoon.IsCocooned && friend.Hero.CameraHeld);

        Revive(world, host, friend);
        AssertUpAndWell(friend);
    }

    [Fact]
    public void AHazardThatWaitsForTheHero_WorksAgain() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.SetHealth(1);
        friend.Hero.Grind();
        Assert.True(friend.Hero.HazardWaiting);
        world.Run(0.1);

        Assert.True(friend.Cocoon.IsLocked);
        Assert.False(friend.Hero.HazardWaiting, "the hazard stopped for good");
    }

    /// <summary>
    /// Hit by a mob and knocked onto spikes while still flashing: the game lets that hit through and
    /// brings the hero back. The cocoon waits for it, and then appears.
    /// </summary>
    [Theory]
    [MemberData(nameof(Networks), MemberType = typeof(Scenarios))]
    public void SpikesRightAfterAHit_TheGameBringsTheHeroBack_ThenTheCocoonAppears(NetProfile network) {
        var (world, host, friend) = TwoPlayers(network, Bench());
        friend.Hero.SetHealth(2);
        friend.Hero.TakeDamage(1);
        Assert.Equal(1, friend.Hero.Health);
        friend.Hero.TakeDamage(1, terrainHazard: true);
        Assert.True(friend.Hero.InGameScene);

        world.Run(1.8);
        Assert.True(friend.Hero.InGameScene);
        Assert.False(friend.Cocoon.IsCocooned);
        world.Run(0.4);
        Assert.False(friend.Hero.InGameScene);
        Assert.True(friend.Cocoon.IsCocooned, "the lethal hit was forgotten");
        Assert.Equal(0, friend.Hero.SceneDisturbed);
        Assert.False(friend.Hero.CameraHeld);

        Assert.True(world.RunUntil(() => host.Statuses.TryGetCocoon(friend.Id, out _, out _), 3));
        Revive(world, host, friend);
        AssertUpAndWell(friend);
    }

    /// <summary>
    /// The Blue Angel's grab: the boss must see its scene through on the game that runs it, or it waits
    /// for the end of the grab forever.
    /// </summary>
    [Fact]
    public void ABossScene_RunsToItsEnd_BeforeTheBossChangesHands() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, BossArena());
        Tough(host, friend);
        host.Brain.MoveTo = 24;
        friend.Brain.MoveTo = 14;
        Assert.True(world.RunUntil(() => host.Enemy("BellBeast").Core!.Role == GroupRole.Owner && host.Enemy("BellBeast").State != "Sleep", 10),
            Describe(host, friend));

        host.Hero.SetHealth(1);
        host.Hero.StartScene();
        host.Hero.TakeQuickDamage(3);
        world.Run(1.5);
        Assert.True(host.Cocoon.IsDown);
        Assert.False(host.Cocoon.IsCocooned, "the cocoon broke into the scene");
        Assert.Equal(GroupRole.Owner, host.Enemy("BellBeast").Core!.Role);
        Assert.Equal(0, host.Hero.SceneDisturbed);

        host.Hero.EndScene();
        world.Run(0.1);
        Assert.True(host.Cocoon.IsCocooned);
        friend.Brain.MoveTo = 26;
        Assert.True(world.RunUntil(() => friend.Enemy("BellBeast").Core!.Role == GroupRole.Owner, 5), Describe(host, friend));
    }

    /// <summary>A deadly current reaches the cocoon: the game washes it back, and it settles there.</summary>
    [Fact]
    public void ACurrentThatTakesTheCocoon_IsNotFought() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.Teleport(9, 0);
        friend.Hero.SetHealth(1);
        friend.Hero.TakeDamage(1);
        world.Run(0.2);
        Assert.True(friend.Cocoon.IsLocked);

        friend.GiveUpHeld = true;
        friend.Hero.ReturnFromHazard();
        world.Run(1.0);
        friend.Hero.TakeDamage(1, terrainHazard: true); // still in the water
        world.Run(0.9);
        Assert.True(friend.Cocoon.IsCocooned && friend.Hero.InGameScene);
        Assert.False(friend.Hero.Frozen);
        Assert.Equal(0, friend.Hero.SceneDisturbed);
        friend.GiveUpHeld = false;

        world.Run(0.3);
        Assert.True(friend.Cocoon.IsLocked && friend.Hero.Frozen);
        Assert.Equal(0, friend.Hero.X);
        Revive(world, host, friend);
        AssertUpAndWell(friend);
    }

    [Fact]
    public void ACocoonBrokenDuringTheGamesOwnReturn_RevivesWhenItEnds() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.SetHealth(1);
        friend.Hero.TakeDamage(1);
        world.Run(0.2);
        friend.Hero.ReturnFromHazard();
        friend.Cocoon.OnStrike(new CocoonHitPacket { TargetPlayerId = friend.Id, Damage = 999 });
        world.Run(1.0);
        Assert.True(friend.Cocoon.IsCocooned, "revived in the middle of the game's own return");
        Assert.Equal(0, friend.Hero.SceneDisturbed);

        world.Run(1.2);
        AssertUpAndWell(friend);
    }

    /// <summary>A scene that never ends must not keep the player out of the cocoon (or the revive) forever, twice in a row.</summary>
    [Fact]
    public void ASceneThatNeverEnds_IsNotWaitedForForever() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        for (int round = 0; round < 2; round++) {
            friend.Hero.SetHealth(1);
            friend.Hero.InvulnerableUntil = -1;
            friend.Hero.StartScene();
            friend.Hero.TakeQuickDamage(1);
            world.Run(CocoonCore.GameSceneLimit - 1);
            Assert.False(friend.Cocoon.IsCocooned);
            world.Run(1.5);
            Assert.True(friend.Cocoon.IsCocooned);
            Revive(world, host, friend);
            AssertUpAndWell(friend);
            friend.Hero.EndScene();
            world.Run(3);
        }
    }

    /// <summary>Since game 1.1: full salt takes all the health, every frame, until the game clears it.</summary>
    [Fact]
    public void DownedBySaltWater_TheRevivedPlayerIsNotDownedAgainAtOnce() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.InSaltWater = true;
        Assert.True(world.RunUntil(() => friend.Cocoon.IsCocooned, 4), Describe(host, friend));
        // Down for longer than the salt takes to fill up.
        world.Run(3);
        Assert.True(friend.Hero.Salt < 0.1f, "the salt kept building up on the downed player");

        Revive(world, host, friend);
        world.Run(1);
        Assert.False(friend.Cocoon.IsDown, "down again right after the revive");
        friend.Hero.InSaltWater = false;
        AssertUpAndWell(friend);
    }

    /// <summary>Enemies ask before a killing move whether it kills; the answer must match what the cocoon will do.</summary>
    [Fact]
    public void WhetherTheCocoonWouldCatchADeath_IsKnownBeforehand() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        Assert.True(friend.Cocoon.CatchesDeath);

        friend.Hero.MaskEquipped = true;
        Assert.False(friend.Cocoon.CatchesDeath); // the mask catches it
        friend.Hero.MaskEquipped = false;

        friend.Hero.SetHealth(1);
        friend.Hero.TakeDamage(1);
        world.Run(0.2);
        Assert.True(friend.Cocoon.CatchesDeath);
        Assert.True(world.RunUntil(() => host.Statuses.TryGetCocoon(friend.Id, out _, out _), 2));
        Assert.False(host.Cocoon.CatchesDeath); // nobody left to revive the host

        // Whoever is down already cannot be killed by a hit, even with no friend left in the room.
        host.EnterRoom(HuntersMarch(), 0);
        Assert.Equal(0, friend.OtherStandingPlayers);
        Assert.True(friend.Cocoon.IsCocooned && friend.Cocoon.CatchesDeath);
    }

    /// <summary>The room changes while the lethal hit still waits: nothing of the hero was touched, so nothing is undone.</summary>
    [Fact]
    public void LeavingTheRoomBeforeTheCocoonAppears_LeavesTheHeroToTheGame() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.SetHealth(1);
        friend.Hero.StartScene();
        friend.Hero.TakeQuickDamage(1);
        world.Run(0.2);
        Assert.True(friend.Cocoon.IsDown && !friend.Cocoon.IsCocooned);

        friend.Hero.CameraHeld = true;
        friend.Cocoon.ForceReset("disconnected", regainControl: true);
        Assert.False(friend.Cocoon.IsDown);
        Assert.True(friend.Hero.CameraHeld, "the scene's camera was taken away");
        world.Run(0.5);
        Assert.False(friend.Cocoon.IsDown);
    }
}

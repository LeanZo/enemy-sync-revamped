using Xunit;
using static EnemySyncRevamped.Tests.Simulation.Scenarios;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>
/// Reported from play: the Fractured Mask never saved anyone. A lethal hit made a cocoon before the
/// game could break the mask. Also, Hornet sometimes stayed invisible for a while after a revive.
/// </summary>
public class MaskScenarioTests {
    [Fact]
    public void TheMaskSavesFromALethalHit_InsteadOfACocoon() {
        var (world, _, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.MaskEquipped = true;
        friend.Hero.SetHealth(2);

        friend.Hero.TakeDamage(3);
        world.Run(0.2);

        Assert.False(friend.Cocoon.IsDown);
        Assert.False(friend.Hero.Dead);
        Assert.Equal(1, friend.Hero.Health);
        Assert.Equal(0, friend.Hero.MaskLeft);
    }

    [Fact]
    public void AGrabsLethalBite_AlsoBreaksTheMask_AndNeverMakesACocoon() {
        var (world, _, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.MaskEquipped = true;
        friend.Hero.SetHealth(1);

        // Hits in the middle of a chain leave 1 health without breaking the mask; the last one breaks it.
        friend.Hero.TakeQuickDamage(2, allowMaskBreak: false);
        friend.Hero.TakeQuickDamage(2, allowMaskBreak: false);
        world.Run(0.1);
        Assert.False(friend.Cocoon.IsDown);
        Assert.Equal(1, friend.Hero.MaskLeft);
        friend.Hero.TakeQuickDamage(2, allowMaskBreak: true);
        world.Run(0.2);

        Assert.False(friend.Cocoon.IsDown);
        Assert.Equal(1, friend.Hero.Health);
        Assert.Equal(0, friend.Hero.MaskLeft);
    }

    [Fact]
    public void ABrokenMask_NoLongerSaves_AndARevive_DoesNotRepairIt() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.MaskEquipped = true;
        friend.Hero.SetHealth(1);
        friend.Hero.TakeDamage(1);
        world.Run(1.5);
        Assert.Equal(0, friend.Hero.MaskLeft);
        Assert.False(friend.Cocoon.IsDown);

        // The next lethal hit downs the player as usual.
        friend.Hero.TakeDamage(1);
        world.Run(0.2);
        Assert.True(friend.Cocoon.IsCocooned);

        host.Brain.Revive = friend;
        Assert.True(world.RunUntil(() => !friend.Cocoon.IsDown, 10), Describe(host, friend));
        world.Run(1);
        Assert.Equal(0, friend.Hero.MaskLeft);

        // Only a bench (or a real death) repairs it.
        friend.Hero.Rest();
        Assert.Equal(1, friend.Hero.MaskLeft);
    }

    [Fact]
    public void WithoutTheMask_ALethalHitStillMakesACocoon() {
        var (world, _, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.SetHealth(2);
        friend.Hero.TakeDamage(3);
        world.Run(0.2);
        Assert.True(friend.Cocoon.IsCocooned);
        Assert.Equal(2, friend.Hero.Health);
    }

    [Fact]
    public void DownedWhileGrabbed_TheRevivedHeroIsVisible_AndFallsNormally() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.SetHealth(1);

        // An enemy grabs the player (the game hides them and turns gravity off), and its bite is lethal.
        friend.Hero.Grab();
        friend.Hero.TakeQuickDamage(1);
        world.Run(0.2);
        Assert.True(friend.Cocoon.IsCocooned);
        Assert.False(friend.Hero.Visible);

        // The enemy never lets go: it was handed to the teammate when the player went down.
        host.Brain.Revive = friend;
        Assert.True(world.RunUntil(() => !friend.Cocoon.IsDown, 10), Describe(host, friend));
        world.Run(0.1);

        Assert.True(friend.Hero.Visible);
        Assert.True(friend.Hero.Gravity);
        Assert.False(friend.Hero.AnimationStopped);
        Assert.True(friend.Hero.AcceptingInput);
    }

    [Fact]
    public void DownedWhileGrabbedInTheAir_TheCocoonFallsToTheGround() {
        var (world, _, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.SetHealth(1);
        friend.Hero.Teleport(0, 4);
        friend.Hero.Grab();
        friend.Hero.TakeQuickDamage(1);
        world.Run(0.8);

        // It falls and settles on its own, well before the time limit that would move it to safe ground.
        Assert.True(friend.Cocoon.IsLocked);
        Assert.True(friend.Hero.OnGround);
    }

    [Fact]
    public void HiddenByTheGameWhenDowned_TheRevivedHeroIsVisible() {
        var (world, host, friend) = TwoPlayers(NetProfile.Lan, Bench());
        friend.Hero.SetHealth(1);
        friend.Hero.HideByGame();
        friend.Hero.TakeDamage(1);
        world.Run(0.2);
        Assert.True(friend.Cocoon.IsCocooned);

        host.Brain.Revive = friend;
        Assert.True(world.RunUntil(() => !friend.Cocoon.IsDown, 10), Describe(host, friend));
        world.Run(0.1);
        Assert.True(friend.Hero.Visible);
    }
}

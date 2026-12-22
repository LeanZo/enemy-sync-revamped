using EnemySyncRevamped.Core;
using Xunit;

namespace EnemySyncRevamped.Tests;

/// <summary>The scripts are the game's own (Silksong 1.1.33404): state names and the events they leave on.</summary>
public class HazardWaitsTests {
    [Theory]
    // The Understore's grinders.
    [InlineData("Hazard Hit", "HAZARD RELOAD", "HAZARD RELOAD")]
    // The void tendrils of the Abyss.
    [InlineData("Hazard Hit", "HAZARD RESPAWNED", "FINISHED", "HAZARD RESPAWNED")]
    [InlineData("Hazard Wait", "HAZARD RESPAWNED", "HAZARD RESPAWNED")]
    // The spikes at the end of the Coral Tower.
    [InlineData("Spike Wave Pause", "HAZARD FADE", "FINISHED", "HAZARD FADE")]
    [InlineData("Kill Spikes Wave D", "HAZARD FADE", "HAZARD FADE")]
    public void AWaitingHazard_GetsTheEventItWaitsFor(string state, string expected, params string[] exits) {
        Assert.Equal(expected, HazardWaits.SignalFor(state, exits));
    }

    [Theory]
    // The same grinder while it moves, and the sand worms, whose script goes on by itself.
    [InlineData("Smash D", "COLLIDE")]
    [InlineData("Hazard Hit", "FINISHED")]
    // Enemies that wait to come back after falling into a hazard: the hero's return means nothing here.
    [InlineData("Wait For Hazard", "HAZARD RELOAD")]
    [InlineData("Lava Death", "HAZARD RESPAWNED")]
    [InlineData(null, "HAZARD RELOAD")]
    public void AnythingElse_IsLeftAlone(string? state, params string[] exits) {
        Assert.Null(HazardWaits.SignalFor(state, exits));
    }
}

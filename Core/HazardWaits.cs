using System.Collections.Generic;

namespace EnemySyncRevamped.Core;

/// <summary>
/// Hazards whose script hits the hero and then waits for the game to bring the hero back before it
/// goes on. When the cocoon cancels that hit the game never brings the hero back, so the hazard
/// would stay stopped until the room is loaded again.
///
/// Taken from the scripts of game 1.1.33404: the Understore's grinders ("Hazard Hit"), the void
/// tendrils of the Abyss ("Hazard Hit", "Hazard Wait") and the spikes that close in at the end of
/// the Coral Tower ("Spike Wave Pause", "Kill Spikes Wave A" to "D").
/// </summary>
public static class HazardWaits {
    // In the order the game announces them on a hazard respawn.
    private static readonly string[] Signals = { "HAZARD FADE", "HAZARD RELOAD", "HAZARD RESPAWNED" };

    /// <summary>
    /// The event that ends the wait of a script in <paramref name="state"/>, which leaves that state
    /// on the events <paramref name="exits"/>. Null if the script is not one of those, or not waiting.
    /// </summary>
    public static string? SignalFor(string? state, IEnumerable<string?> exits) {
        if (!Waits(state)) return null;
        var known = new HashSet<string?>(exits);
        foreach (string signal in Signals) {
            if (known.Contains(signal)) return signal;
        }
        return null;
    }

    private static bool Waits(string? state) {
        return state is "Hazard Hit" or "Hazard Wait" or "Spike Wave Pause"
               || (state != null && state.StartsWith("Kill Spikes Wave", System.StringComparison.Ordinal));
    }
}

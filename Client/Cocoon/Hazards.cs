using System;
using System.Linq;
using System.Reflection;
using EnemySyncRevamped.Core;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>Hazards that hit the hero and then stop until the game brings the hero back (see <see cref="HazardWaits"/>).</summary>
internal static class Hazards {
    // Private in the game: called by reflection.
    private static readonly Lazy<MethodInfo?> CogHeroBack = new(() => GameCalls.WithOptionalRest(typeof(CogMultiHitter), "OnHeroHazardRespawn"));

    /// <summary>
    /// The hit was cancelled and the hero moved away: what was waiting works again.
    /// <paramref name="source"/> is what dealt the hit.
    /// </summary>
    public static void End(GameObject? source) {
        // A copy of the list: a script that goes on can switch others on or off.
        foreach (var fsm in PlayMakerFSM.FsmList.ToArray()) {
            if (fsm == null || !fsm.isActiveAndEnabled) continue;
            var state = fsm.Fsm?.ActiveState;
            if (state?.Transitions == null) continue;
            string? signal = HazardWaits.SignalFor(state.Name, state.Transitions.Select(t => t.EventName));
            if (signal != null) fsm.SendEvent(signal);
        }

        var cog = source != null ? source.GetComponent<CogMultiHitter>() : null;
        if (cog != null) StartCog(cog);
    }

    /// <summary>A cog stops turning when it catches the hero, until the hero is back from the hazard.</summary>
    internal static void StartCog(CogMultiHitter cog) => CogHeroBack.Value?.Invoke(cog, Array.Empty<object>());
}

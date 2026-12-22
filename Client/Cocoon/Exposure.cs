using System;
using System.Reflection;
using EnemySyncRevamped.Core;

namespace EnemySyncRevamped.Client;

/// <summary>What builds up on the hero in some places until it hurts: the cold, and since game 1.1 salt water.</summary>
internal static class Exposure {
    // Only in game 1.1 and later: found by name.
    private static readonly Lazy<MethodInfo?> ResetSalt = new(() => GameCalls.WithOptionalRest(typeof(HeroController), "ResetSaltEffect"));

    /// <summary>
    /// Full salt takes all the health at once, and the game only clears it when the hero dies or
    /// comes back from a hazard. A player caught by the cocoon would go down again right after every
    /// revive. The cold does the same more slowly.
    /// </summary>
    public static void Clear(HeroController? hero) {
        if (hero == null) return;
        hero.SetFrostAmount(0f);
        ResetSalt.Value?.Invoke(hero, Array.Empty<object>());
    }
}

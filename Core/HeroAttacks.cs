using System;

namespace EnemySyncRevamped.Core;

/// <summary>
/// How the game's enemies hurt and hold the hero, beyond a normal touch.
///
/// Strong hits (double damage, stuns, zaps...) come from one shared hitbox FSM, used by hundreds
/// of attacks. It only checks whether the hero touches it, tells the enemy it connected, and tells
/// the hero's own "wound" FSM to start the hit. Grabs and roars also start in that hero FSM.
/// </summary>
public static class HeroAttacks {
    /// <summary>The template of the shared strong-hit hitbox.</summary>
    private const string StrongHitTemplate = "hornet_multi_wounder";

    /// <summary>The hero's FSM that plays strong hits, grabs and roar stuns.</summary>
    public const string HeroWoundFsm = "Roar and Wound States";

    /// <summary>
    /// A strong-hit hitbox runs by itself on every screen and is never mirrored: each player is hit
    /// when the attack touches them on their own screen, and only then.
    /// </summary>
    public static bool IsStrongHitbox(string? templateName) => templateName == StrongHitTemplate;

    /// <summary>
    /// The strong-hit hitbox telling its enemy that it touched the local hero. A copy ignores it and
    /// must not act on it later either: by then the hero is not being hit anymore.
    /// </summary>
    public static bool IsHitReport(string? eventName) => eventName is "MULTI HIT CONNECT" or "CANCEL MULTI HIT";

    /// <summary>A PlayMaker action that hurts the hero directly, by its type name (every version of DamageHeroDirectly).</summary>
    public static bool IsDirectHeroDamage(string typeName) => typeName.StartsWith("DamageHeroDirectly", StringComparison.Ordinal);

    /// <summary>An event that makes the hero's FSM hold the hero in a grab.</summary>
    public static bool IsGrab(string? eventName) => eventName is "HERO GRAB" or "HERO GRAB VULNERABLE";

    /// <summary>The states of <see cref="HeroWoundFsm"/> that hold the hero in a grab.</summary>
    public static bool IsHeldState(string? state) => state is "Hero Grab" or "Hero Grab Invuln";

    /// <summary><see cref="HeroWoundFsm"/> is not doing anything to the hero.</summary>
    public static bool IsIdleState(string? state) => string.IsNullOrEmpty(state) || state == "Idle";

    /// <summary>
    /// The state in which the Swamp Barnacle, chewing on the hero, asks whether the next bite kills.
    /// If so it plays the kill, which has no way out: it counts on the hero being dead. (The other
    /// enemies that ask this let the hero go, or have a way out.)
    /// </summary>
    public static bool IsLastBite(string? state) => state == "Chew Damage";

    /// <summary>An event that starts a strong hit, a grab or a stun in <see cref="HeroWoundFsm"/> (not one that ends it).</summary>
    public static bool TakesHero(string? eventName) {
        if (eventName == null) return false;
        // BONK BACK (game 1.1): knocked back off a boss's shield.
        if (eventName is "HERO GRAB" or "HERO GRAB VULNERABLE" or "WOUND START" or "BONK BACK") return true;
        if (eventName.StartsWith("ROAR ENTER", StringComparison.Ordinal)) return true;
        if (eventName.StartsWith("ROAR BURST ENTER", StringComparison.Ordinal)) return true;
        return eventName.StartsWith("MULTI ", StringComparison.Ordinal) && eventName != "MULTI HIT RELEASE";
    }

    /// <summary>
    /// An event an enemy's grab sends to the hero's other FSMs, which cancels what the hero is doing
    /// (a heal, an attack, a parry). Since game 1.1 more grabs use it.
    /// </summary>
    public static bool InterruptsHero(string? eventName) => eventName is "HERO DAMAGED" or "HERO GRAB BREAK" or "PARRIED";
}

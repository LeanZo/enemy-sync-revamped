using System.Collections.Generic;

namespace EnemySyncRevamped.Core;

/// <summary>
/// Some enemies shrug off nail hits from a player standing below them (the Roachkeeper, the Skull
/// King, the white Cloverstag). A small FSM of their own checks where the hero is and turns the
/// enemy's nail immunity on and off. Each game only knows its own hero, so this check belongs to
/// each player:
///  - The FSM runs in every game for its own player, instead of copying the owner's.
///  - A hit the attacker's own game blocks this way is not sent to the owner.
///  - The owner does not block a teammate's hit because of where the owner stands.
/// Before, the owner's check decided for everyone: while the chased player stood below, nobody
/// could hurt the enemy.
/// </summary>
public static class HeroGuards {
    /// <summary>The game's call that turns nail immunity on or off.</summary>
    public const string ImmunityCall = "SetImmuneToNailAttacks";

    /// <summary>Actions that only look: at the hero, at ranges, at the enemy's own place; or wait.</summary>
    private static readonly HashSet<string> Looking = new() {
        "CheckTargetDirection", "CheckAlertRange", "CheckAlertRangeByName", "CheckAlertRangeByNameV2", "FindAlertRange", "GetParent",
        "GetPosition", "GetPosition2D", "FloatTestToBool", "BoolTest", "BoolTestMulti", "FloatCompare", "Wait"
    };

    /// <summary>Of those, the ones that check where the hero is. The V2 range check came with game 1.1.</summary>
    private static readonly HashSet<string> LooksAtHero = new() { "CheckTargetDirection", "CheckAlertRange", "CheckAlertRangeByName", "CheckAlertRangeByNameV2" };

    /// <summary>
    /// An FSM that does nothing but turn nail immunity on and off by where the hero is.
    /// </summary>
    /// <param name="actions">Every action of every state: its type name, and for "SendMessage" the function it calls.</param>
    public static bool IsHeroGuard(IEnumerable<(string Action, string? Call)> actions) {
        bool toggles = false;
        bool looks = false;
        foreach (var (action, call) in actions) {
            if (action == "SendMessage") {
                if (call != ImmunityCall) return false;
                toggles = true;
            } else if (!Looking.Contains(action)) {
                return false;
            } else if (LooksAtHero.Contains(action)) {
                looks = true;
            }
        }
        return toggles && looks;
    }
}

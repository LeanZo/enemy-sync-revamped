using EnemySyncRevamped.Core;

namespace EnemySyncRevamped.Client;

/// <summary>
/// The local hero's "Roar and Wound States" FSM, which holds the hero during grabs.
/// </summary>
internal static class HeroWound {
    private static PlayMakerFSM? _fsm;

    public static PlayMakerFSM? Fsm {
        get {
            var hero = HeroController.SilentInstance;
            if (hero == null) return null;
            if (_fsm != null && _fsm.gameObject == hero.gameObject) return _fsm;
            _fsm = null;
            foreach (var fsm in hero.GetComponents<PlayMakerFSM>()) {
                if (fsm != null && fsm.FsmName == HeroAttacks.HeroWoundFsm) {
                    _fsm = fsm;
                    break;
                }
            }
            return _fsm;
        }
    }

    /// <summary>A grab holds the hero (hidden, no gravity, no control).</summary>
    public static bool IsHeld {
        get {
            var fsm = Fsm;
            return fsm != null && HeroAttacks.IsHeldState(fsm.ActiveStateName);
        }
    }

    /// <summary>No strong hit, grab or stun is going on.</summary>
    public static bool IsIdle {
        get {
            var fsm = Fsm;
            return fsm == null || HeroAttacks.IsIdleState(fsm.ActiveStateName);
        }
    }

    /// <summary>The game's own way out of a grab: shows the hero, turns gravity back on, ends the grab's invulnerability.</summary>
    public static void ForceRelease() {
        var fsm = Fsm;
        if (fsm != null && HeroAttacks.IsHeldState(fsm.ActiveStateName)) fsm.SendEvent("HERO GRAB RELEASE FORCED");
    }

    /// <summary>Every frame: lets go of a grab that this game's enemy no longer holds (see <see cref="Core.Client.EnemySyncClient.ShouldReleaseHeldHero"/>).</summary>
    public static void Update() {
        if (!EnemySync.Active) return;
        if (EnemySync.Client.ShouldReleaseHeldHero(IsHeld)) ForceRelease();
    }
}

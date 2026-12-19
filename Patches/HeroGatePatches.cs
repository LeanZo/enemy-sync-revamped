using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EnemySyncRevamped.Client;
using EnemySyncRevamped.Core;
using GlobalEnums;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EnemySyncRevamped.Patches;

// A copy of an enemy run by another player replays its owner's moves. Grabs, control locks,
// pushes, silk drains and scripted hits in those moves were aimed at the owner's player, so they
// must not take the local hero (see HeroGate).
// Only taking things away is refused: giving control back, unparenting, restoring gravity and
// similar releases always go through, so nobody can get stuck.

[HarmonyPatch(typeof(HeroController), nameof(HeroController.RelinquishControl))]
internal static class Gate_RelinquishControl {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.RelinquishControlNotVelocity))]
internal static class Gate_RelinquishControlNotVelocity {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.StopAnimationControl))]
internal static class Gate_StopAnimationControl {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.StopAnimationControlVersioned))]
internal static class Gate_StopAnimationControlVersioned {
    private static bool Prefix(ref int __result) {
        if (!HeroGate.BlocksNow()) return true;
        __result = 0;
        return false;
    }
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.SetHeroParent))]
internal static class Gate_SetHeroParent {
    private static bool Prefix(Transform newParent) => newParent == null || !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.AffectedByGravity))]
internal static class Gate_AffectedByGravity {
    private static bool Prefix(bool gravityApplies) => gravityApplies || !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.AddInputBlocker))]
internal static class Gate_AddInputBlocker {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.StartRoarLock))]
internal static class Gate_StartRoarLock {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.StartRoarLockNoRecoil))]
internal static class Gate_StartRoarLockNoRecoil {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.ShoveOff))]
internal static class Gate_ShoveOff {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.SetSilkRegenBlocked))]
internal static class Gate_SetSilkRegenBlocked {
    private static bool Prefix(bool isBlocked) => !isBlocked || !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.SetIsMaggoted))]
internal static class Gate_SetIsMaggoted {
    private static bool Prefix(bool value) => !value || !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeSilk), new[] { typeof(int) })]
internal static class Gate_TakeSilk {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeSilk), new[] { typeof(int), typeof(SilkSpool.SilkTakeSource) })]
internal static class Gate_TakeSilkFromSource {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

/// <summary>Thieves take money from the player they robbed, not from everyone.</summary>
[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeGeo))]
internal static class Gate_TakeGeo {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

/// <summary>A grab on another player does not use up the local player's bell shield.</summary>
[HarmonyPatch(typeof(HeroController), nameof(HeroController.WillDoBellBindHit), new[] { typeof(bool) })]
internal static class Gate_WillDoBellBindHit {
    private static void Prefix(ref bool sendEvent) {
        if (sendEvent && HeroGate.BlocksNow()) sendEvent = false;
    }
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.ActivateVoidAcid))]
internal static class Gate_ActivateVoidAcid {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

// Scripted hits (an FSM action hitting the hero directly, e.g. during a grab). Hits from an
// enemy's hitbox touching the hero do not run inside an FSM action and are not affected.

[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeQuickDamage), new[] { typeof(int), typeof(bool) })]
internal static class Gate_TakeQuickDamage {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeQuickDamage), new[] { typeof(int), typeof(bool), typeof(bool) })]
internal static class Gate_TakeQuickDamageFractured {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeQuickDamageSimple))]
internal static class Gate_TakeQuickDamageSimple {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeChompDamage))]
internal static class Gate_TakeChompDamage {
    private static bool Prefix() => !HeroGate.BlocksNow();
}

/// <summary>
/// The direct-hit actions change the hero (parry, invincibility) before calling TakeDamage, so they
/// are stopped as a whole. Every version is found by name (DamageHeroDirectly, V2, and V3 since game
/// 1.1), so one a game update adds is stopped too.
/// </summary>
[HarmonyPatch]
internal static class Gate_DamageHeroDirectly {
    private static IEnumerable<MethodBase> TargetMethods() {
        Type[] types;
        try {
            types = typeof(HutongGames.PlayMaker.Actions.DamageHeroDirectly).Assembly.GetTypes();
        } catch (ReflectionTypeLoadException e) {
            types = e.Types.Where(t => t != null).ToArray()!;
        }
        foreach (var type in types) {
            if (!typeof(FsmStateAction).IsAssignableFrom(type) || !HeroAttacks.IsDirectHeroDamage(type.Name)) continue;
            var onEnter = AccessTools.DeclaredMethod(type, nameof(FsmStateAction.OnEnter));
            if (onEnter != null) yield return onEnter;
        }
    }

    private static bool Prefix(FsmStateAction __instance) {
        if (!HeroGate.BlocksNow()) return true;
        __instance.Finish();
        return false;
    }
}

/// <summary>
/// Enemy roars reach the hero as events sent to its FSMs (by the roar emitter actions), not
/// through StartRoarLock. A copy's roar aimed at another player does not stun the local hero.
/// "ROAR EXIT" always goes through.
/// </summary>
[HarmonyPatch(typeof(FSMUtility), nameof(FSMUtility.SendEventToGameObject), new[] { typeof(GameObject), typeof(string), typeof(bool) })]
internal static class Gate_RoarEvents {
    private static bool Prefix(GameObject go, string eventName) {
        if (go == null || eventName == null || !eventName.StartsWith("ROAR ", System.StringComparison.Ordinal) || eventName == "ROAR EXIT") return true;
        var hero = HeroController.SilentInstance;
        if (hero == null || go != hero.gameObject) return true;
        return !HeroGate.BlocksNow();
    }
}

// Added by game 1.1 and found by name, so on an older game these patches are simply not applied.
// As above, only taking something from the local hero is refused; undoing it always goes through.

/// <summary>Grabs block the grabbed hero's doors while they hold it (SetHeroSceneTransitionBlock).</summary>
[HarmonyPatch]
internal static class Gate_SetHeroSceneTransitionBlock {
    private static readonly Type? Action = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SetHeroSceneTransitionBlock");
    private static readonly FieldInfo? SetBlocked = Action != null ? AccessTools.DeclaredField(Action, "setBlocked") : null;
    private static readonly FieldInfo? ResetOnExit = Action != null ? AccessTools.DeclaredField(Action, "resetOnExit") : null;

    private static MethodBase? Method(string name) => Action != null ? AccessTools.DeclaredMethod(Action, name) : null;

    private static bool Prepare() => SetBlocked != null && ResetOnExit != null && Method(nameof(FsmStateAction.OnEnter)) != null && Method(nameof(FsmStateAction.OnExit)) != null;

    private static IEnumerable<MethodBase> TargetMethods() {
        yield return Method(nameof(FsmStateAction.OnEnter))!;
        yield return Method(nameof(FsmStateAction.OnExit))!;
    }

    private static bool Prefix(FsmStateAction __instance, MethodBase __originalMethod) {
        bool entering = __originalMethod.Name == nameof(FsmStateAction.OnEnter);
        bool blocked = SetBlocked!.GetValue(__instance) is FsmBool set && set.Value;
        // On leaving the state it sets the opposite, if asked to.
        if (!entering && !(ResetOnExit!.GetValue(__instance) is FsmBool reset && reset.Value)) return true;
        bool blocks = entering ? blocked : !blocked;
        if (!blocks || !HeroGate.BlocksNow()) return true;
        if (entering) __instance.Finish();
        return false;
    }
}

/// <summary>A boss's capture makes the hero take no damage while it holds them (SetBlockDamage).</summary>
[HarmonyPatch]
internal static class Gate_SetBlockDamage {
    private static MethodBase? Target() => AccessTools.DeclaredMethod(typeof(HeroController), "SetBlockDamage", new[] { typeof(bool) });

    private static bool Prepare() => Target() != null;

    private static MethodBase TargetMethod() => Target()!;

    private static bool Prefix(bool block) => !block || !HeroGate.BlocksNow();
}

/// <summary>A boss's kill picks how the hero's next death looks (SetHeroDeathPrefabOverride).</summary>
[HarmonyPatch]
internal static class Gate_SetHeroDeathPrefabOverride {
    private static MethodBase? Target() => AccessTools.DeclaredMethod(typeof(HeroController), "SetHeroDeathPrefabOverride", new[] { typeof(GameObject) });

    private static bool Prepare() => Target() != null;

    private static MethodBase TargetMethod() => Target()!;

    private static bool Prefix(GameObject prefab) => prefab == null || !HeroGate.BlocksNow();
}

/// <summary>An enemy makes the hero invincible for a while (SetHeroInvincibilityV2).</summary>
[HarmonyPatch]
internal static class Gate_SetHeroInvincibilityV2 {
    private static readonly Type? Action = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.SetHeroInvincibilityV2");
    private static readonly FieldInfo? Invincible = Action != null ? AccessTools.DeclaredField(Action, "Invincible") : null;

    private static MethodBase? Target() => Action != null && Invincible != null ? AccessTools.DeclaredMethod(Action, nameof(FsmStateAction.OnEnter)) : null;

    private static bool Prepare() => Target() != null;

    private static MethodBase TargetMethod() => Target()!;

    private static bool Prefix(FsmStateAction __instance) {
        if (!(Invincible!.GetValue(__instance) is FsmBool on && on.Value) || !HeroGate.BlocksNow()) return true;
        __instance.Finish();
        return false;
    }
}

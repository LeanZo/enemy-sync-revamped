using System;
using System.Reflection;
using EnemySyncRevamped.Client;
using EnemySyncRevamped.Core;
using GlobalEnums;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EnemySyncRevamped.Patches;

/// <summary>A lethal hit with a teammate standing turns the player into a cocoon instead of killing them.</summary>
[HarmonyPatch(typeof(PlayerData), nameof(PlayerData.TakeHealth))]
internal static class Patch_PlayerData_TakeHealth {
    private static bool Prefix(int amount) {
        return !LocalCocoon.InterceptHealthLoss(amount);
    }
}

/// <summary>
/// A scripted hit from a copy of an enemy aimed at another player does not reach the local hero
/// (see <see cref="HeroGate"/>). A cocooned player cannot be damaged (hazards just move the
/// cocoon to safety).
/// </summary>
[HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeDamage))]
internal static class Patch_HeroController_TakeDamage {
    private static bool Prefix(HeroController __instance, GameObject go, HazardType hazardType, int damageAmount, DamagePropertyFlags damagePropertyFlags) {
        if (HeroGate.BlocksNow()) return false;
        return !LocalCocoon.BlockHeroDamage(__instance, go, hazardType, damageAmount, damagePropertyFlags);
    }
}

/// <summary>
/// A boss that holds the hero asks whether its hit will kill, and then plays a kill that never ends,
/// because the hero should be dead (the Blue Angel's grab, new in game 1.1). The cocoon catches that
/// death: the answer is no, so the boss deals its hit, lets go and carries on with the fight.
/// </summary>
[HarmonyPatch]
internal static class Patch_HeroController_WillDamageCauseDeath {
    private static MethodBase? Target() => AccessTools.DeclaredMethod(typeof(HeroController), "WillDamageCauseDeath", new[] { typeof(int) });

    private static bool Prepare() => Target() != null;

    private static MethodBase TargetMethod() => Target()!;

    private static void Postfix(ref bool __result) {
        if (__result && LocalCocoon.CatchesDeath) __result = false;
    }
}

/// <summary>The same for the Swamp Barnacle's last bite (see <see cref="HeroAttacks.IsLastBite"/>).</summary>
[HarmonyPatch(typeof(HeroController), nameof(HeroController.IsHealthCritical))]
internal static class Patch_HeroController_IsHealthCritical {
    private static void Postfix(ref bool __result) {
        if (__result && HeroAttacks.IsLastBite(FsmExecutionStack.ExecutingFsm?.ActiveStateName) && LocalCocoon.CatchesDeath) __result = false;
    }
}

/// <summary>Nothing may give control back to a cocooned player except the revive itself.</summary>
[HarmonyPatch(typeof(HeroController), nameof(HeroController.RegainControl), new Type[0])]
internal static class Patch_HeroController_RegainControl {
    private static bool Prefix() => !LocalCocoon.BlocksRegainControl;
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.RegainControl), new[] { typeof(bool) })]
internal static class Patch_HeroController_RegainControlAllowInput {
    private static bool Prefix() => !LocalCocoon.BlocksRegainControl;
}

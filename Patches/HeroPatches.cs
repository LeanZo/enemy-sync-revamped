using System;
using EnemySyncRevamped.Client;
using GlobalEnums;
using HarmonyLib;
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

/// <summary>Nothing may give control back to a cocooned player except the revive itself.</summary>
[HarmonyPatch(typeof(HeroController), nameof(HeroController.RegainControl), new Type[0])]
internal static class Patch_HeroController_RegainControl {
    private static bool Prefix() => !LocalCocoon.BlocksRegainControl;
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.RegainControl), new[] { typeof(bool) })]
internal static class Patch_HeroController_RegainControlAllowInput {
    private static bool Prefix() => !LocalCocoon.BlocksRegainControl;
}

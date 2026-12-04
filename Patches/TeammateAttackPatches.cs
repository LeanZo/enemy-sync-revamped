using System;
using System.Collections.Generic;
using EnemySyncRevamped.Client;
using HarmonyLib;

namespace EnemySyncRevamped.Patches;

// SSMP shows a teammate's attacks with working hitboxes, so they also hit balloons, pods, levers
// and walls on this screen. The game then bounces or pushes back the local hero, whoever attacked.
// The object still reacts; only the effect on the local hero is left out.

/// <summary>Balloons bounce the attacker for "Nail" hits. Any other hit only plays the balloon's animation and sound.</summary>
[HarmonyPatch(typeof(BounceBalloon), nameof(BounceBalloon.Hit))]
internal static class Patch_BounceBalloon_Hit {
    private static void Prefix(ref HitInstance damageInstance) {
        if (damageInstance.AttackType == AttackTypes.Nail && Players.IsRemotePlayerObject(damageInstance.Source)) {
            damageInstance.AttackType = AttackTypes.Generic;
        }
    }
}

/// <summary>Pods work like balloons, but remember the hit while the local hero is hooked to them, so it is ignored then.</summary>
[HarmonyPatch(typeof(BouncePod), nameof(BouncePod.Hit))]
internal static class Patch_BouncePod_Hit {
    private static bool Prefix(BouncePod __instance, ref HitInstance damageInstance, ref IHitResponder.HitResponse __result) {
        if (damageInstance.AttackType != AttackTypes.Nail || !Players.IsRemotePlayerObject(damageInstance.Source)) return true;
        if (__instance.isHarpoonHooked) {
            __result = IHitResponder.Response.None;
            return false;
        }
        damageInstance.AttackType = AttackTypes.Generic;
        return true;
    }
}

/// <summary>Levers, blocked hits and similar push the attacker back while the hit is handled.</summary>
[HarmonyPatch(typeof(DamageEnemies), nameof(DamageEnemies.ProcessDamageBuffer))]
internal static class Patch_DamageEnemies_ProcessDamageBuffer {
    /// <summary>The hits being handled right now come from a teammate's attack.</summary>
    public static bool FromTeammate { get; private set; }

    private static void Prefix(DamageEnemies __instance, List<DamageEnemies.HitResponse> ___currentDamageBuffer, out bool __state) {
        __state = FromTeammate;
        if (___currentDamageBuffer.Count > 0) FromTeammate = Players.IsRemotePlayerObject(__instance.gameObject);
    }

    private static Exception? Finalizer(Exception? __exception, bool __state) {
        FromTeammate = __state;
        return __exception;
    }
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.CanRecoil))]
internal static class Patch_HeroController_CanRecoil {
    private static void Postfix(ref bool __result) {
        if (Patch_DamageEnemies_ProcessDamageBuffer.FromTeammate) __result = false;
    }
}

[HarmonyPatch(typeof(HeroController), nameof(HeroController.RecoilDown))]
internal static class Patch_HeroController_RecoilDown {
    private static bool Prefix() => !Patch_DamageEnemies_ProcessDamageBuffer.FromTeammate;
}

/// <summary>A teammate's attack is copied from the local hero's, and would still tell the local hero's moves that it hit.</summary>
[HarmonyPatch(typeof(DamageEnemies), nameof(DamageEnemies.DoDamage), new[] { typeof(UnityEngine.GameObject), typeof(bool) })]
internal static class Patch_DamageEnemies_DoDamage {
    private static void Prefix(DamageEnemies __instance) {
        var fsm = __instance.dealtDamageFSM;
        if (fsm == null || !Players.IsLocalHeroObject(fsm.gameObject)) return;
        if (Players.IsRemotePlayerObject(__instance.gameObject)) __instance.dealtDamageFSM = null;
    }
}

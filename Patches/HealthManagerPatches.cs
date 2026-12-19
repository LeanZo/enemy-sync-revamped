using System;
using System.Collections.Generic;
using System.Reflection;
using EnemySyncRevamped.Client;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Protocol;
using HarmonyLib;
using UnityEngine;

namespace EnemySyncRevamped.Patches;

/// <summary>
/// Every hit on an enemy goes through here; the decision is made by
/// <see cref="Core.Client.EnemySyncClient.PlanHit"/>.
/// </summary>
[HarmonyPatch(typeof(HealthManager), nameof(HealthManager.TakeDamage))]
internal static class Patch_HealthManager_TakeDamage {
    private static bool Prefix(HealthManager __instance, ref HitInstance hitInstance, out bool __state) {
        __state = false;
        var client = EnemySync.Client;
        client.EnterTakeDamage();
        if (!client.Active) return true;

        var enemy = EnemyRegistry.Get(__instance)?.Core;
        bool fromRemoteAvatar = Players.IsRemotePlayerObject(hitInstance.Source);
        bool heroHit = hitInstance.IsHeroDamage || hitInstance.RepresentingTool != null || Players.IsLocalHeroObject(hitInstance.Source);

        var plan = client.PlanHit(enemy, fromRemoteAvatar, heroHit);
        if (!plan.RunNative) return false;
        if (plan.Forward && enemy != null && client.SendsHit(enemy, BlockedByOwnPosition(__instance, hitInstance))) {
            client.SendHit(enemy, ToPacket(hitInstance, __instance));
        }
        if (client.SharesHitEffect(enemy) && HasHitEffect(__instance, hitInstance)) {
            client.ShareHitEffect(enemy!, ToEffect(hitInstance, __instance.transform), heroHit);
        }
        if (plan.Scale) {
            hitInstance.Multiplier *= client.ScaleFactor();
            __state = true;
        }
        return true;
    }

    private static void Postfix(HealthManager __instance, bool __state) {
        EnemySync.Client.AfterHit(EnemyRegistry.Get(__instance)?.Core, __state);
    }

    private static Exception? Finalizer(Exception? __exception) {
        EnemySync.Client.ExitTakeDamage();
        return __exception;
    }

    /// <summary>This game's nail immunity blocks the hit (for enemies where it depends on where the player stands).</summary>
    private static bool BlockedByOwnPosition(HealthManager hm, in HitInstance hit) {
        return hit.AttackType == AttackTypes.Nail && hm.immuneToNailAttacks;
    }

    /// <summary>This hit makes the enemy flash (the game ignores some hits, and weak ones only spark).</summary>
    private static bool HasHitEffect(HealthManager hm, in HitInstance hit) {
        if (hit.AttackType is AttackTypes.RuinsWater or AttackTypes.ExtractMoss) return false;
        if (hit.DamageDealt <= 0 && hit.HitEffectsType != EnemyHitEffectsProfile.EffectsTypes.LagHit) return false;
        return !hm.IsImmuneTo(hit, false);
    }

    private static HitEffectPacket ToEffect(in HitInstance hit, Transform target) {
        bool weapon = hit.AttackType is AttackTypes.Nail or AttackTypes.NailBeam or AttackTypes.Heavy or AttackTypes.Spell;
        return new HitEffectPacket {
            Direction = hit.GetActualDirection(target, HitInstance.TargetType.Regular),
            AttackType = (byte)hit.AttackType,
            NailElement = (byte)hit.NailElement,
            EffectsType = (byte)hit.HitEffectsType,
            SlashImpact = weapon && hit.HitEffectsType != EnemyHitEffectsProfile.EffectsTypes.LagHit,
            RageHit = hit.RageHit
        };
    }

    private static DamagePacket ToPacket(in HitInstance hit, HealthManager hm) {
        return new DamagePacket {
            // With this player's upgrades: the owner's game only knows its own player's.
            Amount = hm.ApplyDamageScaling(hit).DamageDealt,
            Multiplier = hit.Multiplier,
            // The direction the game itself uses for this hit (circle and movement-based hits
            // resolved here), so the owner judges blocking from the same side.
            Direction = hit.GetActualDirection(hm.transform, HitInstance.TargetType.Regular),
            MagnitudeMultiplier = hit.MagnitudeMultiplier,
            StunDamage = hit.StunDamage,
            AttackType = (byte)hit.AttackType,
            NailElement = (byte)hit.NailElement,
            SpecialType = (ushort)hit.SpecialType,
            EffectsType = (byte)hit.HitEffectsType,
            CanWeakHit = hit.CanWeakHit,
            CriticalHit = hit.CriticalHit,
            NonLethal = hit.NonLethal,
            IgnoreBlock = HitSinceGame11.IgnoresBlock(hit)
        };
    }
}

/// <summary>
/// Parts of a hit that game 1.1 added. Found by name, so the addon still runs against either game
/// version; on a game without them they read as false.
/// </summary>
internal static class HitSinceGame11 {
    private static readonly System.Reflection.FieldInfo? IgnoreBlock = typeof(HitInstance).GetField("IgnoreBlock");

    public static bool IgnoresBlock(in HitInstance hit) => IgnoreBlock != null && IgnoreBlock.GetValue(hit) is true;
}

/// <summary>Only the owner decides when an enemy dies; everyone else runs the death when told.</summary>
internal static class DeathGate {
    public static bool AllowDie(HealthManager hm, float? direction, AttackTypes attackType, NailElements element) {
        return EnemySync.Client.AllowDie(EnemyRegistry.Get(hm)?.Core, direction, (byte)attackType, (byte)element);
    }
}

[HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Die),
    new[] { typeof(float?), typeof(AttackTypes), typeof(NailElements), typeof(GameObject), typeof(bool), typeof(float), typeof(bool), typeof(bool) })]
internal static class Patch_HealthManager_Die_Full {
    private static bool Prefix(HealthManager __instance, float? attackDirection, AttackTypes attackType, NailElements nailElement) {
        return DeathGate.AllowDie(__instance, attackDirection, attackType, nailElement);
    }
}

[HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Die), new[] { typeof(float?), typeof(AttackTypes), typeof(bool) })]
internal static class Patch_HealthManager_Die_Short {
    private static bool Prefix(HealthManager __instance, float? attackDirection, AttackTypes attackType) {
        return DeathGate.AllowDie(__instance, attackDirection, attackType, NailElements.None);
    }
}

[HarmonyPatch(typeof(HealthManager), nameof(HealthManager.Die), new[] { typeof(float?), typeof(AttackTypes), typeof(bool), typeof(float) })]
internal static class Patch_HealthManager_Die_Fling {
    private static bool Prefix(HealthManager __instance, float? attackDirection, AttackTypes attackType) {
        return DeathGate.AllowDie(__instance, attackDirection, attackType, NailElements.None);
    }
}

/// <summary>Spots enemies the game creates during play (see <see cref="RuntimeSpawns"/>).</summary>
[HarmonyPatch(typeof(HealthManager), nameof(HealthManager.OnEnable))]
internal static class Patch_HealthManager_OnEnable {
    private static void Postfix(HealthManager __instance) {
        RuntimeSpawns.OnHealthManagerEnabled(__instance);
    }
}

/// <summary>Knockback on a puppet would only fight the owner's position stream.</summary>
[HarmonyPatch(typeof(Recoil))]
internal static class Patch_Recoil {
    [HarmonyPrefix]
    [HarmonyPatch(nameof(Recoil.RecoilByDirection))]
    private static bool ByDirection(Recoil __instance) => Allow(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(nameof(Recoil.RecoilByDamage))]
    private static bool ByDamage(Recoil __instance) => Allow(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(nameof(Recoil.RecoilDirectly))]
    private static bool Directly(Recoil __instance) => Allow(__instance);

    private static bool Allow(Recoil recoil) {
        if (!EnemySync.Active) return true;
        return EnemySync.Client.AllowKnockback(EnemyRegistry.Get(recoil.GetComponent<HealthManager>())?.Core);
    }
}

/// <summary>Applying a teammate's hit must not give the owner's hero silk.</summary>
[HarmonyPatch]
internal static class Patch_Hero_NoSilkFromTeammateHits {
    private static IEnumerable<MethodBase> TargetMethods() {
        foreach (var method in typeof(HeroController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) {
            if (method.DeclaringType != typeof(HeroController) || method.IsGenericMethodDefinition) continue;
            if (method.Name == "AddSilk" || method.Name == "SilkGain") yield return method;
        }
    }

    private static bool Prefix() => !EnemySync.Client.ApplyingRemoteDamage;
}

/// <summary>
/// Since game 1.1, resting at a bench brings some dead enemies of the room back to life
/// (RespawnEnemyInScene). Only the resting player's game does it, so with teammates in the room
/// that player would fight enemies nobody else has. Then they stay dead, as for everyone else.
/// The type is found by name, so on an older game this patch is simply not applied.
/// </summary>
[HarmonyPatch]
internal static class Patch_RespawnEnemyInScene_Respawn {
    private static MethodBase? Target() {
        var type = AccessTools.TypeByName("RespawnEnemyInScene");
        return type != null ? AccessTools.DeclaredMethod(type, "Respawn", Type.EmptyTypes) : null;
    }

    private static bool Prepare() => Target() != null;

    private static MethodBase TargetMethod() => Target()!;

    private static bool Prefix() => !EnemySync.Active || !EnemySync.Client.HasAudience;
}

using System;
using System.Collections.Generic;
using System.Reflection;
using EnemySyncRevamped.Client;
using HarmonyLib;
using UnityEngine;

namespace EnemySyncRevamped.Patches;

/// <summary>Everything the game throws, places or makes explode comes from here (see <see cref="LocalTools"/>).</summary>
[HarmonyPatch(typeof(ObjectPool), nameof(ObjectPool.Spawn),
    new[] { typeof(GameObject), typeof(Transform), typeof(Vector3), typeof(Quaternion), typeof(bool) })]
internal static class Patch_ObjectPool_Spawn {
    private static void Prefix(GameObject prefab, out bool __state) {
        __state = false;
        if (!EnemySync.Active || prefab == null) return;
        try {
            __state = LocalTools.BeginMaking(prefab);
        } catch (Exception e) {
            Log.ErrorOnce("tool-spawn", e);
        }
    }

    private static Exception? Finalizer(Exception? __exception, bool __state) {
        if (__state) LocalTools.EndMaking();
        return __exception;
    }

    private static void Postfix(GameObject prefab, GameObject __result) {
        if (!EnemySync.Active || prefab == null || __result == null) return;
        try {
            LocalTools.OnSpawned(prefab, __result);
        } catch (Exception e) {
            Log.ErrorOnce("tool-spawn", e);
        }
    }
}

/// <summary>All of the game's one-off sounds come through here (see <see cref="LocalTools.OnSound"/>).</summary>
[HarmonyPatch(typeof(AudioSource), nameof(AudioSource.PlayOneShot), new[] { typeof(AudioClip), typeof(float) })]
internal static class Patch_AudioSource_PlayOneShot {
    private static void Prefix(AudioSource __instance, AudioClip clip, float volumeScale) {
        if (!EnemySync.Active || __instance == null || clip == null) return;
        try {
            LocalTools.OnSound(__instance, clip, volumeScale);
        } catch (Exception e) {
            Log.ErrorOnce("tool-sound", e);
        }
    }
}

/// <summary>
/// SSMP shows four tools itself, as working ones that also hit enemies here. This mod shows all tools,
/// so SSMP's are left out, except when players can hurt each other: then SSMP's must do that.
/// </summary>
[HarmonyPatch]
internal static class Patch_Ssmp_Tools {
    private static readonly string[] Effects = { "StraightPin", "ThreefoldPin", "Longpin", "Tacks" };

    private static bool Prepare() => Find().Count > 0;

    private static IEnumerable<MethodBase> TargetMethods() => Find();

    private static List<MethodBase> Find() {
        var found = new List<MethodBase>();
        foreach (string effect in Effects) {
            var method = AccessTools.TypeByName("SSMP.Animation.Effects.Tools." + effect)?.GetMethod("Play");
            if (method != null) found.Add(method);
        }
        return found;
    }

    private static bool Prefix() => !EnemySync.Active || Players.CanHurtEachOther;
}

[HarmonyPatch(typeof(TagDamageTaker), nameof(TagDamageTaker.AddDamageTagToStack))]
internal static class Patch_TagDamageTaker_Add {
    private static void Postfix(TagDamageTaker __instance, DamageTag damageTag) {
        if (damageTag != null) DamageEffects.OnAdded(__instance, damageTag);
    }
}

[HarmonyPatch(typeof(DamageTag), nameof(DamageTag.OnHit))]
internal static class Patch_DamageTag_OnHit {
    private static void Prefix(DamageTag __instance, ITagDamageTakerOwner owner) => DamageEffects.BeforeHit(__instance, owner);

    private static Exception? Finalizer(Exception? __exception) {
        DamageEffects.AfterHit();
        return __exception;
    }
}

/// <summary>A teammate's poison flashes and drips here, but hurts the enemy only in their game.</summary>
[HarmonyPatch(typeof(HealthManager), nameof(HealthManager.ApplyTagDamage))]
internal static class Patch_HealthManager_ApplyTagDamage {
    private static bool Prefix(HealthManager __instance, ref bool __result) {
        if (!DamageEffects.IsOnlyShown(__instance)) return true;
        __result = !__instance.GetIsDead();
        return false;
    }
}

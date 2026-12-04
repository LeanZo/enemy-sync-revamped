using System;
using EnemySyncRevamped.Client;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;

namespace EnemySyncRevamped.Patches;

/// <summary>The player rested (or similar): the game rolls what awaits them in the rooms.</summary>
[HarmonyPatch(typeof(GameManager), nameof(GameManager.TimePasses))]
internal static class Patch_GameManager_TimePasses {
    private static void Postfix() {
        if (!EnemySync.Active) return;
        try {
            RoomLuck.PickGroups();
            EnemySync.Client.Visitor.OnRolled();
        } catch (Exception e) {
            Log.ErrorOnce("time-passes", e);
        }
    }
}

[HarmonyPatch(typeof(GameManager), nameof(GameManager.SetupSceneRefs))]
internal static class Patch_GameManager_SetupSceneRefs {
    private static void Postfix(GameManager __instance) {
        var shared = RoomLuck.ForScene(__instance.sceneName);
        if (shared != null) __instance.SceneSeededRandom = shared;
    }
}

[HarmonyPatch(typeof(ActivateRandomChild), nameof(ActivateRandomChild.DoActivateRandomChildren))]
internal static class Patch_ActivateRandomChild {
    private static void Prefix(ActivateRandomChild __instance, out bool __state) => __state = RoomLuck.Begin(__instance.transform, null);

    private static Exception? Finalizer(Exception? __exception, bool __state) {
        if (__state) RoomLuck.End();
        return __exception;
    }
}

[HarmonyPatch(typeof(GetRandomChild), nameof(GetRandomChild.DoGetRandomChild))]
internal static class Patch_GetRandomChild {
    private static void Prefix(GetRandomChild __instance, out bool __state) {
        var parent = __instance.Fsm.GetOwnerDefaultTarget(__instance.gameObject);
        __state = parent != null && RoomLuck.Begin(parent.transform, __instance.Fsm);
    }

    private static Exception? Finalizer(Exception? __exception, bool __state) {
        if (__state) RoomLuck.End();
        return __exception;
    }
}

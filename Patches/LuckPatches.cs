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

/// <summary>
/// Since game 1.1: a room's script picks one of a group's children without repeats (GetRandomFromChildList).
/// Same shared pick as <see cref="Patch_GetRandomChild"/>. Found by name, so on an older game this
/// patch is simply not applied.
/// </summary>
[HarmonyPatch]
internal static class Patch_GetRandomFromChildList {
    private static readonly System.Type? Action = AccessTools.TypeByName("HutongGames.PlayMaker.Actions.GetRandomFromChildList");
    private static readonly System.Reflection.FieldInfo? TargetField = Action != null ? AccessTools.DeclaredField(Action, "Target") : null;

    private static System.Reflection.MethodBase? Target() => Action != null && TargetField != null ? AccessTools.DeclaredMethod(Action, "OnEnter") : null;

    private static bool Prepare() => Target() != null;

    private static System.Reflection.MethodBase TargetMethod() => Target()!;

    private static void Prefix(HutongGames.PlayMaker.FsmStateAction __instance, out bool __state) {
        __state = false;
        if (TargetField?.GetValue(__instance) is not HutongGames.PlayMaker.FsmOwnerDefault target) return;
        var parent = __instance.Fsm.GetOwnerDefaultTarget(target);
        __state = parent != null && RoomLuck.Begin(parent.transform, __instance.Fsm);
    }

    private static Exception? Finalizer(Exception? __exception, bool __state) {
        if (__state) RoomLuck.End();
        return __exception;
    }
}

/// <summary>Room layouts: which cages, pillars or platforms a room shows.</summary>
[HarmonyPatch(typeof(ActivateRandomChildren), "OnEnable")]
internal static class Patch_ActivateRandomChildren {
    private static void Prefix(ActivateRandomChildren __instance, out RoomLuck.Swap? __state) {
        __state = RoomLuck.BeginScenePick(__instance, __instance.transform);
    }

    private static Exception? Finalizer(Exception? __exception, RoomLuck.Swap? __state) {
        RoomLuck.EndScenePick(__state);
        return __exception;
    }
}

/// <summary>Spawn points and traps picked by a room's script (the Mist).</summary>
[HarmonyPatch(typeof(GetRandomChildSceneSeed), nameof(GetRandomChildSceneSeed.OnEnter))]
internal static class Patch_GetRandomChildSceneSeed {
    private static void Prefix(GetRandomChildSceneSeed __instance, out RoomLuck.Swap? __state) {
        var parent = __instance.Fsm.GetOwnerDefaultTarget(__instance.Parent);
        __state = parent != null ? RoomLuck.BeginScenePick(__instance, parent.transform) : null;
    }

    private static Exception? Finalizer(Exception? __exception, RoomLuck.Swap? __state) {
        RoomLuck.EndScenePick(__state);
        return __exception;
    }
}

/// <summary>The Mist: where each door of a maze room leads.</summary>
[HarmonyPatch(typeof(MazeController), nameof(MazeController.Activate))]
internal static class Patch_MazeController_Activate {
    private static void Prefix(MazeController __instance, out bool __state) => __state = RoomLuck.BeginMaze(__instance);

    private static Exception? Finalizer(Exception? __exception, bool __state) {
        if (__state) RoomLuck.End();
        return __exception;
    }
}

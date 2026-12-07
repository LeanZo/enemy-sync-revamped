using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EnemySyncRevamped.Client;
using EnemySyncRevamped.Core.Client;
using HarmonyLib;
using HutongGames.PlayMaker;

namespace EnemySyncRevamped.Patches;

/// <summary>
/// Puppet enemies may not change FSM state by themselves (see <see cref="FsmGate"/>), nor start a
/// strong hit, grab or stun on the local hero (see <see cref="HeroGate"/>).
/// </summary>
[HarmonyPatch(typeof(Fsm), nameof(Fsm.DoTransition))]
internal static class Patch_Fsm_DoTransition {
    private static bool Prefix(Fsm __instance, FsmTransition transition, ref bool __result) {
        if (!EnemySync.Active) return true;
        if (FsmGate.ShouldBlock(__instance, transition)) {
            // The owner left this state here: the copy stops too (see FsmStateEnd).
            FsmStateEnd.OnRefused(__instance);
        } else if (!HeroGate.RefusesEvent(__instance, transition)) {
            return true;
        }
        __result = false;
        return false;
    }
}

/// <summary>What to undo after a state was entered or updated.</summary>
internal struct FsmScope {
    public bool Random;
    public bool Entering;
    public Fsm? PreviousEntering;
    public List<(FsmOwnerDefault Target, FsmGameObject Original)>? Hero;
}

/// <summary>
/// Entering a state of a synced FSM, before its actions run: owners stream it (so states keep
/// their order even when one state's actions switch another FSM), and the actions run with the
/// state's random seed (see <see cref="RandomSync"/>). While a state is entered, the FSM is also
/// remembered as "currently running", so enemies it spawns can be attributed to it. A copy's
/// actions that would move or hide the local hero get a stand-in (see <see cref="HeroStandIn"/>).
/// </summary>
[HarmonyPatch(typeof(Fsm), nameof(Fsm.EnterState))]
internal static class Patch_Fsm_EnterState {
    private static void Prefix(Fsm __instance, FsmState state, out FsmScope __state) {
        RuntimeSpawns.PushFsm(__instance);
        __state = default;
        if (!EnemySync.Active || state == null) return;
        if (FsmGate.TryGetSynced(__instance, out var root, out var slot)) {
            uint seed = EnemySync.Client.OnFsmEnteringState(root, slot, state.Name);
            EnemySync.Client.Random.BeginEntry(slot, seed);
            __state.Random = true;
            __state.PreviousEntering = FsmStateEnd.BeginEntering(__instance);
            __state.Entering = true;
        } else if (!__instance.IsSubFsm) {
            return;
        }
        __state.Hero = HeroStandIn.Begin(__instance, state, entering: true);
    }

    private static Exception? Finalizer(Exception? __exception, FsmScope __state) {
        HeroStandIn.End(__state.Hero);
        if (__state.Random) EnemySync.Client.Random.EndEntry();
        if (__state.Entering) FsmStateEnd.EndEntering(__state.PreviousEntering);
        RuntimeSpawns.PopFsm();
        return __exception;
    }
}

/// <summary>
/// A state's per-frame work continues its random sequence. Enemies spawned by "spawn over time"
/// actions are attributed to the FSM updating them. The hero's stand-in applies here too.
/// </summary>
internal static class FsmUpdateScope {
    public static void Begin(Fsm fsm, FsmState state, out FsmScope scope) {
        RuntimeSpawns.PushFsm(fsm);
        scope = default;
        if (!EnemySync.Active) return;
        if (FsmGate.TryGetSynced(fsm, out _, out var slot)) {
            EnemySync.Client.Random.BeginUpdate(slot);
            scope.Random = true;
        } else if (!fsm.IsSubFsm) {
            return;
        }
        scope.Hero = HeroStandIn.Begin(fsm, state, entering: false);
    }

    public static Exception? End(Exception? exception, FsmScope scope) {
        HeroStandIn.End(scope.Hero);
        if (scope.Random) EnemySync.Client.Random.EndUpdate();
        RuntimeSpawns.PopFsm();
        return exception;
    }
}

[HarmonyPatch(typeof(Fsm), nameof(Fsm.UpdateState))]
internal static class Patch_Fsm_UpdateState {
    private static void Prefix(Fsm __instance, FsmState state, out FsmScope __state) => FsmUpdateScope.Begin(__instance, state, out __state);

    private static Exception? Finalizer(Exception? __exception, FsmScope __state) => FsmUpdateScope.End(__exception, __state);
}

[HarmonyPatch(typeof(Fsm), nameof(Fsm.FixedUpdateState))]
internal static class Patch_Fsm_FixedUpdateState {
    private static void Prefix(Fsm __instance, FsmState state, out FsmScope __state) => FsmUpdateScope.Begin(__instance, state, out __state);

    private static Exception? Finalizer(Exception? __exception, FsmScope __state) => FsmUpdateScope.End(__exception, __state);
}

[HarmonyPatch(typeof(Fsm), nameof(Fsm.LateUpdateState))]
internal static class Patch_Fsm_LateUpdateState {
    private static void Prefix(Fsm __instance, FsmState state, out FsmScope __state) => FsmUpdateScope.Begin(__instance, state, out __state);

    private static Exception? Finalizer(Exception? __exception, FsmScope __state) => FsmUpdateScope.End(__exception, __state);
}

/// <summary>
/// Where a state decides whether to run more of its actions (or to finish), PlayMaker asks whether
/// the FSM is leaving the state. A copy whose own exit was refused counts as leaving too (see
/// <see cref="FsmStateEnd"/>).
/// </summary>
[HarmonyPatch]
internal static class Patch_FsmState_StopsWhereTheOwnerLeft {
    private static IEnumerable<MethodBase> TargetMethods() {
        yield return AccessTools.Method(typeof(FsmState), "ActivateActions");
        yield return AccessTools.Method(typeof(FsmState), "CheckAllActionsFinished");
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod) {
        var leaving = AccessTools.PropertyGetter(typeof(Fsm), nameof(Fsm.IsSwitchingState));
        var orEnded = AccessTools.Method(typeof(FsmStateEnd), nameof(FsmStateEnd.SwitchingOrEnded));
        int replaced = 0;
        foreach (var instruction in instructions) {
            if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt) && instruction.operand is MethodInfo method && method == leaving) {
                instruction.opcode = OpCodes.Call;
                instruction.operand = orEnded;
                replaced++;
            }
            yield return instruction;
        }
        if (replaced != 1) Log.Warn($"FsmState.{__originalMethod.Name}: expected one state-change check, found {replaced}");
    }
}

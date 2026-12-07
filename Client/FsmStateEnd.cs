using System;
using System.Collections.Generic;
using System.Reflection;
using HutongGames.PlayMaker;
using EnemySyncRevamped.Core.Client;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>
/// Game side of <see cref="StateEnds{TFsm,TState}"/>: a copy of an enemy another player runs stops a
/// state's remaining actions where its owner left the state (Patches/FsmPatches.cs), so it never runs
/// what the owner did not (a boss turning invincible on the copy only, like the Phantom).
/// </summary>
internal static class FsmStateEnd {
    /// <summary>The decisions (shared with the tests): which state ended on the owner, per FSM.</summary>
    private static readonly StateEnds<Fsm, FsmState> Ends =
        new((fsm, state) => fsm.Owner == null || !ReferenceEquals(state, fsm.ActiveState));

    /// <summary>A synced FSM is entering a state (before its actions run). Returns what <see cref="EndEntering"/> needs.</summary>
    public static Fsm? BeginEntering(Fsm fsm) => Ends.BeginEntering(fsm);

    public static void EndEntering(Fsm? previous) => Ends.EndEntering(previous);

    /// <summary>The transition gate refused one of this copy's own exits.</summary>
    public static void OnRefused(Fsm fsm) {
        if (!Ends.IsEntering(fsm)) return;
        var state = fsm.ActiveState;
        Ends.OnRefused(fsm, state, state != null && LooksAtHero(state.ActiveAction));
    }

    /// <summary>Stands in for <see cref="Fsm.IsSwitchingState"/> where a state decides whether to run more of its actions.</summary>
    public static bool SwitchingOrEnded(Fsm fsm) => fsm.IsSwitchingState || Ends.Ended(fsm, fsm.ActiveState);

    public static void Reset() => Ends.Reset();

    #region Exits that depend on the hero

    private static readonly Dictionary<Type, FieldInfo[]> TargetFields = new();

    /// <summary>
    /// The action decides by looking at a hero: a check of the hero by its type (alert ranges, "can
    /// the hero be hit"), or one with a field pointing at the hero (PlayMaker's global "Hero", or a
    /// player object).
    /// </summary>
    private static bool LooksAtHero(FsmStateAction? action) {
        if (action == null) return false;
        var type = action.GetType();
        string name = type.Name;
        if (name.IndexOf("Hero", StringComparison.Ordinal) >= 0 || name.IndexOf("AlertRange", StringComparison.Ordinal) >= 0) return true;
        foreach (var field in FieldsOf(type)) {
            switch (field.GetValue(action)) {
                case FsmGameObject variable when IsHero(variable):
                    return true;
                case FsmOwnerDefault owner when owner.OwnerOption == OwnerDefaultOption.SpecifyGameObject && owner.GameObject != null && IsHero(owner.GameObject):
                    return true;
            }
        }
        return false;
    }

    private static bool IsHero(FsmGameObject variable) {
        if (variable.Name == "Hero") return true;
        var value = variable.Value;
        return value != null && (Players.IsLocalHeroObject(value) || Players.IsRemotePlayerObject(value));
    }

    private static FieldInfo[] FieldsOf(Type type) {
        if (TargetFields.TryGetValue(type, out var known)) return known;
        var found = new List<FieldInfo>();
        for (var t = type; t != null && t != typeof(FsmStateAction); t = t.BaseType) {
            foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) {
                if (field.FieldType == typeof(FsmGameObject) || field.FieldType == typeof(FsmOwnerDefault)) found.Add(field);
            }
        }
        known = found.ToArray();
        TargetFields[type] = known;
        return known;
    }

    #endregion
}

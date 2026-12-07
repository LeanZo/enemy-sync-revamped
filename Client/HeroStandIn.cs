using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace EnemySyncRevamped.Client;

/// <summary>
/// Grabs and follow-up attacks also pull, carry and hide the hero directly from the enemy's own
/// state machine. On a copy of an enemy another player runs, those actions get an invisible object
/// instead of the local hero: the grab plays out with its normal timing, but nobody else is dragged
/// along. Actions that show the hero again or turn its body back on keep the real hero.
/// </summary>
internal static class HeroStandIn {
    /// <summary>The actions of a state that could move or hide the hero (mostly none).</summary>
    private sealed class Candidates {
        public readonly FsmStateAction[] Source;
        public readonly List<FsmStateAction> Found = new();

        public Candidates(FsmStateAction[] source) {
            Source = source;
            foreach (var action in source) {
                if (action != null && TargetOf(action) != null) Found.Add(action);
            }
        }
    }

    private static readonly ConditionalWeakTable<FsmState, Candidates> ByState = new();
    private static readonly FsmGameObject StandIn = new("Hero Stand In");
    private static Rigidbody2D? _body;

    /// <summary>
    /// Call before a state of this FSM runs. Returns what to pass to <see cref="End"/> afterwards
    /// (null when nothing was replaced).
    /// </summary>
    public static List<(FsmOwnerDefault Target, FsmGameObject Original)>? Begin(Fsm fsm, FsmState? state, bool entering) {
        if (state == null || !HeroGate.BlocksFrom(fsm, out var root)) return null;
        var candidates = CandidatesOf(state);
        if (candidates.Count == 0) return null;
        var hero = Players.Hero;
        if (hero == null) return null;

        List<(FsmOwnerDefault, FsmGameObject)>? replaced = null;
        foreach (var action in candidates) {
            if (GivesBack(action)) continue;
            var target = TargetOf(action);
            if (target == null || target.OwnerOption == OwnerDefaultOption.UseOwner) continue;
            var original = target.GameObject;
            if (original == null || ReferenceEquals(original, StandIn)) continue;
            var value = original.Value;
            if (value == null || !value.transform.IsChildOf(hero.transform)) continue;

            if (replaced == null) {
                replaced = new List<(FsmOwnerDefault, FsmGameObject)>();
                Prepare(hero.transform.position, entering);
            }
            replaced.Add((target, original));
            target.GameObject = StandIn;
        }
        if (replaced != null) EnemySync.Client.NoteHeroEffectBlocked(root);
        return replaced;
    }

    public static void End(List<(FsmOwnerDefault Target, FsmGameObject Original)>? replaced) {
        if (replaced == null) return;
        foreach (var (target, original) in replaced) target.GameObject = original;
    }

    private static void Prepare(Vector3 heroPosition, bool entering) {
        if (_body == null) {
            var obj = new GameObject("EnemySync Hero Stand In");
            Object.DontDestroyOnLoad(obj);
            _body = obj.AddComponent<Rigidbody2D>();
            _body.bodyType = RigidbodyType2D.Kinematic;
            StandIn.Value = obj;
            entering = true;
        }
        if (!entering) return;
        _body.transform.position = heroPosition;
        _body.linearVelocity = Vector2.zero;
    }

    private static List<FsmStateAction> CandidatesOf(FsmState state) {
        var source = state.Actions;
        if (!ByState.TryGetValue(state, out var known) || !ReferenceEquals(known.Source, source)) {
            // First time, or PlayMaker rebuilt the state's actions.
            ByState.Remove(state);
            known = new Candidates(source);
            ByState.Add(state, known);
        }
        return known.Found;
    }

    /// <summary>Shows the hero or turns its body back on: never refused, so nobody stays hidden or frozen.</summary>
    private static bool GivesBack(FsmStateAction action) => action switch {
        SetMeshRenderer a => a.active.Value,
        SetMeshRendererEveryFrame a => a.active.Value,
        SetCollider a => a.active.Value,
        SetIsKinematic2d a => !a.isKinematic.Value,
        _ => false
    };

    /// <summary>The object an action moves or hides: every kind of action the game's enemies use on the hero.</summary>
    private static FsmOwnerDefault? TargetOf(FsmStateAction action) => action switch {
        AnimateRigidBody2DPositionTo a => a.GameObject,
        AnimateRigidBody2DPositionToV2 a => a.GameObject,
        AnimateRigidBodyYPositionTo a => a.GameObject,
        AnimatePositionTo a => a.gameObject,
        MovePosition2dV2 a => a.gameObject,
        RigidBody2DSetPositionSafe a => a.Target,
        SetPosition a => a.gameObject,
        SetPosition2D a => a.GameObject,
        SetPosition2d a => a.gameObject,
        SetPositionToObject a => a.gameObject,
        SetPositionToObject2D a => a.gameObject,
        Translate a => a.gameObject,
        SetVelocity2d a => a.gameObject,
        SetVelocityAsAngle a => a.gameObject,
        DecelerateV2 a => a.gameObject,
        DecelerateXY a => a.gameObject,
        AccelerateToY a => a.gameObject,
        AddForce2d a => a.gameObject,
        ShoveFromWall a => a.gameObject,
        SetIsKinematic2d a => a.gameObject,
        SetCollider a => a.gameObject,
        SetMeshRenderer a => a.gameObject,
        SetMeshRendererEveryFrame a => a.gameObject,
        _ => null
    };
}

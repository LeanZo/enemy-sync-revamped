using System;
using System.Collections.Generic;

namespace EnemySyncRevamped.Core.Client;

/// <summary>
/// A copy of an enemy another player runs cannot leave a state by itself: the transition gate
/// refuses its own exits, and the copy waits for the owner's next state. But the game's FSM only
/// stops a state's remaining actions when the state is really left. So after a refused exit the
/// copy ran the rest of the state, which the owner never runs. A boss could then turn invincible
/// on the copy only (the Phantom's "Final Phase?" check), and only its owner could hurt it.
///
/// This remembers, per FSM, the state whose exit was refused while its actions were being started.
/// The FSM then treats that state as left: its remaining actions do not start, like on the owner.
/// Exits decided by where the local hero is are the exception: that check can come out
/// differently in each game, so those copies keep running the state as before.
/// </summary>
/// <typeparam name="TFsm">The game's FSM.</typeparam>
/// <typeparam name="TState">One of its states.</typeparam>
public sealed class StateEnds<TFsm, TState> where TFsm : class where TState : class {
    private const int MaxRemembered = 256;

    private readonly Dictionary<TFsm, TState> _ended = new();
    private readonly Func<TFsm, TState, bool> _isStale;
    private TFsm? _entering;

    /// <param name="isStale">The FSM is gone or has left that state (for clearing out old entries).</param>
    public StateEnds(Func<TFsm, TState, bool> isStale) {
        _isStale = isStale;
    }

    public int Count => _ended.Count;

    /// <summary>A synced FSM enters a state, before its actions start. Returns what <see cref="EndEntering"/> needs.</summary>
    public TFsm? BeginEntering(TFsm fsm) {
        if (_ended.Count > 0) _ended.Remove(fsm);
        var previous = _entering;
        _entering = fsm;
        return previous;
    }

    /// <summary>The state's actions have all started (or the entry failed).</summary>
    public void EndEntering(TFsm? previous) => _entering = previous;

    /// <summary>This FSM is starting a state's actions right now.</summary>
    public bool IsEntering(TFsm fsm) => ReferenceEquals(fsm, _entering);

    /// <summary>The transition gate refused one of this copy's own exits from <paramref name="state"/>.</summary>
    /// <param name="decidedByHero">The action that tried to leave looks at a hero.</param>
    public void OnRefused(TFsm fsm, TState? state, bool decidedByHero) {
        if (!IsEntering(fsm) || state == null || decidedByHero) return;
        if (_ended.Count >= MaxRemembered) Prune();
        _ended[fsm] = state;
    }

    /// <summary>The owner left <paramref name="activeState"/> at this point: no more of its actions start here.</summary>
    public bool Ended(TFsm fsm, TState? activeState) {
        if (_ended.Count == 0 || !_ended.TryGetValue(fsm, out var state)) return false;
        if (activeState != null && EqualityComparer<TState>.Default.Equals(state, activeState)) return true;
        _ended.Remove(fsm);
        return false;
    }

    private void Prune() {
        var stale = new List<TFsm>();
        foreach (var pair in _ended) {
            if (_isStale(pair.Key, pair.Value)) stale.Add(pair.Key);
        }
        foreach (var fsm in stale) _ended.Remove(fsm);
    }

    /// <summary>New room or connection.</summary>
    public void Reset() {
        _ended.Clear();
        _entering = null;
    }
}

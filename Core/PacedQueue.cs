using System;
using System.Collections.Generic;
using EnemySyncRevamped.Protocol;
using SSMP.Networking.Packet;

namespace EnemySyncRevamped.Core;

/// <summary>
/// Hands packets to SSMP little by little. SSMP cuts a message over 1200 bytes into pieces, and one
/// lost or mixed-up piece can leave that player unable to send anything again. Keeping messages small
/// avoids the cut. With little to send, packets leave at once.
/// </summary>
public sealed class PacedQueue {
    /// <summary>Most bytes that can leave at once.</summary>
    public const int Burst = 350;

    /// <summary>SSMP sends 20 to 60 times a second: even the slowest rate stays well under 1200 bytes a message.</summary>
    public const int BytesPerSecond = 12000;

    private sealed class Item {
        public int Size;
        public Action Send = () => { };
    }

    private readonly object _lock = new();
    private readonly Func<double> _clock;
    private readonly LengthCountingPacket _counter = new();

    private readonly Queue<Item> _urgent = new();

    /// <summary>Repeats of what teammates should already know. They carry sequence numbers, so they may arrive late.</summary>
    private readonly Queue<Item> _refreshes = new();

    /// <summary>Enemies and tools with a position to send, in turn. Only the latest one of each is kept.</summary>
    private readonly Queue<ulong> _stateTurns = new();
    private readonly Dictionary<ulong, Item> _states = new();

    private double _budget = Burst;
    private double _lastTime = double.NaN;
    private bool _refreshNext;

    public PacedQueue(Func<double> clock) {
        _clock = clock;
    }

    public bool IsEmpty {
        get {
            lock (_lock) return Empty;
        }
    }

    private bool Empty => _urgent.Count == 0 && _refreshes.Count == 0 && _stateTurns.Count == 0;

    public void Add(IPacketData packet, Action send) {
        lock (_lock) {
            _counter.Reset();
            packet.WriteData(_counter);
            var item = new Item { Size = _counter.Length, Send = send };
            switch (packet) {
                case EntityStatePacket state:
                    AddState(state.EntityId, item);
                    break;
                case ToolPacket tool:
                    AddState((1ul << 32) | ((ulong)tool.PlayerId << 16) | tool.ToolId, item);
                    break;
                case FsmStatePacket { IsRefresh: true }:
                    _refreshes.Enqueue(item);
                    break;
                default:
                    _urgent.Enqueue(item);
                    break;
            }
            SendDue();
        }
    }

    private void AddState(ulong key, Item item) {
        if (!_states.ContainsKey(key)) _stateTurns.Enqueue(key);
        _states[key] = item;
    }

    /// <summary>Sends what is due. Call often (every frame or so).</summary>
    public void Flush() {
        lock (_lock) SendDue();
    }

    public void Clear() {
        lock (_lock) {
            _urgent.Clear();
            _refreshes.Clear();
            _stateTurns.Clear();
            _states.Clear();
        }
    }

    private void SendDue() {
        double now = _clock();
        if (!double.IsNaN(_lastTime) && now > _lastTime) _budget = Math.Min(Burst, _budget + (now - _lastTime) * BytesPerSecond);
        _lastTime = now;

        while (!Empty) {
            var queue = NextQueue();
            var item = queue?.Peek() ?? _states[_stateTurns.Peek()];
            // A packet bigger than a full budget still leaves, alone.
            if (item.Size > _budget && _budget < Burst) return;

            if (queue != null) queue.Dequeue();
            else _states.Remove(_stateTurns.Dequeue());
            _refreshNext = queue == null;
            _budget -= item.Size;
            item.Send();
        }
    }

    /// <summary>Urgent packets first, then positions and refreshes in turn. Null: positions.</summary>
    private Queue<Item>? NextQueue() {
        if (_urgent.Count > 0) return _urgent;
        if (_refreshes.Count > 0 && (_refreshNext || _stateTurns.Count == 0)) return _refreshes;
        return null;
    }
}

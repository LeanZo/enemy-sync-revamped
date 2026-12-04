using System;
using System.Collections.Generic;
using System.Linq;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Protocol;
using SSMP.Networking.Packet;

namespace EnemySyncRevamped.Server;

/// <summary>The server's outgoing packets, with one <see cref="PacedQueue"/> for each player.</summary>
public sealed class PacedOutbox : IServerOutbox {
    private readonly IServerOutbox _network;
    private readonly Func<double> _clock;
    private readonly Dictionary<ushort, PacedQueue> _queues = new();

    public PacedOutbox(IServerOutbox network, Func<double> clock) {
        _network = network;
        _clock = clock;
    }

    public void Send<T>(PacketId id, T packet, ushort recipient) where T : IPacketData, new() {
        PacedQueue queue;
        lock (_queues) {
            if (!_queues.TryGetValue(recipient, out queue!)) _queues[recipient] = queue = new PacedQueue(_clock);
        }
        queue.Add(packet, () => _network.Send(id, packet, recipient));
    }

    /// <summary>Sends what is due. Returns whether anything still waits.</summary>
    public bool Flush() {
        PacedQueue[] queues;
        lock (_queues) queues = _queues.Values.ToArray();
        foreach (var queue in queues) queue.Flush();
        return queues.Any(q => !q.IsEmpty);
    }

    /// <summary>The player left: nothing more goes to them.</summary>
    public void Forget(ushort player) {
        lock (_queues) {
            if (_queues.TryGetValue(player, out var queue)) queue.Clear();
            _queues.Remove(player);
        }
    }

    public void Clear() {
        lock (_queues) {
            foreach (var queue in _queues.Values) queue.Clear();
            _queues.Clear();
        }
    }
}

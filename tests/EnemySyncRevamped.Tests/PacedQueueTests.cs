using System.Collections.Generic;
using System.Linq;
using EnemySyncRevamped.Core;
using EnemySyncRevamped.Protocol;
using Xunit;

namespace EnemySyncRevamped.Tests;

public class PacedQueueTests {
    private double _now;
    private readonly List<string> _sent = new();
    private readonly PacedQueue _queue;

    public PacedQueueTests() {
        _queue = new PacedQueue(() => _now);
    }

    private void State(uint enemy, string name) => _queue.Add(new EntityStatePacket { EntityId = enemy }, () => _sent.Add(name));
    private void Hit(string name) => _queue.Add(new DamagePacket(), () => _sent.Add(name));
    private void Refresh(string name) => _queue.Add(new FsmStatePacket { IsRefresh = true, StateName = "Idle" }, () => _sent.Add(name));

    private void SendAll() {
        for (int i = 0; i < 1000 && !_queue.IsEmpty; i++) {
            _now += 0.015;
            _queue.Flush();
        }
        Assert.True(_queue.IsEmpty);
    }

    [Fact]
    public void WithLittleToSend_PacketsLeaveAtOnce() {
        Hit("hit");
        State(1, "state");
        Refresh("refresh");
        Assert.Equal(new[] { "hit", "state", "refresh" }, _sent);
    }

    [Fact]
    public void Hits_PassEverythingThatWaits_AndStayInOrder() {
        for (uint i = 0; i < 40; i++) State(i, "state");
        for (int i = 0; i < 40; i++) Refresh("refresh");
        int before = _sent.Count;
        for (int i = 0; i < 20; i++) Hit("hit" + i);
        SendAll();
        Assert.Equal(Enumerable.Range(0, 20).Select(i => "hit" + i), _sent.Skip(before).Take(20));
        Assert.Equal(100, _sent.Count);
    }

    [Fact]
    public void OnlyAnEnemysLatestPosition_IsSent() {
        for (uint i = 0; i < 20; i++) State(i, "filler");
        State(99, "old");
        State(99, "new");
        SendAll();
        Assert.DoesNotContain("old", _sent);
        Assert.Single(_sent, s => s == "new");
    }

    [Fact]
    public void Positions_KeepMoving_WhileManyRefreshesWait() {
        for (int i = 0; i < 60; i++) Refresh("refresh");
        int before = _sent.Count;
        for (uint i = 0; i < 5; i++) State(i, "state");
        SendAll();
        Assert.True(_sent.Skip(before).Take(11).Count(s => s == "state") == 5, string.Join(" ", _sent));
    }

    [Fact]
    public void APacketLargerThanTheBudget_StillLeaves() {
        Hit("first");
        _queue.Add(new SceneEnterPacket { Scene = new string('x', 900) }, () => _sent.Add("large"));
        Hit("last");
        SendAll();
        Assert.Equal(new[] { "first", "large", "last" }, _sent);
    }
}

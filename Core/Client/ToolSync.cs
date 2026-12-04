using System;
using System.Collections.Generic;
using EnemySyncRevamped.Protocol;

namespace EnemySyncRevamped.Core.Client;

/// <summary>Where a tool is.</summary>
public struct ToolPose {
    public float X;
    public float Y;
    public float Z;
    public float Rotation;
    public float ScaleX;
    public float ScaleY;
}

/// <summary>A tool of the local player in the game world: a thrown pin, a bomb, its explosion.</summary>
public interface IToolSource {
    /// <summary>Still in the world.</summary>
    bool IsActive { get; }

    ToolPose Pose { get; }

    /// <summary>Which of its parts are shown and what they play.</summary>
    byte[] Look { get; }
}

/// <summary>What a teammate's tool looks like on this screen. It never touches anything.</summary>
public interface IToolCopy {
    void Move(in ToolPose pose);

    void SetLook(byte[] look);

    void Remove();
}

/// <summary>
/// Shows the players' tools to each other. The game that used a tool runs it; everyone else only sees
/// a copy of how it looks there.
/// </summary>
public sealed class ToolSync {
    /// <summary>A moving tool is sent this often, or less when there are many.</summary>
    public const double SendInterval = 0.04;

    /// <summary>Most packets a second for all tools of this player together.</summary>
    public const double PacketsPerSecond = 60;

    /// <summary>A resting tool is repeated this often, for players who arrive later or missed it.</summary>
    public const double RepeatInterval = 1;

    /// <summary>After its last change it is repeated quickly for a moment: that packet may have been lost.</summary>
    private const double SettleTime = 0.35;
    private const double SettleRepeatInterval = 0.1;

    /// <summary>A copy that is not heard of for this long is removed.</summary>
    public const double CopyTimeout = 3.5;

    /// <summary>Most sounds a second, and how many may come at once.</summary>
    public const int SoundsPerSecond = 20;
    public const int SoundsAtOnce = 10;

    private const int GoneRepeats = 3;
    private const double GoneRepeatInterval = 0.1;

    /// <summary>A copy takes as long to reach its next position as the last one took to arrive, within this.</summary>
    private const double ShortestMove = 0.02;
    private const double LongestMove = 0.15;

    /// <summary>Farther than this in one step, it was moved there rather than flown.</summary>
    private const float JumpDistance = 25;

    private sealed class LocalTool {
        public IToolSource Source = null!;
        public ushort Id;
        public ushort Seq;
        public uint Prefab;
        public bool Poisoned;
        public ToolPose Pose;
        public byte[] Look = Array.Empty<byte>();
        public bool Sent;
        public double SentAt;
        public double ChangedAt = double.MinValue;
        public int GoneLeft = GoneRepeats;
    }

    private sealed class RemoteTool {
        public IToolCopy? Copy;
        public bool Heard;
        public ushort Seq;
        public double HeardAt;
        public ToolPose From;
        public ToolPose To;
        public ToolPose Shown;
        public double MoveStart;
        public double MoveTime;
        public byte[]? NextLook;
        public bool Gone;
    }

    private readonly EnemySyncClient _client;
    private readonly List<LocalTool> _local = new();
    private readonly Dictionary<uint, RemoteTool> _remote = new();
    private readonly List<uint> _expired = new();
    private ushort _lastId;
    private double _soundsUsed;
    private double _soundAt;

    public ToolSync(EnemySyncClient client) {
        _client = client;
    }

    /// <summary>The local player's game made this tool just now.</summary>
    public void Track(IToolSource source, uint prefab, bool poisoned) {
        if (_client.Active) _local.Add(new LocalTool { Source = source, Id = ++_lastId, Prefab = prefab, Poisoned = poisoned });
    }

    /// <summary>The room changed or the connection is gone: teammates' tools are not here any more.</summary>
    public void Reset() {
        foreach (var tool in _remote.Values) tool.Copy?.Remove();
        _remote.Clear();
    }

    /// <summary>Every frame, after the game moved everything.</summary>
    public void Update() {
        double now = _client.Now;
        SendLocal(now);
        MoveCopies(now);
    }

    #region This player's tools

    private void SendLocal(double now) {
        if (_local.Count == 0) return;
        if (!_client.Active) {
            _local.Clear();
            return;
        }

        bool audience = _client.HasAudience;
        int moving = 0;
        foreach (var tool in _local) {
            if (now - tool.ChangedAt < SettleTime) moving++;
        }
        double interval = Math.Max(SendInterval, moving / PacketsPerSecond);
        for (int i = _local.Count - 1; i >= 0; i--) {
            var tool = _local[i];
            if (!tool.Source.IsActive) {
                // Never shown to anyone, or told often enough that it is gone.
                if (!tool.Sent || tool.GoneLeft == 0) _local.RemoveAt(i);
                else if (tool.GoneLeft == GoneRepeats || now - tool.SentAt >= GoneRepeatInterval) {
                    tool.GoneLeft--;
                    Send(tool, now, ToolPacket.FlagGone);
                }
                continue;
            }

            if (!audience || tool.Sent && now - tool.SentAt < interval) continue;
            var pose = tool.Source.Pose;
            var look = tool.Source.Look;
            bool changed = !tool.Sent || !IsSame(pose, tool.Pose) || !IsSame(look, tool.Look);
            if (changed) tool.ChangedAt = now;
            else if (now - tool.SentAt < (now - tool.ChangedAt < SettleTime ? SettleRepeatInterval : RepeatInterval)) continue;
            tool.Pose = pose;
            tool.Look = look;
            Send(tool, now, 0);
        }
    }

    private void Send(LocalTool tool, double now, byte flags) {
        tool.Sent = true;
        tool.SentAt = now;
        if (tool.Poisoned) flags |= ToolPacket.FlagPoisoned;
        _client.Host.Send(PacketId.Tool, new ToolPacket {
            ToolId = tool.Id, Seq = ++tool.Seq, Room = Fnv1a.Hash(_client.CurrentRoom), Prefab = tool.Prefab, Flags = flags,
            X = tool.Pose.X, Y = tool.Pose.Y, Z = tool.Pose.Z,
            Rotation = tool.Pose.Rotation, ScaleX = tool.Pose.ScaleX, ScaleY = tool.Pose.ScaleY, Look = tool.Look
        });
    }

    /// <summary>One of the local player's tools makes a sound.</summary>
    public void SendSound(uint clip, float x, float y, float pitch, float volume) {
        if (!_client.Active || !_client.HasAudience) return;
        double now = _client.Now;
        _soundsUsed = Math.Max(0, _soundsUsed - (now - _soundAt) * SoundsPerSecond);
        _soundAt = now;
        if (_soundsUsed + 1 > SoundsAtOnce) return;
        _soundsUsed++;
        _client.Host.Send(PacketId.ToolSound, new ToolSoundPacket {
            Room = Fnv1a.Hash(_client.CurrentRoom), Clip = clip, X = x, Y = y, Pitch = pitch, Volume = volume
        });
    }

    private static bool IsSame(in ToolPose a, in ToolPose b) {
        return Math.Abs(a.X - b.X) < 0.01f && Math.Abs(a.Y - b.Y) < 0.01f && Math.Abs(a.Z - b.Z) < 0.001f &&
               Math.Abs(a.Rotation - b.Rotation) < 0.5f && Math.Abs(a.ScaleX - b.ScaleX) < 0.01f && Math.Abs(a.ScaleY - b.ScaleY) < 0.01f;
    }

    private static bool IsSame(byte[] a, byte[] b) {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    #endregion

    #region Teammates' tools

    public void OnTool(ToolPacket packet) {
        if (!_client.Active || packet.PlayerId == _client.LocalId || packet.Room != Fnv1a.Hash(_client.CurrentRoom)) return;

        double now = _client.Now;
        uint key = ((uint)packet.PlayerId << 16) | packet.ToolId;
        bool gone = (packet.Flags & ToolPacket.FlagGone) != 0;
        if (_remote.TryGetValue(key, out var tool)) {
            // Older than what is already shown, or late news of a tool that is gone.
            if (tool.Gone || (short)(packet.Seq - tool.Seq) <= 0) return;
        } else {
            if (gone) return;
            _remote[key] = tool = new RemoteTool();
            tool.Copy = _client.Host.CreateToolCopy(packet.PlayerId, packet.Prefab, (packet.Flags & ToolPacket.FlagPoisoned) != 0);
        }

        bool first = !tool.Heard;
        tool.Heard = true;
        double sinceLast = now - tool.HeardAt;
        tool.Seq = packet.Seq;
        tool.HeardAt = now;
        tool.Gone = gone;

        var pose = new ToolPose {
            X = packet.X, Y = packet.Y, Z = packet.Z, Rotation = packet.Rotation, ScaleX = packet.ScaleX, ScaleY = packet.ScaleY
        };
        bool moved = first || !IsSame(pose, tool.To);
        if (moved) ShowNextLook(tool);
        tool.NextLook = packet.Look;
        if (!moved) return;

        tool.From = first || Math.Abs(pose.X - tool.Shown.X) + Math.Abs(pose.Y - tool.Shown.Y) > JumpDistance ? pose : tool.Shown;
        tool.To = pose;
        tool.MoveStart = now;
        tool.MoveTime = Math.Min(LongestMove, Math.Max(ShortestMove, sinceLast));
        if (first) Move(tool, now + tool.MoveTime);
    }

    public void OnSound(ToolSoundPacket packet) {
        if (!_client.Active || packet.PlayerId == _client.LocalId || packet.Room != Fnv1a.Hash(_client.CurrentRoom)) return;
        _client.Host.PlayToolSound(packet);
    }

    /// <summary>The player left the room.</summary>
    public void OnPlayerGone(ushort player) {
        foreach (var entry in _remote) {
            if (entry.Key >> 16 == player) entry.Value.Gone = true;
        }
    }

    private void MoveCopies(double now) {
        foreach (var entry in _remote) {
            var tool = entry.Value;
            Move(tool, now);
            bool arrived = now >= tool.MoveStart + tool.MoveTime;
            if (tool.Gone && arrived) {
                tool.Copy?.Remove();
                tool.Copy = null;
            }
            // What is gone is remembered for a while, so a late packet does not bring it back.
            if (now - tool.HeardAt > CopyTimeout) _expired.Add(entry.Key);
        }
        foreach (uint key in _expired) {
            _remote[key].Copy?.Remove();
            _remote.Remove(key);
        }
        _expired.Clear();
    }

    private static void Move(RemoteTool tool, double now) {
        if (tool.Copy == null) return;
        float t = (float)Math.Min(1, Math.Max(0, (now - tool.MoveStart) / tool.MoveTime));
        var pose = tool.To;
        pose.X = tool.From.X + (tool.To.X - tool.From.X) * t;
        pose.Y = tool.From.Y + (tool.To.Y - tool.From.Y) * t;
        float turn = (tool.To.Rotation - tool.From.Rotation) % 360;
        if (turn > 180) turn -= 360;
        if (turn < -180) turn += 360;
        pose.Rotation = tool.From.Rotation + turn * t;
        tool.Shown = pose;
        tool.Copy.Move(pose);
        // It starts to look different (stuck in a wall, broken) where that happened.
        if (t >= 1) ShowNextLook(tool);
    }

    private static void ShowNextLook(RemoteTool tool) {
        if (tool.NextLook == null) return;
        tool.Copy?.SetLook(tool.NextLook);
        tool.NextLook = null;
    }

    #endregion
}

using System;
using System.Collections.Generic;
using EnemySyncRevamped.Core.Client;

namespace EnemySyncRevamped.Tests.Simulation;

/// <summary>A thrown tool in the game of the player who threw it.</summary>
public sealed class SimTool : IToolSource {
    public string Name = "Tool Pin";
    public float X;
    public float Y;
    public float VX;
    public float WallX = float.MaxValue;

    /// <summary>Seconds it lasts in the world.</summary>
    public double Lifetime = 2;

    public bool Stuck => X >= WallX;
    public bool IsActive => Lifetime > 0;
    public ToolPose Pose => new() { X = X, Y = Y, ScaleX = 1, ScaleY = 1 };

    /// <summary>It looks different once it is stuck in the wall.</summary>
    public byte[] Look => new[] { Stuck ? (byte)2 : (byte)1 };

    public void Update(double dt) {
        Lifetime -= dt;
        X = Math.Min(WallX, X + VX * (float)dt);
    }
}

public sealed class SimToolCopy : IToolCopy {
    public readonly ushort Player;
    public readonly uint Prefab;
    public readonly bool Poisoned;
    public readonly List<float> Path = new();

    /// <summary>Each look it had, and where.</summary>
    public readonly List<(byte Look, float X)> Looks = new();

    public bool Removed;

    public SimToolCopy(ushort player, uint prefab, bool poisoned) {
        Player = player;
        Prefab = prefab;
        Poisoned = poisoned;
    }

    public float X => Path[Path.Count - 1];

    public void Move(in ToolPose pose) => Path.Add(pose.X);

    public void SetLook(byte[] look) {
        if (Looks.Count == 0 || Looks[Looks.Count - 1].Look != look[0]) Looks.Add((look[0], X));
    }

    public void Remove() => Removed = true;
}

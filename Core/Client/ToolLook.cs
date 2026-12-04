using System;
using System.Collections.Generic;

namespace EnemySyncRevamped.Core.Client;

/// <summary>What one part of a tool (a game object inside it) can do that is visible or audible.</summary>
[Flags]
public enum ToolPartKind : byte {
    None = 0,
    Picture = 1,
    Particles = 2,
    Sound = 4,

    /// <summary>Plays the game's sprite animations.</summary>
    Clips = 8,

    /// <summary>Uses Unity's animation system.</summary>
    Animator = 16,

    /// <summary>A sprite that poison can tint.</summary>
    Tinted = 32,

    /// <summary>Turned by the tool's own logic.</summary>
    Turns = 64,

    /// <summary>Put somewhere else or stretched by the tool's own logic.</summary>
    Moves = 128
}

public readonly struct ToolPart {
    /// <summary>Index of the part it is inside of (-1 for the tool itself, which is the first part).</summary>
    public readonly int Parent;

    public readonly ToolPartKind Kind;

    public ToolPart(int parent, ToolPartKind kind) {
        Parent = parent;
        Kind = kind;
    }

    public bool Is(ToolPartKind kind) => (Kind & kind) != 0;
}

/// <summary>How one part looks right now.</summary>
public struct ToolPartLook {
    /// <summary>Switched on. Nothing else counts when it or a part around it is off.</summary>
    public bool Active;

    public bool Visible;
    public bool Emitting;
    public bool Sounding;

    /// <summary>The sprite animation (0: none).</summary>
    public ushort Clip;

    /// <summary>The state of Unity's animation system (0: unknown).</summary>
    public int AnimatorState;

    public ToolTint Tint;

    /// <summary>The tint's colour (0xRRGGBB), or its hue shift in thousandths, counted from -1.</summary>
    public int TintValue;

    /// <summary>Its own turn, in steps of 1/256 of a full one.</summary>
    public byte Turn;

    /// <summary>It is not at its usual place or size (see the four numbers below, in hundredths).</summary>
    public bool Moved;
    public short X;
    public short Y;
    public short ScaleX;
    public short ScaleY;
}

public enum ToolTint : byte {
    None = 0,
    Colour = 1,
    HueShift = 2
}

/// <summary>Packs the look of all parts of a tool into a few bytes. Both games know the list of parts.</summary>
public static class ToolLook {
    public const int MaxBytes = byte.MaxValue;

    public static byte[] Encode(IReadOnlyList<ToolPart> parts, ToolPartLook[] looks) {
        var bits = new BitWriter();
        for (int i = 0; i < parts.Count; i++) {
            var part = parts[i];
            if (part.Parent >= 0 && !IsShown(parts, looks, part.Parent)) continue;
            var look = looks[i];
            bits.Write(look.Active ? 1u : 0, 1);
            if (!look.Active) continue;
            if (part.Is(ToolPartKind.Picture)) bits.Write(look.Visible ? 1u : 0, 1);
            if (part.Is(ToolPartKind.Particles)) bits.Write(look.Emitting ? 1u : 0, 1);
            if (part.Is(ToolPartKind.Sound)) bits.Write(look.Sounding ? 1u : 0, 1);
            if (part.Is(ToolPartKind.Clips)) bits.Write(look.Clip, 16);
            if (part.Is(ToolPartKind.Animator)) bits.Write(unchecked((uint)look.AnimatorState), 32);
            if (part.Is(ToolPartKind.Tinted)) {
                bits.Write((uint)look.Tint, 2);
                if (look.Tint != ToolTint.None) bits.Write(unchecked((uint)look.TintValue) & 0xFFFFFF, 24);
            }
            if (part.Is(ToolPartKind.Turns)) {
                bits.Write(look.Turn != 0 ? 1u : 0, 1);
                if (look.Turn != 0) bits.Write(look.Turn, 8);
            }
            if (part.Is(ToolPartKind.Moves)) {
                bits.Write(look.Moved ? 1u : 0, 1);
                if (look.Moved) {
                    bits.Write((ushort)look.X, 16);
                    bits.Write((ushort)look.Y, 16);
                    bits.Write((ushort)look.ScaleX, 16);
                    bits.Write((ushort)look.ScaleY, 16);
                }
            }
        }
        var bytes = bits.ToArray();
        return bytes.Length <= MaxBytes ? bytes : Array.Empty<byte>();
    }

    /// <summary>Returns false (and leaves the looks as they are) when the bytes do not fit this list of parts.</summary>
    public static bool TryDecode(IReadOnlyList<ToolPart> parts, byte[] bytes, ToolPartLook[] looks) {
        var result = new ToolPartLook[parts.Count];
        var bits = new BitReader(bytes);
        for (int i = 0; i < parts.Count; i++) {
            var part = parts[i];
            if (part.Parent >= 0 && !IsShown(parts, result, part.Parent)) continue;
            ref var look = ref result[i];
            look.Active = bits.Read(1) != 0;
            if (!look.Active) continue;
            if (part.Is(ToolPartKind.Picture)) look.Visible = bits.Read(1) != 0;
            if (part.Is(ToolPartKind.Particles)) look.Emitting = bits.Read(1) != 0;
            if (part.Is(ToolPartKind.Sound)) look.Sounding = bits.Read(1) != 0;
            if (part.Is(ToolPartKind.Clips)) look.Clip = (ushort)bits.Read(16);
            if (part.Is(ToolPartKind.Animator)) look.AnimatorState = unchecked((int)bits.Read(32));
            if (part.Is(ToolPartKind.Tinted)) {
                look.Tint = (ToolTint)bits.Read(2);
                if (look.Tint != ToolTint.None) look.TintValue = (int)bits.Read(24);
            }
            if (part.Is(ToolPartKind.Turns) && bits.Read(1) != 0) look.Turn = (byte)bits.Read(8);
            if (part.Is(ToolPartKind.Moves) && bits.Read(1) != 0) {
                look.Moved = true;
                look.X = (short)bits.Read(16);
                look.Y = (short)bits.Read(16);
                look.ScaleX = (short)bits.Read(16);
                look.ScaleY = (short)bits.Read(16);
            }
        }
        if (!bits.FullyRead) return false;
        Array.Copy(result, looks, result.Length);
        return true;
    }

    private static bool IsShown(IReadOnlyList<ToolPart> parts, ToolPartLook[] looks, int index) {
        for (; index >= 0; index = parts[index].Parent) {
            if (!looks[index].Active) return false;
        }
        return true;
    }

    private sealed class BitWriter {
        private readonly List<byte> _bytes = new();
        private int _used = 8;

        public void Write(uint value, int count) {
            for (int i = 0; i < count; i++) {
                if (_used == 8) {
                    _bytes.Add(0);
                    _used = 0;
                }
                if ((value >> i & 1) != 0) _bytes[_bytes.Count - 1] |= (byte)(1 << _used);
                _used++;
            }
        }

        public byte[] ToArray() => _bytes.ToArray();
    }

    private sealed class BitReader {
        private readonly byte[] _bytes;
        private int _position;

        public BitReader(byte[] bytes) {
            _bytes = bytes;
        }

        /// <summary>Everything was there, and nothing but padding is left.</summary>
        public bool FullyRead => (_position + 7) / 8 == _bytes.Length;

        public uint Read(int count) {
            uint value = 0;
            for (int i = 0; i < count; i++, _position++) {
                if (_position / 8 < _bytes.Length && (_bytes[_position / 8] >> (_position % 8) & 1) != 0) value |= 1u << i;
            }
            return value;
        }
    }
}

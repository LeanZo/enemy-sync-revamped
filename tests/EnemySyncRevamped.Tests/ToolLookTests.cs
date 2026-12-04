using System;
using System.Collections.Generic;
using System.Linq;
using EnemySyncRevamped.Core.Client;
using Xunit;

namespace EnemySyncRevamped.Tests;

public class ToolLookTests {
    private static readonly ToolPartKind[] Kinds = Enum.GetValues<ToolPartKind>();

    [Fact]
    public void EveryLookArrivesAsItWas() {
        var random = new Random(5);
        for (int run = 0; run < 500; run++) {
            var parts = new List<ToolPart>();
            int count = random.Next(1, 40);
            for (int i = 0; i < count; i++) parts.Add(new ToolPart(i == 0 ? -1 : random.Next(i), RandomKind(random)));
            var looks = parts.Select(p => RandomLook(random, p)).ToArray();

            byte[] bytes = ToolLook.Encode(parts, looks);
            var arrived = new ToolPartLook[count];
            Assert.True(ToolLook.TryDecode(parts, bytes, arrived) || bytes.Length == 0);
            if (bytes.Length == 0) continue;

            for (int i = 0; i < count; i++) {
                bool shown = true;
                for (int p = i; p >= 0; p = parts[p].Parent) shown &= looks[p].Active;
                if (shown) Assert.Equal(looks[i], arrived[i]);
                else Assert.False(IsShown(parts, arrived, i));
            }
        }
    }

    [Fact]
    public void ALookOfAnotherTool_IsRefused() {
        var pin = new[] { new ToolPart(-1, ToolPartKind.Picture | ToolPartKind.Clips) };
        var bomb = new[] { new ToolPart(-1, ToolPartKind.Picture | ToolPartKind.Animator) };
        byte[] bytes = ToolLook.Encode(bomb, new[] { new ToolPartLook { Active = true, AnimatorState = 77 } });
        var looks = new ToolPartLook[1];
        Assert.False(ToolLook.TryDecode(pin, bytes, looks));
        Assert.False(looks[0].Active);
    }

    private static bool IsShown(List<ToolPart> parts, ToolPartLook[] looks, int index) {
        for (; index >= 0; index = parts[index].Parent) {
            if (!looks[index].Active) return false;
        }
        return true;
    }

    private static ToolPartKind RandomKind(Random random) {
        var kind = ToolPartKind.None;
        foreach (var k in Kinds) {
            if (random.Next(4) == 0) kind |= k;
        }
        return kind;
    }

    private static ToolPartLook RandomLook(Random random, ToolPart part) {
        var look = new ToolPartLook { Active = random.Next(4) != 0 };
        if (!look.Active) return look;
        if (part.Is(ToolPartKind.Picture)) look.Visible = random.Next(2) == 0;
        if (part.Is(ToolPartKind.Particles)) look.Emitting = random.Next(2) == 0;
        if (part.Is(ToolPartKind.Sound)) look.Sounding = random.Next(2) == 0;
        if (part.Is(ToolPartKind.Clips)) look.Clip = (ushort)random.Next(ushort.MaxValue + 1);
        if (part.Is(ToolPartKind.Animator)) look.AnimatorState = random.Next(int.MinValue, int.MaxValue);
        if (part.Is(ToolPartKind.Tinted)) {
            look.Tint = (ToolTint)random.Next(3);
            if (look.Tint != ToolTint.None) look.TintValue = random.Next(0x1000000);
        }
        if (part.Is(ToolPartKind.Turns)) look.Turn = (byte)random.Next(256);
        if (part.Is(ToolPartKind.Moves) && random.Next(2) == 0) {
            look.Moved = true;
            look.X = (short)random.Next(short.MinValue, short.MaxValue + 1);
            look.Y = (short)random.Next(short.MinValue, short.MaxValue + 1);
            look.ScaleX = (short)random.Next(short.MinValue, short.MaxValue + 1);
            look.ScaleY = (short)random.Next(short.MinValue, short.MaxValue + 1);
        }
        return look;
    }
}

using System.IO.Compression;
using Jus.Game;
using Jus.Game.Engine;
using static Jus.Host.ControllerButton;

namespace Jus.Host;

internal static class ControllerLayouts
{
    private static readonly Dictionary<LayoutFamily, uint[]> Images = [];
    public static uint[] Image(LayoutFamily family)
    {
        if (family == LayoutFamily.Auto) family = LayoutFamily.Xbox;
        if (Images.TryGetValue(family, out var pixels)) return pixels;
        using var stream = typeof(ControllerLayouts).Assembly.GetManifestResourceStream("controller-layouts.pack")!;
        using var archive = new ZipArchive(stream);
        using var reader = new BinaryReader(archive.GetEntry($"{family}.bgra")!.Open());
        if (reader.ReadInt32() != 112 || reader.ReadInt32() != 78) throw new InvalidDataException("Invalid controller image");
        pixels = new uint[112 * 78];
        reader.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pixels.AsSpan()));
        return Images[family] = pixels;
    }

    public static void Draw(IScreen s, LayoutFamily family, int x, int y) =>
        Gfx.Blit(s, new Texels(Image(family), 32, false, 0, 112, true), new Paint([]), x, y, 112, 78);

    public static string Label(LayoutFamily family, ControllerButton button)
    {
        bool ps = family == LayoutFamily.PlayStation, n = family == LayoutFamily.Nintendo;
        return button switch
        {
            A => ps ? "Cross" : n ? "B" : "A", B => ps ? "Circle" : n ? "A" : "B",
            X => ps ? "Square" : n ? "Y" : "X", Y => ps ? "Triangle" : n ? "X" : "Y",
            LeftShoulder => ps ? "L1" : n ? "L" : "LB", RightShoulder => ps ? "R1" : n ? "R" : "RB",
            LeftTrigger => ps ? "L2" : n ? "ZL" : "LT", RightTrigger => ps ? "R2" : n ? "ZR" : "RT",
            LeftStick => "L3", RightStick => "R3",
            Back => ps ? "Share" : n ? "Minus" : "View", Start => ps ? "Options" : n ? "Plus" : "Menu",
            _ => button.ToString()
        };
    }

    public static void DrawShortcuts(IScreen screen, LayoutFamily family, InputBindings bindings, bool editing, bool seals = false, bool right = false)
    {
        Gfx.Fill(screen, 4, 4, 248, 184, 0xFF172232);
        Gfx.Fill(screen, 4, 4, 248, 2, 0xFF8AD5FF);
        Draw(screen, family, 134, 8);
        string Key(PadButtons b) => Label(family, bindings.Controller[b]);
        if (seals)
        {
            screen.DrawText(12, 21, "KOMA SEALS", 0xFF8AD5FF);
            screen.DrawText(12, 42, "Select a seal");
            screen.DrawText(12, 60, "or press a combo");
            var shoulder = right ? PadButtons.R : PadButtons.L;
            for (int i = 0; i < 4; i++)
            {
                var face = InputBindings.Buttons[4 + i];
                int y = 88 + i * 17;
                screen.DrawText(14, y, $"{shoulder} + {face}", 0xFFFFD580);
                screen.DrawText(72, y, $"{Key(shoulder)} + {Key(face)}");
            }
            screen.DrawText(12, 165, "Place again to remove", 0xFF8AD5FF);
            return;
        }
        screen.DrawText(12, 21, editing ? "DECK GRID" : "KOMA LIST", 0xFF8AD5FF);
        screen.DrawText(12, 42, $"Hold {Key(PadButtons.L)} + button");
        screen.DrawText(12, 62, family.ToString(), 0xFF8AD5FF);
        string[] actions = editing ? ["Top row", "Bottom row", "First column", "Last column", "Seals", "Back", "Help", "Page"]
            : ["Help", "Finish", "Filters", "Sort", "Last row", "Test", "Edit", "First row"];
        for (int i = 0; i < 8; i++)
        {
            int x = 12 + 121 * (i / 4), y = 90 + i % 4 * 23;
            screen.DrawText(x, y, Key(InputBindings.Buttons[i]), 0xFFFFD580);
            screen.DrawText(x + 49, y, actions[i]);
        }
    }
}

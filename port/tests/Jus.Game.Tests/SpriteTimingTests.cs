using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Tests;

/// <summary>Which picture a sprite shows in the frame its motion starts and in the ones after (motion task 0x0201C118: evaluate, then
/// advance; compared with the original in melonDS, 2026-12-31).</summary>
public sealed class SpriteTimingTests
{
    private static SpriteWidget Icon(Stage stage)
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        res.Mount("battle/status_icon.aar");
        return stage.Add(new SpriteWidget(new DstxBank(res.Read(0x2FD000, (byte)'@'), id => res.Read(id, (byte)'B')),
            new AlmtMotionSet(res.Read(0x2FD000, (byte)'A')), 0x2FD003));
    }

    /// <summary>The cells of <paramref name="frames"/> frames from the start of a motion.</summary>
    private static List<int> Cells(bool stepsLast, int frames)
    {
        var stage = new Stage { StepsLast = stepsLast };
        var icon = Icon(stage);
        stage.Update();
        var cells = new List<int>();
        for (int n = 0; n < frames; n++)
        {
            if (!stepsLast) stage.Update();                                    // a menu: motions, then the logic
            if (n == 0) icon.SetMotion(0x2FD000);
            if (stepsLast) stage.Update();                                     // the battle: the logic, then the motions
            cells.Add(icon.Cell);
        }
        return cells;
    }

    [Fact]
    public void BothOrdersShowTheSamePictures()
    {
        var battle = Cells(true, 80);
        Assert.Equal(battle, Cells(false, 80));
        Assert.True(battle.Distinct().Count() > 1);
    }

    /// <summary>FUN_0203D658 divides the node's position toward zero: the info/bg picture, a quarter of a pixel right and up in every
    /// frame, moves one pixel both ways in the same frame.</summary>
    [Fact]
    public void TheMovingBackgroundStepsBothWaysAtOnce()
    {
        var res = new ResourceManager(RomAssetsForTests.Instance);
        var bg = new TileBackground(DsigImage.Load(res, "info/bg.dig"), AltmMap.Load(res, "info/bg.atm"));
        var stage = new Stage();
        var node = stage.Add(new Widget());
        node.Attach(Tween.Position(node, 0x100000, unchecked((int)0xFFF00000), 0x400, Tween.FlagWrap, repeat: true));
        var seen = new List<(int X, int Y)>();
        for (int n = 0; n < 40; n++)
        {
            stage.Update();
            bg.ScrollFor(node.X, node.Y);
            if (seen.Count == 0 || seen[^1] != (bg.ScrollX, bg.ScrollY)) seen.Add((bg.ScrollX, bg.ScrollY));
        }
        Assert.Equal(Enumerable.Range(0, seen.Count).Select(i => (-i, i)), seen);
        Assert.True(seen.Count >= 10);
    }
}

using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;

namespace Jus.Game.Scenes.Ov07;

/// <summary>bin/stage.bin as StageData (StageData_Create) reads it: the stage names and series icons.</summary>
public sealed class StageNames(byte[] data)
{
    /// <summary>FUN_02075190.</summary>
    public byte[] Name(int stage)
    {
        int entry = stage * 8, at = entry + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(entry)), end = at;
        while (end < data.Length && data[end] != 0) end++;
        return data[at..end];
    }

    /// <summary>The motion of common/title_icon_2d.aar for a stage: its series (FUN_020751A4), -1 = none (0x2F), -2 = an icon
    /// of its own.</summary>
    public int Icon(int stage)
    {
        int series = (sbyte)data[stage * 8 + 4];
        return 0xA01000 + (series == -1 ? 0x2F : series == -2 ? stage + (stage < 0x13 ? 0x1D : 0xE) : series);
    }
}

/// <summary>
/// SelectStandby.cpp (overlay 7: SelectStandby_Create 0x021635E4, refresh 0x02163FEC, slide 0x02163DB4; overlay 1 has the
/// same code and the same positions: 0x0216447C, 0x02164E74, 0x02164C78, slide out 0x02164D50): the board on the top screen
/// with the stage, the rule and who plays, read from the battle setup 0x020AFE90 every frame. Type 0 lists the four players
/// and their teams, type 1 only this machine's slot. It starts hidden on the left. Its background is BG3 at priority 1.
/// </summary>
public sealed class SelectStandby
{
    private const int Parts = 16;
    /// <summary>The part positions of type 0, code constants of the static initializer 0x02168E20 (0x0216A848).</summary>
    private static readonly (int X, int Y)[] Places =
    [
        (0x28, 0x30), (0x65, 0x50), (200, 0x50), (0x65, 99), (200, 99), (0x60, 0x8C), (0x82, 0x8C), (0xA4, 0x8C), (0xC6, 0x8C),
        (0x60, 0x95), (0x82, 0x95), (0xA4, 0x95), (0xC6, 0x95), (0x2F, 0x95), (0, 0), (0, 0),
    ];
    /// <summary>Type 1: 0x0216A7F4.</summary>
    private static readonly (int X, int Y)[] Places1 =
        [(0x20, 0x38), (0x65, 0x58), (200, 0x58), (0x65, 0x6B), (200, 0x6B), (0xBE, 0x89)];

    private readonly JusGame _game;
    private readonly bool _type1;                             // +0x68
    private readonly Stage _stage = new();
    private readonly Widget _root;
    private readonly TileBackground _board;
    private readonly SpriteWidget[] _parts = new SpriteWidget[Parts];
    private readonly TextWidget _name;
    private readonly StageNames _stages;
    private readonly PaletteAnimation _glow;
    private Tween? _slide;                                    // the position controller (FUN_0215E2EC)
    private int _shownStage = -1;

    public SelectStandby(JusGame game, bool type1 = false)
    {
        _game = game;
        _type1 = type1;
        var res = new ResourceManager(game.Platform.Assets);
        res.Mount("deckselect/deckselect.aar");
        res.Mount("deckselect/deck_standby_obj.aar");
        res.Mount("common/title_icon_2d.aar");
        string board = type1 ? "deckselect/deck_standby00" : "deckselect/deck_standby01";
        _board = new TileBackground(DsigImage.Load(res, board + ".dig"), AltmMap.Load(res, board + ".atm"));
        _stages = new StageNames(res.Read("bin/stage.bin"));
        var icons = (new DstxBank(res.Read(0xA01000, (byte)'@')), new AlmtMotionSet(res.Read(0xA01000, (byte)'A')));
        var bank = (new DstxBank(res.Read(0x885000, (byte)'@')), new AlmtMotionSet(res.Read(0x885000, (byte)'A')));
        _root = _stage.Add(new Widget { X = -0x100000 });
        for (int i = 0; i < Parts; i++)
        {
            var (b, m) = i == 0 ? icons : bank;
            _parts[i] = _root.Add(new SpriteWidget(b, m, i == 0 ? 0xA01000 : 0x885000) { DrawPrio = 0x64000 });
            _parts[i].SetPixelPosition(Places[i].X, Places[i].Y);
        }
        for (int i = 9; i < 13; i++) _parts[i].DrawPrio = 0x63000;
        _parts[15].DrawPrio = 0x61000;
        _parts[14].DrawPrio = 0x62000;
        _parts[15].SetMotion(0x885018);
        _parts[14].SetMotion(0x885017);
        _parts[13].SetMotion(0x88500F);
        int slot = game.Globals.Battle.I32(8);                                         // 0x020AFE98
        if (type1)
        {
            for (int i = 0; i < Parts; i++)
                if (i < Places1.Length) _parts[i].SetPixelPosition(Places1[i].X, Places1[i].Y);
                else _parts[i].Visible = false;
            _parts[5].SetMotion(0x885008 + slot);
        }
        else if (game.Comm.Wrappers.Role == CommRole.Watcher) _parts[14].Visible = _parts[15].Visible = false;
        else
        {
            var (x, y) = Places[slot + 5];
            _parts[14].SetPixelPosition(x, y);
            _parts[15].SetPixelPosition(x - 14, y - 16);                               // 0x0216A8FC
        }
        _glow = new PaletteAnimation(bank.Item1.Texture, 0x21, 3, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };
        _name = _root.Add(new TextWidget(new TextCanvas(AlftFont.Load(game.Platform.Assets, "font/jskfont.aft"), 0xC0, 0x10)) { DrawPrio = 0x65000 });
        if (type1) _name.SetPixelPosition(0x29, 0x31);                                 // 0x0216A83C
        else _name.SetPixelPosition(0x40, 0x29);                                       // 0x0216A908
        Refresh();
    }

    /// <summary>0x02163DB4 / 0x02164C78: from the left in 8 frames ('LI'), when the board is out on either side.</summary>
    public void SlideIn()
    {
        if (_root.X > -0x100000 && _root.X <= 0) return;
        _root.X = -0x100000;
        Slide(0);
    }

    /// <summary>0x02164D50: out to the right in 8 frames.</summary>
    public void SlideOut() => Slide(0x100000);

    private void Slide(int x)
    {
        if (_slide is not null) _root.Detach(_slide);
        _root.Attach(_slide = Tween.Position(_root, x, 0, 8, Tween.FlagWrap, repeat: false));
    }

    /// <summary>The board's x in pixels: -256 and 256 are out of the screen.</summary>
    public int X => _root.X >> 12;

    /// <summary>The stage on the board (for tests).</summary>
    public int Stage => _shownStage;
    /// <summary>The player plates on the board (for tests).</summary>
    public int Plates => _parts[5..9].Count(p => p.Visible);

    /// <summary>0x02163FEC.</summary>
    private void Refresh()
    {
        var b = _game.Globals.Battle;
        int stage = b.I32(0xC), time = b.I32(0x1C);
        if (stage != _shownStage)
        {
            _shownStage = stage;
            _name.Canvas.Clear();
            _name.Canvas.Print(_stages.Name(stage));
            _parts[0].SetMotion(_stages.Icon(stage));
        }
        Show(1, b.I32(0x10));
        Show(2, time < 0x224F ? 3 : time < 0x332F ? 4 : 5);
        Show(3, b.Raw[0x2B] != 0 ? 6 : 7);
        Show(4, b.Raw[0x2C] != 0 ? 6 : 7);
        if (_type1) return;
        bool teams = b.Raw[0x2D] != 0;
        for (int i = 0; i < 4; i++)
        {
            bool on = i < b.I32(0);
            _parts[5 + i].Visible = on;
            _parts[9 + i].Visible = on && teams;
            if (!on) continue;
            Show(5 + i, i + (i < b.I32(4) ? 0x10 : 0x13));
            if (teams) Show(9 + i, (sbyte)b.Raw[0x2E + i] + 0x19);
        }
        _parts[13].Visible = !teams;
    }

    private void Show(int part, int motion)
    {
        if (_parts[part].MotionId != 0x885000 + motion) _parts[part].SetMotion(0x885000 + motion);
    }

    public void Update()
    {
        Refresh();
        _stage.Update();
        _glow.Update();
    }

    public void Draw(IScreen screen)
    {
        _board.DrawAt(screen, _root.X >> 12, 0);                                       // a 64 x 64 map (FUN_0203CFBC)
        _stage.Draw(screen);
    }
}

using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu page 10 (scene 38), CommuMenuSuretigai.cpp (Add 0x0215D1C0): "passing by". The player's record (without comment
/// and friend data) and the deck chosen before are offered to any machine nearby that waits as well; what comes back goes into
/// the save's list of other players' decks. Tasks:
/// <list type="bullet">
/// <item>0x0215D9AC: until the figure's motion 3 is over; 0x0215DA20: three texts, each with the "next" button.</item>
/// <item>0x0215DA48: start the exchange (FUN_02161DAC), text 3. 0x0215DA94: when it is over, a record that is empty or the
///   own one starts it again, another one is stored; a press stops it.</item>
/// <item>0x0215DB74: write the save, text 4, then the end. 0x0215DBDC: after a stop text 5 asks: again, or the end.</item>
/// </list>
/// The menu always ends with code 6. The machine that swaps (<see cref="PassingExchange"/>) works on the local network.
/// </summary>
public sealed class CommuPassingPage : CommuPage
{
    private const int RecordSize = 0x4C, DeckSize = 0x5C;
    private const uint Steps = 0x02168AB8, Texts = 0x02168AC8, ChoiceMap = 0x02168AF8, PlainMap = 0x02168B46;

    private readonly CommuMenuScene _menu;
    private readonly JusTables _tables;
    private readonly CommuDeckView _deck;
    private readonly TileBackground _map;                   // +0x14
    private readonly Widget _pictures, _texts;              // +0x24, +0x28
    private readonly RecordedMotionPlayer _picturesIn, _textsIn;
    private readonly SpriteWidget _figure, _left, _right;   // +0x48, +0x38, +0x3C
    private readonly SpriteWidget _next;                    // +0x4C
    private readonly PaletteAnimation[] _glows = new PaletteAnimation[2];              // +0x74, +0x78
    private readonly CommWinMessages _messages;
    private readonly AlftFont _font;
    private readonly byte[] _own = new byte[RecordSize + DeckSize];                    // +0xC0
    private readonly List<Widget> _lines = [];              // +0x7C
    private int _step;                                      // +0xAC
    private bool _pressed;                                  // +0x9D
    private int _choice = -1;                               // +0x9E is true for 0; -1 = no choice buttons
    private bool _waiting;                                  // the full-screen widget +0x5C is unlocked

    public CommuPassingPage(JusGame game, CommuMenuScene menu) : base(game, "Commu/sure_obj_2d.aar")
    {
        _menu = menu;
        _tables = game.Tables ?? throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");
        var assets = game.Platform.Assets;
        var save = game.Globals.Save.Image.Data;
        save.AsSpan(0xAB8, RecordSize).CopyTo(_own);                                   // FUN_02071F08
        _own.AsSpan(0x14, 0x20).Clear();                                               // FUN_0207260C
        _own.AsSpan(0x40, 0xC).Clear();
        save.AsSpan(0xB04 + game.Globals.Battle.Raw[0x24] * DeckSize, DeckSize).CopyTo(_own.AsSpan(RecordSize));   // FUN_02071F10
        _messages = CommWinMessages.Load(assets);
        _font = AlftFont.Load(assets, "font/jskfont.aft");

        // of the two maps 0x0216A4E0 the second, info/bg, is never shown
        _map = new TileBackground(DsigImage.Load(Res, "Commu/sure02.dig"), AltmMap.Load(Res, "Commu/sure02.atm"));
        _glows[0] = Glow(0xB4);
        _glows[1] = Glow(0xB1);
        AddTitle(0x810000);
        _figure = Place(null, Sprite(0x810000, 3, 0x9E), 0x7C, 0xA0);

        _pictures = Stage.Add(new Widget { Y = 0xC0000 });
        _picturesIn = new RecordedMotionPlayer(_pictures);
        _picturesIn.Add(new RecordedMotion(1, [(0, 0, 0xC0000), (8, 0, 0)], [(0, true)], linear: true));
        Place(_pictures, Sprite(0x810000, 9, 0xA0), 0xD0, 0x88);
        Place(_pictures, Sprite(0x810000, 10, 0x9F), 0xB8, 0x60);
        _left = Place(_pictures, Sprite(0x810000, 5, 0x9E), 0x42, 0x81);
        _right = Place(_pictures, Sprite(0x810000, 7, 0x9E), 0x82, 0x7D);

        _texts = Stage.Add(new Widget { X = -0x100000 });
        _textsIn = new RecordedMotionPlayer(_texts);
        _textsIn.Add(new RecordedMotion(1, [(0, -0x100000, 0), (8, 0, 0)], [(0, true)], linear: true));
        _next = Place(_texts, Sprite(0x810000, 1, 0x70), 0xE0, 0x50);
        _next.TouchBox = (-8, -8, 8, 8);                                               // 0x0216A4E8, set by 0x02168E00
        _next.State.SetIdleMotion(0x810001);
        _next.State.SetStateMotion(3, 0x810001);
        _next.State.SetPressedMotion(0x810002);
        _next.State.OnEnd(4, () =>                                                     // 0x0215DE9C
        {
            Effect(Game, 0);
            _pressed = true;
        });
        _next.Visible = false;

        _deck = new CommuDeckView(game, Res);
        _deck.Show(_own[RecordSize..]);
        game.Fade.Start(FadeKind.FromBlack, 1);                                        // FUN_02073EBC(2)
        foreach (int _ in NextText()) { }                                              // +0xB4 is still 0: no frames in between
        game.PlayMusic(5, 0);
        _picturesIn.Play(1);
        _textsIn.Play(1);
        Run(Fade());                                                                   // 0x0215D97C
        Run(Main());
    }

    /// <summary>The number of the message shown, -1 before the first (for tests).</summary>
    public int Text { get; private set; } = -1;
    /// <summary>The focused answer of the last text: 0 again, 1 the end; -1 without the question.</summary>
    public int Choice => _choice;
    public bool Exchanging => Game.Comm.Passing is { Running: true };

    private PaletteAnimation Glow(int colour) =>                                       // FUN_0215E148
        new(_map.Image, colour, 1, 5) { P16 = 0x8DF, P18 = 0x870, P1A = 0x1E, Dir1B = 1, Flags1C = 3 };

    // ---- texts ----

    private int Word(uint address) => BinaryPrimitives.ReadInt32LittleEndian(_tables.ReadRange(address, 4));

    /// <summary>FUN_0215DC18: the next text of 0x02168AB8, if there is one.</summary>
    private IEnumerable<int> NextText()
    {
        int text = Word(Steps + (uint)_step * 4);
        if (text < 0) yield break;
        foreach (int f in ShowText(text)) yield return f;
        _step++;
    }

    /// <summary>FUN_0215E1B0. Once the page runs (+0xB4), the old lines are gone for one frame and each new line takes one.</summary>
    private IEnumerable<int> ShowText(int text)
    {
        _pressed = false;
        foreach (var l in _lines) l.Destroy();
        _lines.Clear();
        yield return 0;
        int message = Word(Texts + (uint)text * 8), mode = Word(Texts + 4 + (uint)text * 8);
        WriteMap(mode == 2 ? ChoiceMap : PlainMap);                                    // or FUN_0215E634
        _next.Visible = mode == 0;
        _choice = -1;
        if (mode == 2) Focus(0);                                                       // FUN_0215DF54
        else if (mode == 0) _next.State.SetState(_next, 1);
        Text = message;
        for (int i = 0; i < _messages.LineCount(message); i++)
        {
            var canvas = new TextCanvas(_font, 0x100, 0x10) { PaletteIndex = 6 };
            canvas.Print(_messages.Line(message, i));
            var line = Place(_texts, new CustomWidget((w, s) =>
            {
                var (x, y) = w.WorldPosition;
                canvas.Draw(s, x >> 12, y >> 12);
            }) { DrawPrio = 0x20000 }, 0x18, 0x29 + 0x10 * i);
            _lines.Add(line);
            yield return 0;
        }
    }

    /// <summary>Rows 9 to 11, columns 3 to 0x1C of the map, palette 0xB: with or without the two answers.</summary>
    private void WriteMap(uint table)
    {
        byte[] tiles = _tables.ReadRange(table, 3 * 0x1A);
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 0x1A; x++)
                _map.Map.Entries[(9 + y) * _map.Map.Width + 3 + x] = (ushort)(tiles[y * 0x1A + x] | 0xB000);
    }

    /// <summary>0x0215DEF0, which SetState calls: the answer's colour glows, the other one is white.</summary>
    private void Focus(int choice)
    {
        Effect(Game, 3);
        _choice = choice;
        _map.Image.Palette555[_glows[choice ^ 1].Start] = 0x7FFF;                      // FUN_0206AF68
        _map.Image.Refresh();
    }

    // ---- input ----

    protected override void Keys(uint trigger, uint repeated)
    {
        if ((trigger & (uint)PadButtons.A) != 0) Press();
        else if (_choice == 0 && (trigger & (uint)PadButtons.Right) != 0) Focus(1);
        else if (_choice == 1 && (trigger & (uint)PadButtons.Left) != 0) Focus(0);
    }

    protected override bool Touch(int x, int y)
    {
        if (_choice >= 0)
        {
            int hit = Hit(0x3C) ? 0 : Hit(0x84) ? 1 : -1;
            if (hit == _choice) Press();
            else if (hit >= 0) Focus(hit);
        }
        else if (_waiting || _next.Visible && _next.Contains(x, y)) Press();
        return true;

        bool Hit(int left) => x >= left && x < left + 0x40 && y is >= 0x48 and < 0x48 + 0x18;
    }

    private void Press()
    {
        if (_choice >= 0)
        {
            Effect(Game, 0);                                                           // 0x0215DED8
            _pressed = true;
        }
        else if (_waiting) _pressed = true;                                            // 0x0215DDEC
        else if (_next.Visible && (_next.State.Flags & 0x0C) == 0) _next.State.SetState(_next, 4);
    }

    // ---- tasks ----

    private IEnumerable<int> Main()
    {
        while (!_figure.AtEnd) yield return 0;                                         // 0x0215D9AC
        _figure.SetMotion(0x810004);
        InputOn = true;
        yield return 0;
        while (true)                                                                   // 0x0215DA20
        {
            while (!_pressed) yield return 0;
            int before = _step;
            foreach (int f in NextText()) yield return f;
            if (_step == before) break;
            yield return 0;
        }
        var wrappers = Game.Comm.Wrappers;
        byte[]? received;
        while (true)
        {
            yield return 0;
            Send(true);                                                                // 0x0215DA48
            Offer();
            foreach (int f in ShowText(3)) yield return f;
            _waiting = true;                                                           // FUN_0215DDA8(1)
            yield return 0;
            while ((received = Taken()) is null && !_pressed) yield return 0;          // 0x0215DA94
            _waiting = false;
            if (received is not null) break;
            Send(false);
            Game.Comm.Passing?.Stop();                                                 // FUN_02161E68
            Quiet();
            foreach (int f in ShowText(5)) yield return f;
            yield return 0;
            while (!_pressed) yield return 0;                                          // 0x0215DBDC
            if (_choice == 0) continue;
            foreach (int f in Leave()) yield return f;
            yield break;
        }

        int index = ReceivedDecks.Receive(Game, received.AsSpan(0, RecordSize), received.AsSpan(RecordSize), 5);
        if (index < 0)
        {
            Game.Halt("0x0215DA94 stores the received deck at entry -1 of a full list");
            yield break;
        }
        Game.Globals.Battle.Raw[0x20] = 2;                                             // 0x020AFEB0
        Game.Globals.Battle.Raw[0x24] = (byte)index;                                   // 0x020AFEB4
        Send(false);
        yield return 0;
        foreach (int f in CommuWindow.Save(Game, Window, 0x10)) yield return f;        // 0x0215DB74
        Quiet();
        foreach (int f in ShowText(4)) yield return f;
        yield return 0;
        while (!_pressed) yield return 0;                                              // 0x0215DBA8
        yield return 0;
        foreach (int f in Leave()) yield return f;                                     // 0x0215DBC4

        void Offer()
        {
            wrappers.SleepAllowed = false;                                             // FUN_02086C38
            Game.Globals.Battle.Raw[0x28] = 1;                                         // 0x020AFEB8
            Game.Comm.StartPassing(_own);                                              // FUN_02161DAC
        }

        void Quiet()
        {
            wrappers.SleepAllowed = true;                                              // FUN_02086C24
            Game.Globals.Battle.Raw[0x28] = 0;
        }

        // the other player's record and deck; an empty record (FUN_020725AC) or the own one (FUN_020725BC) does not count
        byte[]? Taken()
        {
            if (Game.Comm.Passing is not { Running: false } p) return null;
            if (p.Received is { } r && BinaryPrimitives.ReadInt32LittleEndian(r.AsSpan(0x3C)) != 0 && !ReceivedDecks.IsSamePlayer(r, _own)) return r;
            Offer();
            return null;
        }
    }

    /// <summary>FUN_0215DE20: the two machines of the picture send (motions 6 and 8) or rest (5 and 7).</summary>
    private void Send(bool on)
    {
        _left.SetMotion(on ? 0x810006 : 0x810005);
        _right.SetMotion(on ? 0x810008 : 0x810007);
    }

    /// <summary>FUN_0215DC48.</summary>
    private IEnumerable<int> Leave()
    {
        _menu.EndWith(6);
        InputOn = false;
        foreach (int f in Frames(4)) yield return f;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        foreach (int f in Fade()) yield return f;
        Game.Platform.Sound.ReleaseSceneSoundData();                                   // FUN_020735E4
        Finished = true;
    }

    // ---- the frame ----

    protected override void Step()
    {
        Game.Comm.Passing?.Update();
        _picturesIn.Step();
        _textsIn.Step();
        if (_choice >= 0) _glows[_choice].Update();
    }

    protected override void DrawBottom(IScreen screen) => DrawMap(screen, _map, _pictures);
    protected override void DrawTop(IScreen screen) => _deck.Draw(screen);
}

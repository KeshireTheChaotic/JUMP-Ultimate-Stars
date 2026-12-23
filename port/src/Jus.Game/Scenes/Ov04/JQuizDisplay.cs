using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov04;

// The display objects of the quiz screens (JQuizMain*.cpp, JQuizCommonScore.cpp, overlay 4). Each class is one *Class_Create
// of the original with the functions that drive it. They hold no reference to the scene, so a rollback can save them.

/// <summary>A sprite archive (texture '@' and motions 'A' of one group). <see cref="Draw"/> draws the first cell of a motion
/// at once, for displays that build a number or a gauge from many sprites that never move by themselves.</summary>
public sealed class JQuizBank
{
    private readonly SpriteActor _pen;
    public DstxBank Bank { get; }
    public AlmtMotionSet Motions { get; }
    public int Group { get; }

    public JQuizBank(ResourceManager resources, string archivePath, int group)
    {
        var archive = new AlarArchive(resources.Read(archivePath));
        Bank = new DstxBank(archive.Read(archive.Find(group, (byte)'@') ?? throw new InvalidDataException($"Missing sprite group 0x{group:X6} in {archivePath}")));
        Motions = new AlmtMotionSet(archive.Read(archive.Find(group, (byte)'A') ?? throw new InvalidDataException($"Missing motion group 0x{group:X6} in {archivePath}")));
        Group = group;
        _pen = new SpriteActor(Bank, Motions, Motions.Motions[0].Id);
    }

    public void Draw(IScreen screen, int motion, int x, int y, double scale = 1, double? scaleY = null)
    {
        _pen.FixedCell = null;
        _pen.SetMotion(Group | motion);
        Put(screen, x, y, scale, scaleY);
    }

    public void DrawCell(IScreen screen, int cell, int x, int y)
    {
        _pen.FixedCell = cell;
        Put(screen, x, y, 1, null);
    }

    private void Put(IScreen screen, int x, int y, double scale, double? scaleY)
    {
        (_pen.X, _pen.Y, _pen.Scale, _pen.ScaleY) = (x, y, scale, scaleY);
        _pen.Draw(screen);
    }

    /// <summary>FUN_0214E9F0(display, group, motion, prio): a sprite with its own motion.</summary>
    public SpriteWidget Sprite(Widget parent, int motion, int x, int y, int prio, int layer = 0, bool visible = true)
    {
        var s = parent.Add(new SpriteWidget(Bank, Motions, Group | motion) { DrawPrio = prio << 12, Layer = layer, Visible = visible });
        s.SetPixelPosition(x, y);
        return s;
    }

    public void SetMotion(SpriteWidget sprite, int motion) => sprite.SetMotion(Group | motion);
}

/// <summary>A code-built "Position" motion with two 'LI' keys (FUN_02023C60 / FUN_02023C80): it holds its last key and reports
/// its end one step after reaching it (FUN_0201BDEC). Many of them also have "Disp" keys: hidden until frame
/// <paramref name="start"/>, where the move begins.</summary>
internal struct JQuizSlide(int from, int to, int frames, int start = 0)
{
    private int _frame;
    public bool Ended { get; private set; }
    public readonly int Frame => _frame;
    public readonly bool Shown => _frame >= start;
    /// <summary>20.12.</summary>
    public readonly int Value => _frame <= start ? (frames == 0 ? to : from) << 12
        : _frame >= start + frames ? to << 12 : LinearInterpolator.Vector(from << 12, to << 12, _frame, start, start + frames);
    public readonly int Pixel => Value >> 12;

    public void Step()
    {
        if (Ended) return;
        if (++_frame > start + frames) { _frame = start + frames; Ended = true; }
    }
}

/// <summary>JQuizCommonScore 0x0214FD64: a number of up to n digits whose shown value runs towards the target (task
/// 0x02150AD8): hundredths, <see cref="Speed"/> per frame (+0x34, 10 at creation). Digit i stands at
/// (−(spacing·i + spacing / 2), −height / 2); leading zeros are hidden. How a digit turns to the next one is the mode +0x1A
/// (0x021504E8): 0 = the value is set at once, 1 = the digits scroll, 2 = the next digit is shown at once, 3 = the next digit
/// is shown and shrinks from 1.5 to its size.</summary>
public sealed class JQuizScoreDisplay(JQuizBank bank, int digits, int baseMotion, int spacing, int height) : Widget
{
    private readonly int[] _digit = new int[digits];                                  // +0x10
    private int _shown, _target;                                                      // +0x28, +0x2C
    private uint _counter;                                                            // +0x30
    private bool _running, _empty = true;
    private int? _unit;                                                               // +0x40
    private int _unitX, _unitY;

    public uint Speed { get; set; } = 10;
    public int Mode { get; set; }
    public int Target => _target;
    public bool Running => _running;

    /// <summary>FUN_02150270.</summary>
    public void SetTarget(int value)
    {
        if (Mode == 0) { SetNow(value); return; }
        int old = _target;
        _target = value;
        if (old != _shown) return;                                                    // it runs already
        _counter = (uint)(_shown * 100);
        _running = true;
    }

    /// <summary>FUN_021502D4.</summary>
    public void SetNow(int value) => (_shown, _target, _empty) = (value, value, false);

    /// <summary>FUN_02150160: the sprite after the last digit, w × h at (x, y).</summary>
    public void SetUnit(int motion, int w, int h, int x, int y) => (_unit, _unitX, _unitY) = (motion, x + w / 2, y - h / 2);

    /// <summary>0x02150AD8.</summary>
    protected override void Step()
    {
        if (!_running) return;
        uint target = (uint)(_target * 100);
        _empty = false;
        if (target < _counter && Speed + target < _counter) { _counter -= Speed; return; }
        if (target > _counter && (_counter += Speed) < target) return;
        _shown = _target;
        _running = false;
    }

    public override void Draw(IScreen screen)
    {
        var (wx, wy) = WorldPosition;
        int x = wx >> 12, y = wy >> 12;
        if (_unit is { } unit) bank.Draw(screen, unit, x + _unitX, y + _unitY);
        if (_empty) return;
        int rest = _running ? (int)(_counter % 100) : 0;
        Split(_running ? _counter / 100 : (uint)_shown);                              // FUN_02150A2C
        bool seen = false;
        for (int i = digits - 1; i >= 0; i--)
        {
            bool turns = _running && (i == 0 || AllNines(i));                         // FUN_02150830
            if (!seen && _digit[i] == 0 && i != 0 && !turns) continue;
            seen = true;
            int dx = x - (spacing * i + spacing / 2), dy = y - height / 2;
            if (!turns) { bank.Draw(screen, baseMotion + _digit[i], dx, dy); continue; }
            int next = (_digit[i] + 1) % 10;
            switch (Mode)
            {
                case 1:
                    int step = height * rest / 100;
                    bank.Draw(screen, baseMotion + next, dx, dy + step - height);
                    bank.Draw(screen, baseMotion + _digit[i], dx, dy + step);
                    break;
                case 2: bank.Draw(screen, baseMotion + next, dx, dy); break;
                case 3:
                    bank.Draw(screen, baseMotion + next, dx, dy, ((LinearInterpolator.CosAngle((rest << 14) / 100) >> 1) + 0x1000) / 4096.0);
                    break;
            }
        }
    }

    private void Split(uint value)
    {
        uint unit = 1;
        for (int i = 1; i < digits; i++) unit *= 10;
        if (unit * 10 < value) value = unit * 10 - 1;
        for (int i = digits - 1; i > 0; i--, unit /= 10) (_digit[i], value) = ((int)(value / unit), value % unit);
        _digit[0] = (int)value;
    }

    private bool AllNines(int i)
    {
        for (int k = 0; k < i; k++) if (_digit[k] != 9) return false;
        return i > 0;
    }
}

/// <summary>JQuizMainTimeGauge 0x02154AE4 / 0x02154D68: sixty pieces around the question; n of them are lit, in the colour
/// of the time left.</summary>
public sealed class JQuizTimeGauge : Widget
{
    private readonly JQuizBank _bank;
    [Net.SharedInSnapshots] private readonly (int X, int Y, int Kind)[] _pieces;
    private int _lit = 60;

    public JQuizTimeGauge(JQuizBank bank, JQuizTables tables)
    {
        (_bank, _pieces) = (bank, tables.Gauge);
        SetPixelPosition(0x80, 0x58);
        DrawPrio = 0x76 << 12;
    }

    public int Lit => _lit;
    /// <param name="time">Hundredths of a second.</param>
    public void Set(int time) => _lit = Math.Clamp((time * 60 + 999) / 1000, 0, 60);

    public override void Draw(IScreen screen)
    {
        var (x, y) = WorldPosition;
        int colour = _lit > 0x28 ? 1 : _lit >= 0x15 ? 2 : 3;
        for (int i = 0; i < _pieces.Length; i++)
        {
            var p = _pieces[i];
            _bank.DrawCell(screen, p.Kind * 4 + 0x38 + (i < 60 - _lit ? 0 : colour), (x >> 12) + p.X, (y >> 12) + p.Y);
        }
    }
}

/// <summary>JQuizMainTimePlate 0x02155024 / 0x02155294: the seconds with two decimals; below four seconds the first digit
/// shrinks once per second.</summary>
public sealed class JQuizTimePlate : Widget
{
    private readonly JQuizBank _bank;
    [Net.SharedInSnapshots] private readonly (int X, int Y, int Motion)[] _parts;
    private int _time = 999;

    public JQuizTimePlate(JQuizBank bank, JQuizTables tables)
    {
        (_bank, _parts) = (bank, tables.TimePlate);
        SetPixelPosition(0x80, 0x17);
        DrawPrio = 0x74 << 12;
    }

    public void Set(int time) => _time = time;

    public override void Draw(IScreen screen)
    {
        var (x, y) = WorldPosition;
        int t = Math.Min(_time, 999);
        int[] digits = [t / 100, t / 10 % 10, t % 10];
        double scale = 1;
        if (_time < 400) scale = ((LinearInterpolator.SinAngle((_time % 100 << 14) / 100) >> 1) + 0x1000) / 4096.0;
        for (int i = 0; i < _parts.Length; i++)
        {
            var p = _parts[i];
            _bank.Draw(screen, p.Motion + (i < 2 ? 0 : digits[i - 2]), (x >> 12) + p.X, (y >> 12) + p.Y, i == 2 ? scale : 1);
        }
    }
}

/// <summary>JQuizMainTimeGaugeBG 0x02154E54 / 0x02154F8C: colour 0xCF of the question's BG glows during the last four
/// seconds, twice a second.</summary>
public sealed class JQuizTimeGlow(DsigImage image)
{
    private readonly PaletteAnimation _glow = new(image, 0xCF, 1, 5) { P16 = 0x7FFF, P18 = 0x7FFF, P1A = 0x1E, Flags1C = 3 };
    private bool _on;

    public void Set(int time)
    {
        if (time is >= 400 or 0) { Off(); return; }
        int c = (0x31 - time % 50) * 60 / 50;
        _glow.Counter = (byte)(c > 0x1D ? 0x3B - c : c);
        _on = true;
    }

    /// <summary>FUN_02155008.</summary>
    public void Off()
    {
        if (_on) _glow.Reset();
        _on = false;
    }

    public void Update() { if (_on) _glow.Update(); }
}

/// <summary>JQuizMainBlackBelt 0x021557C4: the band behind the signs, opened in eight frames (0x02155908).</summary>
public sealed class JQuizBlackBelt : Widget
{
    public const int Frames = 8;
    private readonly JQuizBank _bank;
    private int _open = -1;

    public JQuizBlackBelt(JQuizBank bank)
    {
        _bank = bank;
        SetPixelPosition(0x80, 0x60);
        DrawPrio = 0x70 << 12;
    }

    public bool IsOpen => _open >= Frames;
    public void Open() => _open = 0;                                                  // 0x02155908
    public void ShowFull() => _open = Frames;                                         // 0x0215598C
    public void Hide() => _open = -1;                                                 // 0x021559FC
    protected override void Step() { if (_open is >= 0 and < Frames) _open++; }

    public override void Draw(IScreen screen)
    {
        if (_open <= 0) return;
        var (x, y) = WorldPosition;
        _bank.Draw(screen, 0x34, x >> 12, y >> 12, 1, _open / (double)Frames);
    }
}

/// <summary>JQuizMainQuizNoDisp 0x02156274 with JQuizMainSmallNumber 0x02155B1C: "start", "question n", "last question" and
/// "end" on the black belt, and the number that stays in the corner.</summary>
public sealed class JQuizNumberSign : Widget
{
    private enum Step1 { None, Belt, In, Hold, StartHold, Out, End }

    private readonly JusGame _game;
    private readonly JQuizBank _bank;
    private readonly JQuizBlackBelt _belt;
    private Step1 _step;
    private JQuizSlide _slide;
    private int _hold, _mode, _number;
    private int _small;                                                               // the corner's number, 0 = hidden

    public JQuizNumberSign(JusGame game, JQuizBank bank, JQuizBlackBelt belt)
    {
        (_game, _bank, _belt) = (game, bank, belt);
        SetPixelPosition(-0x50, 0x60);
        DrawPrio = 0x6E << 12;
    }

    /// <summary>FUN_0215692C's query: the sign is gone.</summary>
    public bool Done => _step == Step1.None;
    public int SmallNumber => _small;

    /// <summary>0x0215687C (mode 0: "start", then question 1), 0x021568B4 (1: question <paramref name="index"/> + 1),
    /// 0x021568F0 (2: the last question).</summary>
    public void Start(int mode, int index)
    {
        (_mode, _number, _step) = (mode, index + 1, Step1.Belt);
        _belt.Open();
    }

    /// <summary>0x0215692C: "end" stays.</summary>
    public void ShowEnd()
    {
        (_mode, _step) = (3, Step1.End);
        _belt.ShowFull();
        X = 0x80 << 12;
        _game.Platform.Sound.PlayEffect(0x7C, 6);
    }

    /// <summary>0x02155FA4.</summary>
    public void HideSmallNumber() => _small = 0;

    private void Enter()
    {
        _step = Step1.In;
        _slide = new JQuizSlide(-0x50, 0x80, 8);
        X = _slide.Value;
        if (_mode == 0) return;
        _game.Platform.Sound.PlayEffect(0x7C, _mode - 1);                             // 0x02156C48 / 0x02156E7C
        _small = _number;                                                             // 0x02155F78
    }

    protected override void Step()
    {
        switch (_step)
        {
            case Step1.Belt: if (_belt.IsOpen) Enter(); break;
            case Step1.In:
                _slide.Step();
                X = _slide.Value;
                if (!_slide.Ended) break;
                (_step, _hold) = (_mode == 0 ? Step1.StartHold : Step1.Hold, 0);
                break;
            case Step1.Hold:
                if (++_hold <= 0x30) break;
                _belt.Hide();
                _step = Step1.None;
                break;
            case Step1.StartHold:
                if (++_hold <= 0x30) break;
                (_step, _slide) = (Step1.Out, new JQuizSlide(0x80, 0x150, 8));
                break;
            case Step1.Out:
                _slide.Step();
                X = _slide.Value;
                if (!_slide.Ended) break;
                (_mode, _number) = (1, 1);
                Enter();
                break;
        }
    }

    public override void Draw(IScreen screen)
    {
        if (_step is Step1.None or Step1.Belt) return;
        var (wx, wy) = WorldPosition;
        int x = wx >> 12, y = wy >> 12;
        _bank.Draw(screen, _mode switch { 0 => 0x35, 1 => 3, 2 => 0x36, _ => 0x37 }, x, y);
        if (_mode != 1) return;
        if (_number < 10) { _bank.Draw(screen, 4 + _number, x, y); return; }
        _bank.Draw(screen, 4 + _number / 10 % 10, x - 8, y);
        _bank.Draw(screen, 4 + _number % 10, x + 8, y);
    }

    /// <summary>JQuizMainSmallNumber's plate and number (prio 0x76 and 0x74) in the corner.</summary>
    public sealed class Corner : Widget
    {
        private readonly JQuizBank _bank;
        private readonly JQuizNumberSign _sign;
        private readonly bool _plate;

        public Corner(JQuizBank bank, JQuizNumberSign sign, bool plate)
        {
            (_bank, _sign, _plate) = (bank, sign, plate);
            SetPixelPosition(plate ? 0 : 0x24, 0x0D);
            DrawPrio = (plate ? 0x76 : 0x74) << 12;
        }

        public override void Draw(IScreen screen)
        {
            var (wx, wy) = WorldPosition;
            int x = wx >> 12, y = wy >> 12, n = _sign._small;
            if (_plate) { _bank.Draw(screen, 0x38, x, y); return; }
            if (n == 0) return;
            _bank.Draw(screen, 0x26, x, y);
            if (n < 10) { _bank.Draw(screen, 0x27 + n, x, y); return; }
            _bank.Draw(screen, 0x27 + n / 10 % 10, x - 6, y);
            _bank.Draw(screen, 0x27 + n % 10, x + 6, y);
        }
    }
}

/// <summary>JQuizMainResultDisp 0x02156F10: right (0x02157458), wrong (0x02157488) or time up (0x02157428), shown for 0x3C
/// frames.</summary>
public sealed class JQuizResultSign : Widget
{
    public const int Right = 0, Wrong = 1, TimeUp = 2;
    private readonly JQuizBank _bank;
    private int _motion = -1, _left;

    public JQuizResultSign(JQuizBank bank)
    {
        _bank = bank;
        SetPixelPosition(0x80, 0x58);
        DrawPrio = 0x6E << 12;
    }

    public bool Done => _motion < 0;
    public int Shown => _motion;
    /// <param name="frames">0x3C; the pause (0x021574B8) shows the wrong sign for 0x28.</param>
    public void Show(int motion, int frames = 0x3C) => (_motion, _left) = (motion, frames);
    protected override void Step() { if (_motion >= 0 && _left-- == 0) _motion = -1; }

    public override void Draw(IScreen screen)
    {
        if (_motion < 0) return;
        var (x, y) = WorldPosition;
        _bank.Draw(screen, _motion, x >> 12, y >> 12);
    }
}

/// <summary>JQuizMainBattleAnswerDisp 0x0215E660: the two halves of the "answers" sign come in from the sides in eight frames
/// and stay until frame 0x44.</summary>
public sealed class JQuizAnswerSign : Widget
{
    private readonly JQuizBank _bank;
    [Net.SharedInSnapshots] private readonly int[] _x;
    private int _frame = -1;

    public JQuizAnswerSign(JQuizBank bank, JQuizTables tables)
    {
        (_bank, _x) = (bank, tables.AnswerSign);
        SetPixelPosition(0, 0x58);
        DrawPrio = 0x6E << 12;
    }

    public bool Done => _frame < 0;
    public void Start() => _frame = 0;                                                // 0x0215E95C
    protected override void Step() { if (_frame >= 0 && ++_frame > 0x44) _frame = -1; }

    public override void Draw(IScreen screen)
    {
        if (_frame < 0) return;
        for (int i = 0; i < 2; i++)
        {
            int from = _x[i], to = _x[2 + i];
            _bank.Draw(screen, i, _frame >= 8 ? to : LinearInterpolator.Vector(from << 12, to << 12, _frame, 0, 8) >> 12, Y >> 12);
        }
    }
}

/// <summary>The fonts, titles and pictures of the questions (never saved by a rollback).</summary>
[Net.SharedInSnapshots]
public sealed class JQuizWriter(ResourceManager resources, IAssetSource assets)
{
    public ResourceManager Resources => resources;
    public AlftFont Font { get; } = AlftFont.Load(assets, "font/jskfont_q.aft");
    public AlftFont Small { get; } = AlftFont.Load(assets, "font/DSFont.aft");
    private readonly byte[] _titles = assets.Read("bin/title.bin");

    /// <summary>FUN_0207452C(title).</summary>
    public ReadOnlySpan<byte> Title(int title)
    {
        int e = title * 4, o = e + BitConverter.ToInt32(_titles, e);
        return _titles.AsSpan(o, _titles.AsSpan(o).IndexOf((byte)0));
    }
}

/// <summary>JQuizMainTextQDisp 0x021533A0 / 0x021537A4: everything written for one question. It never changes, so snapshots
/// share it.</summary>
[Net.SharedInSnapshots]
public sealed class JQuizQuestionView
{
    private readonly TextCanvas? _title, _secret;
    private readonly TextCanvas[] _lines = new TextCanvas[4], _answers = new TextCanvas[4];
    private readonly JQuizImage? _picture;

    /// <param name="mix">Which answer stands in each row; 0 is the right one.</param>
    /// <param name="secret">The hidden input of the copyright screen was made on this machine (work +0xE).</param>
    public JQuizQuestionView(JQuizWriter writer, JQuizData.Question question, IReadOnlyList<int> mix, bool secret)
    {
        var font = writer.Font;
        int series = question.Category == 0xFF ? 0x15 : question.Category;
        if (series >= 1)                                                              // FUN_0214F2DC → FUN_0207452C(series − 1)
        {
            _title = new TextCanvas(font, 0xE0, 0x20) { PaletteIndex = 0, CursorY = 2 };   // vfunc 0x80(0, 2)
            _title.Print(writer.Title(series - 1));
        }
        _picture = JQuizImage.Load(writer.Resources, question.Image);
        for (int i = 0; i < 4; i++)
        {
            _lines[i] = new TextCanvas(font, 0xE0, 0x10) { PaletteIndex = 6 };
            _lines[i].Print(question.Lines[i]);
            _answers[i] = new TextCanvas(font, 0xE0, 0x10) { PaletteIndex = 6 };
            _answers[i].Print(question.Answers[mix[i]]);
        }
        if (!secret) return;
        // seven characters: the question's number, which needs work +0xF (JQuizCommonWork_Create clears it and nothing sets
        // it), then a star for each level of difficulty
        var text = new string([.. "    ", .. Enumerable.Range(0, 3).Select(i => question.Difficulty < 2 - i ? ' ' : '\u2605')]);
        _secret = new TextCanvas(writer.Small, 0x80, 0x10) { Ink = 0xFF000000 };
        _secret.PrintWide(System.Text.Encoding.Unicode.GetBytes(text));
    }

    public void DrawTop(IScreen screen)
    {
        _title?.Draw(screen, 0x10, 0x20);
        _picture?.Draw(screen);
        for (int i = 0; i < 4; i++) _lines[i].Draw(screen, _picture is null ? 0x10 : 0x70, 0x40 + 0x10 * i);
    }

    /// <summary>On the 3D layer (prio 0x6E).</summary>
    public void DrawSecret(IScreen screen) => _secret?.Draw(screen, 0xA9, 0x82);

    public void DrawBottom(IScreen screen)
    {
        for (int i = 0; i < 4; i++) _answers[i].Draw(screen, 0x18, 0x10 + 0x30 * i);
    }
}

/// <summary>JQuizMainSubScreenPlate 0x02153BFC: the four answer rows on the touch screen. It takes one answer per player and
/// question (task 0x021548D8); the marker shows this machine's own.</summary>
public sealed class JQuizAnswerPlate
{
    private const int RowStep = 0x2F;
    private readonly JQuizBank _bank;
    private readonly TileBackground _map;
    private readonly SpriteWidget _marker;
    private readonly SpriteWidget[] _rowSigns = new SpriteWidget[4];
    private readonly PaletteAnimation[] _solid = new PaletteAnimation[3];             // +0x30
    private readonly PaletteAnimation _blink, _rowGlow;                               // +0x2C, +0x3C
    [Net.SharedInSnapshots] private readonly ushort[] _colours;
    private readonly int[] _answer = [-1, -1, -1, -1];                                // +0x44
    private JQuizSlide _slide = new(0x100, 0, 8);
    private bool _shown, _markerSolid, _markerBlinks, _rowGlows;

    public JQuizAnswerPlate(JQuizBank bank, JQuizTables tables, TileBackground map, Widget parent, int layer)
    {
        (_bank, _map, _colours) = (bank, map, tables.MarkerColours);
        for (int i = 0; i < 4; i++) _rowSigns[i] = bank.Sprite(parent, 1, 0x80, i * RowStep + 0x19, 0x1F, layer, false);
        _marker = bank.Sprite(parent, 0, 0, 0, 0x20, layer, false);
        for (int i = 0; i < 3; i++) _solid[i] = new PaletteAnimation(bank.Bank.Texture, 0x41 + i, 1, 7);
        _blink = new PaletteAnimation(bank.Bank.Texture, 0x41, 3, 6);
        _rowGlow = new PaletteAnimation(map.Image, 0xC5, 1, 6);
    }

    /// <summary>+0x40: the rows are in place.</summary>
    public bool Done { get; private set; }
    /// <summary>+0x41: answers are taken.</summary>
    public bool Open { get; private set; }
    public int AnswerOf(int player) => _answer[player];

    /// <summary>0x021542E0: event 0x10, the rows come in.</summary>
    public void Enter()
    {
        (Done, Open, _shown) = (false, false, true);
        Array.Fill(_answer, -1);
        _slide = new JQuizSlide(0x100, 0, 8);
        _marker.Visible = false;                                                      // start handler 0x0215461C
        foreach (var s in _rowSigns) s.Visible = false;
        StopRowGlow();
        for (int i = 0; i < 4; i++) SetRow(i, false);
    }

    /// <summary>0x0215432C: event 0x20, the rows disappear.</summary>
    public void Leave()
    {
        (Done, Open, _shown) = (false, false, false);
        Array.Fill(_answer, -1);
        _marker.Visible = false;
        foreach (var s in _rowSigns) s.Visible = false;
    }

    /// <summary>0x02154368.</summary>
    public void OpenAnswers()
    {
        Open = true;
        Array.Fill(_answer, -1);
    }

    /// <summary>0x0215438C.</summary>
    public void CloseAnswers() => Open = false;

    /// <summary>0x021548D8 for one player: X, Y, A, B or a touch on a row.</summary>
    public bool Take(int player, InputState input)
    {
        if (!Open || _answer[player] >= 0) return false;
        int row = -1;
        if ((input.Trigger & PadButtons.X) != 0) row = 0;
        else if ((input.Trigger & PadButtons.Y) != 0) row = 1;
        else if ((input.Trigger & PadButtons.A) != 0) row = 2;
        else if ((input.Trigger & PadButtons.B) != 0) row = 3;
        else if (input.TouchTrigger && input.TouchX is > 4 and < 0xFB)
            for (int i = 0; i < 4 && row < 0; i++)
                if (input.TouchY >= i * RowStep + 5 && input.TouchY <= i * RowStep + 0x2A) row = i;
        _answer[player] = row;
        return row >= 0;
    }

    /// <summary>The marker on this machine's own answer.</summary>
    public void Mark(int row)
    {
        MarkerColour(0);
        StopBlink();
        _marker.SetPixelPosition(0x80, row * RowStep + 0x19);
        _marker.Visible = true;
    }

    /// <summary>0x02154448: this machine's answer was wrong.</summary>
    public void MarkWrong()
    {
        StopBlink();
        MarkerColour(1);
    }

    /// <summary>0x02154750: marker colours, set 0 or 1.</summary>
    private void MarkerColour(int set)
    {
        for (int i = 0; i < 3; i++) _solid[i].P16 = _colours[set * 3 + i];
        _markerSolid = true;
    }

    private void StopSolid()                                                          // 0x021547C4
    {
        if (_markerSolid) foreach (var s in _solid) s.Reset();
        _markerSolid = false;
    }

    private void StopBlink()                                                          // 0x021545F8
    {
        if (_markerBlinks) _blink.Reset();
        _markerBlinks = false;
    }

    private void StopRowGlow()
    {
        if (_rowGlows) _rowGlow.Reset();
        _rowGlows = false;
    }

    /// <summary>0x021547F4: a blink of kind 6.</summary>
    private static void Start(PaletteAnimation a, ushort colour, int steps, int times) =>
        (a.P16, a.P18, a.Dir19, a.P1B, a.P1A) = (colour, (ushort)steps, 1, (byte)times, 0);

    /// <summary>0x02154400: this machine's answer was right.</summary>
    public void BlinkMarker()
    {
        StopSolid();
        StopBlink();
        Start(_blink, 0x8DF, 6, 2);
        _markerBlinks = true;
    }

    /// <summary>0x0215446C: the right row glows up.</summary>
    public void ShowRightRow(int row)
    {
        StopRowGlow();
        Start(_rowGlow, 0x7FFF, 0x14, 1);
        _rowGlows = true;
        StopSolid();
        StopBlink();
        for (int i = 0; i < 4; i++) SetRow(i, i == row);
    }

    /// <summary>0x021544F0: 1 = wrong, 2 = right.</summary>
    public void ShowRowSign(int row, int kind)
    {
        _bank.SetMotion(_rowSigns[row], kind == 1 ? 2 : 1);
        _rowSigns[row].Visible = kind != 0;
    }

    /// <summary>0x02154814: the palette of a row's 32 × 6 tiles, 0xC lit, 0xB not.</summary>
    private void SetRow(int row, bool lit)
    {
        var entries = _map.Map.Entries;
        for (int i = row * 6 * 32; i < (row * 6 + 6) * 32; i++) entries[i] = (ushort)(entries[i] & 0xFFF | (lit ? 0xC000 : 0xB000));
    }

    public void Update()
    {
        if (_shown && !Done)
        {
            _slide.Step();
            if (_slide.Ended) (Done, Open) = (true, true);                            // end handler 0x02154720
        }
        if (_markerSolid) foreach (var s in _solid) s.Update();
        if (_markerBlinks)
        {
            _blink.Update();
            if (_blink.Stopped) { StopBlink(); MarkerColour(0); }                     // 0x02154874
        }
        if (_rowGlows) _rowGlow.Update();
    }

    public void Draw(IScreen screen) { if (_shown) _map.DrawAt(screen, _slide.Pixel, 0); }
}

/// <summary>JQuizMainSubPlayerMark 0x0215EAC0: who chose which row. The own mark is shown at once (0x0215EC14), the others
/// with the solution (0x0215ECC8).</summary>
public sealed class JQuizPlayerMarks
{
    private readonly JQuizBank _bank;
    private readonly int _local;
    private readonly SpriteWidget[] _marks = new SpriteWidget[4];
    private readonly int[] _row = [-1, -1, -1, -1];                                   // +0x14
    private readonly List<int> _others = [];                                          // +0x18

    public JQuizPlayerMarks(JQuizBank bank, int local, Widget parent, int layer)
    {
        (_bank, _local) = (bank, local);
        for (int i = 0; i < 4; i++) _marks[i] = bank.Sprite(parent, 3, 0, 0, 0x20, layer, false);
    }

    /// <summary>0x0215EBC4.</summary>
    public void Clear()
    {
        foreach (var m in _marks) m.Visible = false;
        Array.Fill(_row, -1);
        _others.Clear();
    }

    public void Add(int player, int row)
    {
        _row[player] = row;
        if (player == _local) Show(player, player + 3, row * 0x2F + 0xB);
        else _others.Add(player);
    }

    public void ShowOthers()
    {
        Span<int> y = stackalloc int[4];
        for (int i = 0; i < 4; i++) y[i] = i * 0x2F + 0xB + (i == _row[_local] ? 0xC : 0);
        foreach (int p in _others)
        {
            Show(p, p + 7, y[_row[p]]);
            y[_row[p]] += 0xC;
        }
    }

    private void Show(int player, int motion, int y)
    {
        _bank.SetMotion(_marks[player], motion);
        _marks[player].SetPixelPosition(0xE8, y);
        _marks[player].Visible = true;
    }
}

/// <summary>JQuizMainMultiScore 0x02158238 (one player 0x02157B74): face, points and the bubble with rank and time of every
/// player at the bottom of the top screen.</summary>
public sealed class JQuizMultiScore
{
    private readonly JQuizBank _bank;
    private readonly int _players;
    private readonly SpriteWidget[] _face = new SpriteWidget[4];
    private readonly JQuizScoreDisplay[] _score;
    private readonly JQuizRankBubble[] _bubble;
    private readonly PaletteAnimation[,] _effects;                                    // per player: solid, limited, blinking
    private readonly int[] _effect;                                                   // the one that runs, -1 = none

    public JQuizMultiScore(JQuizBank bank, JQuizTables tables, int players, int local, Widget parent)
    {
        (_bank, _players) = (bank, players);
        _score = new JQuizScoreDisplay[players];
        _bubble = new JQuizRankBubble[players];
        _effects = new PaletteAnimation[players, 3];
        _effect = new int[players];
        for (int p = 0; p < 4; p++)
        {
            var node = parent.Add(new Widget());
            node.SetPixelPosition(p * 0x40 + 0x20, 0xC0);
            _face[p] = bank.Sprite(node, p < players ? p + 2 : 6, 0, 0, 0x80);
            if (p >= players) continue;
            _score[p] = node.Add(new JQuizScoreDisplay(bank, 3, 8, 0xB, 0x10) { DrawPrio = 0x6E << 12, Speed = 0x19, Mode = 3 });
            _score[p].SetPixelPosition(4, -4);
            _score[p].SetNow(0);
            if (p == local) bank.Sprite(node, 7, 8, -0x1C, 0x6E);
            _bubble[p] = node.Add(new JQuizRankBubble(bank, tables));
            _effect[p] = -1;
            for (int k = 0; k < 3; k++) _effects[p, k] = new PaletteAnimation(bank.Bank.Texture, p * 0x10 + 0x21, 1, k == 0 ? 7 : k == 1 ? 6 : 3);
        }
    }

    public int Shown(int player) => _score[player].Target;
    public JQuizRankBubble Bubble(int player) => _bubble[player];

    private void Run(int player, int effect)
    {
        if (_effect[player] is var old and >= 0) _effects[player, old].Reset();        // 0x02157FD0 / 0x02157FFC
        _effect[player] = effect;
    }

    /// <summary>0x02158408: this player has answered.</summary>
    public void Answered(int p)
    {
        Run(p, 2);
        var a = _effects[p, 2];
        (a.P16, a.P18, a.Dir19) = (0x7FFF, 0xF, 1);
    }

    /// <summary>0x02158424: the answer counts.</summary>
    public void Waiting(int p)
    {
        Run(p, 0);
        _effects[p, 0].P16 = 0x7FFF;
    }

    /// <summary>0x021583E8.</summary>
    public void Right(int p, int times)
    {
        Run(p, 1);
        var a = _effects[p, 1];
        (a.P16, a.P18, a.Dir19, a.P1B, a.P1A) = (0x7FFF, 6, 1, (byte)times, 0);
    }

    /// <summary>0x02158488 and 0x02158440.</summary>
    public void Wrong(int p)
    {
        _bank.SetMotion(_face[p], p + 0x21);
        Run(p, -1);
    }

    /// <summary>0x021584A4 and 0x0215845C.</summary>
    public void Normal()
    {
        for (int p = 0; p < _players; p++)
        {
            _bank.SetMotion(_face[p], p + 2);
            Run(p, -1);
        }
    }

    /// <summary>0x021582FC.</summary>
    public void SetScore(int p, int value) => _score[p].SetTarget(value);
    /// <summary>0x0215831C.</summary>
    public void Clear() { for (int p = 0; p < _players; p++) _score[p].SetNow(0); }

    public void Update()
    {
        for (int p = 0; p < _players; p++) if (_effect[p] >= 0) _effects[p, _effect[p]].Update();
    }
}

/// <summary>JQuizMainMultiRankBubble 0x021584D0: rank and answer time of a player who was right; the later ranks appear later
/// (task 0x02158820).</summary>
public sealed class JQuizRankBubble : Widget
{
    private readonly JQuizBank _bank;
    [Net.SharedInSnapshots] private readonly (int X, int Y, int Prio)[] _parts;
    private int _rank, _time, _delay, _show, _state;

    public JQuizRankBubble(JQuizBank bank, JQuizTables tables)
    {
        (_bank, _parts) = (bank, tables.Bubble);
        SetPixelPosition(0, -0x3B);
        DrawPrio = 0x7E << 12;
    }

    /// <summary>0x021587D8.</summary>
    public bool Up => _state == 2;
    /// <summary>0x0215880C.</summary>
    public bool Done => _state == 0;

    /// <summary>0x021586C4.</summary>
    public void Start(int rank, int time) => (_rank, _time, _delay, _show, _state) = (rank, Math.Min(time, 999), rank * 16, (3 - rank) * 16 + 0x3C, 1);

    protected override void Step()
    {
        if (_state == 1 && --_delay < 1) _state = 2;
        else if (_state == 2 && --_show < 1) _state = 0;
    }

    public override void Draw(IScreen screen)
    {
        if (_state != 2) return;
        var (wx, wy) = WorldPosition;
        ReadOnlySpan<int> motion = [_rank + 0x12, 0x20, _time / 100 + 0x16, _time / 10 % 10 + 0x16, _time % 10 + 0x16];
        for (int i = 0; i < _parts.Length; i++) _bank.Draw(screen, motion[i], (wx >> 12) + _parts[i].X, (wy >> 12) + _parts[i].Y);
    }
}

/// <summary>JQuizCommonTime 0x02150B94: minutes, seconds and hundredths in eight parts that end at the widget's x (layout
/// 0x02150D9C); parts 2 and 5 are separators. Without a time every digit shows the motion <paramref name="empty"/>, if there is
/// one (0x02150E8C).</summary>
public sealed class JQuizTime(JQuizBank bank, int digits, int empty, int separator, int width, int height, int separatorWidth) : Widget
{
    private int _frames;
    /// <param name="frames">Sixtieths of a second.</param>
    public void Set(int frames) => _frames = frames;
    public int Frames => _frames;

    public override void Draw(IScreen screen)
    {
        var (wx, wy) = WorldPosition;
        int x = (wx >> 12) - 6 * width - 2 * separatorWidth, y = (wy >> 12) - height / 2;
        ReadOnlySpan<int> value = [_frames / 3600, _frames % 3600 / 60, _frames % 60 * 100 / 60];
        for (int i = 0; i < 8; i++)
        {
            bool point = i is 2 or 5;
            int half = (point ? separatorWidth : width) / 2, v = Math.Min(value[i / 3], 99);
            x += half;
            bank.Draw(screen, point ? separator : _frames == 0 && empty >= 0 ? empty : digits + (i % 3 == 0 ? v / 10 : v % 10), x, y);
            x += half;
        }
    }
}

/// <summary>JQuizMainSingleScore 0x021577A0: the player's name and the number of right answers at the bottom of the top
/// screen. Its plate shines while an answer waits for its judgement and blinks when it was right.</summary>
public sealed class JQuizSingleScore
{
    private readonly JQuizScoreDisplay _score;
    private readonly PaletteAnimation _solid, _blink;                                 // +0x10, +0x0C
    private PaletteAnimation? _effect;

    public JQuizSingleScore(JQuizBank bank, AlftFont font, ReadOnlySpan<byte> name, Widget parent)
    {
        _score = parent.Add(new JQuizScoreDisplay(bank, 4, 0x1C, 0xE, 0x12) { DrawPrio = 0x6E << 12, Speed = 0x19, Mode = 3 });
        _score.SetPixelPosition(0xDA, 0xB5);
        _score.SetNow(0);
        var text = parent.Add(new Ov07.NameWidget(font, 0) { DrawPrio = 0x6E << 12 });
        text.SetPixelPosition(0x46, 0xA4);
        text.Set(name);
        bank.Sprite(parent, 0x3A, 0xA0, 0xAC, 0x80);
        _solid = new PaletteAnimation(bank.Bank.Texture, 0x21, 1, 7);
        _blink = new PaletteAnimation(bank.Bank.Texture, 0x21, 1, 6);
    }

    public int Shown => _score.Target;
    public void SetNow(int value) => _score.SetNow(value);                            // 0x02157A5C
    public void SetTarget(int value) => _score.SetTarget(value);                      // 0x02157A44

    private void Run(PaletteAnimation? effect)
    {
        _effect?.Reset();
        _effect = effect;
    }

    /// <summary>0x02157B10.</summary>
    public void Answered()
    {
        Run(_solid);
        _solid.P16 = 0x7FFF;
    }

    /// <summary>0x02157A74.</summary>
    public void Right(int times)
    {
        Run(_blink);
        (_blink.P16, _blink.P18, _blink.Dir19, _blink.P1B, _blink.P1A) = (0x7FFF, 6, 1, (byte)times, 0);
    }

    /// <summary>0x02157B48.</summary>
    public void EffectsOff() => Run(null);

    public void Update() => _effect?.Update();
}

/// <summary>
/// JQuizMainSinglePause 0x021588C4: the pause menu on the touch screen (jquiz/quiz_pose_obj.aar). The panel holds the text of
/// the three items; they are widgets without a picture at (0x80, 0x4E + 0x16·i) with the box 0x02161214, which the overlay's
/// static initializer 0x021605E4 fills in. The first touch moves the focus, a touch on the focused item takes it. B (the
/// panel's key, 0x0215921C) and Start (a hidden widget, index 0) both go on with the quiz.
/// The focus skin 0x8F0001 (0x02158FF0) lies on the focused item; 0x02159050 plays SE 0x78/3 when it moves while it is shown.
/// </summary>
public sealed class JQuizPauseMenu
{
    private readonly Widget _group;
    private readonly Widget[] _items = new Widget[3];
    private readonly SpriteWidget _cursor;
    private readonly FocusFollow<Widget> _follow = new();
    private readonly PaletteAnimation _glow;
    private readonly JusGame _game;
    private (int Selection, int Effect)? _pressed;                                    // message 0x80011001 comes a frame later

    public JQuizPauseMenu(JusGame game, ResourceManager resources, Widget parent, int layer)
    {
        _game = game;
        var bank = new JQuizBank(resources, "jquiz/quiz_pose_obj.aar", 0x8F0000);
        _group = parent.Add(new Widget { Visible = false });
        bank.Sprite(_group, 0, 0x80, 0x60, 0x80, layer);
        for (int i = 0; i < 3; i++)
        {
            _items[i] = _group.Add(new Widget { TouchBox = (-0x43, -9, 0x41, 8) });
            _items[i].SetPixelPosition(0x80, 0x4E + 0x16 * i);
        }
        _cursor = bank.Sprite(_group, 1, 0x80, 0x4E, 0x10, layer, false);
        _glow = new PaletteAnimation(bank.Bank.Texture, 0x11, 3, 5) { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };
    }

    public bool IsOpen => _group.Visible;
    public int Focus { get; private set; }
    /// <summary>+0x1C: 0 the question is given up, 1 a new round, 2 back to the top; −1 = nothing yet.</summary>
    public int Selection { get; private set; } = -1;

    /// <summary>0x02158F6C after its frame.</summary>
    public void Open()
    {
        (Selection, _group.Visible, _pressed) = (-1, true, null);
        SetFocus(0);
    }

    private void SetFocus(int item)
    {
        Focus = item;
        _follow.Request(_items[item]);
    }

    public void Input(InputState input, uint repeated)
    {
        if (_pressed is { } p)
        {
            _game.Platform.Sound.PlayEffect(0x78, p.Effect);
            (Selection, _pressed, _group.Visible, _cursor.Visible) = (p.Selection, null, false, false);
        }
        if (!IsOpen) return;
        if (input.TouchTrigger)
        {
            int hit = Array.FindIndex(_items, w => w.Contains(input.TouchX, input.TouchY));
            if (hit >= 0)
            {
                if (hit == Focus) _pressed = (hit, 0);
                else SetFocus(hit);
                return;
            }
        }
        if ((repeated & (uint)PadButtons.B) != 0) _pressed = (0, 1);
        else if ((repeated & (uint)PadButtons.Start) != 0) _pressed = (0, 0);
        else if ((repeated & (uint)PadButtons.Down) != 0) SetFocus(Focus < 2 ? Focus + 1 : 0);     // 0x0215912C
        else if ((repeated & (uint)PadButtons.Up) != 0) SetFocus(Focus < 1 ? 2 : Focus - 1);
        else if ((input.Trigger & PadButtons.A) != 0) _pressed = (Focus, 0);
    }

    public void Update()
    {
        _glow.Update();
        if (!IsOpen) return;
        _follow.Update((item, _) =>
        {
            if (_cursor.Visible) _game.Platform.Sound.PlayEffect(0x78, 3);
            (_cursor.X, _cursor.Y) = (item.X, item.Y);
        });
        _cursor.Visible = true;                                                       // 0x021590CC
    }
}

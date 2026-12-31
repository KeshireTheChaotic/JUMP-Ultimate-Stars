using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

public sealed partial class BattleScene
{
    private BattleOverlays? _battleOverlays;
    private bool _comicDeckVisible = true;
    private bool _pauseDimming;
    private int _pauseDimFrame = 4, _pauseDimLevel;

    // FUN_02073F24 kinds 0x11/0x12 use the bottom display (mask 0x2F).
    // FUN_0207387C increments the counter by four and reports completion on the following call.
    private void StartPauseDim(bool dim)
    {
        _pauseDimming = dim;
        _pauseDimFrame = 0;
        _pauseDimLevel = dim ? 0 : -8;
    }

    private bool StepPauseDim()
    {
        if (_pauseDimFrame == 4) return true;
        int level = ++_pauseDimFrame * 4;
        _pauseDimLevel = (_pauseDimming ? -level : level - 0x10) >> 1;              // 0x02073DA0 / 0x02073D78
        return false;
    }
}

/// <summary>BattleDemo.cpp 0x02153108 / 0x021537E0 and BattlePause.cpp 0x0214E388.</summary>
internal sealed class BattleOverlays
{
    private sealed record Art(DstxBank Bank, AlmtMotionSet Motions)
    {
        public SpriteWidget Add(Stage stage, int id, int x, int y, int priority) =>
            stage.Add(new SpriteWidget(Bank, Motions, id)
            {
                X = x << 12, Y = y << 12, DrawPrio = priority, Visible = false,
            });
    }

    public Stage Top { get; } = new() { StepsLast = true };
    public Stage Bottom { get; } = new() { StepsLast = true };
    private readonly SpriteWidget? _start, _finish, _ko, _cursor;
    private readonly SpriteWidget[] _tags = [], _recordLabels = [];
    private readonly SpriteWidget[][] _recordDigits = [];
    private readonly SpriteWidget[] _menu = [];
    private readonly List<(SpriteWidget Widget, int Kind)> _optionRows = [];
    private readonly List<(SpriteWidget Widget, bool Right)> _bands = [];
    private readonly PaletteAnimation? _cursorPalette;
    private int _demoGeneration, _koGeneration, _bandCounter;

    public BattleOverlays(IAssetSource assets, BattleRuleTables tables, BattlePause pause, Action<string> log)
    {
        Art? Load(string path, int bank)
        {
            try
            {
                var res = new ResourceManager(assets);
                res.Mount(path);
                return new(new DstxBank(res.Read(bank, (byte)'@')), new AlmtMotionSet(res.Read(bank, (byte)'A')));
            }
            catch (FileNotFoundException)
            {
                log($"Battle: {path} missing");
                return null;
            }
        }

        var start = tables.Demo[0];
        if (Load(start.Archive, start.Resource) is { } get)
        {
            _start = get.Add(Top, start.Resource + start.Cell, 0x80, 0x58, 0x42000);
            for (int i = 0; i < 6; i++)
            {
                _bands.Add((get.Add(Top, start.Resource + 2, 0x100 + i * 0x48, 0x20, 0x42000), false));
                _bands.Add((get.Add(Top, start.Resource + 2, -(i + 1) * 0x48, 0xA0, 0x42000), true));
            }
        }
        var finish = tables.Demo[2];
        _finish = Load(finish.Archive, finish.Resource)?.Add(Top, finish.Resource + finish.Cell, 0x80, 0x58, 0x42000);
        if (Load("battle/ko.aar", 0x530000) is { } ko)
        {
            _tags = Enumerable.Range(0, 4).Select(i => ko.Add(Top, 0x530000 + i, 0x80, 0x20, 0x43000)).ToArray();
            _ko = ko.Add(Top, 0x530004, 0x80, 0x38, 0x43000);
        }

        if (pause.Row is not { } row || Load("battle/pause.aar", 0x520000) is not { } art) return;
        var menu = new List<SpriteWidget>();
        SpriteWidget Menu(int id, int y, int priority)
        {
            var sprite = art.Add(Bottom, id, 0x80, y, priority << 12);
            menu.Add(sprite);
            return sprite;
        }

        _cursor = Menu(0x52001A, row.FirstY, 0x1E);
        if (art.Bank.Texture is { Palette555.Length: >= 0x18 } texture)
            _cursorPalette = new PaletteAnimation(texture, 0x11, 7, 5)
                { P18 = 0x870, P16 = 0x8DF, P1A = 0x1E, Flags1C = 3, Dir1B = 1 };
        Menu(0x520000, row.FirstY - 0x10, 0x21);
        Menu(0x520017, row.FirstY + row.Count * 0x10, 0x21);
        for (int i = 0; i < row.Count; i++)
        {
            int y = pause.ItemY(i);
            int kind = row.Kinds[i];
            Menu(row.Labels[i], y, 0x20);
            Menu(kind is 2 or 3 or 4 ? 0x520002 : 0x520001, y, 0x21);
            if (kind is 2 or 4) Menu(0x520019, y - 9, 0x1D);
            if (kind is 2 or 3 or 4)
                _optionRows.Add((Menu(OptionMotion(pause, kind), y, 0x1F), kind));
        }
        _menu = [.. menu];
        _recordLabels = [art.Add(Bottom, 0x52001B, 0x40, 0xA8, 0x1F000), art.Add(Bottom, 0x52001C, 0xBC, 0xA8, 0x1F000)];
        _recordDigits = new[] { 0x48, 0xCC }.Select(x => Enumerable.Range(0, 4)
            .Select(i => art.Add(Bottom, 0x52001D, x + i * 10, 0xA4, 0x1E000)).ToArray()).ToArray();
    }

    private static int OptionMotion(BattlePause pause, int kind) => kind switch
    {
        2 => 0x520007 + pause.CpuLevel,
        3 => 0x52000C + pause.Option3,
        _ => 0x52000F + pause.Option4,
    };

    public void Update(BattleFlow flow, SaveImage save)
    {
        var demo = flow.Demo;
        var ko = flow.KoDemo;
        // The strips have tasks of their own, made after the sprite's, so they run before it and see its counter 0x02172970 of the
        // frame before; and the sprite's task counts from the frame after FUN_02153108 on (the port in the same one).
        foreach (var (widget, right) in _bands)
        {
            if (!widget.Visible) continue;
            if (flow.ExitCode == 1) widget.Visible = false;
            else if (_bandCounter < 0x6B)                                               // 0x02153570 / 0x021536D8: along the screen,
            {
                widget.X += right ? 0x3000 : -0x3000;
                if (right && widget.X > 0x100000) widget.X -= 0x1B0000;
                if (!right && widget.X < -0x48000) widget.X += 0x168000;
            }
            else                                                                        // then off it, up and down (FUN_02153684)
            {
                widget.Y += right ? 0x3000 : -0x3000;
                if (right ? widget.Y > 0xC0000 : widget.Y < -0x8000) widget.Visible = false;
            }
        }
        // FUN_02153108 makes the sign first and the strips after it, all with priority 0x42000: the strips are in front. The second sign of
        // kind 1 (0x02153454) is a new one, in front of them.
        if (_start is { } start)
        {
            if (demo.Kind == 1 && start.Visible && start.MotionId != demo.Sprite) start.Visible = false;
            Sync(start, demo.Sprite, demo.Kind != 2 && demo.Sprite >= 0);
        }
        if (_finish is { } finish)
            Sync(finish, demo.Sprite, demo.Kind == 2 && demo.Sprite >= 0);
        if (demo.Generation != _demoGeneration)
        {
            _demoGeneration = demo.Generation;
            for (int i = 0; i < _bands.Count; i++)
            {
                var (widget, right) = _bands[i];
                widget.Visible = demo.Kind != 2;
                widget.X = (right ? -(i / 2 + 1) * 0x48 : 0x100 + i / 2 * 0x48) << 12;
                widget.Y = (right ? 0xA0 : 0x20) << 12;
            }
        }
        _bandCounter = demo.Counter - 1;
        if (_ko is { } koWidget)
        {
            if (_koGeneration != ko.Generation)
            {
                _koGeneration = ko.Generation;
                koWidget.SetMotion(0x530004);
            }
            koWidget.Visible = ko.KoVisible;
        }
        for (int i = 0; i < _tags.Length; i++)
        {
            _tags[i].Visible = ko.TagVisible[i];
            _tags[i].X = ko.TagX[i] << 12;
        }
        Top.Update();

        var pause = flow.Pause;
        bool show = pause.Current is BattlePause.State.Records or BattlePause.State.Menu or BattlePause.State.Closing or BattlePause.State.Quit;
        foreach (var widget in _menu) widget.Visible = show;
        if (show && _cursor is { } cursor)
        {
            cursor.Y = pause.ItemY(pause.Cursor) << 12;
            _cursorPalette?.Update();
            foreach (var (widget, kind) in _optionRows) Sync(widget, OptionMotion(pause, kind), true);
        }

        bool records = show && pause.Kind is 5 or 6 && pause.Current != BattlePause.State.Records;
        for (int i = 0; i < _recordLabels.Length; i++)
        {
            _recordLabels[i].Visible = records;
            if (!records)
            {
                foreach (var digit in _recordDigits[i]) digit.Visible = false;
                continue;
            }
            int value = BinaryPrimitives.ReadUInt16LittleEndian(save.Data.AsSpan(0x8E0 + 2 * i));
            var ids = BattlePause.RecordDigits(value);
            for (int j = 0; j < ids.Length; j++)
                Sync(_recordDigits[i][j], ids[j] ?? 0, ids[j].HasValue);
        }
        Bottom.Update();
    }

    private static void Sync(SpriteWidget widget, int id, bool visible)
    {
        if (visible && (!widget.Visible || widget.MotionId != id)) widget.SetMotion(id);
        widget.Visible = visible;
    }
}

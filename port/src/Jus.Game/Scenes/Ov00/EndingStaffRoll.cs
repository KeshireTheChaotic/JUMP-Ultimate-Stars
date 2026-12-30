using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov00;

/// <summary>
/// Ending part 1, EndingStaffRoll (overlay 0): create FUN_0215E2BC, start 0x0215EBC4, end FUN_0215ED2C.
///
/// Translated:
/// - Layers (create): top (main engine) BG1 info/bg (priority 3), BG2 ending/bg_staff_00 (priority 2), BG3 the
///   staff background (priority 1), BG0 the text (priority 0); bottom (sub engine) BG1 info/bg (3), BG2
///   ending/bg_staff_01 (2), BG3 the staff background (0); the bottom text is on display 0x0203B3F4 and drawn
///   last. Both info/bg layers scroll with a 'LI' "Position" controller from (0, 0) to (256, −256) over 0x400
///   frames, flags 2 (wrap), as in Option.
/// - Staff backgrounds FUN_0215EDBC: top = table 0x021619AC[+0x6A] (atm, dig) with palette
///   ending/staff_back_y.ncl at x = −256, bottom = table[+0x6B] with ending/staff_back_b.ncl at x = +256
///   (FUN_0215101C + FUN_0201710C; the .ncl colours are applied as CommuMenuTopPage.ApplyNcl reads them);
///   +0x6A starts at 0, +0x6B at 2, each +1 mod 4 per call.
/// - Text: 7 jskfont text nodes per screen (FUN_0214EEF8(display, 0x20, 0xD8, 2): width 0xD9, centred,
///   palette 9 top / 0xB bottom), x = 0x14, children of a group node that starts hidden.
///   ending/StaffRoll.bin: 0x34-byte records {s32 type, 0x30-byte Shift-JIS text}.
///   Page fill FUN_0215F4E4: unless the end flag +0x68 is set, text records are printed into the nodes until
///   a type-2/3 record (consumed): type 3 = end of the roll (returns true → +0x68 = 1), type 2: +0x69 = 0 when
///   its second word is 1, else 1. The first n nodes are shown at y = table 0x021601EC[(n − 1)·7 + i], the
///   others hidden.
/// - Start 0x0215EBC4: the task (0x0215EF44) resumes; 'D2' "Position" controllers (jus_TagIPMV, from the
///   current value to (0, 0, 0) = 0x02093C8C, 30 frames, flags 3) on both staff backgrounds; the bottom one is
///   put to sleep by a jus_TagDLST ("DelayStart", 10 frames, 0x02014150 → jus_TagDLSE::vfunc_22 0x020140E0:
///   time += 1 frame, at 10 frames it sets the target's "Sleep" property (DAT_020A0EB8, FUN_02011B60) to 0).
/// - Task 0x0215EF44: when the newest 'IPMV' controller (FUN_02155B08 / FUN_02023FB0, list prepended by
///   FUN_02037ED8) of both backgrounds is stopped (vfunc 0x68: finished or asleep) → counter +0x6C = 180,
///   fill the top page then the bottom page, show the group, task 0x0215F00C.
/// - 0x0215F00C: counter−−; when it was 0: hide the group; +0x69 = 0 → counter = 30, show the group again,
///   task 0x0215F234 (counter−−, at 0 refill both pages for 180 frames, back to 0x0215F00C); else 'D2'
///   controllers move the backgrounds out (top to x = +256, bottom to −256, the bottom one delayed 10 frames),
///   task 0x0215F2B8.
/// - 0x0215F2B8: when both newest controllers have stopped: with +0x68 set or the next record of type 3,
///   FUN_0214EC4C(owner, 2) and the task pauses; the backgrounds are replaced (FUN_0215EDBC), and slide in
///   again as at the start, task 0x0215EF44.
/// - End FUN_0215ED2C: layers and the group hidden, task paused.
/// Order within a frame: the world 0x020345D4 runs its tasks by ascending priority (sorted by FUN_0201CCA0), this one with the
/// default 0x80000 (0x0202F378). The "Position" controllers (0xC0000, 0x02012EF0) are in a second list (0x020A1094), whose part
/// from 0x80000 on is run by the task 0x02012AB8 at 0xA0000. So the task runs first (<see cref="RunTasks"/>), and a controller it
/// makes takes its first step in the same frame (<see cref="StepControllers"/>).
/// </summary>
public sealed class EndingStaffRoll
{
    private const int RecordSize = 0x34;

    /// <summary>A "Position" controller on a background node, with the DelayStart sleep.</summary>
    private sealed class Mover(Tween tween, int sleep)
    {
        public Tween Tween { get; } = tween;
        public int Sleep { get; set; } = sleep;      // frames until DelayStart wakes it (0 = awake)
        public bool Stopped => Sleep > 0 || !Tween.Running;
    }

    private sealed class Back
    {
        public required TileBackground Bg;
        public int X;                                  // node position x, 20.12
        public Mover? Newest;
        public readonly List<Mover> Movers = [];
    }

    private readonly ResourceManager _res;
    private readonly byte[] _roll;
    private readonly int[] _lineY;
    private readonly TileBackground _infoTop, _infoBottom, _staffTop, _staffBottom;
    private readonly Widget _infoNodeTop = new(), _infoNodeBottom = new();
    private readonly TextCanvas[] _top = new TextCanvas[7], _bottom = new TextCanvas[7];
    private readonly int[] _topY = new int[7], _bottomY = new int[7];
    private readonly bool[] _topShown = new bool[7], _bottomShown = new bool[7];
    private Back _backTop = null!, _backBottom = null!;
    private int _backIndexTop, _backIndexBottom = 2;   // +0x6A / +0x6B
    private int _record;                                // +0x64 (record index)
    private bool _end;                                  // +0x68
    private bool _newBack;                              // +0x69
    private int _counter;                               // +0x6C
    private bool _groupShown;
    private bool _layersShown;
    private bool _running;
    private Action _task;

    /// <summary>Set when the part asks the scene for part 2 (FUN_0214EC4C(owner, 2)).</summary>
    public bool RequestCopyright { get; private set; }
    public string TaskName => _task.Method.Name;
    public bool GroupShown => _groupShown;
    public int BackTopX => _backTop.X;
    public int BackBottomX => _backBottom.X;
    public int Record => _record;
    public bool EndReached => _end;
    public IReadOnlyList<TextCanvas> TopLines => _top;
    public bool TopLineShown(int i) => _groupShown && _topShown[i];
    public int TopLineY(int i) => _topY[i];

    /// <summary>The ov00 tables this part reads (exported by jus extract): the line y table 0x021601EC (49 × s32)
    /// and the background table 0x021619AC (4 × {char* atm, char* dig}) with its strings (range 0x0216191C).</summary>
    public static (int[] LineY, (string Atm, string Dig)[] Backs)? ReadTables(JusTables? t)
    {
        if (t is null) return null;
        try
        {
            var y = t.ReadRange(0x021601EC, 49 * 4);
            var pool = t.ReadRange(0x0216191C, 0xB0);
            string Str(uint a)
            {
                int o = (int)(a - 0x0216191C), e = Array.IndexOf(pool, (byte)0, o);
                return System.Text.Encoding.ASCII.GetString(pool, o, e - o);
            }
            var backs = Enumerable.Range(0, 4).Select(k => (Str(BitConverter.ToUInt32(pool, 0x90 + 8 * k)), Str(BitConverter.ToUInt32(pool, 0x94 + 8 * k)))).ToArray();
            return ([.. Enumerable.Range(0, 49).Select(k => BitConverter.ToInt32(y, 4 * k))], backs);
        }
        catch (KeyNotFoundException) { return null; }
    }

    private readonly (string Atm, string Dig)[] _backs;

    public EndingStaffRoll(ResourceManager res, IAssetSource assets, int[] lineY, (string Atm, string Dig)[] backs)
    {
        _res = res;
        _lineY = lineY;
        _backs = backs;
        _infoTop = new TileBackground(DsigImage.Load(res, "info/bg.dig"), AltmMap.Load(res, "info/bg.atm"));
        _infoBottom = new TileBackground(DsigImage.Load(res, "info/bg.dig"), AltmMap.Load(res, "info/bg.atm"));
        _staffTop = new TileBackground(DsigImage.Load(res, "ending/bg_staff.dig"), AltmMap.Load(res, "ending/bg_staff_00.atm"));
        _staffBottom = new TileBackground(DsigImage.Load(res, "ending/bg_staff.dig"), AltmMap.Load(res, "ending/bg_staff_01.atm"));
        // jus_TagIPCT(.., "Position", 'LI', &(0,0,0), &(0x100000, 0xFFF00000, 0), 0x400, 2)
        foreach (var n in new[] { _infoNodeTop, _infoNodeBottom })
            n.Attach(Tween.Position(n, 0x100000, unchecked((int)0xFFF00000), 0x400, Tween.FlagWrap, repeat: true));
        var font = AlftFont.Load(assets, "font/jskfont.aft");                             // FUN_0214EEF8
        for (int i = 0; i < 7; i++)
        {
            _top[i] = new TextCanvas(font, 0xD9, 0x10) { Alignment = 2, PaletteIndex = 9 };
            _bottom[i] = new TextCanvas(font, 0xD9, 0x10) { Alignment = 2, PaletteIndex = 0xB };
            _topY[i] = _bottomY[i] = InitialY(i);
        }
        _roll = res.Read("ending/StaffRoll.bin");
        NewBacks();                                                                          // FUN_0215EDBC
        _layersShown = true;
        _task = WaitSlideIn;                                                                 // paused until Start
    }

    /// <summary>The y of node i at creation: 0x02160240[i] = row 4 of the line table.</summary>
    private int InitialY(int i) => _lineY[3 * 7 + i];

    /// <summary>0x0215EBC4.</summary>
    public void Start()
    {
        _running = true;
        SlideIn();
    }

    /// <summary>FUN_0215ED2C.</summary>
    public void End()
    {
        _layersShown = false;
        _groupShown = false;
        _running = false;
    }

    /// <summary>A whole frame of this part alone; <see cref="EndingScene"/> runs its own task between the two halves.</summary>
    public void Update()
    {
        RunTasks();
        StepControllers();
    }

    public void RunTasks() { if (_running) _task(); }

    public void StepControllers()
    {
        foreach (var n in new[] { _infoNodeTop, _infoNodeBottom })
            foreach (var t in n.Controllers) t.Step();
        Step(_backTop);
        Step(_backBottom);
    }

    private static void Step(Back b)
    {
        foreach (var m in b.Movers)
        {
            if (m.Sleep > 0) { m.Sleep--; continue; }                     // DLSE: at 10 frames "Sleep" = 0
            m.Tween.Step();
        }
    }

    private void NewBacks()
    {
        _backTop = new Back { Bg = LoadBack(_backIndexTop, "ending/staff_back_y.ncl"), X = unchecked((int)0xFFF00000) };
        _backBottom = new Back { Bg = LoadBack(_backIndexBottom, "ending/staff_back_b.ncl"), X = 0x100000 };
        _backIndexTop = (_backIndexTop + 1) & 3;
        _backIndexBottom = (_backIndexBottom + 1) & 3;
    }

    /// <summary>Table 0x021619AC[k] = {atm, dig}.</summary>
    private TileBackground LoadBack(int k, string ncl)
    {
        var (atm, dig) = _backs[k];
        var img = DsigImage.Load(_res, dig);
        var pal = _res.Read(ncl);
        if (pal.Length >= 0x20 && pal[0x10] == (byte)'P')
        {
            int n = Math.Min(img.Palette555.Length, (pal.Length - 0x20) / 2);
            for (int i = 0; i < n; i++) img.Palette555[i] = BitConverter.ToUInt16(pal, 0x20 + 2 * i);
            img.Refresh();
        }
        return new TileBackground(img, AltmMap.Load(_res, atm));
    }

    /// <summary>A 'D2' jus_TagIPMV "Position" (x) controller, 30 frames, flags 3; delayed by DelayStart(10).</summary>
    private static void Move(Back b, int toX, bool delayed)
    {
        var m = new Mover(new Tween(LinearInterpolator.Quadratic, [b.X], [toX], 0x1E, 3, false, v => b.X = v[0]), delayed ? 10 : 0);
        b.Movers.Insert(0, m);
        b.Newest = m;
    }

    private void SlideIn()
    {
        Move(_backTop, 0, false);
        Move(_backBottom, 0, true);
    }

    private bool BothStopped => (_backTop.Newest?.Stopped ?? true) && (_backBottom.Newest?.Stopped ?? true);

    /// <summary>0x0215EF44.</summary>
    private void WaitSlideIn()
    {
        if (!BothStopped) return;
        _task = ShowPage;
        FillPages();
    }

    private void FillPages()
    {
        _counter = 0xB4;
        if (Fill(_top, _topY, _topShown)) _end = true;
        if (Fill(_bottom, _bottomY, _bottomShown)) _end = true;
        _groupShown = true;
    }

    /// <summary>0x0215F00C.</summary>
    private void ShowPage()
    {
        if (_counter-- != 0) return;
        _groupShown = false;
        if (!_newBack)
        {
            _counter = 0x1E;
            _groupShown = true;
            _task = Pause;
        }
        else
        {
            _task = WaitSlideOut;
            Move(_backTop, 0x100000, false);
            Move(_backBottom, unchecked((int)0xFFF00000), true);
        }
    }

    /// <summary>0x0215F234.</summary>
    private void Pause()
    {
        if (_counter-- != 0) return;
        _task = ShowPage;
        FillPages();
    }

    /// <summary>0x0215F2B8.</summary>
    private void WaitSlideOut()
    {
        if (!BothStopped) return;
        if (_end || Type(_record) == 3)
        {
            RequestCopyright = true;                                   // FUN_0214EC4C(owner, 2)
            _running = false;                                          // FUN_020282F4 (the task pauses)
        }
        _task = WaitSlideIn;
        NewBacks();
        SlideIn();
    }

    /// <summary>Record type (+0); past the end of the file the roll counts as ended (the original has no bound).</summary>
    private int Type(int rec) => rec * RecordSize + 4 <= _roll.Length ? BitConverter.ToInt32(_roll, rec * RecordSize) : 3;

    /// <summary>FUN_0215F4E4.</summary>
    private bool Fill(TextCanvas[] nodes, int[] ys, bool[] shown)
    {
        if (_end) return true;
        int n = 0;
        bool end = false;
        for (int i = 0; i <= 7; i++)
        {
            if (i > 7) break;
            int type = Type(_record);
            if (type is 2 or 3)
            {
                end = type == 3;
                if (!end) _newBack = BitConverter.ToInt32(_roll, _record * RecordSize + 4) != 1;
                _record++;
                break;
            }
            if (i == 7) break;                         // (an eighth text line would overrun the 7 nodes)
            nodes[i].Clear();                          // vfunc 0x70 + 0xC4
            nodes[i].Print(_roll.AsSpan(_record * RecordSize + 4, 0x30));
            n++;
            _record++;
        }
        for (int k = 0; k < 7; k++)
        {
            shown[k] = k < n;
            if (k < n) ys[k] = _lineY[(n - 1) * 7 + k];
        }
        return end;
    }

    public void Draw(IScreen top, IScreen bottom)
    {
        top.Clear(0xFF000000);
        bottom.Clear(0xFF000000);
        if (!_layersShown) return;
        _infoTop.ScrollX = -(_infoNodeTop.X >> 12);
        _infoTop.ScrollY = -(_infoNodeTop.Y >> 12);
        _infoTop.Draw(top);
        _staffTop.DrawOver(top);
        _backTop.Bg.ScrollX = -(_backTop.X >> 12);
        _backTop.Bg.DrawOver(top);
        _infoBottom.ScrollX = -(_infoNodeBottom.X >> 12);
        _infoBottom.ScrollY = -(_infoNodeBottom.Y >> 12);
        _infoBottom.Draw(bottom);
        _staffBottom.DrawOver(bottom);
        _backBottom.Bg.ScrollX = -(_backBottom.X >> 12);
        _backBottom.Bg.DrawOver(bottom);
        if (!_groupShown) return;
        for (int i = 0; i < 7; i++)
        {
            if (_topShown[i]) _top[i].Draw(top, 0x14, _topY[i]);
            if (_bottomShown[i]) _bottom[i].Draw(bottom, 0x14, _bottomY[i]);
        }
    }
}

using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// JGalaxy mode 2, JGalaxyBattle.cpp (ov02): JGalaxyBattle_Create 0x0214E3BC, the mission list of the cursor
/// stage (work +0x53). The list widget and its buttons are built in 0x0215001C:
/// - one entry per mission i of the stage (stage +0x30 count, ids at +0x31): shown when the mission's
///   prerequisite (mission +4, an index into the same stage list, −1 = none) has save +0x3DCC bit 0 set,
///   otherwise left out of the list (and its top-screen marker hidden); its label is the cleared-objective count
///   (bits 0..n−1 of save +0x3DCC + mission, n = mission +0xB, 5 when above 4) over n, then the MissionData name
///   (record mission +8 of jgalaxy/battle.bin when mission +0xC bit 2 is clear, else jgalaxy/mission.bin; the
///   name is the record's first string, appended by FUN_020741C4);
/// - the initial selection is the entry whose mission is the cursor mission (work +0x4C), else entry 0
///   (vfunc 0x1A0 / 0x198 with the found item);
/// - the list wraps (+0x140 = 1): the list key handler (ov12 0x021AE8DC) moves Down (key 2) +1 and Up
///   (key 1) −1, wrapping, and plays the key SE through 0x021B7714 — the list has no own key sounds, so
///   it is JGalaxy_Add's global 0x30078 = SE 0x78/3;
/// - A on the list (0x02150A3C): SE 0x78/0, cursor mission = stage +0x31 + selected index (the item index, as
///   the original does), action 3 (work +0x58), mode 6;
/// - B button (key 0x20, 0x02150910): SE 0x78/1, back to mode 1 (the zoomed planet view).
///
/// Presentation (FUN_02043264(0): the main engine is on the top screen, the sub engine on the bottom):
/// - Root node +4 (ALNodeImp::Create 0x0214EDD4): a "Position" motion, x key 0 = 0x100000 and key 8 = 0 ('LI'),
///   paused at x = 256; the after function FUN_0214ED0C (table 0x0215BD80[2]) plays it, so everything under it
///   slides in from the right over 8 frames (<see cref="StartSlideIn"/>).
/// - Bottom BG layers (ALControllerImp::Create 0x0214EFE8, FUN_02156D08): BG0 jgalaxy/ba_m_sel01 (priority 1)
///   and BG2 jgalaxy/ba_m_sel00 (priority 2), both under the root; BG3 the galaxy's star field 0x0215C570[galaxy]
///   (priority 3), scrolled by a "Position" controller from (0, 0) to (256, −256) over 0x400 frames, flags 2
///   (wrap), not under the root, without a palette animation. FUN_0214F1BC gives BG2's tile rows 3·count..31
///   (x 0..31; count = the list's item count) palette 8 (layer vfunc 0x88) and moves BG2 to y 0x30 (FUN_0214F244).
///   JGalaxyBattle_Create sets the sub display's window 0 to (0, 0x30)–(0xFF, 0x98) (FUN_0214EDBC into
///   0x0215BEC8, display +0x8E0..+0x8E6) with inside 0x1F and outside 0x1B: BG2 shows only inside it.
/// - Bottom header (FUN_0214F264, bank 0x12000 = ba_m_obj00.aar, sub OBJ, under +8): [0] 0x12000 at (0x80, 0)
///   priority 0x4E; [1..6] the digits of FUN_0214DB0C(cursor stage) at the 0x0215CBA4 positions (FUN_0214DCD8,
///   base 0x12001), priority 0x4D; [7] 0x12014 at (0x9E, 7), shown iff (byte)cleared = (sbyte)total; and
///   0x1200B at 0x0215BF24 = (0xEE, 0x30), priority 0x4F, under the root.
/// - The list (0x0215001C): at (0x18, 0x34) under the root, 0xE2 × 0x60 (FUN_021B5900), rows 0x18 high
///   (FUN_021AD6CC), margin +0x13C = 1; its row text is [F1 80 when every objective is cleared] F1 90,
///   F0 (0x80 + cleared), F0 (0x90 + total), then the name. Those codes are inline glyphs registered by
///   FUN_0214FA1C in jskfont (box (0, −12, 0, 8): no advance; 0xF180 (0, −8, 0, 8)): sprites of bank 0x12000
///   in a node at x 0xCE (0xF080 + i → 0x12001 + i), 0xDC (0xF090 + i → 0x12001 + i), 0xD5 (0xF190 → 0x1200C)
///   and −8 (0xF180 → 0x12014), priority 0x50. The cursor and scroll follow the list widget's vfunc 0x198
///   FUN_021ACD04 / vfunc 0x1A0 FUN_021AD7C8 (as translated for <see cref="Ov05.KomaList"/>).
/// - Top (FUN_0214F264, main displays): a bobbing node linked to +8, "Position" IPCT from 0x0215BF00 = (0x80,
///   0x6C) to (0x80, 0x76), 0xB4 frames, flags 0 (ping-pong, repeating); under it the mission markers (bank
///   0x10000 = ga_map_obj.aar, motion 0x10005, or 0x10006 when mission +0xC bit 2 is set; at the mission's s16
///   +0 / +2; priority 99) and the stage's 3D picture (bank 0x20000 of jgalaxy/&lt;code&gt;_battle.aar, mounted by
///   FUN_0214EF80; motion 0x20000 + 6·(stage not cleared, FUN_0214DF2C) at priority 0xA1, then layers i = 1..5
///   with motion 0x20000 + i + 6·…, priority 0xA1 − i, until a motion is missing (that layer hidden)). The
///   markers' palette colours 0x1A..0x1F pulse (CommonPaletteAnime kind 3: +0x16 = 0x7FFF, +0x18 = 0xF, +0x19 =
///   1); the 3D picture's palette runs jgalaxy/&lt;code&gt;_battle.bin when the stage code is in 0x0215AFE8. Under the
///   root: 0x10003 at 0x0215BED0 = (0x80, 0), priority 0x60, and the stage icon (bank 0xA01000, FUN_0214DFA8)
///   at 0x0215BEDC = (0xE, 0x11), priority 0x21. The cursor callback FUN_02150970 gives the selected item's
///   marker motion +2 and restarts the marker palette animation (FUN_0206AF1C).
///
/// Not translated (unknown here): the top screen's galaxy background (JGalaxyBack_Create 0x021566E0 under node
/// +0xC at (−planet x, −planet y): how that node's position reaches the affine BG3 is not traced for this
/// parent), the stage name plate 0x10002 and its IPMV/DLST slide (0x0215BEF4), the name text widgets
/// (FUN_0214FD34), the focus decoration (FUN_021506E4 / FUN_0215074C: 0x12013) and scroll arrows (FUN_021507B0:
/// 0x1200E / 0x12010), the B/Y buttons (records 0x0215C1D8, JGalaxyMenu_Create), touch, paging (+0x141) and key
/// repeat, and the list's disabled-item test in 0x02150A3C (widget +0x90 bit 2). The layering of the list text
/// against BG0 and of OBJ against the BG layers is not traced: BGs are drawn back to front, then the text, then
/// the sprites by DrawPrio. The row text's palette (set when the ov12 list adds the item, 0x021ACE90, and its
/// draw object ALWidgetBaseImp::CreateDrawFunc 0x0214D8A8 = class 0x021D2A24) is not traced: the rows use the
/// text's palette 0, so on the white row bar the names may not show (to check in melonDS). The root slide follows the motion's keys; the one-frame phase of the motion clock
/// against the widget update is not traced.
/// </summary>
public sealed class JGalaxyMissionList
{
    public sealed record Entry(int Mission, int Cleared, int Total, string Name);

    public const int ListX = 0x18, ListY = 0x34, ListWidth = 0xE2, ListHeight = 0x60, RowHeight = 0x18, Margin = 1;
    public const int VisibleRows = ListHeight / RowHeight;

    private sealed record Glyph(int Motion, int OffsetX);

    private readonly JusGame _game;
    private readonly ResourceManager _res;
    private readonly AlarArchive _battleArchive;
    private readonly JGalaxyRules _rules;
    private readonly AlftFont _font;
    private readonly List<Entry> _entries = [];
    private readonly List<int> _slots = [];                 // stage mission slot of each entry (its marker)
    private readonly List<byte[]> _rowText = [];

    // bottom (sub engine)
    private readonly Stage _bottom = new();
    private readonly Widget _root = new(), _header = new();
    private readonly TileBackground _sel00, _sel01, _stars;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _obj;
    private readonly Dictionary<int, SpriteActor> _glyphActors = [];
    private readonly TextCanvas _row;
    private readonly Tween _slide;
    private int _starFrame;
    // top (main engine)
    private readonly Stage _top = new();
    private readonly Widget _topRoot = new(), _bob = new();
    private readonly SpriteWidget?[] _markers;
    private readonly PaletteAnimation _markerAnim;
    private readonly List<PaletteAnimation> _planetAnims = [];
    private readonly SpriteWidget[] _headerObjs = new SpriteWidget[8];

    public JGalaxyMissionList(JusGame game, ResourceManager res, JGalaxyRules rules, AlftFont font)
    {
        _game = game;_res=res;
        _rules = rules;
        _font = font;
        var d = rules.Data;
        var tables = rules.Tables ?? throw new InvalidOperationException("JGalaxyMissionList needs JGalaxyRules with JGalaxyTables");
        var stage = d.Stages[rules.Stage].Raw;
        var save = game.Globals.Save.Image.Data;
        byte[]? battle = null, mission = null;
        int count = stage[0x30];
        for (int i = 0; i < count; i++)
        {
            int m = stage[0x31 + i];
            var mr = d.Missions[m].Raw;
            int pre = (sbyte)mr[4];
            if (pre != -1 && (save[0x3DCC + stage[0x31 + pre]] & 1) == 0) continue;
            int n = mr[0x0B] > 4 ? 5 : mr[0x0B];
            int cleared = 0;
            for (int b = 0; b < n; b++)
                if ((save[0x3DCC + m] & (1 << b)) != 0) cleared++;
            byte[] src = (mr[0x0C] & 4) == 0
                ? battle ??= res.Read("jgalaxy/battle.bin")
                : mission ??= res.Read("jgalaxy/mission.bin");
            var name = RecordName(src, mr[8]);
            _entries.Add(new Entry(m, cleared, n, ShiftJis.Decode(name)));
            _slots.Add(i);
            // 0x0215001C: the row text
            var text = new List<byte>();
            if (n == cleared) text.AddRange([0xF1, 0x80]);
            text.AddRange([0xF1, 0x90, (byte)((cleared + 0xF080) >> 8), (byte)(cleared + 0xF080),
                           (byte)((n + 0xF090) >> 8), (byte)(n + 0xF090)]);
            text.AddRange(name);
            _rowText.Add([.. text]);
        }

        // ---- bottom ----
        _bottom.Add(_root);
        _root.X = 0x100000;                                                           // 0x0214EDD4: paused at x = 256
        _slide = new Tween(LinearInterpolator.Linear, [0x100000, 0], [0, 0], 8, Tween.FlagWrap, false,
            v => { _root.X = v[0]; _topRoot.X = v[0]; });
        _bottom.Add(_header);                                                         // +8 (DrawPrio 0x4C)
        _sel01 = Picture(res, "jgalaxy/ba_m_sel01");                                  // BG0
        _sel00 = Picture(res, "jgalaxy/ba_m_sel00");                                  // BG2
        var stars = tables.Backgrounds[rules.Galaxy].Bg2;                             // BG3, 0x0215C570[galaxy]
        _stars = Picture(res, stars);
        // FUN_0214F1BC: rows 3·count..31 → palette 8
        for (int y = _entries.Count * 3; y < 0x20 && y < _sel00.Map.Height; y++)
            for (int x = 0; x < 0x20 && x < _sel00.Map.Width; x++)
            {
                ref ushort e = ref _sel00.Map.Entries[y * _sel00.Map.Width + x];
                e = (ushort)((e & 0x0FFF) | 8 << 12);
            }
        _obj = Bank(res, 0x12000);
        for (int i = 0; i < 8; i++)                                                   // FUN_0214F264
        {
            _headerObjs[i] = Sprite(_header, _obj, 0x12000, Header[i].X, Header[i].Y, 0x4D);
        }
        _headerObjs[0].DrawPrio = 0x4E << 12;
        _headerObjs[7].SetMotion(0x12014);
        var (c, t) = JGalaxyCountHeader.StageCounts(rules, rules.Stage);              // FUN_0214DB0C
        JGalaxyCountHeader.Digits((sbyte)c, _headerObjs[1], _headerObjs[2], _headerObjs[3], 0x12001);
        JGalaxyCountHeader.Digits(t, _headerObjs[4], _headerObjs[5], _headerObjs[6], 0x12001);
        _headerObjs[7].X = 0x9E << 12;
        _headerObjs[7].Visible = t == c;
        Sprite(_root, _obj, 0x1200B, 0xEE, 0x30, 0x4F);                               // 0x0215BF24
        // FUN_0214FA1C: the inline glyphs
        for (int i = 0; i < 10; i++)
        {
            font.RegisterInlineGlyph(0xF080 + i, new Glyph(0x12001 + i, 0xCE), 0, -12, 0, 8);
            font.RegisterInlineGlyph(0xF090 + i, new Glyph(0x12001 + i, 0xDC), 0, -12, 0, 8);
        }
        font.RegisterInlineGlyph(0xF190, new Glyph(0x1200C, 0xD5), 0, -12, 0, 8);
        font.RegisterInlineGlyph(0xF180, new Glyph(0x12014, -8), 0, -8, 0, 8);
        _row = new TextCanvas(font, ListWidth, RowHeight);

        // ---- top ----
        _top.Add(_topRoot);
        _topRoot.X = 0x100000;
        _top.Add(_bob);                                                               // linked to +8 at (0, 0)
        _bob.SetPixelPosition(Vec0215BF00.X, Vec0215BF00.Y);
        _bob.Attach(Tween.Position(_bob, Vec0215BF00.X << 12, (Vec0215BF00.Y << 12) + 0xA000, 0xB4, 0, true));
        int code = stage[0x2D];
        string stem = StageStem(game, tables, code);                                   // FUN_0214E008
        _battleArchive=res.Mount($"jgalaxy/{stem}_battle.aar");                                      // FUN_0214EF80
        var planet = (new DstxBank(res.Read(0x20000, (byte)'@'), id => res.Read(id, (byte)'B')),
                      new AlmtMotionSet(res.Read(0x20000, (byte)'A')));
        int add = CountsCleared(rules, rules.Stage) ? 0 : 6;                          // FUN_0214DF2C
        var first = Sprite(_bob, planet, 0x20000 + add, 0, 0, 0xA1);
        for (int i = 1, prio = 0xA1; i < 6; i++)
        {
            prio--;
            var layer = Sprite(_bob, planet, 0x20000, 0, 0, prio);
            if (!layer.Actor.HasMotion(0x20000 + i + add)) { layer.Visible = false; break; }   // FUN_02023894 = 0
            layer.SetMotion(0x20000 + i + add);
        }
        if (tables.BattlePaletteCodes.Contains(code))                                 // 0x0215AFE8
            _planetAnims.AddRange(PaletteAnimation.Load(first.Actor.Bank.Texture, res.Read($"jgalaxy/{stem}_battle.bin")));
        var map = Bank(res, 0x10000);
        _markers = new SpriteWidget?[count];
        for (int i = 0; i < count; i++)
        {
            var mr = d.Missions[stage[0x31 + i]].Raw;
            var w = Sprite(_bob, map, (mr[0xC] & 4) == 0 ? 0x10005 : 0x10006,
                           BitConverter.ToInt16(mr, 0), BitConverter.ToInt16(mr, 2), 99);
            _markers[i] = w;
            if (!_slots.Contains(i)) w.Visible = false;                                 // 0x0215001C: locked
        }
        _markerAnim = new PaletteAnimation(map.Bank.Texture, 0x1A, 6, 3) { P16 = 0x7FFF, P18 = 0xF, Dir19 = 1 };
        Sprite(_topRoot, map, 0x10003, 0x80, 0, 0x60);                                // 0x0215BED0
        var ico = Bank(res, 0xA01000);
        Sprite(_topRoot, ico, JGalaxyCountHeader.IconMotion(stage), 0xE, 0x11, 0x21);  // 0x0215BEDC

        int index = Math.Max(0, _entries.FindIndex(e => e.Mission == rules.Mission));
        SetScroll(index);                                                             // vfunc 0x1A0(item, 0)
        SetCursor(index);                                                             // vfunc 0x198(item)
        CursorChanged();                                                              // FUN_02150970(list, 0)
    }

    /// <summary>0x0215CBA4 as written by FUN_0215B0A0 (see <see cref="JGalaxyCountHeader"/>).</summary>
    private static readonly (int X, int Y)[] Header =
        [(0x80, 0), (0xD4, 0xB), (0xDC, 0xB), (0xD8, 0xB), (0xEC, 0xB), (0xF4, 0xB), (0xF0, 0xB), (0x87, 7)];

    /// <summary>0x0215BF00 as written by the static initializer FUN_0215B2A8.</summary>
    private static readonly (int X, int Y) Vec0215BF00 = (0x80, 0x6C);

    private static TileBackground Picture(ResourceManager res, string name)                 // FUN_02156D08
        => new(DsigImage.Load(res, name + ".dig"), AltmMap.Load(res, name + ".atm"));

    private static (DstxBank Bank, AlmtMotionSet Motions) Bank(ResourceManager res, int id)
        => (new DstxBank(res.Read(id, (byte)'@')), new AlmtMotionSet(res.Read(id, (byte)'A')));

    /// <summary>FUN_0214D53C(motion, bank, display, parent, prio).</summary>
    private static SpriteWidget Sprite(Widget parent, (DstxBank B, AlmtMotionSet M) bank, int motion, int x, int y, int prio)
    {
        var w = parent.Add(new SpriteWidget(bank.B, bank.M, motion));
        w.SetPixelPosition(x, y);                                                     // FUN_0214F960 / FUN_0214D4C0
        w.DrawPrio = prio << 12;
        return w;
    }

    /// <summary>FUN_0214E008: the file stem of a stage code (the series codes arm9 0x0209E840 below 0x2B, else
    /// ov02 0x0215BD9C[code − 0x2B]).</summary>
    private static string StageStem(JusGame game, JGalaxyTables tables, int code)
    {
        string? s = code < 0x2B
            ? (game.Tables is { } t && code < t.SeriesCodes.Length ? t.SeriesCodes[code] : null)
            : code - 0x2B < tables.StageCodesHigh.Length ? tables.StageCodesHigh[code - 0x2B] : null;
        return s ?? throw new InvalidDataException($"stage code 0x{code:X} has no file stem (re-run `jus extract`)");
    }

    /// <summary>FUN_0214DF2C: 1 for a warp stage (+0x2F ≠ −1) or when every mission has save +0x3DCC bit 0.</summary>
    private static bool CountsCleared(JGalaxyRules rules, int stage)
    {
        var st = rules.Data.Stages[stage].Raw;
        if ((sbyte)st[0x2F] != -1) return true;
        for (int i = 0; i < st[0x30]; i++)
            if (!rules.Save.MissionCleared(st[0x31 + i])) return false;
        return true;
    }

    /// <summary>MissionData record <paramref name="index"/> (0xA4 bytes after the u32 count): its first string.</summary>
    private static byte[] RecordName(byte[] src, int index)
    {
        int o = 4 + index * 0xA4;
        if (o + 0xA4 > src.Length) throw new InvalidDataException($"MissionData record {index} out of range");
        int e = Array.IndexOf(src, (byte)0, o, 0xA4);
        return src.AsSpan(o, (e < 0 ? o + 0xA4 : e) - o).ToArray();
    }

    public void Dispose()=>_res.Unmount(_battleArchive);

    public IReadOnlyList<Entry> Entries => _entries;
    /// <summary>The list cursor (vfunc 0x194).</summary>
    public int Selected { get; private set; }
    /// <summary>The list scroll in pixels.</summary>
    public int Scroll { get; private set; }
    /// <summary>The root node's x (20.12): 256 until <see cref="StartSlideIn"/>, then 0 after 8 frames.</summary>
    public int RootX => _root.X;
    /// <summary>The top-screen mission markers by stage slot (for tests).</summary>
    public IReadOnlyList<SpriteWidget?> Markers => _markers;
    /// <summary>The bottom header sprites [0..7] (for tests).</summary>
    public IReadOnlyList<SpriteWidget> HeaderSprites => _headerObjs;

    /// <summary>FUN_0214ED0C: plays the root's "Position" motion.</summary>
    public void StartSlideIn() => _root.Attach(_slide);

    /// <summary>One frame of input. Returns +1 when a mission was chosen (0x02150A3C), −1 for B (0x02150910),
    /// 0 otherwise.</summary>
    public int HandleInput()
    {
        var input=_game.Platform.Input;var t=input.Trigger;
        if(input.TouchEdge()&&input.TouchX>=232&&input.TouchY>=176)t|=PadButtons.B;
        else if(input.TouchEdge()&&input.TouchX>=ListX&&input.TouchX<ListX+ListWidth&&input.TouchY>=ListY&&input.TouchY<ListY+ListHeight&&RootX==0)
        {
            int row=Scroll/RowHeight+(input.TouchY-ListY)/RowHeight;
            if(row<_entries.Count){if(row==Selected)t|=PadButtons.A;else SetCursor(row);}
        }
        var sound = _game.Platform.Sound;
        int n = _entries.Count;
        if (t.HasFlag(PadButtons.B))
        {
            sound.PlayEffect(0x78, 1);
            return -1;
        }
        if (n > 0 && t.HasFlag(PadButtons.A))
        {
            sound.PlayEffect(0x78, 0);
            _rules.Mission = _entries[Selected].Mission;
            return 1;
        }
        if (n > 0 && t.HasFlag(PadButtons.Down))
        {
            sound.PlayEffect(0x78, 3);
            SetCursor(Selected < n - 1 ? Selected + 1 : 0);
        }
        else if (n > 0 && t.HasFlag(PadButtons.Up))
        {
            sound.PlayEffect(0x78, 3);
            SetCursor(Selected > 0 ? Selected - 1 : n - 1);
        }
        return 0;
    }

    // ---- the list widget: FUN_021ACD04 / FUN_021AD7C8, as in KomaList ----

    private void SetCursor(int index)
    {
        if (index == Selected) return;
        Selected = index;
        int scroll = Scroll * 0x1000, h = ListHeight, rh = RowHeight;
        while (h != 0)
        {
            int below = (Selected + Margin) * rh * 0x1000 - scroll;
            if (!(h * 0x1000 <= below)) break;                                        // FUN_021ACE7C
            if ((uint)(rh * _entries.Count - h) < (uint)((scroll >> 12) + rh)) break;
            scroll += rh * 0x1000;
        }
        while (rh * (Selected - Margin) * 0x1000 - scroll < 0 && scroll - rh * 0x1000 >= 0)
            scroll -= rh * 0x1000;
        Scroll = scroll >> 12;
        CursorChanged();                                                              // +0x14C = FUN_02150970
    }

    private void SetScroll(int row)
    {
        if (row < 0 || _entries.Count < VisibleRows) row = 0;
        else if (_entries.Count - VisibleRows < row) row = _entries.Count - VisibleRows;
        int scroll = row * RowHeight;
        if (scroll == Scroll) return;
        Scroll = scroll;
        if (Selected < row + Margin) SetCursor(row + Margin);
        else if (row - Margin + VisibleRows - 1 < Selected) SetCursor(row - Margin + VisibleRows - 1);
    }

    /// <summary>FUN_02150970: marker motions (+2 on the selected item's marker), then FUN_0206AF1C on the marker
    /// palette animation.</summary>
    private void CursorChanged()
    {
        if (_markers is null) return;                                                 // SetCursor during construction
        var stage = _rules.Data.Stages[_rules.Stage].Raw;
        int sel = Selected < _slots.Count ? _slots[Selected] : -1;
        for (int i = 0; i < _markers.Length; i++)
        {
            var w = _markers[i];
            if (w is null) continue;
            int m = (_rules.Data.Missions[stage[0x31 + i]].Raw[0xC] & 4) != 0 ? 0x10006 : 0x10005;
            w.SetMotion(i == sel ? m + 2 : m);
        }
        _markerAnim?.Reset();
    }

    public void Update()
    {
        _bottom.Update();
        _top.Update();
        _starFrame = (_starFrame + 1) % 0x400;
        _markerAnim.Update();
        foreach (var a in _planetAnims) a.Update();
    }

    /// <summary>The bottom screen (sub engine).</summary>
    public void Draw(IScreen screen)
    {
        screen.Clear(0xFF000000);
        int rx = _root.X >> 12;
        // BG3: the star field, (256, −256)·frame / 0x400 (wrap), as in the planet view
        int sx = LinearInterpolator.Integer(0, 256, _starFrame, 0, 0x400);
        int sy = LinearInterpolator.Integer(0, -256, _starFrame, 0, 0x400);
        for (int oy = -256; oy <= 256; oy += 256)
            for (int ox = -256; ox <= 256; ox += 256)
                _stars.DrawAt(screen, ox + (sx & 255), oy + (sy & 255));
        _sel00.DrawAt(screen, rx, 0x30, 0x30, 0x98);                                  // BG2 inside window 0
        _sel01.DrawAt(screen, rx, 0);                                                 // BG0
        // the list rows
        int first = Scroll / RowHeight;
        for (int r = 0; r < VisibleRows && first + r < _entries.Count; r++)
        {
            int x = ListX + rx, y = ListY + r * RowHeight;
            if(first+r==Selected)
            {
                var cursor=new SpriteActor(_obj.Bank,_obj.Motions,0x12013){X=128+rx,Y=y+12};cursor.DrawClipped(screen,0,0x30,255,0x98);
            }
            _row.Clear();
            _row.Print(_rowText[first + r]);
            _row.DrawClipped(screen,x,y,0,0x30,255,0x98);
            foreach (var g in _row.Inline)
            {
                if (g.Node is not Glyph node) continue;
                if (!_glyphActors.TryGetValue(node.Motion, out var a))
                    _glyphActors[node.Motion] = a = new SpriteActor(_obj.Bank, _obj.Motions, node.Motion);
                a.X = x + g.X + node.OffsetX;
                a.Y = y + g.Y;
                a.Draw(screen);
            }
        }
        _bottom.Draw(screen);
    }

    /// <summary>The top screen (main engine).</summary>
    public void DrawTop(IScreen screen)
    {
        screen.Clear(0xFF000000);
        _top.Draw(screen);
    }
}

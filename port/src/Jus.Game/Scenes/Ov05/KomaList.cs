using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// KomaList.cpp (overlay 5): the koma list on the bottom screen that DeckMake (mode 0) and KomaBook (mode 2)
/// use. KomaList_Create 0x0214F598 (work 0x554), destroy FUN_0214FA38.
///
/// Translated:
/// - Entries (FUN_02151888 → ComicDeck FUN_0214D5E4): the deck's list filter (+0x18E8: ComicDeck mode 1 =
///   0x0214D5C0, the owned-koma bits at save +0x8F4; both scenes create the ComicDeck with mode 1), one entry
///   {koma, key} per passing koma.bin record, built by the builder table 0x0216F3AC[sort map 0x0216F40C[sort]],
///   sorted by FUN_0214DD44 (a comb sort, gap·10/13 with 9/10 → 11, until a gap-1 pass makes no swap: the result
///   is the entries ascending by key; the keys are unique because every builder adds the koma id below 0x400).
///   Builders: 0 FUN_0214D738 (series rank 0x02092470[+4] · 0x400), 1 FUN_0214D7B8 (komatxt +6 + +4·10000 +
///   +5·100, · 0x400), 2 FUN_0214D85C (+6 kind · 0x400), 3 FUN_0214D8D0 ((s8)+8 · 0x400), 5 FUN_0214DA3C (id).
///   Filters (FUN_0214DE14 with 0x0216F3C4[filter map 0x0216F414[i]]) for every list-state slot ≠ −1:
///   0 FUN_0214DECC series ==, 1 FUN_0214DEE4 series / 10 ==, 3 FUN_0214DFB0 kind ==, 4 FUN_0214DFC8
///   (+9 | +8 &lt;&lt; 8) ==, 5 FUN_0214DFE8 (s8)+8 ==.
/// - List state (session 0x020AFE5C / 0x020AFE74 / 0x020AFE8C): restored by FUN_02153A24, stored by
///   FUN_021539E8 (<see cref="StoreState"/>).
/// - The list widget (ov12 class 0x021D149C; KomaList's ALWidgetImp::Create 0x02150AF0 sets +0x13C margin 1,
///   +0x140 wrap 1, +0x141 paging 1, +0x144 0, position (0, 0x18), size 0xF0 × 0x90 (FUN_021B5900), row height
///   0x10 (FUN_021AD6CC → text vfunc 0x78 0x021C6B60 = +0xE8), so 9 rows show (FUN_021AD38C = 0x90 / 0x10)):
///   - set cursor vfunc 0x198 = FUN_021ACD04: scrolls down while (cursor + margin) is below the view and the list
///     can still scroll, then up while (cursor − margin) is above it and the scroll stays ≥ 0, then the cursor
///     callback +0x14C = FUN_021514E4 (event 1 with the cursor);
///   - set scroll vfunc 0x1A0 = FUN_021AD7C8 (mode 0: clamped to [0, count − 9], 0 when count &lt; 9);
///   - key handler vfunc 0x138 = FUN_021AD1A4: 0x80000000 with A (decide mask 0x10) presses (vfunc 0x15C =
///     FUN_021B6244 → state 4); 0x80000002 (trigger | repeat, PadRepeat FUN_02028F98): Down +1 (wrapping to 0),
///     Up −1 (wrapping to the last), Right / Left one page (vfunc 0x1A4 = FUN_021ADB60);
///   - touch vfunc 0x134 = FUN_021ADD64 on the touch-down frame (+0xA5 = 0): the row under the stylus; the
///     cursor row of the focused list is pressed, another row becomes the cursor;
///   - the key sound FUN_021B7714 goes through DAT_021D514C, which ov05 never sets (the previous scenes'
///     cleanups clear it), but every row change moves the focus skin at once (vfunc 0x168 = FUN_021AD6E0 → FUN_021B89F8 →
///     FUN_02150724): SE 0x78/3 unless input is locked.
/// - Press handler FUN_021516B4 (state 4, FUN_021B65E8): no entry → unlock, end the press (FUN_021B7170), SE
///   0x78/2 unless mode 2; an entry that may not be chosen (FUN_021517EC: already in the deck, same koma or person
///   as a session koma (+0x14 ← 0x020AFE44), or a deck koma with the same person FUN_0214E654) → unlock, end, SE
///   0x78/2; else event 2 (entry): 0 → unlock, end; 1 → clear the koma's "new" bit (FUN_020713BC, save +0x968)
///   and SE 0x78/0.
/// - ComicDeck mode 2 (DeckMakeTutorial, <see cref="ComicDeckTempBits"/>): the list filter is 0x0214D594 (the bits
///   at ComicDeck +0x60), the row's "new" glyph reads +0x60 +0x74 (FUN_02151888) and a press clears that bit
///   (FUN_021516B4) instead of save +0x968.
/// - Row text (FUN_02151888): the name (komatxt, FUN_0214E030) padded with pad string 0x0216F504[len / 2], or
///   its first 16 bytes and pad string 0 when len / 2 ≥ 9. The row palette (draw callback +0x178 = FUN_0215152C,
///   mode 0 only): font palette 6 for a koma that may be chosen, 1 otherwise.
/// - Bottom buttons (ALWidgetImp::Create: kinds from 0x0216D53F[mode], records 0x0216F7B8 by kind, built by
///   FUN_0215E9E4): sprite group +0, idle motion +4 (states 0/1/2/3), pressed motion +8 (states 4..7), position
///   (+0x10, +0x12), shortcut key +0xC (FUN_021B77A8; +0xAA = 1, +0xAB = 0: pressed on 0x80000002 by
///   FUN_021B6470 without taking the focus), +0xB1 = 1 (a press locks all input). The handler 0x02151270 runs
///   when the pressed motion ends (FUN_021B6760) or, for the art-less kind 6, at once (FUN_021B65E8):
///   kinds 0, 1, 3, 4 → FUN_0214FE54 (list and tab row get no input), enable kind 6; kind 2 → unlock; then
///   event 0 (kind); when the callback returns ≠ 0: kind 0 SE 0x78/1 (usable deck, FUN_0207879C &amp; 0x1F = 0, mode 0
///   only) or 0x78/2, kind 4 SE 0x78/0 or 0x78/2, others SE 0x78/0.
///   Kinds: 0 B (0x20), 1 X (0x40), 2 Y (0x80), 3 Select, 4 Start, 5 R (0x200), 6 L (0x100, no art).
/// - Input gating (FUN_021B712C): nothing while the global lock DAT_021D5160 is set (KomaList_Create sets it,
///   the list task's first step FUN_0214FF54 clears it) or while the list container +0x64 is disabled
///   (KomaList_Create ends with FUN_0214FE54; the owner enables it with FUN_0214FE78).
/// - Close FUN_0214FE1C (<see cref="Close"/>): +0x552 = 0, effect FUN_02073EF0(0x10), +0x552 = 1 once its step
///   FUN_02073840 reports the end (FUN_02150050). Created with param_6 = 1 (back from KomaEdit) the list fades in
///   (FUN_02073EF0(0xF)) and its task FUN_0214FF24 waits for that before it unlocks the input. Both darken the whole
///   bottom screen (<see cref="JusGame.Fade2"/>); the owner draws it.
///
/// The list's text x position is the port's (see <see cref="Draw"/>).
/// The tabs, the sort panel (R) and the filter panels (L) are in <see cref="KomaListPanels"/>.
/// - Touch on the bottom buttons (FUN_021B6FE4): their boxes (record +0x14) are written by the static initializer
///   0x0216D828; pressed at once, without taking the focus.
/// </summary>
public sealed class KomaList
{
    /// <summary>The owner callback (+0x2C / +0x30, FUN_0214FDB0): (event, arg, entry) → result.</summary>
    public delegate bool Callback(int ev, int arg, KomaRecord? entry);

    public const int ListX = 0, ListY = 0x18, ListWidth = 0xF0, ListHeight = 0x90, RowHeight = 0x10, Margin = 1;
    public const int VisibleRows = ListHeight / RowHeight;

    private sealed record ButtonRecord(int Kind, int Group, int Idle, int Pressed, int Key, int X, int Y);
    private uint _trigger, _triggerOrRepeat;            // this frame's pad (FUN_021B6470's 0x80000000 / 0x80000002)

    private readonly JusGame _game;
    private readonly ComicDeck _deck;
    private readonly KomaText _names;
    private readonly AlftFont _font;
    private readonly ComicDeckTempBits? _tempBits;           // ComicDeck mode 2: the block at ComicDeck +0x60
    private readonly Func<int,bool>? _jpowerAvailable;
    private readonly Func<KomaRecord,int>? _treeIndex;
    private int TreeIndex(KomaRecord k)=>_treeIndex?.Invoke(k)??_names.Value8(k.Id);
    private readonly int _mode;                         // +0x3F0
    private readonly int[] _filter = new int[6];        // +0x43C
    private readonly int[] _filterValue = new int[6];   // +0x454
    private int _sort;                                  // +0x438
    private readonly List<int> _deckIds = [];           // +0x3F4, count +0x434
    private readonly int[] _session;
    private readonly int[]? _editorStock;
    private readonly byte[] _battleStats,_supportStats;                    // +0x14: session koma (0x020AFE44)
    private readonly List<KomaRecord> _entries = [];
    private readonly PadRepeat _pad = new();
    private readonly Stage _stage = new();
    private readonly Widget _list = new();
    private readonly List<(ButtonRecord Rec, Widget W)> _buttons = [];
    private Callback _callback = (_, _, _) => true;     // FUN_0214FE14
    private bool _containerDisabled;                    // +0x64 / +0x90 widgets' +0xA8
    private bool _kind6Disabled;                        // +0x88 widget's +0xA8
    private bool _firstStep = true;                     // FUN_0214FF54 before FUN_0214FF74
    private bool _closing, _fadingIn;
    private SpriteActor? _select;                       // +0x1A0: the mark on the Select button (+0x8C)
    private Widget? _selectButton;
    private bool _selectShown;
    private readonly SpriteActor? _focusArt;
    private readonly (DstxBank Bank,AlmtMotionSet Motions)? _glyphArt,_seriesArt;
    private readonly PaletteAnimation? _focusPulse;
    /// <summary>The bank 0x800000 whose colours <see cref="_focusPulse"/> changes: the panels' frames are drawn from it too.</summary>
    public (DstxBank Bank,AlmtMotionSet Motions)? Art=>_glyphArt;
    /// <summary>The "new" mark 0x800037 (24 frames, two pictures). Every row has its own copy, all made in FUN_02151888, so they blink
    /// together from then on.</summary>
    private SpriteActor? _newMark;
    /// <summary>The frame of the tabs (FUN_02150570 / FUN_021505AC), made with the list; its motion 0x80002F has 32 frames and three
    /// pictures and runs all the time.</summary>
    public SpriteActor? TabMark{get;private set;}
    /// <summary>FUN_02150798: the scroll bar at the list's right edge, margin 0xF (FUN_0215019C), thumb FUN_02150A30.</summary>
    private readonly ScrollBar _bar = new(ListHeight, 0xF, 0x18)
        { X = ListX + ListWidth, Y = ListY, Box = (-8, 0, 8, 0x90), ThumbBox = (-8, 0, 8, 0x18) };

    /// <summary>KomaList_Create(mode, deck, select, state, session koma, fade): <paramref name="state"/> is the
    /// session block whose list state (0x020AFE5C) is restored and whose koma pointers (0x020AFE44) are the
    /// exclusions; KomaBook passes null for both.</summary>
    public KomaList(JusGame game, ComicDeck deck, KomaText names, AlftFont font, int mode, int selectKoma,
        SessionWork? state, ResourceManager? res = null, ComicDeckTempBits? tempBits = null, Func<int,bool>? jpowerAvailable = null, Func<KomaRecord,int>? treeIndex = null, bool fadeIn = false)
    {
        _game = game;
        _deck = deck;
        _names = names;
        _font = font;
        _mode = mode;
        _tempBits = tempBits;
        _jpowerAvailable = jpowerAvailable;
        _treeIndex=treeIndex;
        _session = state?.Unk04 ?? new int[6];
        _editorStock=state?.EditorStock;
        _battleStats=game.Platform.Assets.Read("bin/chr_b.bin");_supportStats=game.Platform.Assets.Read("bin/chr_s.bin");                         // +0x14..: 0 when param_5 is null
        AlWidgetState.InputLockAll = true;                             // func_0x021B65BC
        Array.Fill(_filter, -1);                                       // FUN_02153A7C
        if (state is not null)                                         // FUN_02153A24(list, 0x020AFE5C)
        {
            for (int i = 0; i < 6; i++)
            {
                _filter[i] = state.Unk1C[i];
                _filterValue[i] = state.Unk34[i];
            }
            if (state.Unk4C != 0) _sort = (sbyte)state.Unk4C;
        }

        _list.State.LockAllOnPress = true;                             // +0xB1 = 1
        _list.State.SetState(_list, 1);                                // func_0x021B6214(list, 1): focus
        _list.State.SetState(_list, 2);
        _list.State.OnStart(4, OnListPressed);                         // FUN_021B65E8(list, 4, FUN_021516B4)
        _stage.Add(_list);
        BuildButtons(res);
        if(res!=null)
        {
            var bank=new DstxBank(res.Read(0x800000,(byte)'@'));
            var motions=new AlmtMotionSet(res.Read(0x800000,(byte)'A'));
            // FUN_02150524 / FUN_0215019C: group-1 cursor, child offset (114,8),
            // twelve palette entries animated by kind 5, 32-frame ramp.
            _focusArt=new SpriteActor(bank,motions,0x800033);
            _glyphArt=(bank,motions);
            TabMark=new SpriteActor(bank,motions,0x80002F);
            if(_mode is 0 or 1 or 2)
            {
                _seriesArt=(new DstxBank(res.Read(0xA01000,(byte)'@')),new AlmtMotionSet(res.Read(0xA01000,(byte)'A')));
                RegisterNativeRowGlyphs(res);
            }
            _focusPulse=new PaletteAnimation(bank.Texture,0x21,0xC,5)
            {P16=0x8df,P18=0x870,P1A=0x20,Flags1C=3};
        }
        Rebuild(selectKoma);                                           // FUN_02151888(list, +0x438, select, 0)
        _deckIds.AddRange(deck.Placed.Select(n => n.Koma.Id));         // FUN_0214E5F0
        Disable();                                                     // FUN_0214FE54
        if (fadeIn) { _fadingIn = true; game.Fade2.Start(0xF, 0); }    // FUN_02073EF0(0xF, 0), task FUN_0214FF24
    }

    // FUN_02150AF0 / FUN_021CB4D4: inline glyph collision extents give exact advance.
    private void RegisterNativeRowGlyphs(ResourceManager res)
    {
        var ga=_glyphArt!.Value;var sa=_seriesArt!.Value;
        var shape=(new DstxBank(res.Read(0x810000,(byte)'@')),new AlmtMotionSet(res.Read(0x810000,(byte)'A')));
        void Register(int code,(DstxBank Bank,AlmtMotionSet Motions) bank,int motion,short left,short right)
            =>_font.RegisterInlineGlyph(code,new SpriteActor(bank.Bank,bank.Motions,motion),left,-8,right,8);
        for(int i=0;i<42;i++)Register(0x875F+i,sa,0xA01000+i,-14,11);
        for(int i=0;i<8;i++)Register(0x8740+i,ga,0x800006+i,-11,8);
        int[] codes=[0x83A0,0x83A2,0x83A5,0x83AC,0x83BF,0x8440,0x8450,0x8470];
        int[] starts=[0,1,3,9,29,49,69,89];
        for(int i=0;i<8;i++)foreach(int k in _deck.Komas.Records.Where(r=>r.ShapeGroup==i).Select(r=>r.ShapeIndex).Distinct())
            if(shape.Item2.Motions.Any(m=>m.Id==0x810000+starts[i]+k))
                Register(codes[i]+k,shape,0x810000+starts[i]+k,-8,8);
        for(int i=0;i<3;i++)Register(0x8748+i,ga,0x800012+i,-16,16);
        for(int i=0;i<4;i++)Register(0x874D+i,ga,0x80000E+i,-12,12);
        _newMark=new SpriteActor(ga.Bank,ga.Motions,0x800037);
        _font.RegisterInlineGlyph(0x8752,_newMark,0,-8,0,8);Register(0x8753,ga,0x800034,0,0);
    }
    public byte[] NativeRowText(KomaRecord k)
    {
        var row=new List<byte>();
        void Glyph(int code){row.Add((byte)(code>>8));row.Add((byte)code);}
        Glyph(0x875E+k.Series);
        // FUN_02151888: ComicDeck mode 2 reads the +0x60 +0x74 bit, other modes save +0x968 (0x020B0C20)
        if(_tempBits is {} bits?bits.IsNew(k.Id):(_game.Globals.Save.Image.Data[0x968+k.Id/8]&(1<<(k.Id%8)))!=0)Glyph(0x8752);
        row.AddRange(RowText(k));
        int[] shapeCodes=[0x83A0,0x83A2,0x83A5,0x83AC,0x83BF,0x8440,0x8450,0x8470];
        Glyph(0x8740+k.ShapeGroup);Glyph(shapeCodes[k.ShapeGroup]+k.ShapeIndex);
        Glyph(0x8748+k.Kind);Glyph(0x874D+PowerClass(k));
        return row.ToArray();
    }

    /// <summary>The ComicDeck list filter +0x18E8 (FUN_0214D5E4): mode 1 = 0x0214D5C0 (save +0x8F4 owned bits), any
    /// other mode = 0x0214D594 (the bits of the block at ComicDeck +0x60, <see cref="ComicDeckTempBits"/>).</summary>
    private bool Owned(KomaRecord k) => _tempBits is { } bits ? bits.Owned(k.Id) : _game.Globals.Save.KomaOwned(k.Id);

    public IReadOnlyList<KomaRecord> Entries => _entries;
    /// <summary>The list cursor (+0x138, vfunc 0x194).</summary>
    public int Cursor { get; private set; }
    /// <summary>The scroll position in pixels (+0x174 &gt;&gt; 12).</summary>
    public int Scroll { get; private set; }
    public int ScrollRow => Scroll / RowHeight;
    /// <summary>+0x552: the close effect has finished (FUN_0214FE4C).</summary>
    public bool Closed { get; private set; }
    /// <summary>The list and the tab row take input (their +0xA8 is clear).</summary>
    public bool Enabled => !_containerDisabled;
    public int Mode => _mode;
    public IReadOnlyList<int> ButtonKinds => [.. _buttons.Select(b => b.Rec.Kind)];

    /// <summary>The entry under the cursor, or null for an empty list.</summary>
    public KomaRecord? Current => Cursor >= 0 && Cursor < _entries.Count ? _entries[Cursor] : null;

    /// <summary>FUN_0214FDB0(list, callback, work): set the callback; with entries, event 1 for the cursor.</summary>
    public void SetCallback(Callback callback)
    {
        _callback = callback;
        if (_entries.Count != 0) _callback(1, Cursor, null);
    }

    /// <summary>FUN_0214FE54: the list container (+0x64) and the tab row (+0x90) get +0xA8 = 1.</summary>
    public void Disable() => _containerDisabled = true;
    /// <summary>FUN_0214FE78: +0xA8 = 0 on both.</summary>
    public void Enable() => _containerDisabled = false;
    /// <summary>Another root group (KomaHelp, a message window from its slide on) took the focus: the list's skin is gone until
    /// <see cref="FocusList"/> (compared with the original in melonDS, 2026-12-29).</summary>
    public bool FocusLost { get; set; }
    private bool _frameShown;

    /// <summary>FUN_0214FE9C: focus the container and the list (func_0x021B6214(…, 1)).</summary>
    public void FocusList()
    {
        FocusLost = false;
        _kind6Disabled = false;                                        // +0xE4 FUN_02151650: func_0x021B65E0(+0x88)
        FocusTaken?.Invoke();
        _list.State.SetState(_list, 1);
        _list.State.SetState(_list, 2);
    }

    /// <summary>FUN_0214FE1C: start closing (+0x552 = 0, FUN_02073EF0(0x10)).</summary>
    public void Close()
    {
        Closed = false;
        _closing = true;
        _game.Fade2.Start(0x10, 0);
    }

    /// <summary>FUN_021539E8: the list state back into the session block.</summary>
    public void StoreState(SessionWork session)
    {
        for (int i = 0; i < 6; i++)
        {
            session.Unk1C[i] = _filter[i];
            session.Unk34[i] = _filterValue[i];
        }
        session.Unk4C = _sort;
    }

    public bool SelectShown => _selectShown;
    /// <summary>FUN_02150128(list, show): the mark 0x51001E on the Select button.</summary>
    public void ShowSelect(bool show)
    {
        _selectShown = show;
        if (show) _select?.SetMotion(0x51001E);
    }

    // ---- entries ----

    private int Key(int builder, KomaRecord k)
    {
        switch (builder)
        {
            case 0:                                                    // FUN_0214D738
                var sort = _game.Tables?.SeriesSort;
                return k.Id + (sort is not null && k.Series < sort.Length ? sort[k.Series] : 0) * 0x400;
            case 1:                                                    // FUN_0214D7B8
                var t = _names.Record(k.Id);
                return k.Id + (t[6] + t[4] * 10000 + t[5] * 100) * 0x400;
            case 2: return k.Id + k.Kind * 0x400;                      // FUN_0214D85C
            case 3: return k.Id + k.ShapeGroup * 0x400;                // FUN_0214D8D0
            case 4: return k.Id + PowerClass(k)*0x400;
            case 5: return k.Id;                                       // FUN_0214DA3C
            default:
                _game.Platform.Log($"KomaList: sort builder {builder} (FUN_0214D944) is not translated");
                return k.Id;
        }
    }

    public int PowerClass(KomaRecord k)=>k.Kind switch
    {
        0=>k.HighNibble==3?_battleStats[k.Character*0x3c]:k.HighNibble,
        1=>_supportStats[k.Character*0x14+(k.ShapeGroup-1)*8],
        _=>3
    };
    private bool Filter(int fn, KomaRecord k, int value) => fn switch
    {
        0 => k.Series == value,                                        // FUN_0214DECC
        1 => _names.Record(k.Id)[4] / 10 == value,                                   // FUN_0214DEE4
        3 => k.Kind == value,                                          // FUN_0214DFB0
        4 => (k.ShapeIndex | k.ShapeGroup << 8) == value,              // FUN_0214DFC8
        5 => k.ShapeGroup == value,
        2 => PowerClass(k)==value,                                    // FUN_0214DFE8
        _ => true,
    };

    /// <summary>Native index tab selection (FUN_02152EBC), reset (0x02153A9C) and sort (0x02152764).</summary>
    public void ApplyFilter(int tab,int value,int gridPosition)
    {
        if((uint)tab>=6)throw new ArgumentOutOfRangeException(nameof(tab));
        _filterValue[tab]=gridPosition;
        if(_filter[tab]==value)return;
        _filter[tab]=value;Rebuild(Current is {} k?(_mode==1?TreeIndex(k):k.Id):0);
    }
    public void ResetFilters()
    {
        if(_filter.All(v=>v==-1))return;                               // FUN_02153A9C: +0x544 / +0x545 only on a change
        Array.Fill(_filter,-1);Rebuild(Current is {} k?(_mode==1?TreeIndex(k):k.Id):0);
    }
    /// <summary>+0x454 + 4·tab: the cell last chosen in the tab's panel (row or size group &lt;&lt; 16 | column).</summary>
    public int FilterPosition(int tab)=>_filterValue[tab];
    public void ApplySort(int sort)
    {
        if(sort is <0 or >4)throw new ArgumentOutOfRangeException(nameof(sort));
        _sort=sort;Rebuild(Current is {} k?(_mode==1?TreeIndex(k):k.Id):0);
    }
    public int Sort=>_sort;
    /// <summary>The R (5) and L (6) buttons.</summary>
    public event Action<int>? PanelRequested;
    /// <summary>The list takes the focus.</summary>
    public event Action? FocusTaken;
    /// <summary>FUN_02152094: with the focus on a tab the L button is off (func_0x021B65D8(+0x88)).</summary>
    public void TabFocused() => _kind6Disabled = true;
    /// <summary>The row callback again, when the list gets the focus back (FUN_0215201C, FUN_02151650).</summary>
    public void RowEvent() { if (_entries.Count != 0) _callback(1, Cursor, null); }
    /// <summary>FUN_021B712C for the list, the bottom buttons and the tabs.</summary>
    public bool InputBlocked => Blocked;
    public int[] FilterChoices(int tab)
    {
        var all=_deck.Komas.Records.Where(k=>Owned(k)&&(_mode!=1||k.Kind==2));
        return tab switch
        {
            0=>_deck.Komas.Records.Where(k=>k.Series!=0&&Owned(k)).Select(k=>k.Series).Distinct().Order().ToArray(),
            1=>Enumerable.Range(0,10).ToArray(),
            2=>all.Select(k=>k.ShapeGroup).Distinct().Order().ToArray(),
            3=>all.Select(k=>k.ShapeIndex|k.ShapeGroup<<8).Distinct().Order().ToArray(),
            4=>[0,1,2],                                                // FUN_02154504
            5=>[0,1,2,3],                                              // FUN_02154588
            _=>[]
        };
    }
    public bool FilterActive(int tab)=>tab is >=0 and <6&&_filter[tab]!=-1;
    /// <summary>FUN_02151888(list, sort, select, 0): entries, rows, and the cursor on <paramref name="selectKoma"/>.</summary>
    private void Rebuild(int selectKoma)
    {
        var maps = _game.Tables?.ReadOv05(0x0216F40C, 0x0E);
        int builder = maps is null ? 0 : maps[Math.Clamp(_sort, 0, 7)];
        // FUN_0214D5E4: filter 0x0214D5C0 (owned bits) for ComicDeck mode 1
        var list = _deck.Komas.Records.Where(Owned)
            .Where(k => _mode!=1 || k.Kind==2)
            .Select(k => (Koma: k, Key: Key(builder, k))).OrderBy(e => e.Key).ToList();
        for (int i = 0; i < 6; i++)
        {
            if (_filter[i] == -1) continue;
            int fn = maps is null ? -1 : maps[8 + i];
            if (fn == -1)
            {
                _game.Platform.Log($"KomaList: filter {fn} (FUN_0214DF28) is not translated");
                continue;
            }
            list = [.. list.Where(e => Filter(fn, e.Koma, _filter[i]))];
        }
        _entries.Clear();
        _entries.AddRange(list.Select(e => e.Koma));
        int index = 0;
        for (int i = 0; i < _entries.Count; i++)
            if ((_mode==1?TreeIndex(_entries[i]):_entries[i].Id) == selectKoma) index = i;
        Scroll=0;
        Cursor=-1;
        SetScroll(index);                                              // vfunc 0x1A0(index, 0)
        SetCursor(index);                                              // vfunc 0x198(index)
    }

    /// <summary>FUN_021517EC: the koma may be chosen.</summary>
    public bool Available(KomaRecord k)
    {
        bool ok = !_deckIds.Contains(k.Id);
        foreach (int s in _session)
        {
            if (s == 0) continue;                                      // null pointer
            var other = _deck.Komas.Get(s);
            if (other is { } o && (o.Id == k.Id || o.Person == k.Person)) ok = false;
        }
        if (_editorStock is not null&&_editorStock.Any(id=>id>=0&&_deck.Komas.Get(id) is {} other&&(other.Id==k.Id||other.Person==k.Person)))ok=false;
        if (_deck.Placed.Any(n => n.Koma.Person == k.Person)) ok = false;   // FUN_0214E654
        return ok;
    }

    /// <summary>FUN_02151888's row text: the name and its pad string.</summary>
    public byte[] RowText(KomaRecord k)
    {
        var name = _names.NameBytes(k.Id);
        var pads = _game.Tables?.Ov05PadStrings;
        int half = name.Length >> 1;
        IEnumerable<byte> text = half < 9 ? name : name.Take(0x10);
        var pad = pads is null ? [] : pads[half < 9 ? half : 0];
        return _mode==1&&_jpowerAvailable?.Invoke(TreeIndex(k))==true?[.. text,.. pad,0x87,0x53]:[.. text,.. pad];
    }

    // ---- the list widget (ov12 0x021D149C) ----

    private int MaxScrollRow => _entries.Count < VisibleRows ? 0 : _entries.Count - VisibleRows;

    /// <summary>vfunc 0x198 = FUN_021ACD04.</summary>
    public void SetCursor(int index)
    {
        if (index == Cursor) return;
        Cursor = index;
        int scroll = Scroll * 0x1000, h = ListHeight, rh = RowHeight;
        while (h != 0)
        {
            int below = (Cursor + Margin) * rh * 0x1000 - scroll;
            if (!(h * 0x1000 <= below)) break;                         // FUN_021ACE7C
            if ((uint)(rh * _entries.Count - h) < (uint)((scroll >> 12) + rh)) break;
            scroll += rh * 0x1000;
        }
        while (rh * (Cursor - Margin) * 0x1000 - scroll < 0 && scroll - rh * 0x1000 >= 0)
            scroll -= rh * 0x1000;
        Scroll = scroll >> 12;
        _callback(1, Cursor, null);                                    // +0x14C = FUN_021514E4
        SkinMoved();
    }

    /// <summary>vfunc 0x168 = FUN_021AD6E0: the follow function FUN_02150724.</summary>
    private void SkinMoved() { if (!Blocked) _game.Platform.Sound.PlayEffect(0x78, 3); }

    /// <summary>vfunc 0x1A0 = FUN_021AD7C8.</summary>
    private void SetScroll(int row, bool wrap = false)
    {
        row = ScrollBar.Target(row, _entries.Count, VisibleRows, wrap);
        int scroll = row * RowHeight;
        if (scroll == Scroll) return;
        Scroll = scroll;
        if (Cursor < row + Margin) SetCursor(row + Margin);
        else if (row - Margin + VisibleRows - 1 < Cursor) SetCursor(row - Margin + VisibleRows - 1);
        else SkinMoved();
    }

    /// <summary>vfunc 0x1A4 = FUN_021ADB60 (+0x140 wrap = 1, +0x144 = 0).</summary>
    private bool Page(int dir)
    {
        int count = _entries.Count, vis = VisibleRows;
        int i1, i2;
        if (dir < 1)
        {
            i1 = Cursor - vis;
            i2 = ScrollRow - vis;
            if (i1 < 0)
            {
                if (Cursor == 0) { i1 = count - 1; i2 = count - vis; }
                else { i1 = 0; i2 = 0; }
            }
        }
        else
        {
            i1 = Cursor + vis;
            i2 = ScrollRow + vis;
            if (count < i1)
            {
                if (count - 1 == Cursor) { i1 = 0; i2 = 0; }
                else { i2 = count - vis; i1 = count - 1; }
            }
        }
        i1 = Math.Min(i1, count - 1) < 0 ? 0 : count - 1 <= i1 ? count - 1 : i1;
        i2 = Math.Min(i2, count - vis) < 0 ? 0 : count - vis <= i2 ? count - vis : i2;
        if (i1 == Cursor) return false;
        SetScroll(i2);
        SetCursor(i1);
        return true;
    }

    private bool Blocked => AlWidgetState.InputLockAll || _containerDisabled;            // FUN_021B712C
    private bool ListFocused => (_list.State.Flags & 1) != 0 && (_list.State.Flags & 4) == 0;

    /// <summary>One frame: the list task (FUN_0214FF54 / FUN_0214FF74), then input, then the widgets.</summary>
    public void Update() => Update(_game.Platform.Input);

    public void Update(InputState input) => Step(input, true, true);

    /// <summary>A frame while the tabs or a panel have the focus. <paramref name="buttons"/>: the group of the list and the
    /// bottom buttons takes input (keys of the buttons, touches). Returns the frame's trigger and trigger | repeat.</summary>
    public (uint Trigger, uint TriggerOrRepeat) UpdateUnfocused(InputState input, bool buttons)
    {
        Step(input, false, buttons);
        return (_trigger, _triggerOrRepeat);
    }

    private void Step(InputState input, bool focused, bool buttons)
    {
        if (_closing) { if (_game.Fade2.Step()) { _closing = false; Closed = true; } }   // FUN_02150050
        if (_fadingIn) _fadingIn = !_game.Fade2.Step();                 // FUN_0214FF24
        else if (_firstStep) { _firstStep = false; AlWidgetState.InputLockAll = false; }   // FUN_0214FF54: func_0x021B65CC
        uint repeat = _pad.Update((uint)input.Held);
        uint trg = (uint)input.Trigger, trgOrRepeat = trg | repeat;
        (_trigger, _triggerOrRepeat) = (trg, trgOrRepeat);
        var bar = _bar.Touch(input, Blocked || !buttons);
        if (buttons) HandleInput(input, trg, trgOrRepeat, focused, bar);
        _bar.Place(ScrollRow, _entries.Count, VisibleRows);            // vfunc 0x178 = 0x021AD944
        _stage.Update();
        AdvanceFocusArt();
    }

    private void HandleInput(InputState input, uint trg, uint trgOrRepeat, bool focused, (bool Hit, ScrollCommand Command, int Value) bar)
    {
        if (Blocked) return;
        // the bottom buttons' shortcut keys (ALWidgetBaseImp's step 0x021B54C4: a new press; +0xA5, which adds the repeat, is 0)
        foreach (var (rec, w) in _buttons)
        {
            if (rec.Kind == 6 && _kind6Disabled) continue;
            if (((uint)rec.Key & trg) == (uint)rec.Key && (w.State.Flags & 8) == 0 && (w.State.Flags & 4) == 0)
            {
                w.State.SetState(w, 4);                               // vfunc 0x15C = FUN_021B6244
                if (Blocked) return;
            }
        }
        if (bar.Hit) Scrolled(bar.Command, bar.Value);
        else if (input.TouchEdge())
        {
            // FUN_021B6FE4 with +0xAA = 1, +0xAB = 0 (FUN_0215E9E4 with a key): pressed without taking the focus
            foreach (var (_, w) in _buttons)
                if (w.Contains(input.TouchX, input.TouchY) && (w.State.Flags & 0xC) == 0) { w.State.SetState(w, 4); return; }
            ListTouch(input.TouchX, input.TouchY);                     // vfunc 0x134 = FUN_021ADD64
        }
        if (Blocked || !focused || !ListFocused) return;
        // FUN_021AD1A4
        if ((trg & (uint)PadButtons.A) != 0) { Press(); return; }
        if (_entries.Count == 0) return;
        if ((trgOrRepeat & (uint)PadButtons.Down) != 0)
        {
            if (Cursor < _entries.Count - 1) SetCursor(Cursor + 1);
            else SetCursor(0);
        }
        if ((trgOrRepeat & (uint)PadButtons.Up) != 0)
        {
            if (Cursor < 1) SetCursor(_entries.Count - 1);
            else SetCursor(Cursor - 1);
        }
        if ((trgOrRepeat & (uint)PadButtons.Right) != 0) Page(1);
        if ((trgOrRepeat & (uint)PadButtons.Left) != 0) Page(-1);
    }

    /// <summary>The list's message handler vfunc_31 0x021AC85C (+0x140 = 1: it wraps).</summary>
    private void Scrolled(ScrollCommand command, int value)
    {
        if (command == ScrollCommand.Row) SetScroll(ScrollRow + value, wrap: true);
        else if (command == ScrollCommand.Page) Page(value);
        else if (command == ScrollCommand.To && value != ScrollRow) SetScroll(value);
    }

    private void ListTouch(int x, int y)
    {
        if (x < ListX || x >= ListX + ListWidth || y < ListY || y >= ListY + ListHeight) return;
        int row = ScrollRow + (y - ListY) / RowHeight;
        if (row < 0 || row >= _entries.Count) return;
        if (row == Cursor && (_list.State.Flags & 3) == 3)
        {
            SetCursor(row);
            Press();
            return;
        }
        FocusList();                                                   // FUN_021B6214(list, 1)
        SetCursor(row);
    }

    private void Press()
    {
        if ((_list.State.Flags & 0x20) != 0) return;                   // FUN_021B6244
        _list.State.SetState(_list, 4);
    }

    /// <summary>FUN_021516B4.</summary>
    private void OnListPressed()
    {
        var sound = _game.Platform.Sound;
        if (_entries.Count == 0)
        {
            Unpress();
            if (_mode != 2) sound.PlayEffect(0x78, 2);
            return;
        }
        var k = _entries[Cursor];
        if (!Available(k))
        {
            Unpress();
            sound.PlayEffect(0x78, 2);
            return;
        }
        if (!_callback(2, Cursor, k))
        {
            Unpress();
            return;
        }
        if (_tempBits is { } bits) bits.ClearNew(k.Id);                                            // ComicDeck mode 2: +0x60 +0x74 bit
        else ClearNew(k.Id);                                                                       // FUN_020713BC (ComicDeck mode ≠ 2)
        sound.PlayEffect(0x78, 0);
    }

    /// <summary>func_0x021B65CC + FUN_021B7170.</summary>
    private void Unpress()
    {
        AlWidgetState.InputLockAll = false;
        _list.State.ForceEnd(_list);
    }

    /// <summary>FUN_020713BC: clear save +0x968 bit id and mark the word changed (FUN_02073114).</summary>
    private void ClearNew(int id)
    {
        var save = _game.Globals.Save;
        int off = 0x968 + (id >> 5) * 4;
        uint mask = 1u << (id & 31);
        uint bits = BinaryPrimitives.ReadUInt32LittleEndian(save.Image.Data.AsSpan(off));
        if ((bits & mask) == 0) return;
        BinaryPrimitives.WriteUInt32LittleEndian(save.Image.Data.AsSpan(off), bits & ~mask);
        save.AutoSaveRequested = true;
        if (!save.Dirty.Contains((off, 4))) save.Dirty.Add((off, 4));
    }

    // ---- bottom buttons ----

    private void BuildButtons(ResourceManager? res)
    {
        var t = _game.Tables;
        var modes = t?.ReadOv05(0x0216D53F, 0x18);
        if (modes is null)
        {
            _game.Platform.Log("KomaList: ov05 tables missing (re-run jus extract); no bottom buttons");
            return;
        }
        int count = (sbyte)modes[_mode * 8];
        for (int i = 0; i < count; i++)
        {
            int kind = (sbyte)modes[_mode * 8 + 1 + i];
            var r = t!.ReadOv05(0x0216F7B8 + (uint)kind * 0x24, 0x24)!;
            var rec = new ButtonRecord(kind, BinaryPrimitives.ReadInt32LittleEndian(r), BinaryPrimitives.ReadInt32LittleEndian(r.AsSpan(4)),
                BinaryPrimitives.ReadInt32LittleEndian(r.AsSpan(8)), BinaryPrimitives.ReadInt32LittleEndian(r.AsSpan(0xC)),
                BinaryPrimitives.ReadInt16LittleEndian(r.AsSpan(0x10)), BinaryPrimitives.ReadInt16LittleEndian(r.AsSpan(0x12)));
            // kind 5, the sort tab, is drawn by the panels (FUN_0215E4E8 with their picture)
            Widget w = rec.Group != 0 && kind != 5 && res is not null ? TrySprite(res, rec) ?? new Widget() : new Widget();
            bool art = w is SpriteWidget;
            w.SetPixelPosition(kind < 5 ? 0x100 - 50 * i : rec.X, rec.Y);   // FUN_02150A10
            int Box(int o) => BinaryPrimitives.ReadInt16LittleEndian(r.AsSpan(o));
            if (kind != 6) w.TouchBox = (Box(0x14), Box(0x16), Box(0x18), Box(0x1A));   // L has an empty box and no picture
            w.DrawPrio = 0x9F << 12;                                   // FUN_0215E9E4(…, 0x9F) → FUN_0214D494
            w.State.LockAllOnPress = true;                             // +0xB1 = 1
            if (art)
            {
                w.State.SetIdleMotion(rec.Idle);                       // FUN_021B3F78
                w.State.SetStateMotion(3, rec.Idle);                   // FUN_021B3FB0
                w.State.SetPressedMotion(rec.Pressed);                 // FUN_021B3FC4
                w.State.OnEnd(4, () => OnButton(rec.Kind, w));         // FUN_021B6760(…, 4, 0x02151270)
            }
            else w.State.OnStart(4, () => OnButton(rec.Kind, w));      // FUN_021B65E8(…, 4, 0x02151270)
            if (art && i == 0 && _mode != 0)                           // FUN_02150AF0's end: +0x6C, the back button
            {
                ((SpriteWidget)w).SetMotion(0x510000);
                w.State.SetIdleMotion(0x510000);
                w.State.SetStateMotion(3, 0x510000);
                w.State.SetPressedMotion(0x510001);
            }
            if (art && kind == 3)                                      // +0x8C: the mark 0x51001E of FUN_0214F598, prio 0x5F
            {
                var group = VsSceneArt.Bank(res!, 0x510000);
                _select = new SpriteActor(group.Item1, group.Item2, 0x51001E);
                _selectButton = w;
            }
            _stage.Add(w);
            _buttons.Add((rec, w));
        }
    }

    private Widget? TrySprite(ResourceManager res, ButtonRecord rec)
    {
        try
        {
            var w = new SpriteWidget(new DstxBank(res.Read(rec.Group, (byte)'@')), new AlmtMotionSet(res.Read(rec.Group, (byte)'A')), rec.Idle);
            return w;
        }
        catch (Exception e) when (e is FileNotFoundException or InvalidDataException or KeyNotFoundException)
        {
            _game.Platform.Log($"KomaList: button art 0x{rec.Group:X} unavailable ({e.Message})");
            return null;
        }
    }

    /// <summary>The bottom-button handler 0x02151270 (decompiled from 0x02151270; not a Ghidra function).</summary>
    private void OnButton(int kind, Widget w)
    {
        switch (kind)
        {
            case 0: case 1: case 3: case 4:
                Disable();                                             // FUN_0214FE54
                _kind6Disabled = false;                                // func_0x021B65E0(+0x88)
                break;
            case 5:
                _kind6Disabled = false;                                // func_0x021B65E0(+0x88)
                PanelRequested?.Invoke(5);                             // input stays locked until the panel is there
                return;
            case 6:
                AlWidgetState.InputLockAll = false;                    // func_0x021B65CC
                PanelRequested?.Invoke(6);
                w.State.ForceEnd(w);                                   // func_0x021B7170
                return;
            default:                                                   // 2
                AlWidgetState.InputLockAll = false;                    // func_0x021B65CC
                break;
        }
        if (!_callback(0, kind, null)) return;
        int v = _mode == 0 ? _deck.Validity() : 0;                     // FUN_0207879C
        var sound = _game.Platform.Sound;
        if (kind == 0) sound.PlayEffect(0x78, (v & 0x1F) == 0 ? 1 : 2);
        else if (kind == 4) sound.PlayEffect(0x78, (v & 0x1F) == 0 ? 0 : 2);
        else sound.PlayEffect(0x78, 0);
    }

    // ---- drawing ----

    /// <summary>Advance the shared cursor palette even while a nested filter/sort panel owns focus.</summary>
    public void AdvanceFocusArt(){_focusPulse?.Update();_focusArt?.Update();_newMark?.Update();TabMark?.Update();if(_selectShown)_select?.Update();}

    /// <summary>FUN_0215152C/02151888: recolor list00's 28-tile row span in the native BG map.
    /// The native BG origin is (0,-8), making map row 4 the first displayed list row.</summary>
    public void DrawRowsBackground(TileBackground bg,IScreen screen)
    {
        if(_mode==0)
            for(int r=0;r<VisibleRows;r++)
            {
                int index=ScrollRow+r;
                int palette=index<_entries.Count&&!Available(_entries[index])?11:12;
                for(int ty=0;ty<2;ty++)for(int tx=0;tx<28;tx++)
                {
                    int i=(4+r*2+ty)*bg.Map.Width+tx;
                    bg.Map.Entries[i]=(ushort)((bg.Map.Entries[i]&0xfff)|(palette<<12));
                }
            }
        bg.ScrollY=8;bg.Draw(screen);
    }

    /// <summary>Native list cursor sprite and rows; mode 1 uses inline glyphs and the recovered list viewport.</summary>
    public void Draw(IScreen s,bool focused=true)
    {
        _frameShown = focused && !FocusLost;
        for (int r = 0; r < VisibleRows + 1; r++)
        {
            int i = ScrollRow + r;
            if (i >= _entries.Count) break;
            int y = ListY + i * RowHeight - Scroll;
            if (y + RowHeight <= ListY || y >= ListY + ListHeight) continue;
            var canvas = new TextCanvas(_font, ListWidth, RowHeight, tiles: true)
            {
                PaletteIndex = _mode == 0 ? (Available(_entries[i]) ? 1 : 0) * 5 + 1 : 6,   // FUN_0215152C, else FUN_02150AF0: vfunc 0xA8(6)
            };
            var k=_entries[i];
            if(_glyphArt is not null)
            {
                canvas.Print(NativeRowText(k));canvas.DrawClipped(s,ListX,y,ListX,ListY,ListX+ListWidth,ListY+ListHeight);
                foreach(var inline in canvas.Inline)
                    if(inline.Node is SpriteActor actor){actor.X=ListX+inline.X;actor.Y=y+inline.Y;actor.DrawClipped(s,ListX,ListY,ListX+ListWidth,ListY+ListHeight);}
            }
            else {canvas.Print(RowText(k));canvas.DrawClipped(s,ListX,y,ListX,ListY,ListX+ListWidth,ListY+ListHeight);}
        }
    }

    /// <summary>The focused row's frame, a sprite of its own (0x0215019C) 2 px wider than the rows; over the tab row's map, which the
    /// first row's frame reaches into.</summary>
    public void DrawFocus(IScreen s)
    {
        int y0 = ListY + (Cursor - ScrollRow) * RowHeight;
        if (!_frameShown || _focusArt is null || _entries.Count == 0 || y0 < ListY || y0 + RowHeight > ListY + ListHeight) return;
        (_focusArt.X, _focusArt.Y) = (ListX + 114, y0 + 8);
        _focusArt.Draw(s);
    }

    /// <summary>The bottom buttons and the scroll bar: sprites in front of the panels' frame map
    /// (<see cref="KomaListPanels.Draw"/>).</summary>
    public void DrawButtons(IScreen s)
    {
        _stage.Draw(s);
        if (_selectShown && _select is { } mark && _selectButton is { } button)   // prio 0x5F, in front of the buttons (0x9F)
        {
            var (bx, by) = button.WorldPosition;
            (mark.X, mark.Y) = (bx >> 12, by >> 12);
            mark.Draw(s);
        }
        if (!_bar.Visible || _glyphArt is not { } art) return;
        VsSceneArt.Draw(art, 0x800000, _bar.X, _bar.Y + 0xF, s);
        VsSceneArt.Draw(art, 0x800004, _bar.X, _bar.Y + ListHeight - 0xF, s);
        VsSceneArt.Draw(art, 0x800002, _bar.X, _bar.ThumbY + 0xC, s);
    }
    /// <summary>The scroll bar, for the tests.</summary>
    public ScrollBar Bar => _bar;
}

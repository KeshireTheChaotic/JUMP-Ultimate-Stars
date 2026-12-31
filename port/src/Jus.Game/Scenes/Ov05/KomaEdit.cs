using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov02;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// KomaEdit (KomaEdit.cpp, ov05): the page editor DeckMake (9) and DeckMakeTutorial (10) open on the bottom screen.
/// Translation of KomaEdit_Create 0x02157C04(deck, stock, cursor x, cursor y) and its code 0x02158E20…0x0215D140.
/// <list type="bullet">
/// <item>Work 0x4F4 bytes: +0 deck, +0xC held koma record, +0x10..+0x24 the six reserve slots (copied from the
/// session stock, 0 = empty), +0x204/+0x208 the owner callback (FUN_02159088; default FUN_02159094), +0x4E0/+0x4E1
/// the cursor (FUN_02159434), +0x4E2/+0x4E3 the cursor given to the create, +0x4E6 closed (FUN_02159180).</item>
/// <item>Widgets (records 0x0216FC84…0x0216FF0C, boxes from the static initializer 0x0216DCB8): side tools +0x4C
/// (5 × 0x0216FE58: L seal panel, X, Y, Select, B; id | 0x10000000; key FUN_02159840; record handler 0x021598B0;
/// tool 0 also takes R, 0x021B77A8(…, 0x200)), the grid group +0x88 with the 5 × 4 cells (template 0x0216FCA8 at
/// (24 + 48x, 24 + 48y), id = x + 5y; key FUN_02159D08, touch FUN_02159E90, +0xE4 FUN_02159FE4) and the reserve
/// column (7 × 0x0216FF0C; key FUN_0215AB48, +0xE4 FUN_0215ABB0), the seal panel +0x134 (3 × 0x0216FD5C, key
/// FUN_0215B164, +0xE4 FUN_0215B198, close catcher 0x0216FCF0 with handler 0x0215B12C), the help-direction group
/// +0x15C (4 × 0x0216FDC8, key FUN_0215B764, +0xE4 FUN_0215B800), the partner notice OK +0x190 (0x0216FC84, key
/// FUN_0215BCA8, +0xE4 FUN_0215BCD8) and the confirm group +0x1EC (0x0216FD14 × 2 + 0x0216FCCC, key FUN_0215C4F8,
/// +0xE4 FUN_0215C528).</item>
/// <item>Owner callback (work, arg, event, short sub, pointer): event 0 = a side tool (sub = tool id, from the
/// handler 0x021598B0; an empty cell pressed with nothing held gives sub 4), 3 = focus info (the cursor cell's node
/// or null), 4 = changed (the placed / sealed node), 5 = held koma (record). KomaEdit never reads the callback's
/// return value (every call site discards r0), so the owners' return values have no effect here.</item>
/// <item>Placing (FUN_02159FE4 event 4): FUN_02076DD8 up to two tries; a 0xF0000000 failure moves every koma
/// covered by the held shape into the first free reserve slot (FUN_020770A8, FUN_0215B0B4); nothing moved:
/// 0x20000000 (no free node) opens the "cannot set" confirm (FUN_0215C8F0(0)), else on the second try SE 0x78/2.
/// Success: callback 4, then partners (result bit 0x10, FUN_02077178 per node, FUN_0215BDD4) or the help direction
/// (FUN_020775A0 → FUN_0215B8F0).</item>
/// <item>Partner notice FUN_0215BFC4: a partner bit not yet in the save (word 0x020B0D48 + slot·0xC, bit = chr) is
/// set by FUN_020718B0 (0x020B02AC = 1, FUN_02073114(0xA90 + (chr &gt;&gt; 5)·0xC, 0xC)) and shown after 0x18 + 1
/// frames (FUN_0215C0D0) until OK; bits already set are skipped.</item>
/// </list>
/// Screen effects: FUN_02073F24(0x12 / 0x11, 0, 8) darkens the background BG3 (deckmake/edit_bg) to half and back while komas
/// are dimmed, FUN_02073778 ends it (<see cref="JusGame.Fade2"/>, stepped by the tasks FUN_021592D4, FUN_0215C0D0 and
/// FUN_0215C20C). The deck display and the grid group are children of the background (FUN_021500CC to +0x44), so they
/// slide in and out with it; the window +0x4B8 (FUN_0215ED18 / FUN_0215EE88) shows the backgrounds only between its y and
/// y + 192, which hides the map's wrapped part. The frame before the window is on (FUN_02159188) is drawn the same way.
/// </summary>
public sealed class KomaEdit
{
    /// <summary>The owner callback (+0x208): (event, sub, node, record) → result (ignored by KomaEdit).</summary>
    public delegate int EditCallback(int ev, int sub, DeckNode? node, KomaRecord? record);

    private enum Kind { Tool, Cell, Reserve, Seal, SealClose, Dir, PartnerOk, Confirm, ConfirmAny }

    private sealed class Group
    {
        public bool Focus, Locked, Visible = true;
        public int X, Y;
        public W? Child;
    }

    private sealed class W
    {
        public required Kind Kind;
        public required Group G;
        public int Id, X, Y, X0, Y0, X1, Y1;
        public readonly List<(int Mask, W? Target)> Links = [];
        public bool Focus, Pressed, Disabled, Locked, Aa, Ab = true, LockAll;
        public int Shortcut;
        public SpriteActor? Sprite;
        public int Idle, PressMotion, DisabledMotion;                         // DisabledMotion: 0x021B400C, states 8 and 10
        public bool RecordHandler;
    }

    private readonly JusGame _game;
    private readonly ComicDeck _deck;
    private readonly KomaShapes _shapes;
    private readonly byte[] _ov05, _tbl;
    private const uint Ov05Base = 0x0216FC38, TblBase = 0x0216D66C;
    private readonly ResourceManager _res;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _editArt, _stockArt;
    private readonly TileBackground _editBg, _editWords;
    private readonly BattleAbilityTable _abilities;
    private readonly byte[] _chrText;
    private readonly AlftFont _font;
    private readonly PadRepeat _pad = new();

    private readonly Group _tools = new() { X = 256, Y = 16 }, _grid = new(), _seal = new() { X = 384, Y = 144, Visible = false, Locked = true },
        _dir = new() { X = 20, Visible = false }, _partner = new() { X = 256, Visible = false, Locked = true },
        _confirm = new() { X = 256, Visible = false, Locked = true };
    private readonly Group[] _groups;
    private readonly W[] _tool = new W[5], _cell = new W[20], _reserve = new W[7], _sealW = new W[3 + KomaSeals.Count], _dirW = new W[4], _confirmW = new W[3];
    private readonly W _sealClose, _partnerOk;
    private readonly List<W> _all = [];
    private readonly SpriteActor _skin, _heldStock, _selectSprite, _sealPanel, _sealCursor, _flash, _balloon;
    private readonly SpriteActor?[] _stockSprites = new SpriteActor?[6];
    private readonly SpriteActor[] _sealSprites = new SpriteActor[3 + KomaSeals.Count], _dirSprites = new SpriteActor[4];
    private bool _selectVisible, _heldStockVisible, _sealCursorVisible, _flashVisible, _balloonVisible, _heldDispVisible;
    private W? _skinOn, _sealCursorOn, _heldStockOn;
    private readonly FocusFollow<W> _follow = new();
    private int _skinX, _skinY, _skinFromX, _skinFromY, _skinT = 4;
    private uint _lastSkinId;                                                 // DAT_021722B4

    private readonly KomaRecord?[] _stock = new KomaRecord?[6];              // +0x10..+0x24
    private KomaRecord? _held;                                                // +0xC
    private int _grabX, _grabY, _extX, _extY;                                // +0x4D7..+0x4DA
    private int _skinMotion = 0x27;                                           // +0x4D6
    private int _sealSel = -1, _sealCounter;                                  // +0x4DB, +0x4DC
    private int _helpX, _helpY;                                               // +0x4DD, +0x4DE
    private int _curX, _curY;                                                 // +0x4E0, +0x4E1
    private readonly int _initX, _initY;                                      // +0x4E2, +0x4E3
    private int _confirmKind;                                                 // +0x4E4
    private bool _closed;                                                     // +0x4E6
    private readonly bool[] _sealEnabled = new bool[3 + KomaSeals.Count], _dirEnabled = new bool[4];   // +0x4E7.., +0x4EA..
    private bool _partnerOkSet, _flashPlaying, _answer;                       // +0x4EE, +0x4EF, +0x4F0
    private int _reserve0Press = 0x82001A;                                    // +0x4CC
    private KomaRecord? _helpRecord;                                          // +0x184
    private DeckNode? _pendingHelp;                                           // +0x188
    private readonly List<DeckNode?[]> _entries = [];                         // +0x1A8 (count +0x4D0)
    private int _entryIndex;                                                  // +0x4D1
    private DeckNode?[]? _entry;                                              // +0x1E8
    private int _partnerSlot, _partnerDelay;                                  // +0x4D2, +0x4D3
    private DeckNode? _partnerNode;                                           // +0x28
    private DeckNode? _noticeBattle;
    private Widget? _deckObjNode;
    private int _bgY = -192, _wordsX, _wordsY;                                // +0x44 y, +0x48 position
    private bool _wordsVisible, _noticeTexts, _confirmText;
    private TextCanvas[] _lines = [];
    private (object? A, object? B, int Mode) _dim;                            // +0x20C/+0x210/+0x4DF
    private bool _dimOn;
    private Action? _task, _sealTask, _dirTask, _confirmTask;
    private int _frame, _lockUntil;
    private ComicDeckDisp? _display;
    private Stage? _deckObjs;
    private bool _rebuild = true, _objsHidden;
    private readonly Dictionary<DeckNode, ushort[]> _paletteBase = [];
    private int _previewId = -1;
    private byte[]? _previewRaw;
    private DstxBank? _previewBank;

    public EditCallback Callback { get; private set; } = (_, _, _, _) => 1;  // FUN_02159094

    public ComicDeck Deck => _deck;
    /// <summary>+0x4E0/+0x4E1 (FUN_02159434).</summary>
    public (int X, int Y) Cell => (_curX, _curY);
    /// <summary>+0xC: the held koma id, −1 = none (FUN_02159BB4).</summary>
    public int Held => _held?.Id ?? -1;
    /// <summary>+0x10..+0x24 as koma ids, −1 = empty.</summary>
    public IReadOnlyList<int> Stock => _stock.Select(k => k?.Id ?? -1).ToArray();
    /// <summary>The help-direction group is up (FUN_0215B8F0 … FUN_0215BACC).</summary>
    public bool DirectionPending => _dir.Visible;
    /// <summary>The partner notice runs (FUN_0215BDD4 … its end).</summary>
    public bool PartnerNoticePending => _entry is not null || _entryIndex < _entries.Count && _entries.Count > 0 && _partner.Visible;
    /// <summary>The partner notice waits for OK (FUN_0215C20C).</summary>
    public bool PartnerNoticeReady => _partner.Visible && !_partner.Locked;
    /// <summary>+0x4DB.</summary>
    public int SelectedSeal => _sealSel;
    public bool SealPanelOpen => _seal.Visible;
    private readonly bool _extraSeals;
    private readonly SpriteActor? _comboCursor;
    /// <summary>FUN_02159180: the close slide has finished.</summary>
    public bool Closed => _closed;
    /// <summary>Input would be taken (no lock, open slide done).</summary>
    public bool Ready => !AlWidgetState.InputLockAll && _frame >= _lockUntil && _bgY == 0 && !_closing;
    private bool _closing;
    /// <summary>The koma the cursor shows (held, else the cursor cell's).</summary>
    public KomaRecord? Focused => _held ?? _deck.At(_curX, _curY)?.Koma;

    /// <summary>KomaEdit_Create(deck, stock, x, y). <paramref name="stock"/> = the session stock (FUN_02070690).</summary>
    public KomaEdit(JusGame game, ComicDeck deck, int[] stock, (int X, int Y) cursor, bool tutorial = false)
    {
        _extraSeals = game.LocalPlay.DeckShortcuts && !tutorial;
        _game = game;
        _deck = deck;
        _shapes = deck.Shapes;
        _initX = cursor.X; _initY = cursor.Y;
        var t = game.Tables ?? throw new InvalidDataException("KomaEdit needs the JUS tables (re-run jus extract)");
        _ov05 = t.ReadOv05(Ov05Base, 0x4A0) ?? throw new InvalidDataException("ov05 0x0216FC38 not exported (re-run jus extract)");
        _tbl = t.ReadOv05(TblBase, 0x34) ?? throw new InvalidDataException("ov05 0x0216D66C not exported (re-run jus extract)");
        var chrB = BattleChrBTable.Load(game.Platform.Assets);
        deck.PartnerPersons ??= c =>
        {
            var r = chrB.Record(c);
            return (BinaryPrimitives.ReadInt16LittleEndian(r[8..]), BinaryPrimitives.ReadInt16LittleEndian(r[10..]),
                BinaryPrimitives.ReadInt16LittleEndian(r[12..]));
        };
        deck.NeighbourOffsets ??= t.ReadRange(0x02092E34, 8).Select(b => (sbyte)b).ToArray();
        _abilities = BattleAbilityTable.Load(game.Platform.Assets);
        _chrText = game.Platform.Assets.Read("bin/chr_b_t.bin");
        _font = AlftFont.Load(game.Platform.Assets, "font/jskfont.aft");
        for (int i = 0; i < 6; i++) _stock[i] = stock[i] < 0 ? null : deck.Komas.Get(stock[i]);
        _res = new ResourceManager(game.Platform.Assets);
        _res.Mount("koma/koma.aar");
        _res.Mount("deckmake/deckmake.aar");
        for (int i = 0; i < 4; i++) _res.Mount(Str(U32(0x0216FC74u + (uint)i * 4)));   // DAT_0216FC74
        _editBg = VsSceneArt.Background(_res, "deckmake/edit_bg");
        _editWords = VsSceneArt.Background(_res, "deckmake/edit_words");
        _editArt = VsSceneArt.Bank(_res, 0x820000);
        _stockArt = VsSceneArt.Bank(_res, 0x810000);
        // CommonPaletteAnime: +0x180 on the direction sprites' palette, running (FUN_0215B740); +0x1FC / +0x200 on the
        // words' palette (FUN_0215C464), paused (FUN_0215C484)
        _dirPulse = new(_editArt.Bank.Texture, 0x61, 1, 3) { P16 = 0x7FFF, P18 = 0x14, Dir19 = 1 };
        for (int i = 0; i < 2; i++)
            _answerGlow[i] = new(_editWords.Image, 0x213 + 2 * i, 2, 5) { P16 = 0x870, P18 = 0x8DF, P1A = 0x1E, Flags1C = 3, Dir1B = 1 };
        _stockPalette = _stockArt.Bank.Texture.Palette555.AsSpan(0, 16).ToArray();   // +0x114 (FUN_0215D100)
        _groups = [_tools, _grid, _seal, _dir, _partner, _confirm];

        // side tools (records 0x0216FE58), id | 0x10000000, +0xB1
        for (int i = 0; i < 5; i++)
        {
            var w = Make(Kind.Tool, _tools, 0x0216FE58u + (uint)i * 0x24, i, true);
            w.LockAll = true;
            w.RecordHandler = true;
            if (w.Sprite is { } s) w.DisabledMotion = (int)U32(0x0216FC64u + (uint)i * 4);   // 0x021B400C(…, DAT_0216FC64[i])
            _tool[i] = w;
        }
        _tool[0].Shortcut |= 0x200;                                            // 0x021B77A8(tool 0, 0x200)
        for (int i = 0; i < 4; i++) { Link(_tool[i + 1], 1, _tool[i]); Link(_tool[i], 2, _tool[i + 1]); }
        _selectSprite = Sprite(0x820014);                                     // +0x64, child of tool 3 (FUN_02159B40)

        // grid cells (template 0x0216FCA8)
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 5; x++)
            {
                var w = Make(Kind.Cell, _grid, 0x0216FCA8u, x + 5 * y, false);
                w.X = 24 + 48 * x; w.Y = 24 + 48 * y;
                _cell[x + 5 * y] = w;
            }
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 4; x++) { Link(_cell[y * 5 + x + 1], 8, _cell[y * 5 + x]); Link(_cell[y * 5 + x], 4, _cell[y * 5 + x + 1]); }
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 5; x++) { Link(_cell[y * 5 + x + 5], 1, _cell[y * 5 + x]); Link(_cell[y * 5 + x], 2, _cell[y * 5 + x + 5]); }
        // reserve column (records 0x0216FF0C), in the grid group
        for (int i = 0; i < 7; i++) _reserve[i] = Make(Kind.Reserve, _grid, 0x0216FF0Cu + (uint)i * 0x24, i, true);
        _reserve[0].DisabledMotion = 0x820018;                                  // 0x021B400C(reserve 0, 0x820018)
        _reserve[0].LockAll = true;
        for (int i = 0; i < 6; i++) { Link(_reserve[i + 1], 1, _reserve[i]); Link(_reserve[i], 2, _reserve[i + 1]); }
        _heldStock = StockSprite();                                           // +0xF8, prio 0x60

        // seal panel (records 0x0216FD5C), group at (384, 144), hidden and locked
        for (int i = 0; i < 3; i++)
        {
            var w = Make(Kind.Seal, _seal, 0x0216FD5Cu + (uint)i * 0x24, i, false);
            w.LockAll = true;
            _sealW[i] = w;
        }
        Link(_sealW[0], 4, _sealW[1]); Link(_sealW[1], 2, _sealW[2]); Link(_sealW[2], 1, _sealW[1]);
        Link(_sealW[1], 8, _sealW[0]); Link(_sealW[2], 8, _sealW[0]);
        if (_extraSeals)
        {
            _comboCursor = new SpriteActor(KomaSealArt.Bank, KomaSealArt.Motions, KomaSealArt.Badge);
            // Extend the original two rows to the right. Keep the extra widgets out of the
            // cartridge motion/record tables, whose last entry is R (0x0216FD5C + 2*0x24).
            for (int f = 0; f < KomaSeals.Count; f++)
            {
                var w = new W
                {
                    Kind = Kind.Seal, G = _seal, Id = 3 + f, LockAll = true, Aa = true,
                    X = 15 + (f % KomaSeals.Columns) * 31, Y = _sealW[1 + f / KomaSeals.Columns].Y,
                    X0 = -15, Y0 = -13, X1 = 16, Y1 = 13
                };
                _sealW[w.Id] = w;
                _sealSprites[w.Id] = new SpriteActor(KomaSealArt.Bank, KomaSealArt.Motions, KomaSealArt.First + f);
                _all.Add(w);
                var left = f % KomaSeals.Columns == 0 ? _sealW[1 + f / KomaSeals.Columns] : _sealW[w.Id - 1];
                Link(left, 4, w); Link(w, 8, left);
                if (f >= KomaSeals.Columns)
                {
                    var above = _sealW[w.Id - KomaSeals.Columns];
                    Link(w, 1, above); Link(above, 2, w);
                }
            }
        }
        _sealClose = Make(Kind.SealClose, _seal, 0x0216FCF0u, 0, false);
        _sealClose.LockAll = true; _sealClose.Ab = false; _sealClose.Aa = true;
        _sealClose.X = 0; _sealClose.Y = -144;
        _sealPanel = Sprite(0x820000);                                        // +0x148
        for (int i = 0; i < 3; i++) _sealSprites[i] = Sprite(0x820000 + Tbl(0x0216D67Cu + (uint)i * 3));
        _sealCursor = Sprite(0x820000 + Tbl(0x0216D67Eu + 9));                // +0x158 at (−4, −4)

        // help-direction group (records 0x0216FDC8)
        for (int i = 0; i < 4; i++)
        {
            var w = Make(Kind.Dir, _dir, 0x0216FDC8u + (uint)i * 0x24, i, false);
            w.LockAll = true;
            _dirW[i] = w;
            _dirSprites[i] = Sprite((int)(U32(0x0216FDC8u + (uint)i * 0x24) + U32(0x0216FDCCu + (uint)i * 0x24)));
        }
        _skin = Sprite(0x820027);                                             // ALControllerImp::Create 0x02159448: (−4, 0)
        // partner notice: OK (record 0x0216FC84) in a group at (256, 0) (FUN_0215BD18(1))
        _partnerOk = Make(Kind.PartnerOk, _partner, 0x0216FC84u, 0, false);
        _partnerOk.LockAll = true;
        _partner.Child = _partnerOk; _partnerOk.Focus = true;                 // 0x021B6214(+0x190, 1)
        _balloon = Sprite(0x82002D);                                          // +0x1A0
        _flash = Sprite(0x82002B);                                            // +0x1A4
        // confirm group (records 0x0216FD14 × 2, 0x0216FCCC)
        for (int i = 0; i < 2; i++)
        {
            var w = Make(Kind.Confirm, _confirm, 0x0216FD14u + (uint)i * 0x24, i, false);
            w.LockAll = true;
            _confirmW[i] = w;
        }
        Link(_confirmW[1], 8, _confirmW[0]); Link(_confirmW[0], 4, _confirmW[1]);
        _confirmW[2] = Make(Kind.ConfirmAny, _confirm, 0x0216FCCCu, 0, false);
        _confirmW[2].Aa = true; _confirmW[2].LockAll = true;
        ConfirmLayout(true);                                                   // FUN_0215C5A8(work, 1)
        _tools.Locked = true; _grid.Locked = true;                             // 0x021B65D8 on +0x4C / +0x88
        for (int i = 0; i < 6; i++) if (_stock[i] is { } k) ShowStock(i, k);   // FUN_0215B0B4
        AlWidgetState.InputLockAll = true;                                     // func_0x021B65BC
        _task = Open;                                                          // FUN_02159188
    }

    // ------------------------------------------------------------------ data helpers

    private uint U32(uint a) => BinaryPrimitives.ReadUInt32LittleEndian(_ov05.AsSpan((int)(a - Ov05Base)));
    private short S16(uint a) => BinaryPrimitives.ReadInt16LittleEndian(_ov05.AsSpan((int)(a - Ov05Base)));
    private int Tbl(uint a) => (sbyte)_tbl[(int)(a - TblBase)];
    private short TblS16(uint a) => BinaryPrimitives.ReadInt16LittleEndian(_tbl.AsSpan((int)(a - TblBase)));
    private byte[] CStr(uint a)
    {
        int o = (int)(a - Ov05Base), e = Array.IndexOf(_ov05, (byte)0, o);
        return _ov05.AsSpan(o, e - o).ToArray();
    }
    private string Str(uint a) => System.Text.Encoding.ASCII.GetString(CStr(a));

    private SpriteActor Sprite(int motion) => new(_editArt.Bank, _editArt.Motions, _editArt.Motions.Motions.Any(m => m.Id == motion) ? motion : _editArt.Motions.Motions[0].Id);

    /// <summary>FUN_0215E9E4(group, record, sprite, prio, 0): position +0x10/+0x12, box +0x14, shortcut +0xC
    /// (+0xAA = 1, +0xAB = 0), motions +4 / +8 when a sprite (bank +0) is made (FUN_0215E2D4).</summary>
    private W Make(Kind kind, Group g, uint rec, int id, bool sprite)
    {
        var w = new W
        {
            Kind = kind, G = g, Id = id, X = S16(rec + 0x10), Y = S16(rec + 0x12),
            X0 = S16(rec + 0x14), Y0 = S16(rec + 0x16), X1 = S16(rec + 0x18), Y1 = S16(rec + 0x1A),
        };
        uint shortcut = U32(rec + 0xC);
        if (shortcut != 0) { w.Aa = true; w.Ab = false; w.Shortcut = (int)shortcut; }
        uint bank = U32(rec);
        if (sprite && bank != 0)
        {
            w.Idle = (int)U32(rec + 4);
            w.PressMotion = (int)U32(rec + 8);
            w.Sprite = Sprite(w.Idle);
        }
        _all.Add(w);
        return w;
    }

    private void Sound(int n) => _game.Platform.Sound.PlayEffect(0x78, n);

    // ------------------------------------------------------------------ widget engine pieces (as InputScene)

    private static void Link(W w, int mask, W? target)
    {
        int i = w.Links.FindIndex(l => l.Mask == mask);
        if (i >= 0) w.Links[i] = (mask, target); else w.Links.Add((mask, target));
    }

    /// <summary>FUN_021B712C.</summary>
    private bool Locked(W w) => AlWidgetState.InputLockAll || _frame < _lockUntil || w.Locked || w.G.Locked;

    private static void LockAll() => AlWidgetState.InputLockAll = true;       // func_0x021B65BC
    private void UnlockAll() { AlWidgetState.InputLockAll = false; _lockUntil = 0; }   // func_0x021B65CC

    private Group? _focusGroup;
    private W? Leaf => _focusGroup?.Child;

    /// <summary>SetState(1) on a group (0x021B6214): its siblings lose focus.</summary>
    private void FocusGroup(Group g)
    {
        if (_focusGroup == g) return;
        if (_focusGroup is not null) _focusGroup.Focus = false;
        g.Focus = true;
        _focusGroup = g;
        if (g.Child is not { } c) return;
        Handler(c, 2);                                                        // flag 2 newly set on the focused child
        if (Skinned(g)) _follow.Request(c);
    }

    /// <summary>SetState(1) on a widget: the group's previous child loses flag 1; +0xE4 event 1.</summary>
    private void SetFocus(W w, bool viaTouch = false)
    {
        if (w.Focus) return;
        if (w.G.Child is { } old) old.Focus = false;
        w.Focus = true;
        w.G.Child = w;
        Handler(w, 1);
        if (Skinned(w.G)) _follow.Request(w);
    }

    /// <summary>vfunc 0x15C → SetState(4): +0xB1 locks all input, else for 2 frames; +0xE4 event 4; a widget with
    /// a sprite runs its record handler at the end of the pressed motion, one without at once.</summary>
    private void Press(W w)
    {
        if (w.Pressed || w.Disabled) return;
        if (w.LockAll) LockAll();
        else if (!AlWidgetState.InputLockAll && _lockUntil <= _frame) _lockUntil = _frame + 2;
        w.Pressed = true;
        if (w.Sprite is { } s) s.SetMotion(w.PressMotion);
        Handler(w, 4);
        if (w.RecordHandler && w.Sprite is null) ToolHandler(w);              // OnStart(4)
        if (w.Kind == Kind.SealClose) SealCloseHandler(w);                    // record handler 0x0215B12C
        else if (w.Kind == Kind.Seal) ForceEnd(w);                            // record handler 0x0215B11C = FUN_021B7170
    }

    /// <summary>FUN_021B7170.</summary>
    private static void ForceEnd(W w)
    {
        w.Sprite?.JumpToEnd();
        w.Pressed = false;
    }

    /// <summary>The skin (ALDrawLink 0x021AF26C with ALControllerImp::Create 0x02159448 and follow FUN_02159610):
    /// within one class (side tools = id bit 0x10000000, the rest) it tweens to the focused widget over 4 frames,
    /// between classes (or on a jump) it moves at once; then SE 0x78/3 when the widget is not locked.</summary>
    private void SkinFollow(W leaf, bool jump)
    {
        _skinOn = leaf;
        var (x, y) = Abs(leaf);
        uint id = Uid(leaf);
        if (!jump && (_lastSkinId & 0x10000000) == (id & 0x10000000))
        {
            _skinFromX = _skinX; _skinFromY = _skinY; _skinT = 0;
        }
        else _skinT = 4;
        _skinTargetX = x; _skinTargetY = y;
        if (_skinT == 4) { _skinX = x; _skinY = y; }
        if (!jump) _lastSkinId = id;
        if (!Locked(leaf)) Sound(3);
    }
    private int _skinTargetX, _skinTargetY;

    /// <summary>ALWidgetBaseImp::Create's 4th argument (0x021B7744): the tools, grid and seal groups have a skin
    /// (r3 = 1 at 0x02157E98 / 0x021580A4 / 0x02158468), the help-direction, partner and confirm groups not.</summary>
    private bool Skinned(Group g) => g == _tools || g == _grid || g == _seal;

    private static uint Uid(W w) => w.Kind == Kind.Tool ? (uint)w.Id | 0x10000000 : (uint)w.Id;
    private static (int X, int Y) Abs(W w) => (w.X + w.G.X, w.Y + w.G.Y);

    // Use the same focus and side-tool paths as 0x02159C30 / 0x021598B0 and the
    // 0x0214EA0C callback. Never skip a confirmation, held-piece check or widget lock.
    internal void Shortcut(PadButtons chord)
    {
        if (chord == 0 || !Ready || _sealSel != -1) return;
        if (_extraSeals && _seal.Visible)
        {
            int face = KomaSeals.Slot(chord);
            if (face >= 0 && !Locked(_sealW[3 + face])) Touch(_sealW[3 + face]);
            return;
        }
        if (_grid.Locked || _focusGroup != _grid || Leaf?.Kind != Kind.Cell) return;
        int tool = chord switch
        {
            PadButtons.L or PadButtons.A => 0, PadButtons.B => 1, PadButtons.Y => 2, PadButtons.X => 3, _ => -1
        };
        if (tool >= 0)
        {
            var w = _tool[tool];
            if (!Locked(w) && !w.Disabled && (_held is null || tool == 2)) Press(w);
            return;
        }
        if (_held is not null) return;
        int cell = chord switch
        {
            PadButtons.Left => _curY * 5, PadButtons.Right => _curY * 5 + 4,
            PadButtons.Up => _curX, PadButtons.Down => 15 + _curX, _ => -1
        };
        if (cell >= 0 && !Locked(_cell[cell]) && !_cell[cell].Disabled) SetFocus(_cell[cell]);
    }

    private void Dispatch(InputState input)
    {
        uint trg = (uint)input.Trigger;
        uint rep = trg | _pad.Update((uint)input.Held);                      // 0x80000002: trigger | repeat
        if (input.TouchEdge() && Hit(input.TouchX, input.TouchY) is { } hit && !Locked(hit))
        {
            if (hit.Kind == Kind.Cell && _sealSel >= 3) { SetFocus(hit); Press(hit); }
            else if (hit.Kind != Kind.Cell || !TouchCell(hit)) Touch(hit);
        }
        if (Leaf is { } leaf && !Locked(leaf) && !leaf.Disabled && !leaf.G.Locked)
        {
            if ((trg & 0x10) != 0) Press(leaf);                               // decide mask A
            else Follow(leaf, rep);
        }
        _follow.Update(SkinFollow);
        foreach (var w in _all)                                               // 0x021B54C4: shortcut masks on the trigger
        {
            if (w.Shortcut == 0 || (trg & (uint)w.Shortcut) == 0 || Locked(w) || !w.G.Visible && w.Kind != Kind.Tool) continue;
            if ((trg & (uint)w.Shortcut) != (trg & (uint)w.Shortcut & 0xFFFF)) continue;
            if (!w.Aa && !w.Focus) { FocusGroup(w.G); SetFocus(w); continue; }
            if (w.Ab) { FocusGroup(w.G); SetFocus(w); }
            Press(w);
        }
    }

    private W? Hit(int x, int y)
    {
        foreach (var w in _all)
        {
            if (!w.G.Visible || _seal.Visible && w.G != _seal) continue;
            var (ax, ay) = Abs(w);
            int dx = x - ax, dy = y - ay;
            if (dx >= w.X0 && dx < w.X1 && dy >= w.Y0 && dy < w.Y1) return w;
        }
        return null;
    }

    /// <summary>FUN_021B6FE4 (+0xA5 = 0).</summary>
    private void Touch(W w)
    {
        if (!w.G.Focus)
        {
            if (w.Focus) { FocusGroup(w.G); return; }
            FocusGroup(w.G);
        }
        if (w.Aa || w.Focus && w.G.Focus)
        {
            if (w.Ab) { FocusGroup(w.G); SetFocus(w); }
            Press(w);
            return;
        }
        FocusGroup(w.G);
        SetFocus(w);
    }

    /// <summary>FUN_021B74BC's link branch with the +0xEC callback.</summary>
    private void Follow(W w, uint keys)
    {
        bool any = false;
        foreach (var (mask, target) in w.Links.ToArray())
        {
            if ((mask & keys) != (uint)mask) continue;
            any = true;
            var t = target;
            for (int n = 0; t is not null && t.Disabled && n < 0x65; n++)
                t = t.Links.FirstOrDefault(l => l.Mask == mask).Target;
            t = KeyCallback(w, keys, t);
            if (t is not null) { FocusGroup(t.G); SetFocus(t); }
        }
        if (!any && KeyCallback(w, keys, null) is { } to) { FocusGroup(to.G); SetFocus(to); }
    }

    private W? KeyCallback(W w, uint keys, W? target) => w.Kind switch
    {
        Kind.Tool => ToolKey(w, keys, target),
        Kind.Cell => CellKey(w, keys, target),
        Kind.Reserve => ReserveKey(w, keys, target),
        Kind.Seal => SealKey(keys, target),
        Kind.Dir => DirKey(keys, target),
        Kind.PartnerOk => PartnerKey(keys, target),
        Kind.Confirm or Kind.ConfirmAny => ConfirmKey(keys, target),
        _ => target,
    };

    private void Handler(W w, int ev)
    {
        switch (w.Kind)
        {
            case Kind.Cell: CellEvent(w, ev); break;
            case Kind.Reserve: ReserveEvent(w, ev); break;
            case Kind.Seal: SealEvent(w, ev); break;
            case Kind.Dir: DirEvent(w, ev); break;
            case Kind.PartnerOk: if (ev == 4) { _partnerOkSet = true; Sound(0); ForceEnd(w); } break;   // FUN_0215BCD8
            case Kind.Confirm or Kind.ConfirmAny: ConfirmEvent(w, ev); break;
        }
    }

    // ------------------------------------------------------------------ owner API

    /// <summary>FUN_02159088.</summary>
    public void SetCallback(EditCallback cb) => Callback = cb;

    /// <summary>FUN_0215A6A8(work, record, x, y): hold a koma; x = −0x10 → −(the column of its shape's first part
    /// cell, FUN_0214D500).</summary>
    public void Hold(KomaRecord? record, int x = -0x10, int y = 0)
    {
        if (record is not { } k) return;
        _held = k;
        var cells = _shapes.For(k).Cells;
        _grabX = x == -0x10 ? -FirstPartColumn(cells) : x;
        _grabY = y;
        _extX = _extY = 0;
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 5; c++)
                if (cells[r * 5 + c] != 0) { _extX = Math.Max(_extX, c); _extY = Math.Max(_extY, r); }
        SetDim(k, null, 0, fadeOut: false, effect: false);                     // FUN_0215CCF0(work, rec, 0, 0, 0)
        _tool[0].Disabled = true;                                              // vfunc 0x148(tool 0, 8)
        Callback(5, 0, null, k);
    }

    private static int FirstPartColumn(byte[] cells)
    {
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 5; c++)
                if (cells[r * 5 + c] == 1) return c;
        return 0;
    }

    /// <summary>FUN_02159108: close (slide the background up 48 px a frame).</summary>
    public void Close()
    {
        RestorePalettes();                                                     // FUN_0215CEEC
        _closed = false;
        _closing = true;
        _tools.Locked = true; _grid.Locked = true;
        _bgY = 0;
        _task = CloseSlide;                                                    // FUN_021592F0
    }

    /// <summary>FUN_0215B0FC: the six reserve slots into <paramref name="dst"/> (koma ids, −1 = none).</summary>
    public void TransferStock(int[] dst)
    {
        for (int i = 0; i < 6; i++) dst[i] = _stock[i]?.Id ?? -1;
    }

    /// <summary>FUN_021590B0(work, flags) / FUN_021590DC: lock / unlock the tools (with flag 8) and the grid.</summary>
    public void LockInput(bool on)
    {
        LockTools(on, false);
        LockGrid(on, false);
    }

    /// <summary>FUN_0215909C = FUN_02159C30(work, 0): refocus the grid group.</summary>
    public void Refocus() => FocusGrid(false);

    /// <summary>FUN_02159B40(work, show): the Select tool's sprite 0x820014.</summary>
    public void ShowSelect(bool show)
    {
        _selectVisible = show;
        if (show) _selectSprite.SetMotion(0x820014);
    }

    /// <summary>FUN_02159BBC: the node at the cursor.</summary>
    public DeckNode? CursorNode => _deck.At(_curX, _curY);

    // ------------------------------------------------------------------ tasks

    /// <summary>FUN_02159188: background at −192, FUN_02159C30(work, 1).</summary>
    private void Open()
    {
        _bgY = -192;
        FocusGrid(true);
        _task = OpenSlide;
    }

    /// <summary>FUN_021591E8: +48 px a frame; past 0 → 0, unlock all, tools and grid.</summary>
    private void OpenSlide()
    {
        _bgY += 48;
        if (_bgY > 0)
        {
            _bgY = 0;
            UnlockAll();
            _tools.Locked = false; _grid.Locked = false;
            _task = Idle;
        }
    }

    /// <summary>FUN_021592D4: the per-frame palette effect (+0x4B4).</summary>
    private void Idle() { DimStep(); _game.Fade2.Step(); }

    /// <summary>FUN_021592F0: −48 px a frame; below −192 → −192, closed.</summary>
    private void CloseSlide()
    {
        _bgY -= 48;
        if (_bgY < -192)
        {
            _bgY = -192;
            _closed = true;
            _closing = false;
            _task = Idle;
        }
    }

    /// <summary>FUN_02159C30(work, initial): focus the grid group; with <paramref name="initial"/> the cursor
    /// cell (+0x4E2/+0x4E3) is touched (FUN_02159CD8, 0x10001) after FUN_0215A88C and the held skin motion 0x29.</summary>
    private void FocusGrid(bool initial)
    {
        FocusGroup(_grid);
        if (!initial) return;
        CellInfo(0, 0, _cell[0], false);
        if (_held is not null) { _skinMotion = -1; SkinMotion(0x29, false); }
        var w = _cell[Math.Clamp(_initY, 0, 3) * 5 + Math.Clamp(_initX, 0, 4)];
        if (!TouchCell(w)) Touch(w);
    }

    // ------------------------------------------------------------------ tools

    /// <summary>FUN_02159840: Left → the cell in row DAT_0216FC3C[tool] (FUN_0215A7C8), side bar back; Down on tool 3
    /// → reserve 0.</summary>
    private W? ToolKey(W w, uint keys, W? target)
    {
        if ((keys & 8) != 0) { target = LeftTarget(_ov05[(int)(0x0216FC3Cu - Ov05Base) + w.Id]); SideBar(false); return target; }
        if ((keys & 2) != 0 && w.Id == 3) { SideBar(false); return _reserve[0]; }
        return target;
    }

    /// <summary>FUN_0215A7C8(work, row): the right-most cell of a row, shifted so the held shape fits.</summary>
    private W LeftTarget(int row)
    {
        if (_held is null) return _cell[row * 5 + 4];
        int v = _grabY + row + _extY;
        if (v < _extY) row += _extY - v;
        else if (v > 3) row += 3 - v;
        return _cell[row * 5 + (4 - _extX - _grabX)];
    }

    /// <summary>FUN_02159AFC: side tools at x = 232 (shown) or 256.</summary>
    private void SideBar(bool show) => _tools.X = show ? 232 : 256;

    /// <summary>0x021598B0 (record handler of the side tools).</summary>
    private void ToolHandler(W w)
    {
        switch (w.Id)
        {
            case 0:
                if (_held is not null) break;
                LockTools(true, true);
                if (_deck.BattleCount != 0) { for (int i = 0; i < 3; i++) _sealEnabled[i] = true; }
                else { _sealEnabled[0] = false; _sealEnabled[1] = _sealEnabled[2] = _deck.SupportCount != 0; }
                if (_extraSeals)
                    for (int i = 3; i < _sealW.Length; i++)
                    {
                        _sealEnabled[i] = _sealEnabled[1];
                        _sealSprites[i].SetMotion(KomaSealArt.First + i - 3 + (_sealEnabled[i] ? 0 : KomaSeals.Count));
                    }
                for (int i = 0; i < 3; i++) _sealSprites[i].SetMotion(0x820000 + Tbl(0x0216D67Cu + (uint)i * 3 + (_sealEnabled[i] ? 0u : 1u)));
                SealPanel(true);                                               // FUN_0215B228(1)
                LockTools(true, true);
                LockGrid(true, true);
                Sound(4);
                Callback(3, 0, null, null);
                _sealTask = UnlockOnce;                                        // FUN_0215B390
                SideBar(false);
                break;
            case 1 or 3:
                RestorePalettes();
                SideBar(false);
                Sound(0);
                break;
            case 2:
                UnlockAll();
                Sound(0);
                break;
            case 4:
                Sound(0);
                break;
        }
        Callback(0, w.Id, null, null);
    }

    private void UnlockOnce() { UnlockAll(); _sealTask = null; }

    /// <summary>FUN_02159778(work, lock, withFlags): the tools group (+FUN_021597CC: flag 8 on tools 1–3, and tool 0
    /// when nothing is held).</summary>
    private void LockTools(bool on, bool flags)
    {
        _tools.Locked = on;
        if (!flags) return;
        for (int i = 0; i < 4; i++)
            if (i != 0 || _held is null) _tool[i].Disabled = on;
    }

    /// <summary>FUN_02159BDC(work, lock, withFlags): the grid group (+FUN_0215AEBC: the reserve widgets' flag 8 and
    /// their sprites' palette at 50 %).</summary>
    private void LockGrid(bool on, bool flags)
    {
        _grid.Locked = on;
        if (flags) ReserveFlags(on);
    }

    /// <summary>FUN_0215AEBC(work, on): flag 8 on the reserve widgets (FUN_02159810) and colours 1–15 of their sprites'
    /// palette at 50 %, or as saved.</summary>
    private void ReserveFlags(bool on)
    {
        foreach (var r in _reserve) r.Disabled = on;
        var texture = _stockArt.Bank.Texture;
        for (int i = 1; i < 16; i++)
        {
            int c = _stockPalette[i];
            texture.Palette555[i] = (ushort)(on ? (c & 31) / 2 | (c >> 5 & 31) / 2 << 5 | (c >> 10 & 31) / 2 << 10 : c);
        }
        texture.Refresh();
    }

    // ------------------------------------------------------------------ cells

    /// <summary>FUN_02159D08.</summary>
    private W? CellKey(W w, uint keys, W? target)
    {
        int col = w.Id % 5, row = w.Id / 5;
        if (_held is not null)
        {
            if ((keys & 1) != 0 && row - 1 + _grabY < 0) target = null;
            if ((keys & 2) != 0 && _extY + row + 1 + _grabY > 3) target = null;
            if ((keys & 8) != 0 && col - 1 + _grabX < 0) target = null;
            if ((keys & 4) == 0) return target;
            if (_extX + col + 1 + _grabX < 5) return target;
            return row < 3 ? _reserve[1] : _reserve[4];
        }
        if (_sealSel != -1)
        {
            if ((keys & 0x20) == 0) return target;
            // B is already handled here. Don't send it again to the newly unlocked Back tool.
            _lockUntil = _frame + 2;
            SealCancel(w);                                                     // FUN_0215B5D8
            Sound(1);
            return target;
        }
        if ((keys & 4) == 0 || col + 1 < 5) return target;
        if (row < 2) { SideBar(true); return _tool[row * 3]; }
        return _reserve[(row - 2) * 3 + 1];
    }

    /// <summary>FUN_02159E90 (+0xF0): a touch on a cell; with a koma held the cell is moved so its shape fits and
    /// that cell is touched instead (returns true, the default touch is skipped).</summary>
    private bool TouchCell(W w)
    {
        if (_held is null) return false;
        int col = w.Id % 5, row = w.Id / 5;
        bool moved = false;
        int v = row + _grabY;
        if (v < 0) { row += Math.Abs(v); moved = true; }
        else if (_extY + v + 1 > 4) { row -= Math.Abs(_extY + v - 3); moved = true; }
        v = col + _grabX;
        if (v < 0) { col += Math.Abs(v); moved = true; }
        else if (_extX + v + 1 > 5) { col -= Math.Abs(_extX + v - 4); moved = true; }
        if (!moved) return false;
        Touch(_cell[row * 5 + col]);
        return true;
    }

    /// <summary>FUN_02159FE4 (+0xE4 of the cells).</summary>
    private void CellEvent(W w, int ev)
    {
        int col = w.Id % 5, row = w.Id / 5;
        bool inherit = false;
        if (ev == 2) { SideBar(false); _skinMotion = -1; inherit = true; }
        else if (ev != 1)
        {
            if (ev == 4) CellPress(w, col, row);
            return;
        }
        if (w.Focus && w.G.Focus) inherit = false;                            // vfunc 0x128: flags 1 and 2
        if (_sealSel == -1) CellInfo(col, row, w, inherit);
        else
        {
            SealCursorOn(w);                                                   // FUN_0215B67C
            if (!inherit) Info(col, row, false);
        }
    }

    /// <summary>FUN_0215A88C(work, x, y, widget, keep).</summary>
    private void CellInfo(int col, int row, W w, bool keep)
    {
        if (!keep) { _curX = col; _curY = row; }
        if (_held is not null)
        {
            _heldStockVisible = false;
            _heldDispVisible = true;                                           // FUN_0214CF50 + FUN_0214CEBC(disp, 1)
            return;
        }
        if (!keep) Info(col, row, false);
        SkinMotion(0x27, true);
    }

    /// <summary>FUN_0215A938(work, x, y, changed).</summary>
    private void Info(int col, int row, bool changed)
    {
        if (!changed) Callback(3, 0, _deck.At(col, row), null);
        else Callback(4, 0, null, null);
    }

    /// <summary>FUN_0215AA08(work, widget, motion, sound): the skin's motion 0x820000 + n (0x2A goes back to 0x27 at
    /// its end, FUN_0215AADC); SE 0x79/1 for 0x2A, 0x79/0 for 0x28.</summary>
    private void SkinMotion(int n, bool sound)
    {
        if (_skinMotion == n) return;
        _skinMotion = n;
        _skin.SetMotion(0x820000 + n);
        if (!sound) return;
        if (n == 0x2A) _game.Platform.Sound.PlayEffect(0x79, 1);
        else if (n == 0x28) _game.Platform.Sound.PlayEffect(0x79, 0);
    }

    private void CellPress(W w, int col, int row)
    {
        ForceEnd(w);
        if (_grid.Locked) return;
        if (_held is null)
        {
            if (_sealSel == -1)
            {
                var node = _deck.At(col, row);
                if (node is null)
                {
                    Callback(0, 4, null, null);
                    Sound(1);
                    return;
                }
                RestorePalettes();
                var k = node.Koma;
                Hold(k, node.X - col, node.Y - row);
                _deck.Remove(col, row);
                _rebuild = true;
                _heldDispVisible = true;
                _heldStockVisible = false;
                SkinMotion(0x28, true);
                return;
            }
            var sealedNode = _deck.At(col, row);
            bool sealPlaced = _sealSel >= 3 ? _deck.Seals.Place(_sealSel - 3, sealedNode) : _deck.Seal(_sealSel, col, row);
            if (!sealPlaced)
            {
                SealCancel(w);
                Sound(1);
                return;
            }
            _rebuild = true;                                                   // FUN_020797E4
            SetDim(null, null, SealDimMask, fadeOut: true, effect: true);
            _sealCursorVisible = false;
            _sealSel = -1;
            SkinMotion(0x2A, true);
            LockTools(false, true);                                            // FUN_02159778(work, 0, 1)
            ReserveFlags(false);                                               // FUN_0215AEBC(work, 0)
            Info(col, row, true);                                              // FUN_0215A938(work, x, y, 1)
            Callback(4, 0, sealedNode, null);
            return;
        }
        bool fits = false;
        uint result = 0;
        int x = col + _grabX, y = row + _grabY;
        if (x >= 0 && y >= 0)
        {
            var cells = _shapes.For(_held.Value).Cells;
            int mx = 0, my = 0;
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 5; c++)
                    if (cells[r * 5 + c] != 0) { mx = Math.Max(mx, c); my = Math.Max(my, r); }
            fits = mx + x < 6 && my + y < 5;
        }
        if (!fits) { Sound(2); return; }
        var held = _held.Value;
        bool placed = false;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            result = _deck.PlaceAndUpdate(held.Id, x, y, 0);
            if ((result & 0xF0000000) == 0) { placed = true; break; }
            bool moved = false;
            var cells = _shapes.For(held).Cells;
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 5; c++)
                {
                    if (cells[r * 5 + c] == 0) continue;
                    if (_deck.Remove((x + c) & 0xFF, (y + r) & 0xFF) is not { } out1) continue;
                    moved = true;
                    _rebuild = true;
                    for (int i = 0; i < 6; i++)
                        if (_stock[i] is null) { _stock[i] = out1; ShowStock(i, out1); break; }
                }
            if (!moved)
            {
                if ((result & 0x20000000) != 0) { StartConfirm(0); return; }   // FUN_0215C8F0(work, 0)
                if (attempt == 1) { Sound(2); return; }
            }
        }
        if (!placed) { Sound(2); return; }
        var node2 = _deck.Placed[^1];
        RestorePalettes();
        Drop();                                                                // FUN_0215A83C
        _rebuild = true;
        DimStep();                                                             // FUN_0215CDCC
        SkinMotion(0x2A, true);
        Callback(4, 0, node2, null);
        _pendingHelp = HelpDirectionNeeded(node2) ? node2 : null;
        if ((result & 0x10) == 0)
        {
            if (_pendingHelp is not null) StartDirection(_pendingHelp);
            return;
        }
        LockAll();
        _entries.Clear();
        _entryIndex = 0;
        var slots = new DeckNode?[3];
        foreach (var n in _deck.Placed)
        {
            if (_deck.Partners(n, slots) == 0) continue;
            if (n == node2) { _entries.Add([n, slots[0], slots[1], slots[2]]); continue; }
            for (int i = 0; i < 3; i++)
                if (slots[i] == node2)
                {
                    var e = new DeckNode?[4];
                    e[0] = n; e[i + 1] = slots[i];
                    _entries.Add(e);
                }
        }
        NextEntry();                                                           // FUN_0215BDD4
        Info(_curX, _curY, true);
    }

    /// <summary>FUN_0215A83C: put the held koma down (palette restore, display cleared, tool 0 flag 8 off).</summary>
    private void Drop()
    {
        SetDim(_held, null, 0, fadeOut: true, effect: false);
        _held = null;
        _heldDispVisible = false;
        _heldStockVisible = false;
        _tool[0].Disabled = false;
    }

    /// <summary>FUN_020775A0: a help koma whose ability (bin/ability.bin) is not type 2, or type 2 with sub 3, 5 or 6.</summary>
    private bool HelpDirectionNeeded(DeckNode n)
    {
        if (n.Kind != 2) return false;
        var (type, sub, _) = _abilities[n.Koma.Character];
        return type != 2 || sub is 3 or 5 or 6;
    }

    // ------------------------------------------------------------------ reserve

    /// <summary>FUN_0215AB48.</summary>
    private W? ReserveKey(W w, uint keys, W? target)
    {
        if ((keys & 8) != 0) return LeftTarget(_ov05[(int)(0x0216FC4Cu - Ov05Base) + w.Id]);
        if ((keys & 1) == 0) return target;
        if (w.Id == 0 && _held is null) { SideBar(true); return _tool[2]; }   // +0x5C
        return target;
    }

    /// <summary>FUN_0215ABB0.</summary>
    private void ReserveEvent(W w, int ev)
    {
        int id = w.Id;
        if (ev == 1 || ev == 2 && w.Focus && w.G.Focus)                       // event 2: vfunc 0x128 & 3 == 3
        {
            ReserveFocus(w, id);
            if (id == 0) Reserve0Motion();
            return;
        }
        if (ev != 4) return;
        if (id == 0)
        {
            if (_held is null)
            {
                if (_deck.BattleCount + _deck.SupportCount + _deck.HelpCount == 0) { UnlockAll(); Sound(2); }
                else { StartConfirm(1); Sound(0); }
            }
            else
            {
                _heldStockVisible = false;                                     // +0xF8 hidden
                Drop();
                SkinMotion(0x2A, true);
                Callback(3, 0, null, null);
                UnlockAll();
                Sound(0);
            }
            Reserve0Motion();
            return;
        }
        if (_held is null)
        {
            if (_stock[id - 1] is { } k)
            {
                Hold(k, -0x10, 0);
                _stock[id - 1] = null;
                _stockSprites[id - 1] = null;
                _heldStockVisible = true; _heldStockOn = w;
                SetStockMotion(_heldStock, k);
                SkinMotion(0x28, true);
            }
            else Sound(2);
        }
        else
        {
            if (_stock[id - 1] is null)
            {
                _stock[id - 1] = _held;
                ShowStock(id - 1, _held.Value);
                _heldStockVisible = false;
                Drop();
                SkinMotion(0x2A, true);
            }
            else Sound(2);
        }
        ForceEnd(w);
    }

    /// <summary>FUN_0215B018: the held koma shown small on the reserve cursor, else callback 5 with the slot's koma.</summary>
    private void ReserveFocus(W w, int id)
    {
        if (_held is { } k)
        {
            _heldDispVisible = false;                                         // FUN_0214CEBC(disp, 0)
            SetStockMotion(_heldStock, k);
            _heldStockVisible = true; _heldStockOn = w;
            return;
        }
        Callback(5, 0, null, id == 0 ? null : _stock[id - 1]);
    }

    /// <summary>FUN_0215AE70: reserve 0's motion 0x820019 when the page is empty and nothing is held, else 0x82001A.</summary>
    private void Reserve0Motion()
    {
        int m = _deck.BattleCount + _deck.SupportCount + _deck.HelpCount == 0 && _held is null ? 0x820019 : 0x82001A;
        if (_reserve0Press == m) return;
        _reserve0Press = m;
        _reserve[0].PressMotion = m;
    }

    /// <summary>FUN_0215B0B4(sprite, record): motion 0x810000 + DAT_0216D688[group] + index, shown.</summary>
    private void SetStockMotion(SpriteActor s, KomaRecord k) =>
        s.SetMotion(0x810000 + Tbl(0x0216D688u + (uint)k.ShapeGroup) + k.ShapeIndex);

    private SpriteActor StockSprite() => new(_stockArt.Bank, _stockArt.Motions, _stockArt.Motions.Motions[0].Id);

    /// <summary>+0xFC + 4i, a child of reserve i + 1, shown with the koma's motion (FUN_0215B0B4).</summary>
    private void ShowStock(int i, KomaRecord k)
    {
        var s = StockSprite();
        SetStockMotion(s, k);
        _stockSprites[i] = s;
    }

    // ------------------------------------------------------------------ seals

    // Shoulder combinations use the L eligibility mask (battle and support). B cancels without losing the binding.
    private byte SealDimMask => _ov05[(int)(0x0216FC38u - Ov05Base) + (_sealSel >= 3 ? 1 : _sealSel)];

    /// <summary>FUN_0215B228(work, show).</summary>
    private void SealPanel(bool show)
    {
        _seal.Visible = show;
        if (show)
        {
            _seal.X = _extraSeals ? 126 : 256;
            _seal.Locked = false;
            FocusGroup(_seal);
            SetFocus(_sealW[0]);
            _sealClose.X = -_seal.X;
        }
        else
        {
            _seal.X = 384;
            _seal.Locked = true;
            _sealClose.X = 0;
        }
    }

    /// <summary>FUN_0215B164: B → close the panel (FUN_0215B3B0(work, −1)), SE 0x78/1.</summary>
    private W? SealKey(uint keys, W? target)
    {
        if ((keys & 0x20) == 0) return target;
        LockAll();
        SealChoose(-1);
        Sound(1);
        return target;
    }

    /// <summary>FUN_0215B198.</summary>
    private void SealEvent(W w, int ev)
    {
        if (ev == 2) { _skinMotion = -1; SealCursorOn(w); return; }
        if (ev == 1) { SealCursorOn(w); return; }
        if (ev != 4) return;
        if (!_sealEnabled[w.Id]) { UnlockAll(); Sound(2); return; }
        SealChoose(w.Id);
        SealCursorOn(w);
        Sound(0);
    }

    /// <summary>0x0215B12C: the full-screen catcher closes the panel.</summary>
    private void SealCloseHandler(W w)
    {
        LockAll();
        ForceEnd(w);
        SealChoose(-1);
        Sound(1);
    }

    /// <summary>FUN_0215B3B0(work, seal): −1 closes the panel; else the seal sprite moves to (−8, −8) and after 13
    /// frames (FUN_0215B498) the seal is taken: FUN_02077494 removes it from the page, the koma it may go on stay lit
    /// (DAT_0216FC38[seal]), the seal cursor 0x820000 + DAT_0216D67E[seal·3] follows the cursor.</summary>
    private void SealChoose(int seal)
    {
        if (seal == -1)
        {
            LockTools(false, true);                                            // FUN_02159778(work, 0, 1)
            SealPanel(false);
            ReserveFlags(false);                                               // FUN_0215AEBC(work, 0)
            Sound(5);
            // FUN_0215B468 → FUN_0215B5A4
            _sealTask = () => { FocusGrid(false); _sealTask = () => { UnlockAll(); _grid.Locked = false; _sealTask = null; }; };
            return;
        }
        _sealSel = seal;
        _sealCounter = 0;
        _seal.Locked = true;
        _sealTask = () =>
        {
            if (++_sealCounter < 13) return;
            if (_sealSel < 3) _deck.RemoveSeal(_sealSel);                      // FUN_02077494
            _rebuild = true;
            SetDim(null, null, SealDimMask, fadeOut: false, effect: true);
            if (_sealSel < 3) _sealCursor.SetMotion(0x820000 + Tbl(0x0216D67Eu + (uint)_sealSel * 3));
            else _comboCursor!.SetMotion(KomaSealArt.Badge + _sealSel - 3);
            _sealCursorVisible = true;
            SealPanel(false);
            FocusGrid(false);
            if (Leaf is { } l) SealCursorOn(l);
            Sound(5);
            _sealTask = () => { UnlockAll(); _grid.Locked = false; _sealTask = null; };
        };
    }

    /// <summary>FUN_0215B5D8: leave seal mode.</summary>
    private void SealCancel(W w)
    {
        SetDim(null, null, SealDimMask, fadeOut: true, effect: true);
        _sealCursorVisible = false;
        _sealSel = -1;
        SkinMotion(0x27, true);
        LockTools(false, true);
        ReserveFlags(false);
    }

    /// <summary>FUN_0215B67C: outside seal mode the skin shows 0x27, else the seal cursor follows and the skin 0x28.</summary>
    private void SealCursorOn(W w)
    {
        if (_sealSel == -1) { SkinMotion(0x27, true); return; }
        _sealCursorOn = w;
        SkinMotion(0x28, true);
    }

    // ------------------------------------------------------------------ help direction

    /// <summary>FUN_0215B8F0(work, node).</summary>
    private void StartDirection(DeckNode n)
    {
        _helpX = n.X; _helpY = n.Y;
        for (int i = 0; i < 4; i++) _dirEnabled[i] = true;
        if (_helpX == 0) _dirEnabled[1] = false;
        if (_helpX > 3) _dirEnabled[3] = false;
        if (_helpY == 0) _dirEnabled[2] = false;
        if (_helpY > 2) _dirEnabled[0] = false;
        for (int i = 0; i < 4; i++) _dirW[i].Disabled = !_dirEnabled[i];
        _dir.X = _helpX * 48 + 24; _dir.Y = _helpY * 48 + 24;                   // FUN_0215BB8C(work, 1, …)
        _dir.Locked = false; _dir.Visible = true;
        LockTools(true, true);
        LockGrid(true, true);
        for (int i = 0; i < 4; i++)
        {
            if (!_dirEnabled[i]) continue;
            FocusGroup(_dir);
            SetFocus(_dirW[i]);
            DirSprites(i);
            break;
        }
        _helpRecord = n.Koma;
        RestorePalettes();
        SetDim(n.Koma, null, 0, fadeOut: false, effect: true);
        _dirTask = () => { UnlockAll(); _dirTask = null; };                   // FUN_0215BAAC
    }

    /// <summary>FUN_0215B88C.</summary>
    private void DirSprites(int sel)
    {
        for (int i = 0; i < 4; i++) _dirSprites[i].SetMotion(i == sel ? 0x82001F + i : 0x82001B + i);
    }

    /// <summary>FUN_0215B764.</summary>
    private W? DirKey(uint keys, W? target)
    {
        if (_dirEnabled[0] && (keys & 2) != 0) target = _dirW[0];
        else if (_dirEnabled[1] && (keys & 8) != 0) target = _dirW[1];
        else if (_dirEnabled[2] && (keys & 1) != 0) target = _dirW[2];
        else if (_dirEnabled[3] && (keys & 4) != 0) target = _dirW[3];
        if ((keys & 0x20) == 0) return target;
        LockAll();
        EndDirection();
        Sound(1);
        return target;
    }

    /// <summary>FUN_0215B800.</summary>
    private void DirEvent(W w, int ev)
    {
        if (ev == 1)
        {
            DirSprites(w.Id);
            if (!Locked(w)) Sound(3);
            return;
        }
        if (ev != 4) return;
        EndDirection();
        Sound(0);
        ForceEnd(w);
        _deck.AssignHelp(_helpX, _helpY, w.Id + 1);                            // FUN_02077508 (table 0x02092E2C = identity)
        _rebuild = true;
    }

    /// <summary>FUN_0215BACC.</summary>
    private void EndDirection()
    {
        SetDim(_helpRecord, null, 0, fadeOut: true, effect: true);
        _dir.Visible = false; _dir.Locked = true; _dir.X = 20; _dir.Y = 0;
        LockTools(false, true);
        LockGrid(false, true);
        _dirTask = () => { FocusGrid(false); _dirTask = () => { UnlockAll(); _dirTask = null; }; };
    }

    // ------------------------------------------------------------------ partners

    /// <summary>FUN_0215BDD4: the next partner entry (flash 0x82002B on its battle node's first part, SE 0x79/3),
    /// or the end.</summary>
    private void NextEntry()
    {
        if (_entryIndex < _entries.Count)
        {
            _entry = _entries[_entryIndex++];
            var b = _entry[0]!;
            _noticeBattle = b;
            _flash.X = (b.X + b.FirstPart.X) * 48 + 24;
            _flash.Y = (b.Y + b.FirstPart.Y) * 48 + 24;
            _flash.SetMotion(0x82002B);
            _flashVisible = true;
            _flashPlaying = true;
            _game.Platform.Sound.PlayEffect(0x79, 3);
            _tools.Locked = true; _grid.Locked = true;
            _task = PartnerSlots;
            return;
        }
        _entry = null;
        RestorePalettes();
        _game.Fade2.Reset();                                                   // FUN_02073778
        Notice(false);                                                         // FUN_0215BD18(work, 1)
        _tools.Locked = false; _grid.Locked = false;
        if (_pendingHelp is null)
        {
            FocusGrid(false);
            _task = () => { UnlockAll(); _task = Idle; };                     // FUN_0215BF9C
        }
        else
        {
            StartDirection(_pendingHelp);
            _task = Idle;
        }
    }

    /// <summary>FUN_0215BFC4.</summary>
    private void PartnerSlots()
    {
        var e = _entry!;
        for (int i = 0; i < 3; i++)
        {
            if (e[i + 1] is not { } p) continue;
            int chr = e[0]!.Koma.Character;
            var save = _game.Globals.Save;
            int word = 0xA90 + i * 0xC + (chr >> 5) * 4;
            uint bit = 1u << (chr & 31);
            if ((BinaryPrimitives.ReadUInt32LittleEndian(save.Image.Data.AsSpan(word)) & bit) == 0)
            {
                SetPartnerBit(chr, i);                                         // FUN_020718B0
                _partnerSlot = i;
                _partnerDelay = 0x18;
                _partnerNode = p;
                RestorePalettes();
                SetDim(e[0]!.Koma, p.Koma, 0, fadeOut: false, effect: true);
                _task = PartnerWait;
            }
            e[i + 1] = null;
            return;
        }
        if (!_flashPlaying) NextEntry();
    }

    /// <summary>FUN_020718B0(chr, slot): set the bit in save word 0x020B0D48 + slot·0xC + (chr &gt;&gt; 5)·4, the
    /// changed flag 0x020B02AC, and mark (0xA90 + (chr &gt;&gt; 5)·0xC, 0xC) dirty (FUN_02073114), as the code does.</summary>
    private void SetPartnerBit(int chr, int slot)
    {
        var save = _game.Globals.Save;
        int word = 0xA90 + slot * 0xC + (chr >> 5) * 4;
        uint cur = BinaryPrimitives.ReadUInt32LittleEndian(save.Image.Data.AsSpan(word));
        uint bit = 1u << (chr & 31);
        if ((cur & bit) != 0) return;
        BinaryPrimitives.WriteUInt32LittleEndian(save.Image.Data.AsSpan(word), cur | bit);
        save.AutoSaveRequested = true;
        save.Dirty.Add((0xA90 + (chr >> 5) * 0xC, 0xC));
    }

    /// <summary>FUN_0215C0D0: after the flash, 0x18 + 1 frames, then the notice (FUN_0215C260(work, 1, …)).</summary>
    private void PartnerWait()
    {
        if (_flashPlaying) return;
        if (--_partnerDelay < 0)
        {
            var b = _entry![0]!;
            ShowNotice(b.Koma, _partnerSlot);
            var p = _partnerNode!;
            int row = p.Y + p.Anchor.Y;
            int y;
            if (row < 2) { y = (row + 1) * 0x30 + 0xC; _balloon.SetMotion(0x82002E); }
            else { y = (row - 1) * 0x30 - 4; _balloon.SetMotion(0x82002D); }
            _wordsY = y;
            _balloon.X = (p.X + p.Anchor.X) * 0x30 + 0x18;
            Notice(true);                                                      // FUN_0215BD18(work, 0)
            UnlockAll();
            _task = PartnerOkWait;
        }
        DimStep();
        _game.Fade2.Step();
    }

    /// <summary>FUN_0215C20C.</summary>
    private void PartnerOkWait()
    {
        if (_partnerOkSet)
        {
            HideNotice();
            _task = PartnerSlots;
        }
        DimStep();
        _game.Fade2.Step();
    }

    /// <summary>FUN_0215BD18(work, hide).</summary>
    private void Notice(bool show)
    {
        _partner.Visible = show;
        _partner.Locked = !show;
        _partner.X = show ? 0 : 256;
        if (show) { _partnerOkSet = false; FocusGroup(_partner); }
    }

    /// <summary>FUN_0215C260(work, 1, record, slot): the words BG at x 0, the two texts of chr_b_t (FUN_0214E1E0) at
    /// (8, 5 + 16i) in palette 6, the balloon; the deck's seal icons hidden (FUN_02079B18(disp, 0)).</summary>
    private void ShowNotice(KomaRecord battle, int slot)
    {
        _wordsVisible = true; _wordsX = 0;
        _lines = new TextCanvas[2];
        for (int i = 0; i < 2; i++)
        {
            var c = new TextCanvas(_font, 240, 16) { PaletteIndex = 6 };
            if (battle.Kind == 0)
            {
                int p = battle.Character * 0xD4 + 0xB4 + slot * 8 + i * 4;
                int o = p + BinaryPrimitives.ReadInt32LittleEndian(_chrText.AsSpan(p));
                int end = Array.IndexOf(_chrText, (byte)0, o);
                c.Print(_chrText.AsSpan(o, end - o).ToArray());
            }
            _lines[i] = c;
        }
        _noticeTexts = true;
        _balloonVisible = true;
        _objsHidden = true;
    }

    /// <summary>FUN_0215C260(work, 0).</summary>
    private void HideNotice()
    {
        _wordsVisible = false;
        _balloonVisible = false;
        _noticeTexts = false;
        _objsHidden = false;
        Notice(false);
    }

    private W? PartnerKey(uint keys, W? target)
    {
        if ((keys & 0x10) == 0) return target;                                 // FUN_0215BCA8
        LockAll();
        _partnerOkSet = true;
        Sound(0);
        return target;
    }

    // ------------------------------------------------------------------ confirm

    /// <summary>FUN_0215C8F0(work, kind): 0 = "cannot set more" (0x021700AC), 1 = "return all to the list?"
    /// (0x0217008C).</summary>
    private void StartConfirm(int kind)
    {
        LockAll();
        _answer = false;
        _confirmKind = kind;
        _confirmTask = ConfirmOpen;
    }

    /// <summary>FUN_0215C924.</summary>
    private void ConfirmOpen()
    {
        var cur = _cell[_curY * 5 + _curX];
        _grid.Child = cur;
        foreach (var c in _cell) c.Focus = c == cur;
        LockTools(true, true);
        LockGrid(true, true);
        ConfirmWords(true);
        ConfirmLayout(false);
        RestorePalettes();
        SetDim(null, null, 0, fadeOut: false, effect: true);
        Callback(3, 0, null, null);
        _confirmTask = () =>                                                   // FUN_0215C9F4
        {
            _wordsX -= 32;
            if (_wordsX < 0) { _wordsX = 0; _confirmTask = () => { UnlockAll(); _confirmTask = BlinkWords; }; }   // FUN_0215CA70
        };
    }

    /// <summary>FUN_0215CA90: 5 × 2 tiles of the words map, the two sets of DAT_0216D66C in turn, 32 frames each.</summary>
    private void BlinkWords()
    {
        int tile = _tbl[(_blink++ >> 5 & 1) * 4];                              // +0x4E5, u8
        var map = _editWords.Map;
        for (int i = 0; i < 5; i++)
            for (int y = 0; y < 2; y++) map.Entries[(0x2E + y) * map.Width + 0x15 + i] = (ushort)(2 << 12 | tile + 0x20 * y + i);
    }
    private byte _blink;

    /// <summary>FUN_0215C4A8: the palette pulse on answer <paramref name="on"/>, the other one black.</summary>
    private void AnswerGlow(int on)
    {
        _answerOn = on;
        for (int i = 0; i < 2; i++) if (i != on) _answerGlow[i].Fill(0);       // FUN_0206AF68(anim, 0, 0)
    }
    private readonly PaletteAnimation[] _answerGlow = new PaletteAnimation[2];
    private readonly PaletteAnimation _dirPulse;
    private readonly ushort[] _stockPalette;
    private int _answerOn = -1;

    /// <summary>FUN_0215C794(work, show, kind): the words BG at (256, DAT_0216D674[kind].y) and the text at
    /// (24, DAT_0216D676[kind]); the deck's seal icons hidden.</summary>
    private void ConfirmWords(bool show)
    {
        if (!show) { _wordsVisible = false; _confirmText = false; _objsHidden = false; return; }
        _wordsY = TblS16(0x0216D674u + (uint)_confirmKind * 4);
        _wordsX = 256;
        _wordsVisible = true;
        _confirmTextY = TblS16(0x0216D676u + (uint)_confirmKind * 4);
        var c = new TextCanvas(_font, 240, 16) { PaletteIndex = 0 };
        c.Print(CStr(U32(0x0216FC5Cu + (uint)_confirmKind * 4)));
        _lines = [c];
        _confirmText = true;
        _objsHidden = true;
    }
    private int _confirmTextY;

    /// <summary>FUN_0215C5A8(work, hide).</summary>
    private void ConfirmLayout(bool hide)
    {
        if (hide)
        {
            _confirm.Locked = true; _confirm.Visible = false; _confirm.X = 256;
            _confirmW[0].X = 0; _confirmW[1].X = 0; _confirmW[2].X = 0;
            return;
        }
        FocusGroup(_confirm);
        _confirm.Locked = false; _confirm.Visible = true; _confirm.X = 0;
        SetFocus(_confirmW[1]);
        AnswerGlow(1);
        if (_confirmKind == 1)
        {
            for (int i = 0; i < 2; i++) { _confirmW[i].Locked = false; _confirmW[i].X = S16(0x0216FD24u + (uint)i * 0x24); }
            _confirmW[2].Locked = true; _confirmW[2].X = 256;
        }
        else
        {
            for (int i = 0; i < 2; i++) { _confirmW[i].Locked = true; _confirmW[i].X = 256; }
            _confirmW[2].Locked = false; _confirmW[2].X = 0;
        }
    }

    /// <summary>FUN_0215C4F8.</summary>
    private W? ConfirmKey(uint keys, W? target)
    {
        if ((keys & 0x20) == 0) return target;
        LockAll();
        ConfirmClose();
        Sound(1);
        return target;
    }

    /// <summary>FUN_0215C528 (event 1: the palette pulse on the button (FUN_0215C4A8), SE 0x78/3 when unlocked).</summary>
    private void ConfirmEvent(W w, int ev)
    {
        if (ev == 1) { AnswerGlow(w.Id); if (!Locked(w)) Sound(3); return; }
        if (ev != 4) return;
        _answer = w.Id == 0;
        ForceEnd(w);
        ConfirmClose();
        Sound(0);
    }

    /// <summary>FUN_0215CB60: close; "yes" on kind 1 clears the page (FUN_021593CC) and calls back 3.</summary>
    private void ConfirmClose()
    {
        SetDim(null, null, 0, fadeOut: true, effect: true);
        ConfirmLayout(true);
        LockTools(false, true);
        LockGrid(false, true);
        FocusGrid(false);
        if (_answer && _confirmKind == 1)
        {
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 5; c++) _deck.Remove(c, r);
            _rebuild = true;
            Reserve0Motion();
            Callback(3, 0, null, null);
        }
        _confirmTask = () =>                                                   // FUN_0215CC18
        {
            _wordsX -= 32;
            if (_wordsX < -256)
            {
                _wordsX = -256;
                ConfirmWords(false);
                _confirmTask = () => { AnswerGlow(-1); UnlockAll(); _confirmTask = null; };   // FUN_0215CCA8
            }
        };
    }

    // ------------------------------------------------------------------ palettes (FUN_0215CCF0 / CD30 / CF68)

    private int _dimLevel = 8;
    private bool _dimDown;

    /// <summary>FUN_0215CCF0 (fade out = false: +0x4D5 = 8, then FUN_0215CD74 one step down a frame to 4, where the
    /// palettes stay (FUN_0215CE14)) / FUN_0215CD30 (true: 4, then FUN_0215CDCC one step up a frame; at 8 the saved
    /// palettes come back, FUN_0215CEEC). FUN_0215CF68 keeps a koma lit when mode bit 0 is set and it is a battle koma
    /// (+0x40 == 0), when bit 1 is set and it is not a help koma, or else when it is one of the two records; the others'
    /// colours 1–15 become c·level / 8. <paramref name="effect"/>: FUN_02073F24(0x12 / 0x11, 0, 8), the background.</summary>
    private void SetDim(object? a, object? b, int mode, bool fadeOut, bool effect)
    {
        _dim = (a, b, mode);
        _dimOn = true;
        _dimDown = !fadeOut;
        _dimHold = false;
        _dimLevel = fadeOut ? 4 : 8;
        if (effect) _game.Fade2.Start(fadeOut ? 0x11 : 0x12, 0, 8);
    }

    private void DimStep()
    {
        if (!_dimOn) return;
        if (_dimDown)
        {
            if (--_dimLevel <= 4) { _dimLevel = 4; _dimDown = false; _dimHold = true; }
        }
        else if (!_dimHold && ++_dimLevel >= 8) RestorePalettes();
    }
    private bool _dimHold;

    /// <summary>FUN_0215CEEC.</summary>
    private void RestorePalettes()
    {
        _dimOn = false;
        _dimHold = false;
        _dimLevel = 8;
        _dim = (null, null, 0);
    }

    private bool Lit(DeckNode n)
    {
        int mode = _dim.Mode;
        if ((mode & 1) != 0) return n.Kind == 0;
        if ((mode & 2) != 0) return n.Kind != 2;
        return Equals(_dim.A, n.Koma) || Equals(_dim.B, n.Koma);
    }

    // ------------------------------------------------------------------ frame

    public void Update(InputState input)
    {
        _frame++;
        if (!_closing && _bgY == 0) Dispatch(input);
        _task?.Invoke();
        _sealTask?.Invoke();
        _dirTask?.Invoke();
        _confirmTask?.Invoke();
        if (_flashVisible)
        {
            _flash.Update();
            if (_flash.Ended) { _flashPlaying = false; _flashVisible = false; }   // FUN_0215C400
        }
        foreach (var w in _all)
        {
            if (w.Sprite is not { } s) continue;
            s.Update();
            int want = w.Pressed ? w.PressMotion : w.Disabled && w.DisabledMotion != 0 ? w.DisabledMotion : w.Idle;
            if (s.MotionId != want && s.HasMotion(want)) s.SetMotion(want);
            if (w.Pressed && !s.Looping && s.Ended)
            {
                w.Pressed = false;
                if (w.RecordHandler) ToolHandler(w);                           // OnEnd(4)
            }
        }
        _skin.Update();
        if (_skinMotion == 0x2A && _skin.Ended) { _skinMotion = 0x27; _skin.SetMotion(0x820027); }   // FUN_0215AADC
        if (_skinT < 4)
        {
            _skinT++;
            _skinX = _skinFromX + ((_skinTargetX - _skinFromX) * _skinT >> 2);   // LI on 20.12, whole pixels by >> 12
            _skinY = _skinFromY + ((_skinTargetY - _skinFromY) * _skinT >> 2);
        }
        if (_selectVisible) _selectSprite.Update();
        _dirPulse.Update();
        if (_answerOn >= 0) _answerGlow[_answerOn].Update();
    }

    // ------------------------------------------------------------------ drawing

    public void Draw(IScreen screen)
    {
        screen.Clear(0xFF000000);
        _editBg.DrawAt(screen, 0, _bgY);
        if ((_game.Fade2.Sub.Mask & 8) != 0) LayerFade.Shade(screen, _game.Fade2.Sub.Value);
        _grid.Y = _bgY;
        if (_rebuild)
        {
            var battleDeck = new BattleDeck(_deck);
            _paletteBase.Clear();
            _display = new ComicDeckDisp(_game.Platform.Assets, battleDeck, CommonInfo.SeriesCode, deckMake: true);
            _deckObjs = new Stage();
            var objs = new ComicDeckDispObjs(_game.Platform.Assets, _deckObjs, _deck, battleDeck, _abilities,
                _game.Tables!.ReadRange(0x02092E34, 8), _game.Tables.ReadRange(0x02092E3C, 8), 0x60);
            _deckObjNode = objs.Node;
            _rebuild = false;
        }
        if (_display is { } display)
        {
            foreach (var a in display.Arts)
            {
                var tex = a.Bank.Texture;
                if (!_paletteBase.TryGetValue(a.Koma.Node, out var saved)) { saved = tex.Palette555.ToArray(); _paletteBase[a.Koma.Node] = saved; }
                bool dim = _dimOn && !Lit(a.Koma.Node);
                for (int i = 1; i < saved.Length; i++)
                {
                    int c = saved[i];
                    tex.Palette555[i] = dim ? (ushort)((c & 0x8000) | Scale(c & 31) | Scale((c >> 5) & 31) << 5 | Scale((c >> 10) & 31) << 10) : saved[i];
                }
                tex.Refresh();
            }
            display.Draw(screen, _bgY);
        }
        if (!_objsHidden)
        {
            _deckObjs?.Update();
            _deckObjNode?.SetPixelPosition(0, _bgY);
            _deckObjs?.Draw(screen);
        }
        DrawHeld(screen);
        for (int i = 0; i < 6; i++)
            if (_stockSprites[i] is { } s) { var (x, y) = Abs(_reserve[i + 1]); s.X = x; s.Y = y; s.Draw(screen); }
        foreach (var w in _all)
        {
            if (w.Sprite is not { } s || !w.G.Visible) continue;
            var (x, y) = Abs(w);                                               // the tools' sprites reach 16 px left of their group at x = 256
            s.X = x; s.Y = y; s.Draw(screen);
        }
        if (_selectVisible) { var (x, y) = Abs(_tool[3]); _selectSprite.X = x; _selectSprite.Y = y; _selectSprite.Draw(screen); }
        if (_seal.Visible)
        {
            _sealPanel.X = _seal.X; _sealPanel.Y = _seal.Y; _sealPanel.Draw(screen);
            if (_extraSeals) KomaSealArt.ExtendPanel(screen, _seal.X, _seal.Y);
            for (int i = 0; i < (_extraSeals ? _sealW.Length : 3); i++)
            {
                var (x, y) = Abs(_sealW[i]);
                _sealSprites[i].X = x;
                _sealSprites[i].Y = y;
                _sealSprites[i].Draw(screen);
            }
        }
        if (_dir.Visible)
            for (int i = 0; i < 4; i++)
                if (_dirEnabled[i]) { var (x, y) = Abs(_dirW[i]); _dirSprites[i].X = x; _dirSprites[i].Y = y; _dirSprites[i].Draw(screen); }
        if (_skinOn is not null && Leaf is { } sl && Skinned(sl.G))
        {
            _skin.X = _skinX - 4;
            _skin.Y = _skinY + (sl.G == _grid ? _bgY : 0);
            _skin.Draw(screen);
        }
        if (_heldStockVisible) { _heldStock.X = _skinX; _heldStock.Y = _skinY + _bgY; _heldStock.Draw(screen); }
        if (_sealCursorVisible)
        {
            var stamp = _sealSel >= 3 ? _comboCursor! : _sealCursor;
            stamp.X = _skinX - 4; stamp.Y = _skinY - 4;
            stamp.Draw(screen);
        }
        if (_flashVisible) _flash.Draw(screen);
        if (_wordsVisible)
        {
            _editWords.DrawWrappedAt(screen, _wordsX, _wordsY, 0, IScreen.Height);
            if (_balloonVisible) { _balloon.Y = _wordsY; _balloon.Draw(screen); }
            if (_noticeTexts) for (int i = 0; i < _lines.Length; i++) _lines[i].Draw(screen, _wordsX + 8, _wordsY + 5 + 16 * i);
            if (_confirmText && _lines.Length > 0) _lines[0].Draw(screen, _wordsX + 24, _wordsY + _confirmTextY);
        }
    }

    private int Scale(int v) => v * _dimLevel / 8;

    /// <summary>The held koma's display (FUN_0214CF50) on the skin at (grab·48 − 27) (FUN_0215A984 / FUN_0214CE0C).</summary>
    private void DrawHeld(IScreen screen)
    {
        if (_held is not { } k || !_heldDispVisible) return;
        if (_previewId != k.Id)
        {
            _previewRaw = _res.Read(ComicDeckDisp.ArtPath(k, CommonInfo.SeriesCode));
            _previewBank = new DstxBank(_previewRaw);
            _previewId = k.Id;
        }
        var shape = _shapes.For(k).Cells;
        int block = 0;
        int ox = _skinX + _grabX * 48 - 27, oy = _skinY + _grabY * 48 - 27 + _bgY;
        for (int i = 0; i < 20 && block < _previewBank!.Blocks.Count; i++)
        {
            if (shape[i] == 0) continue;
            DstxBgBlock.Draw(screen, _previewBank, block, DstxBgBlock.ReadEntry(_previewRaw!, block),
                ox + 48 * (i % 5), oy + 48 * (i / 5), _previewBank.Texture.Palette);
            block++;
        }
    }
}

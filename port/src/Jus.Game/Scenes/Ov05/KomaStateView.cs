using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov02;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// The top-screen part of KomaState_Create (ov05 0x021546C8), shared by DeckMake mode 0 and KomaBook
/// mode 2. The background uses edit_bg and the page of the affine state map chosen by FUN_021556D8.
/// Page 5 uses the deck's ComicDeckDisp (FUN_0207907C, manager +0x18E4 = 1) with the briefly visible
/// name plate (0x02155458 / 0x021554D0 / 0x0215550C).
/// <para>The five koma pages are the table 0x0216D60C {create, show, hide, used}; FUN_021556D8 calls the page's show function
/// (or the one it left in +0x3A8) once a frame until it returns 1, so three pages take two frames: 0 the summary
/// (FUN_0215587C; FUN_02156004, then the gauges and the face FUN_02156578), 1 the moves (FUN_02156F04; FUN_02157188), 2 the
/// series' explanation (FUN_02157554; FUN_021575CC, then FUN_0215765C), 3 the partners (FUN_021576DC; FUN_021577B0), 4 the
/// koma and its character (FUN_021578DC; FUN_02157968, then FUN_02157A7C). Texts, sprites and bars are on the 3D layer
/// (0x0203B404, BG0, priority 1), the koma (DrawPrio 0x9F) and the character (0x1F) are OBJ (0x0203B3E4).</para>
/// <para>Screen changes: created again after KomaHelp the page fades in (FUN_02073EF0(6), FUN_0215508C), before it it fades out
/// (FUN_0215502C, FUN_021550E0). When KomaEdit opens (FUN_02154F78(state, 0)) the deck's BG1 / BG2 and the six reserve
/// marks come to the front (FUN_021553B4(0, 0x1F)) and slide down 48 px a frame to 192 (FUN_021551E8) over the new page, as
/// KomaEdit's own slide down on the other screen; closing it slides them up again over the old page (FUN_02155100). Both
/// maps are 32 x 32 tiles and no window is set, so the hardware repeats them after 256 lines.</para>
/// </summary>
internal sealed class KomaStateView
{
    private readonly JusGame _game;
    private readonly ComicDeck _deck;
    private readonly KomaShapes _shapes;
    private readonly KomaText _names;
    private readonly AlftFont _font;
    private int _mode;
    private readonly byte[] _battle,_support,_battleText,_supportText,_abilityText;
    /// <summary>The page's nodes on the 3D layer, back to front (higher DrawPrio first, equal ones in the order shown).</summary>
    private readonly List<(int Prio, Action<IScreen> Draw)> _items = [];
    private readonly AlftFont _smallFont;                                      // +0x3DC font/js8font.aft (+0x3D8 = jskfont)
    private byte[]? _deckSnapshot;
    private BattleDeck? _statusDeck;
    private readonly BattleChrBTable _chrB;
    private readonly BattleAbilityTable _abilities;
    private readonly DsigImage _hudTexture;
    private readonly byte[] _offsets;
    public (int Base,int Effective,int SP,int FaceMotion)? Status {get;private set;}
    private readonly byte[] _layout;                                           // 0x0216D5D8
    private readonly ResourceManager _res;
    private readonly TileBackground _editBg, _stateBg;
    private Stage _deckObjects = new();
    private ComicDeckDisp? _panels;
    private readonly TextCanvas? _deckName;
    private readonly SpriteActor? _namePlate;
    private readonly List<SpriteActor> _detailSprites = [];
    private readonly Dictionary<int, (DstxBank Bank, AlmtMotionSet Motions)> _banks = [];
    private Func<bool>? _show;                                                 // +0x3A8
    private ResourceManager? _charaRes;                                        // +0x3D4 chr/ChrArc.aar
    private Ov06CharaSprite? _chara;                                           // +0x3B4
    private DstxBank? _selectedBank;
    private byte[]? _selectedRaw;
    private byte[]? _selectedShape;
    private KomaRecord? _selected;                                             // +0x3C4, or the node's koma (FUN_02155824)
    private DeckNode? _node;                                                   // +0x3C8
    private int _index, _plateFrame, _plateX;
    private bool _plateVisible, _dirty = true;
    private enum Change { None, FadeIn, FadeOut, Down, DownEnd, Up, UpEnd }
    private Change _change;
    private int _deckY;                                                        // +0x410's y
    private bool _deckFront;                                                   // FUN_021553B4: BG1 / BG2 priority 0, else 3
    private Widget? _deckNode;
    private readonly DsSurface _deckLayer = new();
    private readonly SpriteActor?[] _stock = new SpriteActor?[6];              // +0x41C
    private readonly bool[] _stockShown = new bool[6];

    /// <summary>+0x469 (FUN_02155024 / FUN_0215505C): the screen change is over.</summary>
    public bool Ready { get; private set; }
    /// <summary>The deck's y (0 on the page, 192 while KomaEdit has it).</summary>
    public int DeckY => _deckY;

    public int Page { get; private set; }

    /// <summary>The character of page 4, or null.</summary>
    public int? CharaMotion => _chara?.MotionId;

    public KomaStateView(JusGame game, ComicDeck deck, KomaShapes shapes, KomaText names, AlftFont font, int mode, bool fade = false)
    {
        _game = game;
        _deck = deck;
        _shapes = shapes;
        _names = names;
        _font = font;
        _mode = mode;
        _layout = game.Tables?.ReadOv05(0x0216D5D8, 0x34)??throw new InvalidDataException("ov05 0x0216D5D8 not exported (re-run jus extract)");
        var assets=game.Platform.Assets;
        _battle=assets.Read("bin/chr_b.bin");_chrB=new(_battle);_abilities=BattleAbilityTable.Load(assets);
        _offsets=(game.Tables??throw new InvalidDataException("KomaState needs the JUS tables (re-run jus extract)")).ReadRange(0x02092E34,8);_support=assets.Read("bin/chr_s.bin");
        _battleText=assets.Read("bin/chr_b_t.bin");_supportText=assets.Read("bin/chr_s_t.bin");_abilityText=assets.Read("bin/ability_t.bin");
        _res = new ResourceManager(game.Platform.Assets);
        _res.Mount("deckmake/deckmake.aar");
        _editBg = LoadBg("edit_bg");
        _stateBg = LoadBg("state");
        _res.Mount("deckmake/state_obj.aar");
        _res.Mount("deckmake/state_koma1.aar");
        _res.Mount("Common/title_icon_3d.aar");
        _res.Mount("koma/koma.aar");
        _res.Mount("bin/InfoDeck.aar");
        _res.Mount("battle/win_bt00.aar");_hudTexture=new DsigImage(_res.Read(0x5F0000,(byte)'B'));
        _res.Mount("battle/ChrWin.aar");
        _smallFont = AlftFont.Load(assets, "font/js8font.aft");

        if (mode != 2)
        {
            _res.Mount("deckmake/state_name.aar");
            _res.Mount("deckmake/list_koma1.aar");                             // 0x0216FA14
            for (int i = 0; i < 6; i++) _stock[i] = Actor(0x810000, 0x810000, 0xF8, i * 0x10 + 0x68);
            _namePlate = Actor(0x830200, 0x830200, 0x80, 0);
            _deckName = new TextCanvas(font, IScreen.Width, 16);
            _deckName.Print(deck.Name);
            RefreshDeck();
        }

        FirstPage(mode);
        if (fade)
        {
            if (mode == 1) _deckY = 192;                                     // +0x410 to 0xC0000
            game.Fade2.Start(6, 0);                                          // FUN_02073EF0(6, 0), task FUN_0215508C
            _change = Change.FadeIn;
        }
    }

    /// <summary>FUN_02154EDC.</summary>
    private void FirstPage(int mode)
    {
        _mode = mode;
        _index = _layout[mode];
        NextPage();
    }

    /// <summary>FUN_02154F78(state, back): mode 1 while KomaEdit is open, 0 for the list. The new page appears at once
    /// behind the sliding deck; the old one stays until the deck is back.</summary>
    public void SetMode(int mode)
    {
        _deckFront = true;                                                   // FUN_021553B4(state, 0, 0x1F)
        if (mode == 1) { FirstPage(1); _plateVisible = false; _change = Change.Down; }
        else _change = Change.Up;
        Ready = false;
        _game.Fade2.Reset();                                                 // FUN_02073778
    }

    /// <summary>FUN_0215502C.</summary>
    public void Close()
    {
        Ready = false;
        _change = Change.FadeOut;
        _game.Fade2.Start(7, 0);
    }

    /// <summary>FUN_02155310: the reserve marks, motion 0x810000 + s8 0x0216D5DC[group] + index.</summary>
    public void SetStock(IReadOnlyList<int> stock)
    {
        for (int i = 0; i < 6; i++)
        {
            _stockShown[i] = false;
            if (stock[i] < 0 || _stock[i] is not { } mark || _deck.Komas.Get(stock[i]) is not { } k) continue;
            _stockShown[i] = true;
            mark.SetMotion(0x810000 + (sbyte)_layout[4 + k.ShapeGroup] + k.ShapeIndex);
        }
    }

    private void StepChange()
    {
        switch (_change)
        {
            case Change.FadeIn: if (_game.Fade2.Step()) _change = Change.None; break;        // FUN_0215508C
            case Change.FadeOut: if (_game.Fade2.Step()) Ready = true; break;                // FUN_021550E0
            case Change.Down:                                                                // FUN_021551E8
                _deckY += 48;
                if (_deckY > 192) { _deckY = 192; _change = Change.DownEnd; }
                break;
            case Change.Up:                                                                  // FUN_02155100
                _deckY -= 48;
                if (_deckY >= 0) break;
                _deckY = 0;
                FirstPage(0);
                _plateVisible = false;                                                       // FUN_021556D8(state, 0)
                _change = Change.UpEnd;
                break;
            case Change.DownEnd or Change.UpEnd:                                             // FUN_02155274 / FUN_021551A0
                Ready = true;
                _deckFront = false;                                                          // FUN_021553B4(state, 3, 0xDF)
                _change = Change.None;
                break;
        }
    }
    private int _sealRevision;
    public void RefreshDeck()
    {
        var record=new byte[ComicDeck.RecordSize];_deck.Store(record);
        if(_deckSnapshot is not null&&_sealRevision == _deck.Seals.Revision&&record.SequenceEqual(_deckSnapshot))return;
        _sealRevision = _deck.Seals.Revision;
        _deckSnapshot=record;
        var battleDeck=new BattleDeck(_deck);_statusDeck=battleDeck;
        var tables=_game.Tables;
        battleDeck.InitBattleHp(_chrB,k=>tables?.BattleWalkSpeeds is {} ws&&tables.BattleJumpSpeeds is {} js?
            new BattleCharaParams(_chrB,_abilities,k.Character,k.Node.Koma.ShapeGroup,ws,js):null,_offsets);
        var help=BattleHelpKoma.Collect(battleDeck,_abilities,_offsets);help.ApplyHp();
        battleDeck.GaugeLevelMax=Math.Clamp(battleDeck.GaugeLevelMax+help.LimitAdds,0,16);
        if(tables is null)return;
        _deckObjects=new Stage();
        _panels=new ComicDeckDisp(_game.Platform.Assets,battleDeck,SeriesCode,deckMake:true);
        var objs=new ComicDeckDispObjs(_game.Platform.Assets,_deckObjects,_deck,battleDeck,
            BattleAbilityTable.Load(_game.Platform.Assets),tables.ReadRange(0x02092E34,8),
            tables.ReadRange(0x02092E3C,8),0xE0,_game.Platform.Log);
        _deckNode=objs.Node;
    }
    private TileBackground LoadBg(string name) =>
        new(DsigImage.Load(_res, $"deckmake/{name}.dig"), AltmMap.Load(_res, $"deckmake/{name}.atm"));

    private string? SeriesCode(int id) =>
        _game.Tables is { } tables && (uint)id < (uint)tables.SeriesCodes.Length ? tables.SeriesCodes[id] : null;

    private SpriteActor Actor(int bankId, int motion, int x, int y) => new(
        new DstxBank(_res.Read(bankId, (byte)'@'),id=>_res.Read(id,(byte)'B')), new AlmtMotionSet(_res.Read(bankId, (byte)'A')), motion)
        { X = x, Y = y };

    public void NextPage()
    {
        // The preceding index is the prior page, and +0x45A selects the next on each Y press.
        _index = _index == _layout[_mode] ? 0 : _index + 1;
        Page = _layout[0xC + _mode * 5 + _index];                              // FUN_02154EFC, 0x0216D5E4
        StartPlate();
        _dirty = true;
    }

    private void StartPlate()
    {
        _plateVisible = Page == 5;
        _plateFrame = _plateX = 0;
    }

    /// <summary>FUN_02155064(state, record, node, force): a koma of the list or the reserve, or a koma placed in the deck
    /// (then the page also shows its HP in the deck).</summary>
    public void Select(KomaRecord? record, DeckNode? node = null, bool force = false)
    {
        record ??= node?.Koma;                                                 // FUN_02155824
        if (_selected == record && _node == node && !force) return;
        _selected = record;
        _node = node;
        _dirty = true;                                                         // +0x468
    }

    public void Update()
    {
        StepChange();
        foreach (var s in _stock) s?.Update();
        if (_dirty)
        {
            _dirty = false;
            _show = Page switch                                                // 0x0216D610 + page * 0x10
            {
                0 => ShowSummary, 1 => ShowMoves, 2 => ShowExplanation, 3 => ShowPartners, 4 => ShowKoma,
                _ => () => { Clear(); return true; }                           // page 5 shows only the deck: FUN_021556D8 hides the old page
            };
            if (Page != 4) HideKoma();
        }
        if (_show is { } show && show() && _show == show) _show = null;
        if (_plateVisible && ++_plateFrame > 0x3D)
        {
            _plateX -= 4;                                                      // FUN_0215550C
            _plateVisible = _plateX >= -0x20;
        }
        _namePlate?.Update();
        _deckObjects.Update();
        foreach (var actor in _detailSprites) actor.Update();
        _chara?.Update();
    }

    private void Clear()
    {
        _detailSprites.Clear();
        _items.Clear();
        Status = null;
    }

    private void Add(int prio, Action<IScreen> draw)
    {
        int i = _items.Count;
        while (i > 0 && _items[i - 1].Prio < prio) i--;
        _items.Insert(i, (prio, draw));
    }

    /// <summary>FUN_0215E2D4: a sprite on the 3D display.</summary>
    private void Sprite(int bank, int motion, int x, int y, int prio = 0x80)
    {
        if (!_banks.TryGetValue(bank, out var b))
            _banks[bank] = b = (new DstxBank(_res.Read(bank, (byte)'@'), id => _res.Read(id, (byte)'B')), new AlmtMotionSet(_res.Read(bank, (byte)'A')));
        var sprite = new SpriteActor(b.Bank, b.Motions, motion) { X = x, Y = y };
        _detailSprites.Add(sprite);
        Add(prio, sprite.Draw);
    }

    /// <summary>FUN_0215E660 and FUN_02155848: a text on the 3D display.</summary>
    private void Line(byte[] text, int x, int y, int palette = 6, bool small = false)
    {
        if (text.Length == 0) return;
        var canvas = new TextCanvas(small ? _smallFont : _font, IScreen.Width, 16) { PaletteIndex = palette };
        canvas.Print(text);
        Add(0x80, s => canvas.Draw(s, x, y));
    }

    private const int NoIcon = 0x1C;                                           // motion 0x83001C

    private byte[] Dash => OverlayText(0x0216FA10);
    private byte[] Name(KomaRecord k) => _names.NameBytes(k.Id);               // FUN_0214E030

    /// <summary>The string a pointer of ov05 points to.</summary>
    private byte[] OverlayText(uint pointer)
    {
        var p = _game.Tables!.ReadOv05(pointer, 4) ?? throw new InvalidDataException($"ov05 0x{pointer:X8} not exported (re-run jus extract)");
        return OverlayString(BinaryPrimitives.ReadUInt32LittleEndian(p));
    }

    private byte[] OverlayString(uint address)
    {
        for (int n = 0; ; n++)
        {
            var text = _game.Tables!.ReadOv05(address, n + 1) ?? throw new InvalidDataException($"ov05 0x{address:X8} not exported (re-run jus extract)");
            if (text[n] == 0) return text[..n];
        }
    }

    /// <summary>FUN_02156004: page 0's texts and icons; a battle koma's gauges follow on the next frame.</summary>
    private bool ShowSummary()
    {
        Clear();
        if (_selected is not { } k)
        {
            Sprite(0x830000, 0x83001C, 0x40, 0x48);
            Sprite(0x830000, 0x83001B, 0x79, 0x47);
            Sprite(0x830000, 0x83001C, 0xF2, 0x8E);
            Sprite(0x830000, 0x83001C, 0xF2, 0xAE);
            return true;
        }
        int special = NoIcon, other = NoIcon, size = k.ShapeGroup - 3;
        Line(Name(k), 0x18, 1);
        if (k.Kind == 0)
        {
            special = BattleIcon(k, 0);
            other = BattleIcon(k, 1);
            Line(BattleText(k, 0x54), 0x28, 0x58, 3);                                       // FUN_0214E190(k, 0) / (k, 1)
            Line(BattleText(k, 0x58), 0x28, 0x68, 3, small: true);
            for (int i = 0; i < 3; i++)
            {
                byte[] name = PartnerKnown(k, i) ? PartnerName(k, i) : OverlayText(0x0216FA0C);
                Line(name, 0xC4 - (name.Length >> 1) * 12 / 2, 0x41 + i * 0x10);            // FUN_02074294
            }
            for (int i = 0; i < 2; i++)
            {
                Line(BattleText(k, 4 + size * 0x10 + i * 4), 0x10, 0x80 + i * 0x20);        // FUN_0214E0A4(k, i)
                Line(BattleText(k, 0xC + size * 0x10 + i * 4), 0x10, 0x90 + i * 0x20, small: true);   // FUN_0214E10C
            }
        }
        else
        {
            if (k.Kind == 1)
            {
                special = SupportIcon(k);
                Line(SupportText(k, 4), 0x10, 0x80);                                        // FUN_0214E350
                Line(SupportText(k, 8), 0x10, 0x90, small: true);                           // FUN_0214E360
            }
            else Line(Dash, 0x10, 0x80);
            Line(Dash, 0x28, 0x58, 3);
            for (int i = 0; i < 3; i++) Line(Dash, 0xBE, 0x41 + i * 0x10);
            Line(Dash, 0x10, 0xA0);
        }
        Sprite(0xA00000, 0x9FFFFF + k.Series, 0x10, 8);
        Sprite(0x830000, 0x830013 + k.ShapeGroup, 0x33, 0x43);
        Sprite(0x830100, 0x830100 + (sbyte)_layout[4 + k.ShapeGroup] + k.ShapeIndex, 0x40, 0x48);
        Sprite(0x830000, 0x830004 + k.Kind, 0x79, 0x47);
        Sprite(0x830000, 0x830000 + special, 0xF2, 0x8E);
        Sprite(0x830000, 0x830000 + other, 0xF2, 0xAE);
        _show = () => { if (k.Kind == 0) ShowGauge(k); return true; };                      // FUN_02156578
        return false;
    }

    /// <summary>FUN_0214E238: 0 below the 4-cell shapes.</summary>
    private int BattleIcon(KomaRecord k, int n) => k.ShapeGroup < 3 ? 0 : _battle[k.Character * 0x3C + (k.ShapeGroup - 3) * 4 + n + 0x12];
    /// <summary>FUN_0214E43C.</summary>
    private int SupportIcon(KomaRecord k) => k.ShapeGroup < 1 ? 0 : _support[k.Character * 0x14 + (k.ShapeGroup - 1) * 8];
    private byte[] BattleText(KomaRecord k, int offset) => Ptr(_battleText, k.Character * 0xD4 + offset);
    private byte[] SupportText(KomaRecord k, int offset) => Ptr(_supportText, k.Character * 0x24 + offset + (k.ShapeGroup - 1) * 8);

    public static int HpBarWidth(int hp)=>Math.Clamp(hp,64,256)*3/4;

    /// <summary>FUN_02156578: the koma's own HP, in white, and for a koma in the deck what the deck adds, in orange
    /// (0x0216FA54 = {1.0, 0.5, 0, 1.0}, static initializer 0x0216DBF4); the frame of its nature and the gauge's level limit;
    /// both HP values; the character's face, which lies behind them (DrawPrio 0x80). The bars' quads are FUN_0215587C's.</summary>
    private void ShowGauge(KomaRecord k)
    {
        int baseHp=Math.Clamp((int)_battle[k.Character*0x3c+(k.ShapeGroup-3)*4+0x10],64,256);           // FUN_0214E2D0
        var node=_node is null?null:_statusDeck?.Nodes.FirstOrDefault(n=>n.Node==_node);
        int effective=node is null?-1:Math.Clamp(node.MaxHp>>6,64,256);                                // node +0x16
        int sp=_statusDeck?.GaugeLevelMax??0;                                                          // deck +0x5CC
        int rank=k.HighNibble==3?_battle[k.Character*0x3c]:k.HighNibble;                               // FUN_0214E284, node +0x13
        int face=(k.HighNibble==3?0x5F1000:0x5F2000)+k.Character;                                      // FUN_02078CB8
        Status=(baseHp,effective,sp,face);
        int width=HpBarWidth(baseHp);
        BattleHudQuadWidget Quad(int x,int y,int colour=0x7FFF){var w=new BattleHudQuadWidget(_hudTexture,1){Colour=colour};w.SetPixelPosition(x,y);Add(0x7F,w.Draw);return w;}
        void Hp(int x,int w,int colour)
        {
            var q=Quad(x,0x19,colour);
            q.Add(-8,0,0,8,0x80,0,0x100,0x200);
            q.Add(0,0,w,9,0,0,0x80,0x240);
            q.Add(w,0,w+8,8,0x100,0,0x180,0x200);
        }
        Hp(0x16,width,0x7FFF);
        int extra=effective<0?0:HpBarWidth(effective)-width;
        if(extra>0)Hp(0x16+width,extra,0x01FF);
        int x=Math.Clamp(width,0x60,0xD0);
        void Digits(int label,int value)
        {
            Sprite(0x830000,label,x,0x28,0x7E);x+=8;
            foreach(char ch in value.ToString()){Sprite(0x830000,0x830008+ch-'0',x,0x28,0x7E);x+=8;}
        }
        Digits(0x830007,baseHp);
        if(effective>=0)Digits(0x830012,effective);
        var names=_game.Tables!.BattleCharaNames??throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");
        var archive=_res.Mount($"battle/chr/{names[k.Character].Name}{(k.HighNibble==3?"":"_b")}.aar");
        try{Sprite(face,face,3,0x18);}
        finally{_res.Unmount(archive);}
        Sprite(0x5F0000,0x5F001A+rank,3,0x18,0x7F);
        Sprite(0x5F0000,0x5F0006+sp,3,0x18,0x7F);
        var gauge=Quad(0x1E,0x22);
        gauge.Add(-8,0,0,7,0x80,0x200,0x100,0x400);
        gauge.Add(0,0,0x3A,7,0x100,0x200,0x180,0x400);
        gauge.Add(0x3A,0,0x42,7,0x400,0x200,0x480,0x400);
    }

    private static byte[] Ptr(byte[] bytes,int p)
    {
        if(p<0||p+4>bytes.Length)return [];
        int o=p+BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(p));
        if(o<0||o>=bytes.Length)return [];
        int end=Array.IndexOf(bytes,(byte)0,o);return end<0?[]:bytes.AsSpan(o,end-o).ToArray();
    }

    /// <summary>FUN_0215654C: the partner's bit in the save's three sets (0x020B0D48).</summary>
    private bool PartnerKnown(KomaRecord k, int i) =>
        (_game.Globals.Save.Image.Data[0xA90 + i * 12 + k.Character / 8] & 1 << k.Character % 8) != 0;

    /// <summary>FUN_0214E05C(FUN_0214E318(k, i)).</summary>
    private byte[] PartnerName(KomaRecord k, int i) =>
        _names.NameBytes(BinaryPrimitives.ReadUInt16LittleEndian(_battleText.AsSpan(k.Character * 0xD4 + 0xCC + i * 2)));

    /// <summary>FUN_02157188: page 1.</summary>
    private bool ShowMoves()
    {
        Clear();
        int special = NoIcon, other = NoIcon;
        if (_selected is { } k)
        {
            Sprite(0xA00000, 0x9FFFFF + k.Series, 0x10, 8);
            Line(Name(k), 0x18, 1);
            int size = k.ShapeGroup - 3;
            switch (k.Kind)
            {
                case 0:
                    special = BattleIcon(k, 0);
                    other = BattleIcon(k, 1);
                    Line(BattleText(k, 0x54), 0x10, 0x19, 7);
                    Line(BattleText(k, 0x5C), 0x10, 0x29);
                    Line(BattleText(k, 0x60), 0x10, 0x39);
                    for (int i = 0; i < 2; i++)
                    {
                        Line(BattleText(k, 4 + size * 0x10 + i * 4), 0x10, 0x59 + i * 0x30, 7);
                        Line(BattleText(k, 0x64 + size * 0x10 + i * 8), 0x10, 0x69 + i * 0x30);        // FUN_0214E11C
                        Line(BattleText(k, 0x68 + size * 0x10 + i * 8), 0x10, 0x78 + i * 0x30);
                    }
                    break;
                case 1:
                    special = SupportIcon(k);
                    Line(SupportText(k, 4), 0x10, 0x59, 7);
                    Line(SupportText(k, 0x14), 0x10, 0x69);                                            // FUN_0214E3D4
                    Line(SupportText(k, 0x18), 0x10, 0x78);
                    Line(Dash, 0x10, 0x19, 7);
                    Line(Dash, 0x10, 0x89, 7);
                    break;
                case 2:
                    Line([.. OverlayString(0x0216FC28), .. Ptr(_abilityText, k.Character * 12)], 0x10, 0x19, 7);   // FUN_0214E518
                    Line(Ptr(_abilityText, k.Character * 12 + 4), 0x10, 0x29);                         // FUN_0214E554
                    Line(Ptr(_abilityText, k.Character * 12 + 8), 0x10, 0x39);
                    Line(Dash, 0x10, 0x59, 7);
                    Line(Dash, 0x10, 0x89, 7);
                    break;
            }
        }
        Sprite(0x830000, 0x830000 + special, 0xEE, 0x61);
        Sprite(0x830000, 0x830000 + other, 0xEE, 0x91);
        return true;
    }

    /// <summary>FUN_021575CC: page 2; the series' texts are opened here and shown on the next frame (FUN_0215765C).</summary>
    private bool ShowExplanation()
    {
        Clear();
        if (_selected is not { } k) return true;
        _show = () =>
        {
            if (SeriesCode(k.Series) is not { } code) return true;
            byte[] bytes = _res.Read($"bin/deck/{code}.bin");
            for (int i = 0; i < 9; i++) Line(Ptr(bytes, k.Number * 0x28 + i * 4), 8, 0x21 + i * 0x10);  // FUN_0215F400
            return true;
        };
        return false;
    }

    /// <summary>FUN_021577B0: page 3.</summary>
    private bool ShowPartners()
    {
        Clear();
        if (_selected is not { } k) return true;
        for (int i = 0; i < 3; i++)
        {
            if (k.Kind != 0) { Line(Dash, 8, 0x19 + i * 0x38, 1); continue; }
            if (!PartnerKnown(k, i)) { Line(OverlayText(0x0216FA0C), 8, 0x19 + i * 0x38, 1); continue; }
            Line(PartnerName(k, i), 8, 0x19 + i * 0x38, 1);
            Line(BattleText(k, 0xB4 + i * 8), 8, 0x29 + i * 0x38);                                     // FUN_0214E1E0
            Line(BattleText(k, 0xB8 + i * 8), 8, 0x39 + i * 0x38);
        }
        return true;
    }

    /// <summary>FUN_02157968: page 4, a battle koma's character (CharaData_Create with motion base + 0, FUN_02157B4C, at (0xC0,
    /// 0xB8), DrawPrio 0x1F, facing as its cells are: FUN_0207506C is not called); the koma on the next frame
    /// (FUN_02157A7C). No CommonEffect_Init runs in this overlay, so the character's effect nodes make nothing.</summary>
    private bool ShowKoma()
    {
        Clear();
        HideKoma();
        if (_selected is { Kind: 0 } battle) LoadChara(battle.Character);
        _show = () =>
        {
            if (_selected is not { } k || SeriesCode(k.Series) is null) return true;
            _selectedRaw = _res.Read(ComicDeckDisp.ArtPath(k, SeriesCode));
            _selectedBank = new DstxBank(_selectedRaw);
            _selectedShape = _shapes.For(k).Cells;
            return true;
        };
        return false;
    }

    /// <summary>FUN_0214CFBC and FUN_02157BA8, or FUN_02157B1C when the page is left.</summary>
    private void HideKoma()
    {
        _selectedBank = null;
        _chara = null;
    }

    /// <summary>FUN_02074728: "chr/" + name + ".aar" and "c.aar", closed again with the character (FUN_02074608).</summary>
    private void LoadChara(int character)
    {
        var names = _game.Tables!.BattleCharaNames ?? throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");
        if (_charaRes is null)
        {
            _charaRes = new ResourceManager(_game.Platform.Assets);
            _charaRes.Mount("chr/ChrArc.aar");
        }
        var res = _charaRes;
        var archive = res.Mount($"chr/{names[character].Name}.aar");
        var texture = res.Mount($"chr/{names[character].Name}c.aar");
        try
        {
            int id = (int)(names[character].Base & 0xFFFF00);
            _chara = new Ov06CharaSprite(new DstxBank(res.Read(id, (byte)'@'), t => res.Read(t, (byte)'B')), new AlmtMotionSet(res.Read(id, (byte)'A')), id);
        }
        finally { res.Unmount(texture); res.Unmount(archive); }
    }

    public void Draw(IScreen screen)
    {
        screen.Clear(0xFF000000);                                              // Display backdrop 0x8000.
        if (!_deckFront) DrawDeck(screen);                                    // BG2 / BG1, priority 3
        _deckNode?.SetPixelPosition(0, _deckY);
        _deckObjects.Draw(screen);                                            // OBJ, DrawPrio 0xE0 (priority 3)
        if (!_deckFront) DrawStock(screen);                                   // DrawPrio 0xDF
        if (_plateVisible && _namePlate is not null)
        {
            _namePlate.X = 0x80 + _plateX;
            _namePlate.Draw(screen);                                          // OBJ, DrawPrio 0xDF, its text 0xDE
            _deckName?.Draw(screen, 8 + _plateX, 0);
        }
        int origin = 0x1C + Page * 4;
        int x = BinaryPrimitives.ReadInt16LittleEndian(_layout.AsSpan(origin));
        int y = BinaryPrimitives.ReadInt16LittleEndian(_layout.AsSpan(origin + 2));
        _stateBg.DrawAt(screen, -x, -y);                                      // BG3, priority 2
        DrawSelectedKoma(screen);                                             // OBJ, DrawPrio 0x9F (priority 2)
        foreach (var (_, draw) in _items) draw(screen);                       // BG0 (3D), priority 1
        _chara?.Draw(screen, 0xC0, 0xB8);                                     // OBJ, DrawPrio 0x1F (priority 0)
        if (_deckFront) { DrawDeck(screen); DrawStock(screen); }                // priority 0, DrawPrio 0x1F
    }

    private void DrawDeck(IScreen screen)
    {
        _editBg.DrawWrappedAt(screen, 0, _deckY, 0, IScreen.Height);
        if (_panels is null) return;
        if (_deckY == 0) { _panels.Draw(screen); return; }
        _deckLayer.Clear(0);
        _panels.Draw(_deckLayer);
        Span<short> cols = stackalloc short[IScreen.Width], rows = stackalloc short[IScreen.Height];
        for (int x = 0; x < cols.Length; x++) cols[x] = (short)x;
        for (int y = 0; y < rows.Length; y++)
        {
            int row = (y - _deckY) & 0xFF;
            rows[y] = (short)(row < IScreen.Height ? row : -1);               // the map's rows below the deck are empty
        }
        Gfx.Merge(screen, _deckLayer, 0, cols, 0, rows);
    }

    private void DrawStock(IScreen screen)
    {
        for (int i = 0; i < 6; i++)
            if (_stockShown[i] && _stock[i] is { } s) { s.Y = i * 0x10 + 0x68 + _deckY; s.Draw(screen); }
    }

    private void DrawSelectedKoma(IScreen screen)
    {
        if (_selectedBank is null || _selectedRaw is null || _selectedShape is null) return;
        // FUN_02157A7C: the first panel (the shape's first cell, FUN_0214D064) goes to x = 48 × the column of the anchor
        // cell (value 1, FUN_0214D500) + 8, y = 0; the other panels are its children.
        int first = Array.FindIndex(_selectedShape, c => c != 0);
        int x = Math.Max(0, Array.IndexOf(_selectedShape, (byte)1)) % 5 * ComicDeckDisp.CellSize + 8;
        int bounds = 0;
        for (int i = 0; i < _selectedShape.Length && bounds < 8 && bounds < _selectedBank.Blocks.Count; i++)
        {
            if (_selectedShape[i] == 0) continue;
            DstxBgBlock.Draw(screen, _selectedBank, bounds, DstxBgBlock.ReadEntry(_selectedRaw, bounds),
                x + (i % 5 - first % 5) * ComicDeckDisp.CellSize, (i / 5 - first / 5) * ComicDeckDisp.CellSize, _selectedBank.Texture.Palette);
            bounds++;
        }
    }
}

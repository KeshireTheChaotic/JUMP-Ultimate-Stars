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
/// name plate (0x02155458 / 0x021554D0 / 0x0215550C). Page 4 uses the selected koma's DSTX blocks
/// (0x021578DC / 0x02157A7C / 0x0214D064). The status text, character preview, and detail-page
/// content are only partially translated.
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
    private readonly List<(TextCanvas Canvas,int X,int Y)> _lines=[];
    private byte[]? _deckSnapshot;
    private BattleDeck? _statusDeck;
    private readonly List<BattleHudQuadWidget> _gauges=[];
    private readonly BattleChrBTable _chrB;
    private readonly BattleAbilityTable _abilities;
    private readonly DsigImage _hudTexture;
    private readonly AlarArchive _faceArchive;
    private readonly byte[] _offsets;
    public (int Base,int Effective,int SP,int FaceMotion)? Status {get;private set;}
    private readonly byte[]? _layout;
    private readonly ResourceManager _res;
    private readonly TileBackground _editBg, _stateBg;
    private Stage _deckObjects = new();
    private ComicDeckDisp? _panels;
    private readonly TextCanvas? _deckName;
    private readonly SpriteActor? _namePlate;
    private readonly List<SpriteActor> _detailSprites = [];
    private TextCanvas? _detailName;
    private DstxBank? _selectedBank;
    private byte[]? _selectedRaw;
    private byte[]? _selectedShape;
    private KomaRecord? _selected;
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
        _faceArchive=_res.Mount("battle/ChrWin.aar");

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

        if (_layout is null)
        {
            game.Platform.Log("KomaState: page table 0x0216D5D8 missing. Re-run jus extract.");
            Page = mode == 0 ? 5 : 4;                                        // Initial pages, FUN_02154EDC.
            StartPlate();
        }
        else
        {
            FirstPage(mode);
        }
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
        _index = _layout![mode];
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
            mark.SetMotion(0x810000 + (sbyte)_layout![4 + k.ShapeGroup] + k.ShapeIndex);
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
    public void RefreshDeck()
    {
        var record=new byte[ComicDeck.RecordSize];_deck.Store(record);
        if(_deckSnapshot is not null&&record.SequenceEqual(_deckSnapshot))return;
        _deckSnapshot=record;
        var battleDeck=new BattleDeck(_deck);_statusDeck=battleDeck;
        var tables=_game.Tables;
        battleDeck.InitBattleHp(_chrB,k=>tables?.BattleWalkSpeeds is {} ws&&tables.BattleJumpSpeeds is {} js?
            new BattleCharaParams(_chrB,_abilities,k.Character,k.Node.Koma.ShapeGroup,ws,js):null,_offsets);
        var help=BattleHelpKoma.Collect(battleDeck,_abilities,_offsets);help.ApplyHp();
        battleDeck.GaugeLevelMax=Math.Clamp(battleDeck.GaugeLevelMax+help.LimitAdds,0,16);
        _dirty=true;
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
        if (_layout is null) return;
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

    public void Select(KomaRecord? record)
    {
        if (_selected == record) return;
        _selected = record;                                                    // FUN_02155064
        _dirty = true;
    }

    public void Update()
    {
        StepChange();
        foreach (var s in _stock) s?.Update();
        if (_dirty)
        {
            _dirty = false;
            BuildPage();
        }
        if (_plateVisible && ++_plateFrame > 0x3D)
        {
            _plateX -= 4;                                                      // FUN_0215550C
            _plateVisible = _plateX >= -0x20;
        }
        _namePlate?.Update();
        _deckObjects.Update();
        foreach (var actor in _detailSprites) actor.Update();
    }

    private void BuildPage()
    {
        _detailSprites.Clear();_lines.Clear();_gauges.Clear();Status=null;
        _detailName = null;
        _selectedBank = null;
        if (Page == 4 && _selected is { } selected && SeriesCode(selected.Series) is not null)
        {
            _selectedRaw = _res.Read(ComicDeckDisp.ArtPath(selected, SeriesCode));
            _selectedBank = new DstxBank(_selectedRaw);
            _selectedShape = _shapes.For(selected).Cells;
        }
        if (Page == 0) BuildSummary();
        if (_selected is {} record)
        {
            if(Page==1)BuildMoveDetails(record);
            if(Page==2)BuildExplanation(record);
            if(Page==3)BuildRelationships(record);
        }
    }

    private void BuildSummary()
    {
        // FUN_0215587C places these widgets, then FUN_02156004 chooses their motions.
        if (_selected is not { } record || _layout is null)
        {
            _detailSprites.Add(Actor(0x830000, 0x83001C, 0x40, 0x48));
            _detailSprites.Add(Actor(0x830000, 0x83001B, 0x79, 0x47));
            _detailSprites.Add(Actor(0x830000, 0x83001C, 0xF2, 0x8E));
            _detailSprites.Add(Actor(0x830000, 0x83001C, 0xF2, 0xAE));
            return;
        }
        _detailSprites.Add(Actor(0xA00000, 0x9FFFFF + record.Series, 0x10, 8));
        _detailSprites.Add(Actor(0x830000, 0x830013 + record.ShapeGroup, 0x33, 0x43));
        _detailSprites.Add(Actor(0x830100, 0x830100 + _layout[4 + record.ShapeGroup] + record.ShapeIndex, 0x40, 0x48));
        _detailSprites.Add(Actor(0x830000, 0x830004 + record.Kind, 0x79, 0x47));
        int size=record.ShapeGroup-3,cb=record.Character*0xd4,cs=record.Character*0x24;
        int special=0x1c,other=0x1c;
        if(record.Kind==0)
        {
            BuildGauge(record);
            special=_battle[record.Character*0x3c+size*4+0x12];other=_battle[record.Character*0x3c+size*4+0x13];
            Line(Ptr(_battleText,cb+0x54),40,88,3);Line(Ptr(_battleText,cb+0x58),40,104,3);
            for(int i=0;i<3;i++)Line(PartnerName(record,i),152,65+16*i,6);
            for(int i=0;i<2;i++)
            {
                Line(Ptr(_battleText,cb+4+size*16+i*4),16,128+i*32,6);
                Line(Ptr(_battleText,cb+12+size*16+i*4),16,144+i*32,6);
            }
        }
        else if(record.Kind==1)
        {
            special=_support[record.Character*0x14+(record.ShapeGroup-1)*8];
            Line(Ptr(_supportText,cs+4+(record.ShapeGroup-1)*8),16,128,6);
            Line(Ptr(_supportText,cs+8+(record.ShapeGroup-1)*8),16,144,6);
        }
        _detailSprites.Add(Actor(0x830000,0x830000+special,242,142));
        _detailSprites.Add(Actor(0x830000,0x830000+other,242,174));

        _detailName = new TextCanvas(_font, IScreen.Width - 0x18, 16) { PaletteIndex = 6 };
        _detailName.Print(_names.NameBytes(record.Index));
    }

    // FUN_0215587C / 02156578: native UV quads at (22,25), (22+width,25), (30,34).
    public static int HpBarWidth(int hp)=>Math.Clamp(hp,64,256)*3/4;
    private void BuildGauge(KomaRecord k)
    {
        int baseHp=Math.Clamp((int)_battle[k.Character*0x3c+(k.ShapeGroup-3)*4+0x10],64,256);
        var node=_mode==1?_statusDeck?.Nodes.FirstOrDefault(n=>n.Node.Koma.Id==k.Id):null;
        int effective=node is null?-1:Math.Clamp(node.MaxHp>>6,64,256);
        int sp=_statusDeck?.GaugeLevelMax??0;
        int face=(k.HighNibble==3?0x5F1000:0x5F2000)+k.Character;
        Status=(baseHp,effective,sp,-1);
        int width=HpBarWidth(baseHp);
        BattleHudQuadWidget Quad(int x,int y){var w=new BattleHudQuadWidget(_hudTexture);w.SetPixelPosition(x,y);_gauges.Add(w);return w;}
        void Hp(int x,int w)
        {
            var q=Quad(x,25);
            q.Add(-8,0,0,8,0x80,0,0x100,0x200);
            q.Add(0,0,w,9,0,0,0x80,0x240);
            q.Add(w,0,w+8,8,0x100,0,0x180,0x200);
        }
        Hp(22,width);
        int extra=effective<0?0:HpBarWidth(effective)-width;
        if(extra>0)Hp(22+width,extra);
        var gauge=Quad(30,34);
        gauge.Add(-8,0,0,7,0x80,0x200,0x100,0x400);
        gauge.Add(0,0,58,7,0x100,0x200,0x180,0x400);
        gauge.Add(58,0,66,7,0x400,0x200,0x480,0x400);
        int rank=k.HighNibble==3?_battle[k.Character*0x3c]:k.HighNibble;
        _detailSprites.Add(Actor(0x5F0000,0x5F001A+rank,3,24));
        _detailSprites.Add(Actor(0x5F0000,0x5F0006+sp,3,24));
        int x=Math.Clamp(width,96,208);
        void Digits(int label,int value)
        {
            _detailSprites.Add(Actor(0x830000,label,x,40));x+=8;
            foreach(char ch in value.ToString()){_detailSprites.Add(Actor(0x830000,0x830008+ch-'0',x,40));x+=8;}
        }
        Digits(0x830007,baseHp);
        if(effective>=0)Digits(0x830012,effective);
        foreach(var e in _faceArchive.Entries)
        {
            if(e.Kind!=(byte)'G')continue;
            var archive=new AlarArchive(_faceArchive.Read(e));
            if(archive.Find(face,(byte)'@') is null)continue;
            var mounted=_res.Mount(e.Name);
            try{_detailSprites.Add(Actor(face,face,3,24));Status=(baseHp,effective,sp,face);}
            finally{_res.Unmount(mounted);}
            break;
        }
    }

    private static byte[] Ptr(byte[] bytes,int p)
    {
        if(p<0||p+4>bytes.Length)return [];
        int o=p+BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(p));
        if(o<0||o>=bytes.Length)return [];
        int end=Array.IndexOf(bytes,(byte)0,o);return end<0?[]:bytes.AsSpan(o,end-o).ToArray();
    }
    private void Line(byte[] text,int x,int y,int palette=6)
    {
        if(text.Length==0)return;
        var canvas=new TextCanvas(_font,Math.Max(8,256-x),16){PaletteIndex=palette};
        canvas.Print(text);_lines.Add((canvas,x,y));
    }
    private byte[] PartnerName(KomaRecord record,int index)
    {
        int o=record.Character*0xd4+0xcc+index*2;
        if(o+2>_battleText.Length)return [];
        int id=BinaryPrimitives.ReadUInt16LittleEndian(_battleText.AsSpan(o));
        // FUN_0215654C uses the three save-backed partner visibility bitsets.
        var raw=_game.Globals.Save.Image.Data;int bit=record.Character;
        if((raw[0xA90+index*12+bit/8]&(1<<(bit%8)))==0)return UnknownPartner();   // DAT_0216FA0C
        return _deck.Komas.Get(id) is {} partner?_names.NameBytes(partner.Id):[];
    }
    /// <summary>The string DAT_0216FA0C points to (FUN_02156004 shows it for a partner not yet met).</summary>
    private byte[] UnknownPartner()
    {
        var t=_game.Tables!;
        uint ptr=BinaryPrimitives.ReadUInt32LittleEndian(t.ReadOv05(0x0216FA0C,4)??throw new InvalidDataException("ov05 0x0216FA0C not exported (re-run jus extract)"));
        var text=t.ReadOv05(ptr,8)??throw new InvalidDataException($"ov05 0x{ptr:X8} not exported (re-run jus extract)");
        int end=Array.IndexOf(text,(byte)0);
        return text[..(end<0?text.Length:end)];
    }
    private void BuildMoveDetails(KomaRecord r)
    {
        _detailSprites.Add(Actor(0xA00000,0x9FFFFF+r.Series,16,8));Line(_names.NameBytes(r.Id),24,1);
        int b=r.Character*0xd4,sz=r.ShapeGroup-3,c=r.Character*0x24;
        int a=0x1c,d=0x1c;
        if(r.Kind==0)
        {
            a=_battle[r.Character*0x3c+sz*4+0x12];d=_battle[r.Character*0x3c+sz*4+0x13];
            Line(Ptr(_battleText,b+0x54),16,25,7);Line(Ptr(_battleText,b+0x5c),16,41);Line(Ptr(_battleText,b+0x60),16,57);
            for(int i=0;i<2;i++)
            {
                int y=89+i*48;
                Line(Ptr(_battleText,b+4+sz*16+i*4),16,y,7);
                Line(Ptr(_battleText,b+100+sz*16+i*8),16,y+16);
                Line(Ptr(_battleText,b+104+sz*16+i*8),16,y+31);
            }
        }
        else if(r.Kind==1)
        {
            a=_support[r.Character*0x14+(r.ShapeGroup-1)*8];
            Line(Ptr(_supportText,c+4+(r.ShapeGroup-1)*8),16,89,7);
            Line(Ptr(_supportText,c+0x14+(r.ShapeGroup-1)*8),16,105);
            Line(Ptr(_supportText,c+0x18+(r.ShapeGroup-1)*8),16,120);
        }
        else
        {
            Line(Ptr(_abilityText,r.Character*12),16,25,7);
            Line(Ptr(_abilityText,r.Character*12+4),16,41);
            Line(Ptr(_abilityText,r.Character*12+8),16,57);
        }
        _detailSprites.Add(Actor(0x830000,0x830000+a,238,97));
        _detailSprites.Add(Actor(0x830000,0x830000+d,238,145));
    }
    private void BuildExplanation(KomaRecord r)
    {
        string? code=SeriesCode(r.Series);if(code is null)return;
        byte[] bytes=_res.Read($"bin/deck/{code}.bin");
        for(int i=0;i<9;i++)Line(Ptr(bytes,r.Number*0x28+i*4),8,33+i*16);
    }
    private void BuildRelationships(KomaRecord r)
    {
        if(r.Kind!=0)return;
        for(int i=0;i<3;i++)
        {
            byte[] name=PartnerName(r,i);Line(name,8,25+i*56,1);
            if(name.Length>0&&name[0]!=0x81)
            {
                Line(Ptr(_battleText,r.Character*0xd4+0xb4+i*8),8,41+i*56);
                Line(Ptr(_battleText,r.Character*0xd4+0xb8+i*8),8,57+i*56);
            }
        }
    }

    public void Draw(IScreen screen)
    {
        screen.Clear(0xFF000000);                                              // Display backdrop 0x8000.
        if (!_deckFront) DrawDeck(screen);                                    // BG2 / BG1, priority 3
        _deckNode?.SetPixelPosition(0, _deckY);
        _deckObjects.Draw(screen);                                            // OBJ, DrawPrio 0xE0 (priority 3)
        if (!_deckFront) DrawStock(screen);                                   // DrawPrio 0xDF
        int origin = 0x1C + Page * 4;
        int x = _layout is null ? Page == 5 ? 256 : 0 : BinaryPrimitives.ReadInt16LittleEndian(_layout.AsSpan(origin));
        int y = _layout is null ? 192 : BinaryPrimitives.ReadInt16LittleEndian(_layout.AsSpan(origin + 2));
        _stateBg.DrawAt(screen, -x, -y);                                      // BG3, priority 2
        DrawSelectedKoma(screen);
        foreach(var gauge in _gauges)gauge.Draw(screen);
        foreach (var actor in _detailSprites) actor.Draw(screen);
        _detailName?.Draw(screen, 0x18, 1);
        foreach(var l in _lines)l.Canvas.Draw(screen,l.X,l.Y);
        if (_deckFront) { DrawDeck(screen); DrawStock(screen); }                // priority 0, DrawPrio 0x1F
        if (_plateVisible && _namePlate is not null)
        {
            _namePlate.X = 0x80 + _plateX;
            _namePlate.Draw(screen);
            _deckName?.Draw(screen, 8 + _plateX, 0);
        }
    }

    private void DrawDeck(IScreen screen)
    {
        _editBg.DrawWrappedAt(screen, 0, _deckY, 0, IScreen.Height);
        if (_panels is null) return;
        if (_deckY == 0) { _panels.Draw(screen); return; }
        _deckLayer.Clear(0);
        _panels.Draw(_deckLayer);
        for (int y = 0; y < IScreen.Height; y++)
        {
            int row = (y - _deckY) & 0xFF;
            if (row >= IScreen.Height) continue;                              // the map's rows below the deck are empty
            for (int x = 0; x < IScreen.Width; x++)
                if (_deckLayer.Pixels[row * IScreen.Width + x] is var c && c >> 24 != 0) screen.Pixels[y * IScreen.Width + x] = c;
        }
    }

    private void DrawStock(IScreen screen)
    {
        for (int i = 0; i < 6; i++)
            if (_stockShown[i] && _stock[i] is { } s) { s.Y = i * 0x10 + 0x68 + _deckY; s.Draw(screen); }
    }

    private void DrawSelectedKoma(IScreen screen)
    {
        if (_selectedBank is null || _selectedRaw is null || _selectedShape is null) return;
        // FUN_0214D500 returns the first-part column. FUN_02157A7C adds column × 48 + 8 to the
        // container's x. FUN_0214D064 uses successive graphics blocks on nonzero shape cells.
        int x = (Array.IndexOf(_selectedShape, (byte)1) % 5) * ComicDeckDisp.CellSize + 8;
        int bounds = 0;
        for (int i = 0; i < _selectedShape.Length && bounds < _selectedBank.Blocks.Count; i++)
        {
            if (_selectedShape[i] == 0) continue;
            DstxBgBlock.Draw(screen, _selectedBank, bounds, DstxBgBlock.ReadEntry(_selectedRaw, bounds),
                x + i % 5 * ComicDeckDisp.CellSize, i / 5 * ComicDeckDisp.CellSize, _selectedBank.Texture.Palette);
            bounds++;
        }
    }
}


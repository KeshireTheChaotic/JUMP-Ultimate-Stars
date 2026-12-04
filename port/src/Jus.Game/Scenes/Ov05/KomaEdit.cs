using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov02;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov05;

/// <summary>KomaEdit_Create 02157C04, grid press 02159FE4, held koma 0215A6A8,
/// reserve transfer 0215B0FC. Editable deck is owned by Scene9; stock is session-local.</summary>
public sealed class KomaEdit
{
    private readonly JusGame _game;
    private readonly BattleAbilityTable _abilities;
    private readonly BattleChrBTable _chrB;
    private readonly byte[] _chrText;
    private readonly AlftFont _noticeFont;
    private readonly Queue<(DeckNode Battle,DeckNode Partner,int Slot)> _newPartners=[];
    private (DeckNode Battle,DeckNode Partner,int Slot)? _partnerNotice;
    private SpriteActor? _partnerFlash;
    private int _partnerDelay;
    private TextCanvas[] _noticeLines=[];
    public bool PartnerNoticePending=>_partnerNotice.HasValue;
    public bool PartnerNoticeReady=>_partnerNotice.HasValue&&_partnerDelay==0&&_partnerFlash is null;
    private readonly TileBackground _editBg,_editWords;
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _editArt,_stockArt;
    private readonly int[] _stock=Enumerable.Repeat(-1,6).ToArray();
    private readonly Dictionary<int,int> _heldFlags=new();
    private static readonly (int X,int Y)[] Directions=[(0,1),(-1,0),(0,-1),(1,0)];
    private int _x,_y,_held=-1,_grabX,_grabY,_seal=-1,_panel,_selectedSeal,_stockIndex,_helpX,_helpY,_direction;
    private bool _helpDirection,_rebuild=true,_clearPending;
    private int _clearChoice=1;
    private readonly ResourceManager _resources;
    private int _previewId=-1;
    private byte[]? _previewRaw;
    private DstxBank? _previewBank;
    private ComicDeckDisp? _display;
    private readonly Dictionary<DeckNode,ushort[]> _paletteBase=[];
    private Stage? _deckObjs;
    public ComicDeck Deck{get;}
    public (int X,int Y) Cell=>(_x,_y);
    public int Held=>_held;
    public IReadOnlyList<int> Stock=>_stock;
    public bool DirectionPending=>_helpDirection;
    public int HelpDirection=>_direction+1;
    public int SelectedSeal=>_seal;
    public bool Finished{get;private set;}
    public bool HelpRequested{get;private set;}
    public bool PageRequested{get;private set;}
    public KomaRecord? Focused=>_held>=0?Deck.Komas.Get(_held):_x>=5?(_stockIndex>=0?Deck.Komas.Get(_stock[_stockIndex]):null):Deck.At(_x,_y)?.Koma;
    public KomaEdit(JusGame game,ComicDeck deck,KomaRecord? selected,(int X,int Y) cell)
    {
        _game=game;Deck=deck;_x=Math.Clamp(cell.X,0,4);_y=Math.Clamp(cell.Y,0,3);
        var r=new ResourceManager(game.Platform.Assets);_resources=r;
        r.Mount("koma/koma.aar");
        foreach(var name in new[]{"deckmake/deckmake.aar","deckmake/edit_obj.aar","deckmake/cdeck_obj.aar","deckmake/list_koma1.aar"})r.Mount(name);
        _editBg=VsSceneArt.Background(r,"deckmake/edit_bg");_editWords=VsSceneArt.Background(r,"deckmake/edit_words");
        _editArt=VsSceneArt.Bank(r,0x820000);_stockArt=VsSceneArt.Bank(r,0x810000);
        _abilities=BattleAbilityTable.Load(game.Platform.Assets);
        _chrB=BattleChrBTable.Load(game.Platform.Assets);_chrText=game.Platform.Assets.Read("bin/chr_b_t.bin");
        _noticeFont=AlftFont.Load(game.Platform.Assets,"font/jskfont.aft");
        var slots=game.Globals.Session.EditorStock;
        slots.CopyTo(_stock,0);
        if(selected is {} k){_held=k.Id;int first=Array.IndexOf(Deck.Shapes.For(k).Cells,(byte)1);_grabX=first%5;_grabY=first/5;ClampHeld();}
    }
    public void ResumeHelp()=>HelpRequested=false;
    public void ResumePage()=>PageRequested=false;
    private void Sound(int n)=>_game.Platform.Sound.PlayEffect(0x78,n);
    private void ClampHeld()
    {
        if(_held<0||_x>=5)return;
        var shape=Deck.Shapes.For(Deck.Komas.Get(_held)!.Value);
        int w=Enumerable.Range(0,20).Where(i=>shape.Cells[i]!=0).Max(i=>i%5);
        int h=Enumerable.Range(0,20).Where(i=>shape.Cells[i]!=0).Max(i=>i/5);
        _x=Math.Clamp(_x,_grabX,4-w+_grabX);_y=Math.Clamp(_y,_grabY,3-h+_grabY);
    }
    private bool AddStock(int id)
    {
        int slot=Array.IndexOf(_stock,-1);
        if(slot<0)return false;
        _stock[slot]=id;return true;
    }
    private void ReturnList()
    {
        // FUN_0215B0FC transfers only the six actual stock entries, not the held koma.
        _held=-1;_seal=-1;_panel=0;_helpDirection=false;
        _stock.CopyTo(_game.Globals.Session.EditorStock,0);
        Finished=true;Sound(1);
    }
    private bool DirectionAllowed(int d)=>Deck.At(_helpX+Directions[d].X,_helpY+Directions[d].Y)!=null ||
        _helpX+Directions[d].X is >=0 and <5 && _helpY+Directions[d].Y is >=0 and <4;
    private void BeginHelp(int x,int y)
    {
        _helpX=x;_helpY=y;_helpDirection=true;
        _direction=Enumerable.Range(0,4).First(DirectionAllowed);
    }
    // FUN_02077178 identifies adjacent partner person IDs, one node per slot.
    // FUN_0215BFC4 sets the persistent bit and presents the two native text lines.
    private void DiscoverPartners(int placedId)
    {
        foreach(var b in Deck.Placed.Where(n=>n.Kind==0))
        {
            var record=_chrB.Record(b.Koma.Character);
            for(int slot=0;slot<3;slot++)
            {
                int person=BinaryPrimitives.ReadInt16LittleEndian(record[(8+2*slot)..]);
                if(person<0)continue;
                DeckNode? partner=null;
                for(int i=0;i<20&&partner is null;i++)
                {
                    if(b.Shape.Cells[i]==0)continue;
                    foreach(var d in Directions)
                    {
                        var n=Deck.At(b.X+i%5+d.X,b.Y+i/5+d.Y);
                        if(n is not null&&n!=b&&n.Koma.Person==person){partner=n;break;}
                    }
                }
                if(partner is null||(b.Koma.Id!=placedId&&partner.Koma.Id!=placedId))continue;
                int offset=0xA90+slot*12+b.Koma.Character/8,mask=1<<(b.Koma.Character%8);
                if((_game.Globals.Save.Image.Data[offset]&mask)!=0)continue;
                _newPartners.Enqueue((b,partner,slot));
            }
        }
        NextPartner();
    }
    private void NextPartner()
    {
        _partnerNotice=null;_partnerFlash=null;
        while(_newPartners.TryDequeue(out var pair))
        {
            int offset=0xA90+pair.Slot*12+pair.Battle.Koma.Character/8;
            int mask=1<<(pair.Battle.Koma.Character%8);
            var save=_game.Globals.Save;
            if((save.Image.Data[offset]&mask)!=0)continue;
            save.Image.Data[offset]|=(byte)mask;save.Dirty.Add((0xA90,36));save.AutoSaveRequested=true;
            _partnerNotice=pair;_partnerDelay=25;
            _partnerFlash=new SpriteActor(_editArt.Bank,_editArt.Motions,0x82002B){
                X=24+48*(pair.Battle.X+pair.Battle.FirstPart.X),Y=24+48*(pair.Battle.Y+pair.Battle.FirstPart.Y)};
            _noticeLines=new TextCanvas[2];
            for(int i=0;i<2;i++)
            {
                int p=pair.Battle.Koma.Character*0xd4+0xb4+pair.Slot*8+i*4;
                int o=p+BinaryPrimitives.ReadInt32LittleEndian(_chrText.AsSpan(p));
                int end=o>=0&&o<_chrText.Length?Array.IndexOf(_chrText,(byte)0,o):-1;
                var canvas=new TextCanvas(_noticeFont,240,16){PaletteIndex=6};
                if(end>=o&&o>=0)canvas.Print(_chrText.AsSpan(o,end-o).ToArray());_noticeLines[i]=canvas;
            }
            _game.Platform.Sound.PlayEffect(0x79,3);
            return;
        }
    }
    private bool UpdatePartner(InputState input)
    {
        if(_partnerNotice is null)return false;
        if(_partnerFlash is {} flash)
        {
            flash.Update();if(flash.Ended)_partnerFlash=null;
        }
        else if(_partnerDelay>0)_partnerDelay--;
        else if((input.Trigger&PadButtons.A)!=0){Sound(0);NextPartner();}
        return true;
    }
    private void DrawPartner(IScreen screen)
    {
        if(_partnerNotice is not {} p)return;
        if(_partnerFlash is {} flash){flash.Draw(screen);return;}
        if(_partnerDelay>0)return;
        int row=p.Partner.Y+p.Partner.Anchor.Y;
        int y=row<2?(row+1)*48+12:(row-1)*48-4;
        Art(_editArt,row<2?0x82002E:0x82002D,24+48*(p.Partner.X+p.Partner.Anchor.X),y,screen);
        for(int i=0;i<_noticeLines.Length;i++)_noticeLines[i].Draw(screen,8,y+5+i*16);
    }

    public void Update(InputState input)
    {
        if(Finished||HelpRequested||PageRequested)return;
        if(UpdatePartner(input))return;
        var key=input.Trigger;
        if(_clearPending)
        {
            if((key&(PadButtons.Left|PadButtons.Right))!=0)_clearChoice=1-_clearChoice;
            if((key&PadButtons.B)!=0){_clearPending=false;Sound(1);return;}
            if((key&PadButtons.A)!=0)
            {
                if(_clearChoice==0)
                {
                    foreach(var n in Deck.Placed.ToArray())Deck.Remove(n.X,n.Y);
                    _rebuild=true;
                }
                _clearPending=false;Sound(0);
            }
            return;
        }
        if((key&PadButtons.Select)!=0){HelpRequested=true;return;}
        if((key&PadButtons.Y)!=0){PageRequested=true;return;}
        if((key&PadButtons.X)!=0){ReturnList();return;}
        if(input.TouchEdge())
        {
            int tx=input.TouchX,ty=input.TouchY;
            if(_helpDirection)
            {
                int d=Enumerable.Range(0,4).Where(DirectionAllowed).MinBy(d=>Math.Abs(tx-(24+48*_helpX+16*Directions[d].X))+Math.Abs(ty-(24+48*_helpY+16*Directions[d].Y)));
                if(d==_direction)key|=PadButtons.A;else _direction=d;
            }
            else if(tx<240)
            {
                int x=tx/48,y=ty/48;
                if(_x==x&&_y==y)key|=PadButtons.A;else{_x=x;_y=y;ClampHeld();}
            }
            else if(ty>=80)
            {
                int i=Math.Clamp((ty-104+8)/16,-1,5);
                if(_x==5&&_stockIndex==i)key|=PadButtons.A;else{_x=5;_stockIndex=i;}
            }
            else if(ty>=24&&ty<72){_panel=5;_selectedSeal=(ty-24)/16;}
        }
        if(_helpDirection)
        {
            if((key&PadButtons.B)!=0){_helpDirection=false;return;}
            int d=key switch{PadButtons.Down=>0,PadButtons.Left=>1,PadButtons.Up=>2,PadButtons.Right=>3,_=>-1};
            if(d>=0&&DirectionAllowed(d))_direction=d;
            if((key&PadButtons.A)!=0){Deck.AssignHelp(_helpX,_helpY,_direction+1);_helpDirection=false;_rebuild=true;}
            return;
        }
        if((key&PadButtons.B)!=0){if(_panel!=0||_seal>=0){_panel=0;_seal=-1;}return;}
        if((key&PadButtons.Start)!=0){ReturnList();return;}
        if((key&PadButtons.L)!=0){if(_held>=0){Sound(2);return;}_panel=5;_selectedSeal=0;return;}
        if(_panel==5)
        {
            if((key&PadButtons.Right)!=0)_selectedSeal=_selectedSeal==0?1:2;
            if((key&PadButtons.Left)!=0)_selectedSeal=0;
            if((key&PadButtons.Down)!=0)_selectedSeal=2;
            if((key&PadButtons.Up)!=0)_selectedSeal=1;
            if((key&PadButtons.A)!=0){_seal=_selectedSeal;_panel=0;}
            return;
        }
        if(_x>=5)
        {
            // Native right-hand column: return/clear at y=88, six stock cells at y=104+16*i.
            if((key&PadButtons.Up)!=0)_stockIndex=Math.Max(-1,_stockIndex-1);
            if((key&PadButtons.Down)!=0)_stockIndex=Math.Min(5,_stockIndex+1);
            if((key&PadButtons.Left)!=0){_x=4;_y=_stockIndex<0?1:_stockIndex<3?2:3;ClampHeld();}
            if(_x>=5&&(key&PadButtons.A)!=0)
            {
                if(_stockIndex==-1)
                {
                    if(_held>=0){_heldFlags.Remove(_held);_held=-1;}
                    else if(Deck.Placed.Count>0){_clearPending=true;_clearChoice=1;Sound(0);}else Sound(2);
                }
                else if(_held<0&&_stock[_stockIndex]>=0)
                {
                    _held=_stock[_stockIndex];_stock[_stockIndex]=-1;
                    int first=Array.IndexOf(Deck.Shapes.For(Deck.Komas.Get(_held)!.Value).Cells,(byte)1);
                    _grabX=first%5;_grabY=first/5;Sound(0);
                }
                else if(_held>=0&&_stock[_stockIndex]<0){_stock[_stockIndex]=_held;_held=-1;Sound(0);}
                else Sound(2);
            }
            return;
        }
        if((key&PadButtons.Right)!=0)
        {
            int old=_x;_x++;ClampHeld();
            if(_x==old||_x>=5){_x=5;_stockIndex=_y<2?-1:(_y-2)*3;}
        }
        if((key&PadButtons.Left)!=0){_x=Math.Max(0,_x-1);ClampHeld();}
        if((key&PadButtons.Up)!=0){_y=Math.Max(0,_y-1);ClampHeld();}
        if((key&PadButtons.Down)!=0){_y=Math.Min(3,_y+1);ClampHeld();}
        if((key&PadButtons.A)==0)return;
        if(_seal>=0)
        {
            if(Deck.Seal(_seal,_x,_y)){_seal=-1;_rebuild=true;}
            return;
        }
        if(_held>=0)
        {
            int ax=_x-_grabX,ay=_y-_grabY;
            var k=Deck.Komas.Get(_held)!.Value;var shape=Deck.Shapes.For(k);
            var overlaps=new HashSet<DeckNode>();
            for(int i=0;i<20;i++)if(shape.Cells[i]!=0&&Deck.At(ax+i%5,ay+i/5) is {} n)overlaps.Add(n);
            if(ax<0||ay<0||ax>=5||ay>=4||overlaps.Count>_stock.Count(id=>id<0)||
                Deck.Placed.Count-overlaps.Count>=ComicDeck.MaxNodes||
                Deck.Placed.Any(n=>!overlaps.Contains(n)&&(n.Koma.Id==k.Id||n.Koma.Person==k.Person))||
                Enumerable.Range(0,20).Any(i=>shape.Cells[i]!=0&&(ax+i%5>=5||ay+i/5>=4)))
            {Sound(2);return;}
            var backup=new byte[ComicDeck.RecordSize];Deck.Store(backup);
            var stockBefore=_stock.ToArray();
            foreach(var n in overlaps){_heldFlags[n.Koma.Id]=n.Flags;Deck.Remove(n.X,n.Y);AddStock(n.Koma.Id);}
            if(Deck.PlaceAndUpdate(_held,ax,ay,_heldFlags.GetValueOrDefault(_held)&0xF)==ComicDeck.PlaceOk)
            {
                if(k.Kind==2&&k.Character<_abilities.Count){var(type,sub,_)=_abilities[k.Character];if(type!=2||sub is 3 or 5 or 6)BeginHelp(ax,ay);}_held=-1;_rebuild=true;Sound(0);DiscoverPartners(k.Id);
            }
            else{Deck.Load(backup);stockBefore.CopyTo(_stock,0);Sound(2);}
            return;
        }
        if(Deck.At(_x,_y) is { } node)
        {
            _held=node.Koma.Id;_heldFlags[_held]=node.Flags;_grabX=_x-node.X;_grabY=_y-node.Y;Deck.Remove(_x,_y);_rebuild=true;
        }
        else ReturnList();
    }
    private static void Art((DstxBank Bank,AlmtMotionSet Motions) bank,int motion,int x,int y,IScreen screen)
    {
        if(bank.Motions.Motions.Any(m=>m.Id==motion))VsSceneArt.Draw(bank,motion,x,y,screen);
    }
    private void DrawEditorOverlay(IScreen screen)
    {
        // KomaEdit's native coordinates: deck centres (24+48*x,24+48*y), stock at (248,104+16*i).
        int x=_x>=5?248:24+48*_x,y=_x>=5?104+16*_stockIndex:24+48*_y;
        for(int i=0;i<6;i++)
        {
            if(_stock[i]<0)continue;
            var k=Deck.Komas.Get(_stock[i])!.Value;
            int[] offsets=[0,1,3,9,29,49,69,89];
            if(k.ShapeGroup>=0&&k.ShapeGroup<offsets.Length)Art(_stockArt,0x810000+offsets[k.ShapeGroup]+k.ShapeIndex,248,104+i*16,screen);
        }
        Art(_editArt,0x820019,248,88,screen);
        if(_panel==5)
        {
            // FUN_02159AFC moves toolbar parent to x=0xe8000 (232 px).
            // Widget child x=4, parent y=16; seal children are spaced 16 px.
            int[] sx=[236,236,236],sy=[32,48,64];
            for(int i=0;i<3;i++)Art(_editArt,0x82000D+i*3+(i==_selectedSeal?1:0),sx[i],sy[i],screen);
        }
        if(_helpDirection)
            for(int d=0;d<4;d++)if(DirectionAllowed(d))
                Art(_editArt,(d==_direction?0x82001F:0x82001B)+d,
                    24+48*_helpX+16*Directions[d].X,24+48*_helpY+16*Directions[d].Y,screen);
        // Original edit cursor sprite 0x820000 / selected stock return sprite.
        if(!_helpDirection)Art(_editArt,_x>=5?0x82001A:0x820000,x,y,screen);
        if(_held>=0&&_x>=5)
        {
            var k=Deck.Komas.Get(_held)!.Value;
            int[] offsets=[0,1,3,9,29,49,69,89];
            if(k.ShapeGroup>=0&&k.ShapeGroup<offsets.Length)
                Art(_stockArt,0x810000+offsets[k.ShapeGroup]+k.ShapeIndex,x,y,screen);
        }
    }

    private void DrawHeld(IScreen screen)
    {
        if(_held<0||_x>=5)return;
        var k=Deck.Komas.Get(_held)!.Value;
        if(_previewId!=_held)
        {
            _previewRaw=_resources.Read(ComicDeckDisp.ArtPath(k,CommonInfo.SeriesCode));
            _previewBank=new DstxBank(_previewRaw);_previewId=_held;
        }
        var shape=Deck.Shapes.For(k).Cells;
        int block=0;
        for(int i=0;i<20&&block<_previewBank!.Blocks.Count;i++)
        {
            if(shape[i]==0)continue;
            DstxBgBlock.Draw(screen,_previewBank,block,DstxBgBlock.ReadEntry(_previewRaw!,block),
                48*(_x-_grabX+i%5)-3,48*(_y-_grabY+i/5)-3,_previewBank.Texture.Palette);
            block++;
        }
    }

    public void Draw(IScreen screen)
    {
        _editBg.Draw(screen);_editWords.DrawAt(screen,0,0);
        if(_rebuild)
        {
            var battleDeck=new BattleDeck(Deck);
            _paletteBase.Clear();_display=new ComicDeckDisp(_game.Platform.Assets,battleDeck,CommonInfo.SeriesCode,deckMake:true);
            _deckObjs=new Stage();
            var objs=new ComicDeckDispObjs(_game.Platform.Assets,_deckObjs,Deck,battleDeck,_abilities,
                _game.Tables?.ReadRange(0x02092E34,8)??new byte[]{0,1,255,0,0,255,1,0},
                _game.Tables?.ReadRange(0x02092E3C,8)??new byte[]{0,20,236,0,0,236,20,0},0x60);
            objs.Node.SetPixelPosition(0,0);_rebuild=false;
        }
        // FUN_0215CF68: non-selected palettes' channels are scaled to 4/8.
        if(_display is {} display)
        {
            foreach(var a in display.Arts)
            {
                bool dim=_partnerNotice is {} p?a.Koma.Node!=p.Battle&&a.Koma.Node!=p.Partner:
                    _helpDirection?a.Koma.Node!=Deck.At(_helpX,_helpY):
                    _seal>=0?(_seal==0?a.Koma.Kind!=0:a.Koma.Kind==2):false;
                var tex=a.Bank.Texture;
                if(!_paletteBase.TryGetValue(a.Koma.Node,out var saved)){saved=tex.Palette555.ToArray();_paletteBase[a.Koma.Node]=saved;}
                for(int i=1;i<saved.Length;i++)
                {
                    int c=saved[i];tex.Palette555[i]=dim?(ushort)((c&0x8000)|((c&31)>>1)|((((c>>5)&31)>>1)<<5)|((((c>>10)&31)>>1)<<10)):saved[i];
                }
                tex.Refresh();
            }
            display.Draw(screen);
        }
        _deckObjs?.Update();_deckObjs?.Draw(screen);DrawHeld(screen);DrawEditorOverlay(screen);DrawPartner(screen);
        if(_clearPending)
        {
            // Native confirmation group FUN_0215C794; use original dialog and button motions.
            Art(_editArt,0x82002B,128,96,screen);
            Art(_editArt,0x82002D,128,96,screen);
            Art(_editArt,0x820019,_clearChoice==0?80:176,128,screen);
        }
    }
}

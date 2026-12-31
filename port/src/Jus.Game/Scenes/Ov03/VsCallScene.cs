using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov03;

/// <summary>Scene 15: VsCall_Add 0215B7D4. Main/top and sub/bottom each hold two participants.
/// Uses copied battle records; never chooses opponents or modifies the battle setup.</summary>
public sealed class VsCallScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly TileBackground[] _bg=new TileBackground[2];
    private readonly TileBackground?[] _portrait=new TileBackground?[4];
    private readonly (DstxBank Bank,AlmtMotionSet Motions)[] _art=new (DstxBank,AlmtMotionSet)[2];
    private readonly SpriteActor[][] _actors=new SpriteActor[2][];
    private readonly byte[][] _names=new byte[4][],_titles=new byte[4][];
    private readonly int[] _leaders=new int[4],_rankOrTeam=new int[4];
    private readonly bool[] _shown=new bool[4];
    private readonly int[] _panelX=[-128,384,-128,384];
    private readonly AlftFont _nameFont,_titleFont;
    private readonly PaletteAnimation[] _pulse=new PaletteAnimation[2];
    private readonly bool _teams;
    private int _phase,_flash,_speed,_hold;
    public int Mode{get;}
    public int PlayerCount{get;}
    public IReadOnlyList<int> LeaderIds=>_leaders;
    public IReadOnlyList<int> RankOrTeam=>_rankOrTeam;
    public IReadOnlyList<bool> Revealed=>_shown;
    public IReadOnlyList<int> PanelX=>_panelX;
    public bool Ready=>_phase==4;
    public int HoldFrames=>_hold;
    public bool Finished{get;private set;}
    public VsCallScene(JusGame game,int mode)
    {
        _game=game;Mode=mode;
        var g=game.Globals;
        PlayerCount=Math.Clamp(g.Battle.I32(0),0,4);
        _teams=mode!=1&&g.Battle.Raw[0x2D]!=0;
        var assets=game.Platform.Assets;
        var r=new ResourceManager(assets);
        foreach(var a in new[]{"vscall/vscall.aar","vscall/obj_a.aar","vscall/obj_b.aar","Common/chr/chr.aar"})r.Mount(a);
        _bg[0]=new(DsigImage.Load(r,"vscall/vs00.dig"),AltmMap.Load(r,"vscall/vs00_a.atm"));
        _bg[1]=new(DsigImage.Load(r,"vscall/vs00.dig"),AltmMap.Load(r,"vscall/vs00_b.atm"));
        var charNames=game.Tables?.BattleCharaNames??throw new InvalidDataException("VsCall requires extracted battle character names");
        // Palette writes by FUN_02029C68: the signs of mode 2, a place in mode 2 and an empty place.
        ushort[] modePalette=Colours(game.Tables,0x0215D7C8,15),active=Colours(game.Tables,0x0215D7E6,12),absent=Colours(game.Tables,0x0215D7FE,12);
        for(int i=0;i<4;i++)
        {
            if(i>=PlayerCount||mode==2)
                (i>=PlayerCount?absent:active).CopyTo(_bg[i/2].Image.Palette555,(i+12)*16+4);
        }
        foreach(var bg in _bg)bg.Image.Refresh();
        var deck=new ComicDeck(KomaTable.Load(assets),KomaShapes.Load(assets));
        var copies=BattleDeckCopies.Of(g);var pname=r.Read("bin/pname.bin");
        int nameCount=BinaryPrimitives.ReadInt32LittleEndian(pname);
        for(int i=0;i<4;i++)
        {
            if(i<PlayerCount)
            {
                // FUN_020789C0 returns character id of the first sealed battle node, or zero.
                if(copies[i] is {} record){deck.Load(record);_leaders[i]=deck.Placed.FirstOrDefault(n=>n.Kind==0&&(n.Flags&0x10)!=0)?.Koma.Character??0;}
                else game.Platform.Log($"VsCall: player {i} has no battle deck copy");
                _rankOrTeam[i]=(sbyte)(mode==1?g.Stage.Raw[0x34+i]:g.Battle.Raw[0x2E+i]);
                string path="Common/chr/"+charNames[_leaders[i]].Name;
                _portrait[i]=new(DsigImage.Load(r,path+"a.dig"),AltmMap.Load(r,path+"va.atm"));
            }
            var personal=g.PlayerRecords.Of(i);
            _names[i]=personal[..0x14].ToArray();
            int index=Math.Clamp((int)personal[0x34],0,nameCount-1);
            int p=4+4*index;
            _titles[i]=VsSceneArt.CString(pname,p+BinaryPrimitives.ReadInt32LittleEndian(pname.AsSpan(p)));
        }
        _titleFont=AlftFont.Load(assets,"font/jskfont.aft");_nameFont=AlftFont.Load(assets,"font/DSFont.aft");
        for(int s=0;s<2;s++)
        {
            int bank=0x800000+s*0x10000;_art[s]=VsSceneArt.Bank(r,bank);
            // Original table 0215D860 (main), 0215D818 (sub).
            int y=s==0?192:0,dir=s==0?1:-1;
            (int m,int x,int y)[] spec=[(1,128,y),(2,128,y+16*dir),(13,80,53*dir),(13,88,53*dir),
                (13,-56,53*dir),(13,-64,53*dir),(3,-128,s==0?0:190),(7,384,s==0?0:190),(0,s==0?-32:288,y)];
            _actors[s]=spec.Select(t=>new SpriteActor(_art[s].Bank,_art[s].Motions,bank+t.m){X=t.x,Y=t.y}).ToArray();
            if(mode==2){modePalette.CopyTo(_art[s].Bank.Texture.Palette555,0x11);_art[s].Bank.Texture.Refresh();}
            if(mode==1)
            {
                _actors[s][6].SetMotion(bank+11);_actors[s][7].SetMotion(bank+12);
            }
            else if(_teams)
            {
                _actors[s][6].SetMotion(bank+4+_rankOrTeam[s*2]);
                _actors[s][7].SetMotion(bank+8+_rankOrTeam[s*2+1]);
            }
            _pulse[s]=new(_art[s].Bank.Texture,0x61,2,6){P16=0x7FFF,P18=10,P1B=1};
            _actors[s][6].Visible=s*2<PlayerCount;_actors[s][7].Visible=s*2+1<PlayerCount;
        }
        game.PlayMusic(0x37,0);game.Fade.Start(FadeKind.FromBlack,1);
    }
    private static ushort[] Colours(JusTables tables,uint address,int count)
    {
        var bytes=tables.ReadRange(address,count*2);var c=new ushort[count];
        for(int i=0;i<count;i++)c[i]=BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i*2));
        return c;
    }
    public static int[] RankMotions(int rank)
    {
        if(rank<0)return [];
        if(rank<3)return [0x17+rank];
        int n=rank+1;return n<10?[0xD+n]:[0xD+n/10,0xD+n%10];
    }
    public void Update()
    {
        if(Finished)return;
        switch(_phase)
        {
            case 0:if(_game.Fade.Step())_phase=1;break;
            case 1:
                // FUN_0215CDF8/CEC4, strict crossing of the destination before reveal.
                for(int i=0;i<PlayerCount;i++)
                {
                    if(_shown[i])continue;
                    bool left=(i&1)==0;_panelX[i]+=left?21:-21;
                    if(left?_panelX[i]>0:_panelX[i]<256){_panelX[i]=left?0:256;_shown[i]=true;}
                }
                if(PlayerCount==0||_shown[0]){_flash=0;_phase=2;}
                break;
            case 2:
                // 0215CD8C -> 0215D038: white flash effect 0, shift 0, layers mask 0xC.
                if(++_flash>=6){_phase=3;_speed=6;}
                break;
            case 3:
                _speed=_speed*160/100;
                _actors[0][8].X=Math.Min(128,_speed-32);
                _actors[1][8].X=Math.Max(128,288-_speed);
                if(_speed>160){_phase=4;}
                break;
            case 4:
                // FUN_0215D1FC post-increments +0xB8; A or previous count >=0x85. No key in a communication session.
                if(_hold++>=0x85||!_game.Comm.Wrappers.IsActive&&(_game.Platform.Input.Trigger&PadButtons.A)!=0)
                {_game.Fade.Start(FadeKind.ToBlack,1);_phase=5;}
                break;
            case 5:
                if(_game.Fade.Step())
                {
                    foreach(var a in _pulse)a.Restore();
                    _game.Platform.Sound.FadeOutMusic(8);
                    _game.Globals.Director.ExitCode=0;Finished=true;return;
                }
                break;
        }
        for(int s=0;s<2;s++){foreach(var a in _actors[s])a.Update();if(_phase>=4)_pulse[s].Update();}
        Draw();
    }
    private void Draw()
    {
        for(int s=0;s<2;s++)
        {
            var screen=s==0?_game.Platform.TopScreen:_game.Platform.BottomScreen;
            _bg[s].Draw(screen);
            for(int j=0;j<2;j++)
            {
                int i=s*2+j;
                if(!_shown[i])continue;
                // Original 0215C934 offsets: second portrait +0x88, lower screen -0x2C.
                if(_portrait[i] is not {} portrait)continue;
                // Effect 0, mask 0xC: only main BG2/BG3 (portrait pixels).
                if(_phase==2&&s==0)
                {
                    int level=Math.Clamp(16-4*_flash,0,16);
                    var palette=portrait.Image.Palette;
                    for(int k=0;k<palette.Length;k++)
                    {
                        int c=portrait.Image.Palette555[k];
                        int C(int b){int v=(c>>b)&31;return v+((31-v)*level>>4);}
                        palette[k]=DsigImage.Bgr555((ushort)(C(0)|(C(5)<<5)|(C(10)<<10)));
                    }
                    portrait.DrawAt(screen,j*136,0);
                    portrait.Image.Refresh();
                }
                else portrait.DrawAt(screen,j*136,s==0?0:-44);
            }
            var actors=_actors[s];
            for(int j=0;j<2;j++)
            {
                int i=s*2+j;actors[6+j].X=_panelX[i];actors[6+j].Draw(screen);
                if(i>=PlayerCount)continue;
                if(Mode==1)
                {
                    var digits=RankMotions(_rankOrTeam[i]);
                    int x=_panelX[i]+(j==0?80:-56)-(_rankOrTeam[i]>=10?4:0);
                    for(int k=0;k<digits.Length;k++)VsSceneArt.Draw(_art[s],0x800000+s*0x10000+digits[k],x+k*8,s==0?53:139,screen);
                }
                if(_shown[i])
                {
                    Name(_names[i],screen,j*136,s==0?10:152);
                    Text(_titleFont,_titles[i],screen,j*136,s==0?26:168);
                }
            }
            actors[0].Draw(screen);actors[1].Draw(screen);actors[8].Draw(screen);
        }
    }
    // vfunc 0x6C: UTF-16, not aligned
    private void Name(byte[] text,IScreen screen,int x,int y)
    {
        var canvas=new TextCanvas(_nameFont,120,16);canvas.PrintWide(text);canvas.Draw(screen,x,y);
    }
    private static void Text(AlftFont f,byte[] text,IScreen screen,int x,int y)
    {
        var canvas=new TextCanvas(f,120,16);canvas.Print(text);canvas.Draw(screen,x,y);
    }
}


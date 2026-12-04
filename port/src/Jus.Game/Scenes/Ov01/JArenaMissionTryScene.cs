using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov01;

/// <summary>Scene 22, JArenaMissionTry_Add 0x0214FE1C.
/// FUN_0215121C: six 232x24 rows, filtered by save +0xA80; +0xA88 marks newly unlocked rows.
/// FUN_021502D8: selected mission's title, name and descriptions/rules.
/// FUN_02152680: apply the selected mission, then fade and exit with 0x100 | cursor.
/// The original swaps the DS engines (0x021504F0); list on bottom, detail on top.
/// Exact slide, scrollbar and palette-controller timing remain open.
/// </summary>
public sealed class JArenaMissionTryScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly MissionDataFile _missions;
    private readonly RuleMessData _rules;
    private readonly byte[] _ruleText, _titles, _save, _rowRaw;
    private readonly DstxBank _rowBank;
    private readonly AlftFont _font;
    private readonly TileBackground _listBg, _detailBg, _list, _detail;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _listIcons, _detailIcons, _markers, _header, _buttons, _recordDigits;
    private readonly PadRepeat _repeat = new();
    private readonly int[] _ids;
    private int _cursor, _scroll, _phase, _frame, _exit, _slide;
    public bool Finished { get; private set; }
    public bool InputEnabled => _phase == 1;
    public IReadOnlyList<int> MissionIds => _ids;
    public int SelectedMission => _ids.Length == 0 ? -1 : _ids[_cursor];
    public int Cursor => _cursor;

    public JArenaMissionTryScene(JusGame game, int arg)
    {
        _game = game;
        _save = game.Globals.Save.Image.Data;
        var res = new ResourceManager(game.Platform.Assets);
        foreach (var arc in new[] { "JArena/JArena.aar", "JArena/mis_obj_3d.aar", "JArena/mis_obj_2d.aar", "JArena/mis_top_obj.aar",
            "Common/button.aar", "Common/title_icon_3d.aar", "Common/title_icon_2d.aar", "jgalaxy/jgalaxy.aar" })
            res.Mount(arc);
        _missions = MissionDataFile.Load(res,0);
        _rules = RuleMessData.Load(res);
        _ruleText = res.Read("bin/rulemess.bin");
        _titles = res.Read("bin/title.bin");
        _font = AlftFont.Load(game.Platform.Assets,"font/jskfont.aft");
        _listBg = VsSceneArt.Background(res,"info/bg");
        _detailBg = VsSceneArt.Background(res,"info/bg");
        _list = VsSceneArt.Background(res,"JArena/mis01");
        _detail = VsSceneArt.Background(res,"JArena/mis_top10");
        _rowRaw = res.Read("JArena/mis00.dtx");
        _rowBank = new DstxBank(_rowRaw);
        _markers = VsSceneArt.Bank(res,0x870000);
        _header = VsSceneArt.Bank(res,0x871000);
        _listIcons = VsSceneArt.Bank(res,0xA00000);
        _detailIcons = VsSceneArt.Bank(res,0xA01000);
        _buttons = VsSceneArt.Bank(res,0x510000);
        _recordDigits = VsSceneArt.Bank(res,0x861000);
        _ids = Enumerable.Range(0,Math.Min(_missions.Count,64)).Where(i => Bit(0xA80,i)).ToArray();
        _cursor = Math.Clamp(arg & 0xFF,0,Math.Max(0,_ids.Length-1));
        _scroll = Math.Max(0,_cursor-5);
        game.PlayMusic(0x34,0);
        game.Fade.Start(FadeKind.FromBlack,1);
    }

    private bool Bit(int offset,int id) => (_save[offset + id/8] & (1 << (id%8))) != 0;
    public bool IsNew(int id) => Bit(0xA88,id);
    private void Move(int delta)
    {
        if (_ids.Length == 0) return;
        int next = ((_cursor+delta)%_ids.Length+_ids.Length)%_ids.Length;
        if (next == _cursor) return;
        _cursor = next;
        _scroll = Math.Clamp(_scroll,Math.Max(0,_cursor-5),_cursor);
        _game.Platform.Sound.PlayEffect(0x78,3);
    }
    private void Leave(bool accept)
    {
        if (accept && SelectedMission < 0) return;
        if (accept) BattleMission.Apply(_game,_missions,SelectedMission,_rules);
        _exit = (accept ? 0x100 : 0) | _cursor;
        _game.Platform.Sound.PlayEffect(0x78,accept ? 0 : 1);
        _game.Fade.Start(FadeKind.ToBlack,1);
        _phase = 2;
    }
    public void Update()
    {
        if (Finished) return;
        var input = _game.Platform.Input;
        uint keys = (uint)input.Trigger | _repeat.Update((uint)input.Held);
        ++_frame;
        if (_phase == 0)
        {
            if (_game.Fade.Step()) { _phase = 1; _slide = 8; }
        }
        else if (_phase == 2)
        {
            if (_game.Fade.Step())
            {
                _game.Globals.Director.ExitCode = _exit;
                if ((_exit & 0x100) != 0) _game.Platform.Sound.FadeOutMusic(8);
                Finished = true; return;
            }
        }
        else
        {
            if (_slide > 0) --_slide;
            if ((keys & (uint)PadButtons.Up) != 0) Move(-1);
            else if ((keys & (uint)PadButtons.Down) != 0) Move(1);
            else if ((keys & (uint)PadButtons.Left) != 0) Move(-6);
            else if ((keys & (uint)PadButtons.Right) != 0) Move(6);
            if ((input.Trigger & PadButtons.B) != 0) Leave(false);
            else if ((input.Trigger & PadButtons.A) != 0) Leave(true);
            else if (input.TouchTrigger)
            {
                if (input.TouchY >= 176 && input.TouchX >= 208) Leave(false);
                else if (input.TouchX >= 6 && input.TouchX < 238 && input.TouchY >= 33 && input.TouchY < 177)
                {
                    int row = _scroll + (input.TouchY-33)/24;
                    if (row < _ids.Length)
                    {
                        if (row == _cursor) Leave(true);
                        else Move(row-_cursor);
                    }
                }
            }
        }
        Draw();
    }
    private static byte[] Cstr(ReadOnlySpan<byte> d)
    {
        int n = d.IndexOf((byte)0);
        return (n < 0 ? d : d[..n]).ToArray();
    }
    private byte[] Title(int id)
    {
        if (id < 0 || id >= 42) return [];
        int o = id*4;
        return Cstr(_titles.AsSpan(o+BinaryPrimitives.ReadInt32LittleEndian(_titles.AsSpan(o))));
    }
    private byte[] Rule(int id,int line)
    {
        int o = id*16 + line*4;
        return Cstr(_ruleText.AsSpan(o+BinaryPrimitives.ReadInt32LittleEndian(_ruleText.AsSpan(o))));
    }
    private static void Icon((DstxBank Bank, AlmtMotionSet Motions) b, int baseId, int series, int x, int y, IScreen screen)
    {
        int id = baseId + series;
        if (series >= 0 && b.Motions.Motions.Any(m=>m.Id==id))
            VsSceneArt.Draw(b,id,x,y,screen);
    }
    private void Draw()
    {
        var p = _game.Platform;
        _listBg.ScrollX = _detailBg.ScrollX = -(_frame>>2);
        _listBg.ScrollY = _detailBg.ScrollY = _frame>>2;
        _listBg.Draw(p.BottomScreen);
        _detailBg.Draw(p.TopScreen);
        int x = _slide*32;
        _list.DrawAt(p.BottomScreen,-x,0);
        _detail.DrawAt(p.TopScreen,x,0);
        VsSceneArt.Draw(_header,0x871000,128,0,p.BottomScreen);
        VsSceneArt.Draw(_buttons,0x510000,256,192,p.BottomScreen);
        for (int row=0; row<6 && _scroll+row<_ids.Length; row++)
        {
            int i = _scroll+row, id=_ids[i], y=33+row*24;
            var rec = _missions.Record(id);
            int cell = i==_cursor ? 1 : 0;
            DstxBgBlock.Draw(p.BottomScreen,_rowBank,cell,DstxBgBlock.ReadEntry(_rowRaw,cell),-x,y,_rowBank.Texture.Palette);
            Icon(_listIcons,0xA00000,rec[0x74]-1,14-x,y+8,p.BottomScreen);
            VsSceneArt.Text(_font,Cstr(rec[..0x20]),p.BottomScreen,26-x,y,6);
            VsSceneArt.Draw(_markers,(sbyte)rec[0x77]==-1 ? 0x87000A : 0x870009,203-x,y+7,p.BottomScreen);
            if (IsNew(id)) VsSceneArt.Draw(_markers,0x870008,14-x,y+8,p.BottomScreen);
        }
        if (SelectedMission < 0) return;
        var r = _missions.Record(SelectedMission);
        int series = r[0x74]-1;
        Icon(_detailIcons,0xA01000,series,14+x,17,p.TopScreen);
        VsSceneArt.Text(_font,Title(series),p.TopScreen,24+x,8,4);
        VsSceneArt.Text(_font,Cstr(r[..0x20]),p.TopScreen,24+x,40,6);
        int line=0;
        if (r[0x20]!=0 || r[0x48]!=0)
        {
            for (int i=0;i<2;i++,line++)
                VsSceneArt.Text(_font,Cstr(r.Slice(0x20+i*0x28,0x28)),p.TopScreen,16+x,56+line*16,0);
        }
        for (int i=0;i<3;i++,line++)
            VsSceneArt.Text(_font,Rule(r[0x76],i),p.TopScreen,16+x,56+line*16,0);

        for(int place=0;place<3;place++)
            DrawRecord(place,_rules.TimeKind(r[0x76]),JArenaMissionResultScene.ReadRecord(_save,SelectedMission,place).Value,x,p.TopScreen);
    }

    // FUN_02151F2C, base positions table 0x02169CF0. The first record uses large digits.
    private void DrawRecord(int place,int kind,int value,int slide,IScreen screen)
    {
        bool first=place==0;
        int x=(first?55:174)+slide,y=place==0?165:place==1?154:171;
        int b=0x861000+(first?0:13);
        int spacing=first?12:8,sep=first?8:6;
        void S(int id,int dx)=>VsSceneArt.Draw(_recordDigits,id,x+dx,y,screen);
        void D(int digit,int dx)=>S(b+(value<0?10:digit),dx);
        if(kind==1)
        {
            var (m,s,h)=ResultMissionPanel.Time(Math.Max(0,value));
            if(m>59){m=59;s=59;h=99;}
            int pos=first?7:5;
            D(m/10,pos);pos+=spacing;D(m%10,pos);pos+=sep;
            S(0x86100C,pos);pos+=sep;D(s/10,pos);pos+=spacing;D(s%10,pos);
            pos+=sep;S(0x86100C,pos);pos+=sep;D(h/10,pos);pos+=spacing;D(h%10,pos);
        }
        else if(kind==0)
        {
            int v=Math.Clamp(value,0,999),pos=first?23:15;
            if(value<0 || v>=100)D(v/100,pos);
            pos+=spacing;
            if(value<0 || v>=10)D(v/10%10,pos);
            pos+=spacing;D(v%10,pos);
            S(first?0x86100B:0x861018,pos+(first?22:17));
        }
        else if(kind==2)
        {
            int v=Math.Clamp(value,0,99),pos=(first?23:15)+spacing;
            if(value<0 || v>=10)D(v/10,pos);
            D(v%10,pos+spacing);
        }
    }
}

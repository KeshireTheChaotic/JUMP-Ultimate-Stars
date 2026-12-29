using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// The StageView stage preview (ov12 StageView.cpp), the normal (not small-map) path of ALNodeImp::Create 0x021C3BA8,
/// its camera path FUN_021C4D68 / task 0x021C4E40 and the page-2 scroll task 0x021C3AA8 / FUN_021C3488.
/// <list type="bullet">
/// <item>Node +4 (FUN_02020D90 in StageView_Create 0x021C2B58) is the stage's origin: everything below is placed
/// relative to it. Its task is 0x021C4E40, paused at creation (FUN_020282F4) and resumed by ALNodeImp::Create when +0xA9
/// bit 3 is set (mode ≠ 3: StageView_Create sets it before calling ALNodeImp::Create).</item>
/// <item>FUN_021C46B8 opens <c>stage/&lt;name&gt;.bin</c> (+0x2C) and <c>stage/&lt;name&gt;.mob</c> (+0x30) (names
/// from the stage table 0x02092D08, suffixes 0x021D4574 / 0x021D457C).</item>
/// <item>Items: the .mob item block (+4): archive 0x021D43AC[block +4] (item/item01.aar / item02.aar); the spawn points
/// at block +0x24 (12 bytes) whose y &gt; 0x16000 (24.8) are shuffled with the game RNG (FUN_02031070, FUN_0200D338
/// remainder; swap a[r] ↔ a[i] for every i), at most 4 are used; each picks a kind 0..2 from rand % 100 against the
/// bytes at block +0x18 + 4k (cumulative); a node (FUN_02020DAC) at ((x &gt;&gt; 8), (y + 1) &gt;&gt; 8) under node
/// +0x68 holds a sprite of bank 0x300000 (FUN_021C4644: DrawPrio 0x82, display 0x0203B404, 'SP01' at +0x54), and the
/// node plays motion 0x300000 + 2·kind (FUN_02023894 + vfunc 0x6C).</item>
/// <item>Gimmicks: the .mob gimmick block (+0xC), when its count (+1) ≠ 0: stage/&lt;name&gt;_gimmick.aar; records
/// from +4 (+0 s32 size, +4/+8 s32 x/y in 24.8, +0xC type, +0xD image); a type whose byte in 0x021D0254 is ≠ 0 gets a
/// sprite of bank 0x401200 (FUN_02010BB4) playing 0x401200 + image, DrawPrio 0x82000 (FUN_021BBDE0), shown, under node
/// +0x68, at ((x &gt;&gt; 8), (y + 1) &gt;&gt; 8). The gimmick setting 0x020AFEBC is not consulted here.</item>
/// <item>BattleMapBG_Create(stage, node +4, +0x2C, 1, 0, 0) main 0x02083FCC: the three layer records of the .bin; a
/// layer with +9 ≠ 0 shows map 0x400000 + i (param 6 = 0, so layer 1 keeps 0x400000) with image 0x400100 + i
/// (FUN_02084F10), its node parented to node +4 at the record's (+0, +2) (FUN_0206C9F8), priority +6 (FUN_02084EEC).
/// The same load as the battle's (<see cref="BattleScene"/>, <see cref="Ov06StageInfo"/>, <see cref="Ov06PackedMap"/>).</item>
/// <item>The camera file <c>stage/&lt;name&gt;.cam</c> (suffix 0x021D4558, FUN_021BD4D4): +4/+6/+8/+0xA s16, +0xC speed
/// index into 0x021D0218 (s32), +0xD point count, points from +0x10 (s16 x, s16 y). Bounds (FUN_021C4D40): x max =
/// −(+4 − 0x80), y max = −(+6 − 0x60), x min = −(+8 − 0x80), y min = −(+0xA − 0x60), each as s16.</item>
/// </list>
/// <list type="bullet">
/// <item>Moving floors: BattleMapMoveFloorCreate(0, .mob +0, stage, node +4) on the object manager StageView_Create makes
/// (+0x90, Battle_ObjManCreate 0x02083204: update lists, move manager), so they run as in a battle
/// (<see cref="BattleMapMoveFloors"/>, <see cref="BattleMapFloorSprites"/>; gimmick setting 0x020AFEBC), with no map: no
/// floor records are written and nothing ever stands on them.</item>
/// <item>Small map (+0xA9 bit 2): one node per floor under node +0x68 with a looping "Position" code motion ('LI') through
/// the home and every path point at half size, whatever the floor's mode; frames per leg (int)(256·distance / speed),
/// waits as given; its left end, middle (scaled to the width) and right end are 0x820005–0x820007 (DrawPrio 0x83, behind
/// the start markers at 0x82).</item>
/// </list>
/// The BG layer animations (BattleMapBG_Create's SetAnime part) run as in a battle (<see cref="BattleMapLayerAnims"/>), with
/// node +4 as the camera node (BG work +0x40) and the player filter of the animated cells off (param 4 = 1 → +0x60).
/// The small map is not reached from scene 17. BG0's priority is
/// not set on this path; the widgets are drawn over the stage layers (priorities 2/3 in every stage).
/// </summary>
public sealed class StageViewPreview
{
    /// <summary>Item / gimmick sprite DrawPrio (FUN_021C4644 with 0x82; FUN_021BBDE0 with 0x82000).</summary>
    public const int SpriteDrawPrio = 0x82000;

    private readonly List<(TileBackground Bg, int X, int Y, int Priority, int Index)> _layers = [];
    private readonly BattleStageLayerView _layerView = new();
    private readonly BattleLayerBuffer _band = new();
    private readonly short[] _points;
    private readonly int _pointCount, _speed;
    private readonly short _maxX, _maxY, _minX, _minY;               // +0x9C, +0x9E, +0xA0, +0xA2
    private readonly bool _smallMap;
    private readonly TileBackground? _smallBackdrop,_smallTiles;
    private readonly List<(int X,int Y,int Motion)> _smallMarkers=[];
    private readonly BattleMapMoveFloors? _moveFloors;                                // +0x8C
    private readonly BattleMapFloorSprites? _floorSprites;
    private readonly List<Widget> _floorNodes = [];
    private readonly List<(BattleMoveFloorRecord Record, int Middle, Widget Node, DynamicMotionSet Motion)> _smallFloors = [];
    /// <summary>The moving floors (normal path) and the small map's floor nodes, for tests.</summary>
    public BattleMapMoveFloors? MoveFloors => _moveFloors;
    public BattleMapFloorSprites? FloorSprites => _floorSprites;
    public IReadOnlyList<Widget> SmallFloors => [.. _smallFloors.Select(f => f.Node)];
    private readonly (DstxBank Bank,AlmtMotionSet Motions) _smallArt;
    public bool SmallMap=>_smallMap;
    public AltmMap? CollisionMap=>_smallTiles?.Map;
    private int _lastTouchX, _lastTouchY;                           // +0x94, +0x98

    /// <summary>Node +4.</summary>
    public Widget Node { get; } = new();
    /// <summary>Node +0x68 (FUN_020152D4), parented to node +4.</summary>
    public Widget Objects { get; }
    public IReadOnlyList<SpriteWidget> Items { get; }
    public IReadOnlyList<SpriteWidget> Gimmicks { get; }
    public int LayerCount => _layers.Count;
    /// <summary>The layers' animations (BG work +0x44); null on the small map.</summary>
    public BattleMapLayerAnims? LayerAnims { get; }

    /// <summary>+0x88: the current camera point.</summary>
    public int PointIndex { get; private set; }
    /// <summary>+0x84 / +0x86: frames run / frames to the next point.</summary>
    public ushort Counter { get; private set; }
    public ushort Frames { get; private set; }
    /// <summary>+0x7C / +0x80: velocity (20.12 per frame).</summary>
    public int Vx { get; private set; }
    public int Vy { get; private set; }
    /// <summary>The camera task 0x021C4E40 runs (node +4's task not paused).</summary>
    public bool CameraRunning { get; private set; }
    /// <summary>The view task 0x021C3AA8 runs (page 2).</summary>
    public bool ScrollRunning { get; private set; }
    public (short MaxX, short MaxY, short MinX, short MinY) Bounds => (_maxX, _maxY, _minX, _minY);

    public StageViewPreview(JusGame game, Stage stage, int stageId,bool smallMap=false)
    {
        _smallMap=smallMap;
        var p = game.Platform;
        var tables = game.Tables ?? throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");
        string name = (uint)stageId < (uint)tables.Stages.Length ? tables.Stages[stageId].Name
            : throw new InvalidDataException($"stage {stageId} outside the stage table 0x02092D08");
        var res = new ResourceManager(p.Assets);
        res.Mount("stage/stage.aar");                                                  // StageView_Create +0x10
        stage.Add(Node);
        Objects = Node.Add(new Widget());                                              // +0x68, FUN_021C38D8(+0x68, +4)

        byte[] bin = res.Read($"stage/{name}.bin");                                    // FUN_021C46B8 → +0x2C
        byte[] mob = res.Read($"stage/{name}.mob");                                    // +0x30
        var items = new List<SpriteWidget>();
        var gimmicks = new List<SpriteWidget>();

        if(smallMap)
        {
            var sr=new ResourceManager(p.Assets);sr.Mount("stageselect/stageselect.aar");sr.Mount("stageselect/smallmap_obj.aar");
            _smallArt=VsSceneArt.Bank(sr,0x820000);
            _smallBackdrop=VsSceneArt.Background(sr,"stageselect/smallmap00");
            _smallTiles=new TileBackground(DsigImage.Load(sr,"stageselect/smallmap01.dig"),BuildSmallMap(bin));
            var si=new Ov06StageInfo(bin);
            for(int i=0;i<4;i++)_smallMarkers.Add((si.Starts[i].X>>9,(si.Starts[i].Y+1)>>9,0x820000+i));
        }
        else
        {
        // items (ALNodeImp::Create, normal path)
        res.Mount("item/item.aar");                                                    // StageView_Create +0x24
        int block = BinaryPrimitives.ReadInt32LittleEndian(mob.AsSpan(4));
        {
            uint ptr = BinaryPrimitives.ReadUInt32LittleEndian(tables.ReadRange(0x021D43ACu + (uint)mob[block + 4] * 4, 4));
            byte[] s = tables.ReadRange(ptr, 16);
            int nul = Array.IndexOf(s, (byte)0);
            res.Mount(System.Text.Encoding.ASCII.GetString(s, 0, nul < 0 ? s.Length : nul));   // FUN_020101F4 → +0x20
            var bank = new DstxBank(res.Read(0x300000, (byte)'@'), t => res.Read(t, (byte)'B'));
            var motions = new AlmtMotionSet(res.Read(0x300000, (byte)'A'));
            var spawns = new List<(int X, int Y)>();
            for (int i = 0; i < mob[block + 1]; i++)
            {
                int o = block + 0x24 + i * 0xC;
                int x = BinaryPrimitives.ReadInt32LittleEndian(mob.AsSpan(o)), y = BinaryPrimitives.ReadInt32LittleEndian(mob.AsSpan(o + 4));
                if (0x16000 < y) spawns.Add((x, y));
            }
            int n = spawns.Count;
            for (int i = 0; i < n; i++)
            {
                int r = (int)BattleDiv.UMod(game.BattleRandom.Next(), (uint)n);        // FUN_02031070, FUN_0200D338
                (spawns[r], spawns[i]) = (spawns[i], spawns[r]);                       // FUN_021C4EB4 ×3
            }
            if (3 < n) n = 4;
            for (int i = 0; i < n; i++)
            {
                int kind = 0;
                uint r = BattleDiv.UMod(game.BattleRandom.Next(), 100);
                for (int k = 0; k < 3; k++)
                {
                    uint w = mob[block + 0x18 + k * 4];
                    if (r < w) { kind = k; break; }
                    r -= w;
                }
                var node = Objects.Add(new Widget());                                  // FUN_02020DAC, FUN_021B87E0 / FUN_021C38D8
                node.X = (spawns[i].X >> 8) << 12;
                node.Y = ((spawns[i].Y + 1) >> 8) << 12;
                // FUN_021C4644(0x300000, 0, 0x82, node, …) + FUN_02023894(node, 0x300000 + 2·kind, 0): the node's motion
                // drives its 'SP01' child; played on the sprite here
                items.Add(node.Add(new SpriteWidget(bank, motions, 0x300000 + kind * 2) { DrawPrio = SpriteDrawPrio }));
            }
        }

        // gimmick sprites
        int g = BinaryPrimitives.ReadInt32LittleEndian(mob.AsSpan(0xC));
        if (mob[g + 1] != 0)
        {
            res.Mount($"stage/{name}_gimmick.aar");                                    // +0x28
            var bank = new DstxBank(res.Read(0x401200, (byte)'@'), t => res.Read(t, (byte)'B'));
            var motions = new AlmtMotionSet(res.Read(0x401200, (byte)'A'));
            byte[] shown = tables.ReadRange(0x021D0254, 12);
            for (int i = 0, o = g + 4; i < mob[g + 1]; i++)
            {
                byte type = mob[o + 0xC];
                if (type < shown.Length && shown[type] != 0)
                {
                    var s = Objects.Add(new SpriteWidget(bank, motions, 0x401200 + mob[o + 0xD]) { DrawPrio = SpriteDrawPrio });
                    s.X = (BinaryPrimitives.ReadInt32LittleEndian(mob.AsSpan(o + 4)) >> 8) << 12;
                    s.Y = ((BinaryPrimitives.ReadInt32LittleEndian(mob.AsSpan(o + 8)) + 1) >> 8) << 12;
                    gimmicks.Add(s);
                }
                o += BinaryPrimitives.ReadInt32LittleEndian(mob.AsSpan(o));
            }
        }
        }
        var mobFile = new BattleMobFile(mob);
        if (mobFile.MoveFloors.Count > 0)
        {
            var speeds = tables.BattleMoveFloorSpeeds
                ?? throw new InvalidDataException("jus/arm9tables.json has no battleMoveFloorSpeeds: re-run `jus extract`");
            if (smallMap) foreach (var f in mobFile.MoveFloors) AddSmallFloor(f, speeds, mob);
            else
            {
                bool gimmicksOn = game.Globals.Battle.Raw[0x2C] != 0;                  // 0x020AFEBC
                res.Mount($"stage/{name}_floor.aar");
                _moveFloors = new BattleMapMoveFloors(mobFile, new BattleStageObjects((byte[])bin.Clone(), gimmicksOn), speeds, gimmicksOn);
                _floorSprites = new BattleMapFloorSprites(res, _moveFloors);
                for (int i = 0; i < _floorSprites.Actors.Count; i++)
                    _floorNodes.Add(Node.Add(new CustomWidget((w, s) => DrawFloor(w, s)) { DrawPrio = BattleMapFloorSprites.DrawPrio }));
                PlaceFloors();
            }
        }
        Items = items;
        Gimmicks = gimmicks;

        // BattleMapBG_Create(stage, node +4, +0x2C, 1, 0, 0)
        res.Mount($"stage/{name}.aar");
        var info = new Ov06StageInfo(bin);
        var images = new DsigImage?[3];
        for (int i = 0; !smallMap && i < 3; i++)
        {
            var l = info.Layers[i];
            if (l.Vram == 0) continue;
            var cells = _layerView.Banks[i] = BattleStageLayerView.Bank(res, 0x400100 + i);
            var image = images[i] = cells?.Texture ?? BattleScene.Image(res, 0x400100 + i);
            if (image is null) continue;
            _layers.Add((new TileBackground(image, Ov06PackedMap.Load(res.Read(0x400000 + i, (byte)'F'))), l.X, l.Y, l.Priority, i + 1));
        }
        if (!smallMap) LayerAnims = new BattleMapLayerAnims(bin, images, game.Comm.Wrappers.IsActive);   // FUN_02086BD4
        _layers.Sort((a, b) => a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority) : b.Index.CompareTo(a.Index));

        // the camera file (+0x34, +0x74 header, +0x78 points)
        byte[] cam = res.Read($"stage/{name}.cam");
        short H(int o) => BinaryPrimitives.ReadInt16LittleEndian(cam.AsSpan(o));
        _speed = BinaryPrimitives.ReadInt32LittleEndian(tables.ReadRange(0x021D0218u + cam[0xC] * 4u, 4));
        _pointCount = cam[0xD];
        _points = new short[_pointCount * 2];
        for (int i = 0; i < _points.Length; i++) _points[i] = H(0x10 + i * 2);
        _maxX = (short)-(H(4) - 0x80);                                                 // FUN_021C4D40 (normal path)
        _maxY = (short)-(H(6) - 0x60);
        _minX = (short)-(H(8) - 0x80);
        _minY = (short)-(H(10) - 0x60);

        if(smallMap)
        {
            _maxX=(short)-(H(4)/2-64);_maxY=(short)-(H(6)/2-48);
            _minX=(short)-(H(8)/2-192);_minY=(short)-(H(10)/2-144);
        }
        CameraRunning = true;                                                          // +0xA9 bit 3: FUN_02028330(node +4)
        PointIndex = 0;                                                                // +0x88 = 0
        StartLeg();                                                                    // FUN_021C4D68
    }

    // 021C3BA8, dispatch table 021D0224. Each collision-region unit is 16 original pixels / 8 preview pixels.
    public static AltmMap BuildSmallMap(byte[] bin)
    {
        int I(int o)=>BinaryPrimitives.ReadInt32LittleEndian(bin.AsSpan(o));
        int H(int o)=>BinaryPrimitives.ReadInt16LittleEndian(bin.AsSpan(o));
        int U(int o)=>BinaryPrimitives.ReadUInt16LittleEndian(bin.AsSpan(o));
        int info=I(4),regions=I(8),w=H(info+4),h=H(info+6);
        var raw=new byte[0x18+64*64*2];BinaryPrimitives.WriteUInt32LittleEndian(raw,0x4D544C41);
        raw[5]=3;raw[0x10]=64;raw[0x12]=64;
        var map=new AltmMap(raw);
        void Put(int x,int y,int tile){if((uint)x<64&&(uint)y<64)map.Entries[y*64+x]=(ushort)(0xE000|tile);}
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)Put(x,y,1);
        bool Solid(int x,int y)=>x>=0&&y>=0&&x<w&&y<h&&(bin[info+0x34+(y*w+x)*8+2] is 1 or 3);
        void Strip(int x,int y,int end,int tile)
        {
            Put(x,y,tile);for(int a=x+1;a<end;a++)Put(a,y,tile+1);Put(end,y,tile+2);
        }
        int collision=info+0x34+w*h*8;
        bool Adjacent(int id)=>id>=0&&collision+id*24+20<bin.Length&&bin[collision+id*24+20]==2;
        for(int n=0;n<U(info+0x30);n++)
        {
            int p=regions+n*24,x=I(p)>>12,y=I(p+4)>>12,xe=x+(I(p+8)>>12),ye=y+(I(p+12)>>12),kind=bin[p+20];
            if(kind is 1 or 3)
            {
                if(y>0)for(int a=x;a<=xe;a++)
                {
                    bool solid=Solid(a,y-1);
                    Put(a,y,(solid?5:2)+(a==x?0:a==xe?2:1));
                    if(solid&&a==x&&Solid(a-1,y-1))Put(a,y-1,0x14);
                    if(solid&&a==xe&&Solid(a+1,y-1))Put(a,y-1,0x15);
                }
                for(int b=y+1;b<ye;b++)Strip(x,b,xe,5);
                if(ye<h-1)for(int a=x;a<=xe;a++)
                    Put(a,ye,(Solid(a,ye+1)?5:8)+(a==x?0:a==xe?2:1));
            }
            else if(kind is 4 or 5 or 6)Strip(x,y,xe,kind==4?0xB:kind==5?0xE:0x11);
            else if(kind==2)
            {
                int q=collision+U(info+0x2e)*24+H(p+22)*20;
                int slope=H(q+2),tile=0x44;
                if(slope<1)tile=0xE0;
                else if(slope>=100)tile=0xE4;
                else if(slope<31)tile=0xE8;
                else if(Adjacent(H(q+8)))tile=Adjacent(H(q+10))?0x51:0x4D;
                else if(Adjacent(H(q+10)))tile=0x55;
                else if(!Adjacent(H(q+4)))tile=0x40;
                else if(!Adjacent(H(q+6)))tile=0x48;
                for(int b=y;b<=ye;b++)for(int a=x;a<=xe;a++)Put(a,b,tile+a-x+(b-y)*32);
            }
            else for(int b=y;b<=ye;b++)for(int a=x;a<=xe;a++)Put(a,b,kind==7?0x180:0);
        }
        return map;
    }

    /// <summary>FUN_021C4D68 (normal path): from point +0x88 to the next one (point 0 after the last): node +4 at the point
    /// + (0x80, 0x60); frames = (float)4096·sqrt(dx² + dy²) / speed (FUN_0200C954 / 0200CB80 / 0200C9E4 / 0200C5AC,
    /// FUN_0200C914 → u16 +0x86); velocity = (d &lt;&lt; 12) / frames (FUN_0200D12C); +0x84 = 0.</summary>
    private void StartLeg()
    {
        int i = PointIndex, j = i != _pointCount - 1 ? i + 1 : 0;
        int cx = _points[i * 2], cy = _points[i * 2 + 1];
        int ex=_points[j*2],ey=_points[j*2+1];
        if(_smallMap){cx>>=1;cy>>=1;ex>>=1;ey>>=1;}
        int dx = (ex + 0x80) - (cx + 0x80);
        int dy = (ey + 0x60) - (cy + 0x60);
        float d = MathF.Sqrt(dx * dx + dy * dy);
        float f = 4096.0f * d / _speed;
        Frames = (ushort)FloatToUInt(f);
        Vx = BattleDiv.Div(dx * 0x1000, Frames);
        Vy = BattleDiv.Div(dy * 0x1000, Frames);
        Node.X = (cx + 0x80) * 0x1000;
        Node.Y = (cy + 0x60) * 0x1000;
        Counter = 0;
    }

    /// <summary>FUN_0200C914: float → u32, truncating; negative → 0.</summary>
    private static uint FloatToUInt(float f) => float.IsNaN(f) ? 0xFFFFFFFF : f <= 0 ? 0 : f >= 4294967296f ? 0xFFFFFFFF : (uint)f;

    /// <summary>One frame of the running tasks: 0x021C4E40 (camera) or 0x021C3AA8 (scroll).</summary>
    public void Update(InputState input)
    {
        if (_moveFloors is not null)
        {
            _moveFloors.Update();
            _floorSprites!.Sync();
            _floorSprites.Step();
            PlaceFloors();
        }
        foreach (var f in _smallFloors) { f.Motion.Apply(f.Node); f.Motion.Step(); }
        if (CameraRunning) CameraStep();
        if (ScrollRunning) Scroll(input);
        LayerAnims?.Update(Node.X, Node.Y, bgPauseFlag: true);                         // tasks at 0x8A000 / 0x9A000, after the camera's
    }

    /// <summary>Task 0x021C4E40: node += velocity; +0x84 + 1; past +0x86 the next point (wrapping at +0xD) and FUN_021C4D68.</summary>
    private void CameraStep()
    {
        Node.X += Vx;                                                                  // FUN_021BDA7C / FUN_021B956C
        Node.Y += Vy;                                                                  // FUN_021BD8A4 / FUN_021BD884
        Counter++;
        if (Frames < Counter)
        {
            PointIndex++;
            if (PointIndex == _pointCount) PointIndex = 0;
            StartLeg();
        }
    }

    /// <summary>Task 0x021C3AA8: pad (held, pad device FUN_02028920(0) slot +0x70): Up → dy + 2, Down → dy − 2, Left →
    /// dx + 2, Right → dx − 2; pointer FUN_020208EC(0): a new touch (vfunc 0x130) stores the point (+0x94/+0x98), a held
    /// touch (vfunc 0x128) adds its movement since then; any movement → FUN_021C3488.</summary>
    private void Scroll(InputState input)
    {
        int dx = 0, dy = 0;
        var held = input.Held;
        if (held.HasFlag(PadButtons.Up)) dy = 2;
        if (held.HasFlag(PadButtons.Down)) dy -= 2;
        if (held.HasFlag(PadButtons.Left)) dx = 2;
        if (held.HasFlag(PadButtons.Right)) dx -= 2;
        if (input.TouchTrigger)
        {
            _lastTouchX = input.TouchX;
            _lastTouchY = input.TouchY;
        }
        else if (input.Touching)
        {
            dx += input.TouchX - _lastTouchX;
            dy += input.TouchY - _lastTouchY;
            _lastTouchX = input.TouchX;
            _lastTouchY = input.TouchY;
        }
        if (dx != 0 || dy != 0) MoveBy(dx, dy);
    }

    /// <summary>FUN_021C3488: node +4 moved by (dx, dy) pixels (whole pixels, rounded toward zero), clamped to
    /// x ≤ +0x9C, then x ≥ +0xA0, y ≤ +0x9E, then y ≥ +0xA2.</summary>
    public void MoveBy(int dx, int dy)
    {
        int x = (Node.X + dx * 0x1000) / 0x1000;
        int y = (Node.Y + dy * 0x1000) / 0x1000;
        if (_maxX < x) x = _maxX;
        if (x < _minX) x = _minX;
        if (_maxY < y) y = _maxY;
        if (y < _minY) y = _minY;
        Node.X = x << 12;
        Node.Y = y << 12;
    }

    /// <summary>FUN_021C35FC's preview part: view task 0x021C3AA8 started, FUN_021C3488(view, 0, 0), +0xA9 bit 3 cleared,
    /// node +4's task (the camera) paused.</summary>
    public void EnterScroll()
    {
        ScrollRunning = true;
        MoveBy(0, 0);
        CameraRunning = false;
    }

    /// <summary>FUN_021C3564's preview part: view task paused; FUN_021C3538: +0xA9 bit 3, camera resumed, +0x88 = 0,
    /// FUN_021C4D68.</summary>
    public void LeaveScroll()
    {
        ScrollRunning = false;
        CameraRunning = true;
        PointIndex = 0;
        StartLeg();
    }

    private void DrawFloor(Widget w, IScreen screen)
    {
        var a = _floorSprites!.Actors[_floorNodes.IndexOf(w)];
        var (x, y) = w.WorldPosition;
        a.X = x >> 12;
        a.Y = y >> 12;
        a.Draw(screen);
    }

    /// <summary>The object position (24.8) on its node (20.12).</summary>
    private void PlaceFloors()
    {
        for (int i = 0; i < _floorNodes.Count; i++)
            (_floorNodes[i].X, _floorNodes[i].Y) = (_moveFloors!.Floors[i].Move.X << 4, _moveFloors.Floors[i].Move.Y << 4);
    }

    /// <summary>The small-map path of 0x021C3BA8 for one floor record.</summary>
    private void AddSmallFloor(BattleMoveFloorRecord f, IReadOnlyList<short> speeds, byte[] mob)
    {
        var node = new Widget();
        var motion = new DynamicMotionSet { Loop = true };                             // FUN_02023940, vfunc 0xAC(1), 'LI'
        int x = f.HomeX, y = f.HomeY, time = 0;
        void Key()
        {
            node.X = (x >> 1) << 12;
            node.Y = (y >> 1) << 12;
            motion.AddPositionKey(node, time);                                         // FUN_02023C60
        }
        Key();
        foreach (var pt in f.Path)
        {
            if (pt.Type == 0)
            {
                int dx = pt.X - x, dy = pt.Y - y;
                time += (int)(256.0f * MathF.Sqrt(dx * dx + dy * dy) / speeds[f.SpeedIndex]);
                (x, y) = (pt.X, pt.Y);
            }
            else if (pt.Type == 1) time += pt.Value;
            Key();
        }
        motion.Bind(0);
        motion.Restart();                                                              // vfunc 0x6C
        motion.Apply(node);
        int width = BinaryPrimitives.ReadInt16LittleEndian(mob.AsSpan(f.Offset + 8));
        _smallFloors.Add((f, (width * 2 - 0x20) / 2 / 8, node, motion));
    }

    /// <summary>The stage layers (BG1–BG3) behind the widgets, back to front, positioned from node +4, on the black backdrop
    /// (<see cref="TileBackground.Backdrop"/>).</summary>
    public void DrawLayers(IScreen screen)
    {
        if(_smallMap)
        {
            _smallBackdrop!.ScrollX=-(Node.X>>12);_smallBackdrop.ScrollY=-(Node.Y>>12);
            _smallBackdrop.Draw(screen);_smallTiles!.DrawAt(screen,Node.X>>12,Node.Y>>12);
            foreach (var (f, middle, node, _) in _smallFloors)
            {
                int x = (Node.X + node.X >> 12) + (f.RecordOffsetX >> 1), y = (Node.Y + node.Y >> 12) + (f.RecordOffsetY >> 1);
                VsSceneArt.Draw(_smallArt, 0x820005, x, y, screen);
                for (int j = 0; j < middle; j++) VsSceneArt.Draw(_smallArt, 0x820006, x + 8 + 8 * j, y, screen);   // FUN_020236CC: x scale = middle
                VsSceneArt.Draw(_smallArt, 0x820007, x + 8 + 8 * middle, y, screen);
            }
            foreach(var m in _smallMarkers)VsSceneArt.Draw(_smallArt,m.Motion,m.X+(Node.X>>12),m.Y+(Node.Y>>12),screen);
            return;
        }
        screen.Clear(TileBackground.Black);
        if (!Node.WorldVisible) return;
        var (nx, ny) = Node.WorldPosition;
        BattleMapLayerAnims.Anim? Bands(int index) => LayerAnims?.Layer(index - 1).LastOrDefault(a => a.Record.Kind == 4);
        void Layer(IScreen to, (TileBackground Bg, int X, int Y, int Priority, int Index) l) =>
            _layerView.Draw(to, l.Bg, l.Index - 1, l.X + (nx >> 12), l.Y + (ny >> 12), LayerAnims?.Layer(l.Index - 1));
        if (_layers.All(l => Bands(l.Index) is null))
        {
            foreach (var l in _layers) Layer(screen, l);
            return;
        }
        // priority bands (FUN_02085314): the layers' order changes from line to line
        var order = new (int Priority, int Index)[IScreen.Height, _layers.Count];
        for (int i = 0; i < _layers.Count; i++)
        {
            var band = Bands(_layers[i].Index);
            int priority = band?.Priority ?? _layers[i].Priority, next = 0;
            for (int y = 0; y < IScreen.Height; y++)
            {
                while (band is not null && next < band.PriorityLines.Count && band.PriorityLines[next].Line <= y)
                    priority = band.PriorityLines[next++].Priority;
                order[y, i] = (priority, _layers[i].Index);
            }
        }
        var top = new int[IScreen.Width * IScreen.Height];
        Array.Fill(top, int.MaxValue);
        for (int i = 0; i < _layers.Count; i++)
        {
            _band.Clear(0);
            Layer(_band, _layers[i]);
            var px = screen.Pixels;
            for (int p = 0; p < top.Length; p++)
            {
                if (_band.Data[p] == 0) continue;
                var (priority, index) = order[p / IScreen.Width, i];
                int key = priority * 4 + index;                                        // lower = in front
                if (key < top[p]) { top[p] = key; px[p] = _band.Data[p]; }
            }
        }
    }
}

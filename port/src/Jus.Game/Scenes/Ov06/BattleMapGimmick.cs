using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>What the stage gimmicks (<see cref="BattleMapGimmicks"/>) and grips (<see cref="BattleMapGrips"/>) need from
/// the battle outside the object manager.</summary>
public interface IBattleGimmickHost
{
    /// <summary>The gimmick's sprite node (FUN_02010BB4(0, 0x401200, 0) + FUN_02151294, stage/&lt;name&gt;_gimmick.aar);
    /// null when the archive is missing.</summary>
    BattleStageObjNode? CreateNode();
    /// <summary>FUN_0216AB58(shooter, record, facing, x, y, p6, 0, 0, −1, 0, 0).</summary>
    void Fire(BattleObj shooter, BattleShotData data, BattleShotRecord rec, bool facingLeft, int x, int y, byte p6);
    /// <summary>FUN_0207342C(arc, n).</summary>
    void PlaySe(int arc, int n);
    /// <summary>FUN_0206C7FC(id, x, y, 0) then the effect's flip (its drawable vfunc 0x5C).</summary>
    void Effect(uint id, int x, int y, bool flip);
    /// <summary>FUN_021520DC(frames, ax, ay): the camera quake (camera +0x28 / +0x2A / +0x2C / +0x2D).</summary>
    void Quake(short frames, byte ax, byte ay);
    /// <summary>Map +0x3C.</summary>
    uint MapFlags { get; set; }
    /// <summary>FUN_02162CC0(map, i, on): conveyor i's +6.</summary>
    void SetConveyor(int i, bool on);
    /// <summary>FUN_02085C40(map +0x30, map, i, on).</summary>
    void SetFloorSolid(int i, bool on);
    /// <summary>The battle generator (FUN_0215B3E0 = FUN_02031070 % n, FUN_0200D338).</summary>
    IBattleRandom Random { get; }
}

/// <summary>
/// A stage-object sprite node (the 'SP01' node the gimmicks (FUN_02163630) and grips (BattleMapGripInit) create): the
/// motion found in the given motion sets (FUN_02023894 → FUN_0201C170), with the motion object's calls the gimmick code
/// uses: vfunc 0x68 (<see cref="Ended"/>; the ended flag +0x28 that vfunc 0x70 sets at the end of a non-looping motion),
/// 0x6C (<see cref="ClearEnded"/>), 0xAC (<see cref="Loop"/>: motion +0x32 bit 1, FUN_0204AD50), 0xB8 (time),
/// 0xFC (<see cref="MarkerNext"/> = 0x0201C06C) and the flip (node +0x64 +0x48).
/// </summary>
public sealed class BattleStageObjNode(IReadOnlyList<(DstxBank Bank, AlmtMotionSet Set)> sources) : IBattleObjNode
{
    private Ov06CharaSprite? _sprite;
    private AlmtMotionSet? _set;
    private int _starts;

    public bool FacingLeft { get; private set; }
    public void SetFacing(bool left) { FacingLeft = left; if (_sprite is not null) _sprite.Flipped = left; }
    public bool Visible { get; set; } = true;
    public bool Ended { get; private set; }
    /// <summary>vfunc 0xAC: null = the motion's own loop flag.</summary>
    public bool? Loop { get; set; }
    /// <summary>The drawable's DrawPrio where the creator sets one (the gimmick objects: FUN_02163630, 0x89000).</summary>
    public int? DrawPrio { get; set; }
    /// <summary>Node vfunc 0x94 where the creator calls it (the gimmick objects: FUN_02163630, 0x400).</summary>
    public uint? TaskGroup { get; set; }
    public int MotionId => _sprite?.MotionId ?? -1;
    public int Frame => _sprite?.Frame ?? 0;
    public Ov06CharaSprite? Sprite => _sprite;
    public (AlmtMotionSet Set, int MotionId, int Starts, int Frame)? CollisionMotion =>
        _sprite is null || _set is null ? null : (_set, _sprite.MotionId, _starts, _sprite.Frame);

    /// <summary>FUN_02023894(node, id, 0): the motion from time 0 (a motion no set has leaves the node as it is).</summary>
    public void Play(int id)
    {
        foreach (var (bank, set) in sources)
        {
            if (set.Motions.All(m => m.Id != id)) continue;
            if (_sprite is null || !ReferenceEquals(_set, set) || !ReferenceEquals(_sprite.Bank, bank))
                _sprite = new Ov06CharaSprite(bank, set, id) { Flipped = FacingLeft };
            else _sprite.SetMotion(id);
            _set = set;
            _starts++;
            return;
        }
    }

    public void ClearEnded() => Ended = false;
    /// <summary>vfunc 0xB8.</summary>
    public void SetFrame(int frame) => _sprite?.SetFrame(frame);

    /// <summary>vfunc 0xFC = 0x0201C06C (see <see cref="BattleItemNode.MarkerNext"/>, the same engine function).</summary>
    public void MarkerNext()
    {
        if (_set is null || _sprite is null) return;
        var keys = BattleItemNode.MarkerKeys(_set, _sprite.MotionId);
        if (keys.Count == 0) return;
        int cur = 0;
        for (int i = 0; i < keys.Count; i++) if (keys[i].Frame <= _sprite.Frame) cur = i;
        for (int i = cur + 1; i < keys.Count; i++)
            if ((keys[i].Value & 0xFFF0) == 0xFF80) { _sprite.SetFrame(keys[i].Frame); return; }
    }

    /// <summary>The motion task (FUN_0201C118 → FUN_0201BDEC): looping motions wrap (FUN_02013A3C), others end (vfunc
    /// 0x70) and hold.</summary>
    public void StepMotion()
    {
        if (_sprite is null || _set is null) return;
        var m = _set.Get(_sprite.MotionId);
        bool loop = Loop ?? m.Loop;
        int f = _sprite.Frame + 1;
        if (loop) { if (m.Length > 0 && f >= m.Length) f -= m.Length; }
        else if (f > m.Length) { f = m.Length; Ended = true; }
        _sprite.SetFrame(f);
    }

    public void Draw(IScreen screen, int x, int y)
    {
        if (!Visible || _sprite is null) return;
        _sprite.Draw(screen, x, y);
    }
}

/// <summary>An empty node (FUN_02151294 without a motion, hidden: the gimmick work's shooter object FUN_021635C0).</summary>
internal sealed class BattleEmptyNode : IBattleObjNode
{
    public bool FacingLeft { get; private set; }
    public void SetFacing(bool left) => FacingLeft = left;
    public bool Visible { get; set; }
    public (AlmtMotionSet Set, int MotionId, int Starts, int Frame)? CollisionMotion => null;
    public void StepMotion() { }
    public void Draw(IScreen screen, int x, int y) { }
    /// <summary>Node vfunc 0x94 (the shooter's FUN_021635C0 sets 0x400).</summary>
    public uint? TaskGroup { get; set; }
    public void SetTaskGroup(uint group) => TaskGroup = group;
}

/// <summary>
/// BattleMapGimmick.cpp (overlay 6): BattleMapGimmick_Create 0x02163188 (map +0x34, called by BattleMapInit 0x02161CB4 with
/// the .mob gimmick block; nothing when the gimmick setting 0x020AFEBC is off or the block is empty). The work (0x20 bytes):
/// +0 the task (priority 0x89000, FUN_021634FC), +4 stage/&lt;name&gt;_gimmick.aar, +8 its node 0x401200, +0xC the shooter
/// object (FUN_02083624(FUN_021635C0, 0, 0x2000, 0x8002800, 0), +0x39 = 0xC, move +0x34 |= 2 (FUN_02163584), collision +0x40
/// |= 0x40000000 (FUN_021635A4)), +0x10 the map, +0x14 the entries (0x14 bytes each), +0x18 BattlePrmData(2, 0) (chr/col/
/// item.bin) with +0x10 = the shot records 0x02172438, +0x1C the count.
/// <para>Each entry (+0 object, +4 record, +8 the work, +0xC the type data, +0x10 s16 timer, +0x12 state, +0x13) is set up by
/// the init table 0x021715C0[type] and run every frame by the task table 0x02171590[type]:</para>
/// <list type="table">
/// <item>0 trampoline: init 0x021638A4 (object 0x80000 / 0x5FFFFFF0, looping motion), task 0x02163AE0 (collision +0x40 bit
/// 0x80000000, set by FUN_0207D3A0 when a character bounces, → motion vfunc 0xFC).</item>
/// <item>1 timed switch: 0x021638DC (object 0x2000 / 0x2100, timer = data u16 0) / 0x02163B14.</item>
/// <item>2 conveyor switch: 0x02163900 (timer 0xB4) / 0x02163BFC (hit → conveyors of the data list off / on).</item>
/// <item>3 solid block: 0x02163928 (object 0x2000 / 0x509FF800, collision +0x3C |= 0x10000000) / 0x02163ADC (nothing).</item>
/// <item>4 dropper: 0x02163954 (shot records 0 motion / effect = 0x401200 / 0x401201 + image, timer 0x78) / 0x02163D30.</item>
/// <item>5 random shot 1: 0x02163994 / 0x02163DC0. 6 random shot 2: 0x021639C4 / 0x02163E60.</item>
/// <item>7 shot point: 0x02163A1C (shot record motions only) / 0x02163ADC. 8 shot switch: 0x02163900 / 0x02163EE4.</item>
/// <item>9 floor switch: 0x02163900 / 0x02164034. 10 quake: 0x02163A68 (no object) / 0x0216417C. 11 cannon: 0x02163A80
/// / 0x02164254.</item>
/// </list>
/// Objects: FUN_0216378C(entry, p34, p3C) = FUN_02083624(FUN_02163630, …) at the record's position (+4 / +8, 24.8 px), the
/// shot data as collision +0x6C, move +0x34 |= 2, collision +0x40 |= 0x40000000, motion 0x401200 + record +0xD, +0x39 =
/// record +0xC (the CPU's field-object kind). All p34 values put them in category 5 (FUN_02083CD8).
/// A conveyor switch also pauses or resumes its layer animations (FUN_02084CB8 / FUN_02084D0C, map +0x28; see
/// <see cref="BattleMapLayerAnims.SetPaused"/>). Records 1 / 3 use shot types 0x18 / 8 (BattleObjShotTypes.cs).
/// </summary>
public sealed class BattleMapGimmicks
{
    public const uint ShotTableAddress = 0x02172438, CannonSpeedAddress = 0x02171588;

    public sealed class Entry
    {
        public BattleObj? Obj;                 // +0
        public required BattleGimmickRecord Record;   // +4
        public required byte[] Data;           // +0xC
        public short Timer;                    // +0x10
        public byte State;                     // +0x12
        public byte Pick;                      // +0x13
        public BattleStageObjNode? Node => Obj?.Node as BattleStageObjNode;
        public int Type => Record.Type;
        public int Image => Record.Image;
        internal uint U32(int o) => BinaryPrimitives.ReadUInt32LittleEndian(Data.AsSpan(o));
        internal int I32(int o) => BinaryPrimitives.ReadInt32LittleEndian(Data.AsSpan(o));
        internal ushort U16(int o) => BinaryPrimitives.ReadUInt16LittleEndian(Data.AsSpan(o));
        internal short S16(int o) => BinaryPrimitives.ReadInt16LittleEndian(Data.AsSpan(o));
    }

    private readonly IBattleGimmickHost _host;
    private readonly BattleObjManager _man;
    private readonly BattleColWorks? _works;
    private readonly byte[] _shotBytes;
    private readonly ushort[] _cannonSpeeds = new ushort[4];
    private readonly Entry[] _entries;

    public IReadOnlyList<Entry> Entries => _entries;
    /// <summary>+0xC.</summary>
    public BattleObj? Shooter { get; }
    /// <summary>The shot records (0x02172438 with the init patches).</summary>
    public BattleShotData ShotData { get; }

    /// <summary>BattleMapGimmick_Create; null when <paramref name="gimmicksOn"/> (0x020AFEBC) is off or the block is empty.</summary>
    public static BattleMapGimmicks? Create(bool gimmicksOn, BattleMobFile mob, BattleObjManager man, IBattleGimmickHost host,
        BattleColWorks? works, Func<uint, int, byte[]> readRange)
    {
        if (!gimmicksOn || mob.Gimmicks.Count == 0) return null;
        return new BattleMapGimmicks(mob, man, host, works, readRange);
    }

    private BattleMapGimmicks(BattleMobFile mob, BattleObjManager man, IBattleGimmickHost host, BattleColWorks? works,
        Func<uint, int, byte[]> readRange)
    {
        _man = man; _host = host; _works = works;
        _shotBytes = readRange(ShotTableAddress, 0x100);
        var sp = readRange(CannonSpeedAddress, 8);
        for (int i = 0; i < 4; i++) _cannonSpeeds[i] = BinaryPrimitives.ReadUInt16LittleEndian(sp.AsSpan(i * 2));
        // FUN_021635C0: the shooter (an empty, hidden node; FUN_02163548 / FUN_020329D4 are display setup)
        Shooter = man.Create(o => { o.SetNode(new BattleEmptyNode { TaskGroup = 0x400 }); return 0; }, 0x2000, 0, 0x8002800, 0, works, _ => (0, 0));   // FUN_021635C0: vfunc 0x94(0x400)
        if (Shooter is not null)
        {
            Shooter.Move!.Flags |= BattleMoveObject.FlagNoGravity;                    // FUN_02163584(obj, 1)
            Shooter.Col!.Flags40 |= 0x40000000;                                       // FUN_021635A4(obj, 1)
            Shooter.Byte39 = 0xC;
        }
        _entries = new Entry[mob.Gimmicks.Count];
        for (int i = 0; i < _entries.Length; i++)
        {
            var r = mob.Gimmicks[i];
            var e = _entries[i] = new Entry { Record = r, Data = r.TypeData.ToArray() };
            Init(e);
        }
        ShotData = new BattleShotData(_shotBytes);
    }

    private void PatchMotion(uint recordAddress, int image, int add) =>
        BinaryPrimitives.WriteInt32LittleEndian(_shotBytes.AsSpan((int)(recordAddress - ShotTableAddress)), image + 0x401200 + add);

    /// <summary>The init table 0x021715C0.</summary>
    private void Init(Entry e)
    {
        int img = e.Image;
        switch (e.Type)
        {
            case 0:                                                                   // 0x021638A4
                MakeObject(e, 0x80000, 0x5FFFFFF0);
                if (e.Node is { } n) n.Loop = true;                                   // node +0x68 vfunc 0xAC(1)
                break;
            case 1:                                                                   // 0x021638DC
                MakeObject(e, 0x2000, 0x2100);
                e.Timer = (short)e.U16(0);
                break;
            case 2: case 8: case 9:                                                   // 0x02163900
                MakeObject(e, 0x2000, 0x2100);
                e.Timer = 0xB4;
                e.State = 0;
                break;
            case 3:                                                                   // 0x02163928
                MakeObject(e, 0x2000, 0x509FF800);
                if (e.Obj is { } o) o.AddCol3CBits(0x10000000);                      // FUN_0207CE7C
                break;
            case 4:                                                                   // 0x02163954
                PatchMotion(0x02172444, img, 0);                                     // record 0 +0xC
                PatchMotion(0x0217244C, img, 1);                                     // record 0 +0x14
                e.Timer = 0x78;
                break;
            case 5:                                                                   // 0x02163994
                PatchMotion(0x02172464, img, 0);
                e.Timer = 0x78;
                e.State = 0;
                break;
            case 6:                                                                   // 0x021639C4
                PatchMotion(0x02172484, img, 0);
                PatchMotion(0x021724A4, img, 4);
                PatchMotion(0x021724C4, img, 3);
                e.Timer = 0xB4;
                break;
            case 7:                                                                   // 0x02163A1C
                PatchMotion(0x021724E4, img, 0);
                PatchMotion(0x02172504, img, 1);
                PatchMotion(0x021724C4, img, 3);
                break;
            case 10:                                                                  // 0x02163A68
                e.Timer = (short)e.U16(0);
                e.State = 0;
                break;
            case 11:                                                                  // 0x02163A80
                MakeObject(e, 0x2000, 0x2100);
                e.State = 0;
                e.Timer = 0xB4;
                PatchMotion(0x02172524, img, 5);
                PatchMotion(0x021724C4, img, 6);
                break;
        }
    }

    /// <summary>FUN_0216378C(entry, p34, p3C).</summary>
    private void MakeObject(Entry e, uint p34, uint p3C)
    {
        var node = _host.CreateNode();
        var obj = _man.Create(o =>
        {
            if (node is null) return null;
            node.DrawPrio = 0x89000;                                                  // FUN_02163630: FUN_021512BC(node, 0x89000)
            node.TaskGroup = 0x400;                                                   // FUN_02163630: vfunc 0x94(0x400)
            node.Visible = true;                                                      // FUN_02163630: vfunc 0xD8(1)
            o.SetNode(node);
            return e;
        }, p34, 0, p3C, 0, _works, _ => (e.Record.X, e.Record.Y));
        if (obj is null) return;
        obj.Move!.Flags |= BattleMoveObject.FlagNoGravity;                            // FUN_02163584(obj, 1)
        obj.Col!.Flags40 |= 0x40000000;                                               // FUN_021635A4(obj, 1)
        obj.Props?.Reset();                                                           // FUN_0207A878
        node!.Play(0x401200 + e.Image);
        node.ClearEnded();
        e.Obj = obj;
        obj.Byte39 = (byte)e.Type;
    }

    /// <summary>FUN_0216383C(entry, n): props reset, motion 0x401200 + image + n, vfunc 0x6C.</summary>
    private static void PlayN(Entry e, int n)
    {
        e.Obj?.Props?.Reset();
        if (e.Node is not { } node) return;
        node.Play(0x401200 + e.Image + n);
        node.ClearEnded();
    }

    /// <summary>FUN_02163D18: collision +0x40 bit 0x10 (hit last hit pass).</summary>
    private static bool Hit(Entry e) => e.Obj?.Col is { } c && (c.Flags40 & 0x10) != 0;
    /// <summary>FUN_02163BC8: the motion's vfunc 0x68 (ended).</summary>
    private static bool Ended(Entry e) => e.Node?.Ended ?? false;
    private uint Rand(uint n) => BattleDiv.UMod(_host.Random.Next(), n);       // FUN_0215B3E0

    private BattleShotRecord Rec(uint address) => ShotData[(int)(address - ShotTableAddress) / BattleShotRecord.Size]!;

    private void Fire(BattleShotRecord rec, bool left, int x, int y, byte p6)
    {
        if (Shooter is not null) _host.Fire(Shooter, ShotData, rec, left, x, y, p6);
    }

    /// <summary>The task FUN_021634FC (priority 0x89000): the task table 0x02171590 per entry.</summary>
    public void Task()
    {
        foreach (var e in _entries)
            switch (e.Type)
            {
                case 0: Trampoline(e); break;
                case 1: TimedSwitch(e); break;
                case 2: ConveyorSwitch(e); break;
                case 4: Dropper(e); break;
                case 5: RandomShot1(e); break;
                case 6: RandomShot2(e); break;
                case 8: ShotSwitch(e); break;
                case 9: FloorSwitch(e); break;
                case 10: Quake(e); break;
                case 11: Cannon(e); break;
                default: break;                                                       // 3 / 7: 0x02163ADC returns
            }
    }

    /// <summary>0x02163AE0.</summary>
    private static void Trampoline(Entry e)
    {
        if (e.Obj?.Col is { } c && (c.Flags40 & 0x80000000) != 0) e.Node?.MarkerNext();
    }

    /// <summary>0x02163B14.</summary>
    private void TimedSwitch(Entry e)
    {
        if (e.Timer != 0)
        {
            e.Timer--;
            if (e.Timer == 0) e.Node?.MarkerNext();
            return;
        }
        if (!Ended(e)) return;
        if (e.State == 0)
        {
            e.Timer = (short)e.U16(2);
            e.State = 1;
            PlayN(e, 1);
            _host.PlaySe(0x7A, 0x4D);
            return;
        }
        e.Timer = (short)e.U16(0);
        e.State = 0;
        PlayN(e, 0);
    }

    /// <summary>0x02163BFC: data = u32 count + the conveyor indices.</summary>
    private void ConveyorSwitch(Entry e)
    {
        if (Hit(e))
        {
            e.Node?.MarkerNext();
            uint n = e.U32(0);
            bool on = e.State != 0;
            for (uint i = 0; i < n; i++) _host.SetConveyor(e.Data[4 + i], on);
            e.State = (byte)(on ? 0 : 1);
        }
        if (!Ended(e)) return;
        e.Node?.Play(0x401200 + e.Image + e.State);
        e.Node?.ClearEnded();
    }

    /// <summary>0x02163D30: data = u32 count + {s32 x, s32 y} points.</summary>
    private void Dropper(Entry e)
    {
        short t = e.Timer;
        e.Timer--;
        if (t != 0) return;
        uint i = Rand(e.U32(0));
        int x = e.I32(4 + (int)i * 8), y = e.I32(8 + (int)i * 8);
        Fire(Rec(0x02172438), x > 0x20000, x, y, 4);
        e.Timer = 0x78;
    }

    /// <summary>0x02163DC0.</summary>
    private void RandomShot1(Entry e)
    {
        if (e.Timer == 0)
        {
            e.Timer = 0x78;
            e.Pick = (byte)Rand(e.U32(0));
            _host.PlaySe(0x7A, 0x4C);
            Fire(Rec(0x02172458), false, e.I32(4 + e.Pick * 8), e.I32(8 + e.Pick * 8), 5);
        }
        e.Timer--;
    }

    /// <summary>0x02163E60.</summary>
    private void RandomShot2(Entry e)
    {
        short t = e.Timer;
        e.Timer--;
        if (t != 0) return;
        uint i = Rand(e.U32(0));
        Fire(Rec(0x02172478), false, e.I32(4 + (int)i * 8), e.I32(8 + (int)i * 8), 6);
        e.Timer = 0xB4;
    }

    /// <summary>0x02163EE4: data = u32 count + entry indices (the shot points).</summary>
    private void ShotSwitch(Entry e)
    {
        if (e.State == 0)
        {
            if (Hit(e))
            {
                e.Node?.MarkerNext();
                uint n = e.U32(0);
                for (uint i = 0; i < n; i++)
                {
                    int k = e.Data[4 + i];
                    if (k >= _entries.Length) continue;
                    var p = _entries[k].Record;
                    Fire(Rec(0x021724D8), false, p.X, p.Y, 7);
                }
            }
            if (Ended(e)) { e.State = 1; e.Timer = 0xB4; }
            return;
        }
        short t = e.Timer;
        e.Timer--;
        if (t != 0) return;
        e.State = 0;
        e.Node?.SetFrame(0);                                                          // vfunc 0xB8(&0)
        e.Node?.ClearEnded();                                                         // vfunc 0x6C
    }

    /// <summary>0x02164034: data = u32 count + moving-floor indices.</summary>
    private void FloorSwitch(Entry e)
    {
        uint n = e.U32(0);
        if (e.State == 0)
        {
            if (Hit(e))
            {
                e.Node?.MarkerNext();
                for (uint i = 0; i < n; i++) _host.SetFloorSolid(e.Data[4 + i], false);
            }
            if (Ended(e)) { e.State = 1; e.Timer = 0xB4; }
            return;
        }
        short t = e.Timer;
        e.Timer--;
        if (t != 0) return;
        e.State = 0;
        e.Node?.SetFrame(0);
        e.Node?.ClearEnded();
        for (uint i = 0; i < n; i++) _host.SetFloorSolid(e.Data[4 + i], true);
    }

    /// <summary>0x0216417C: data = u16 wait, s16 quake frames. Map +0x3C bit 2 is on while it shakes; the stage contact
    /// 0x0207E864 then gives grounded objects of list +0x88 collision +0x78 bit 0x10000000.</summary>
    private void Quake(Entry e)
    {
        short t = e.Timer;
        if (e.State == 0)
        {
            if (t == 0x3C || t == 0x1E)
            {
                _host.Quake(8, 8, 8);
                _host.PlaySe(0x7A, 0x4A);
            }
            else if (t == 0)
            {
                _host.Quake(e.S16(2), 8, 8);
                _host.MapFlags |= 4;
                e.Timer = e.S16(2);
                e.State = 1;
                _host.PlaySe(0x7A, 0x4B);
            }
        }
        else if (t == 0)
        {
            _host.MapFlags &= ~4u;
            e.Timer = (short)e.U16(0);
            e.State = 0;
        }
        e.Timer--;
    }

    /// <summary>0x02164254.</summary>
    private void Cannon(Entry e)
    {
        switch (e.State)
        {
            case 0:
            {
                short t = e.Timer;
                e.Timer--;
                if (t == 0)
                {
                    PlayN(e, 2);
                    e.State = 1;
                    e.Timer = 0;
                }
                if (Hit(e))
                {
                    PlayN(e, 7);
                    e.State = 2;
                    e.Timer = 0x78;
                }
                break;
            }
            case 1:
            {
                short t = e.Timer;
                e.Timer++;
                if (t == 0x10)
                {
                    bool left = e.Node?.FacingLeft ?? true;                           // FUN_021644A8
                    int y = e.Record.Y, x = e.Record.X + (left ? -0x1500 : 0x1500);
                    uint r = Rand(3);
                    var rec = Rec(0x02172518) with { Speed = _cannonSpeeds[r] };   // DAT_0217251C = 0x02171588[r]
                    Fire(rec, left, x, y - 0x2800, 0xB);
                    _host.Effect((uint)(e.Image + 0x401204), e.Record.X >> 8, e.Record.Y >> 8, left);
                    _host.Effect((uint)(e.Image + 0x401203), e.Record.X >> 8, e.Record.Y >> 8, left);
                    _host.PlaySe(0x7A, 0x4E);
                }
                if (Ended(e))
                {
                    PlayN(e, 0);
                    e.State = 0;
                    e.Timer = 0xB4;
                }
                break;
            }
            case 2:
            {
                short t = e.Timer;
                e.Timer--;
                if (t != 0) break;
                bool left = e.Node?.FacingLeft ?? true;
                PlayN(e, 0);
                e.Obj?.SetFacing(!left);                                              // FUN_02083950(obj, facing == 0)
                e.State = 0;
                e.Timer = 0x3C;
                break;
            }
        }
    }

    /// <summary>
    /// FUN_020805E8 (in FUN_0207F480 after FUN_02080510): for every object of list +0xD0 (collision +0x34 bit 0x80000: the
    /// trampolines) and every contact of its engine object that is a node contact (+0x10 bit 4), the other object gets
    /// collision +0x40 bit 0x400 when its move object is not rising (+0x34 bit 0x10) and its vy (+0x26) and ay (+0x32) are
    /// ≥ 0. FUN_0215E470 then starts state 0xF.
    /// </summary>
    public static void BouncePass(IEnumerable<BattleObj> objects)
    {
        foreach (var o in objects)
        {
            if (o.Col is not { } col || (col.Flags34 & 0x80000) == 0 || o.ColObj is not { } co) continue;
            foreach (var c in co.Contacts)
            {
                if ((c.Flags & 4) == 0 || c.B.Obj.Owner is not { } other) continue;
                var m = other.Move;
                if ((m.Flags & BattleMoveObject.FlagRising) != 0) continue;
                if (m.Vy >= 0 && m.Ay >= 0) other.Flags40 |= 0x400;
            }
        }
    }
}

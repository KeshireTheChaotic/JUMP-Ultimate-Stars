using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// <c>bin/chr_s.bin</c>: the support-koma data, 0x14 bytes per support character (193, the size of the support name
/// table 0x02092700), loaded by ComicDeckCreate main 0x02075FBC into *(0x0214BD80 + 0x48). Per CharaData type t (koma
/// +8, 1 or 2) one 8-byte entry at character·0x14 + (t − 1)·8, then a s16 per type at +0x10 + (t − 1)·2. FUN_02077CB8
/// (the support handler of the deck build) copies: +0 → node +0x13 (rank), +5 → node +0x16 / +0x18 (&lt;&lt; 6), +4 →
/// node +0x2A, +1 → node +0x2B, s16 +0x10 + (t − 1)·2 → node +0x30; FUN_02078110 passes (s8) +2 / +3 with deck code 7.
/// The CharaData entry of a support koma points at node +0x10 (FUN_0215F3E0), so ov06 reads these as entry data +3,
/// +6, +0x1A, +0x1B, +0x20; data +2 is node +0x12 = koma +0xB low nibble (FUN_02076E38).
/// </summary>
public sealed class BattleChrSTable(byte[] data)
{
    public const int RecordSize = 0x14;
    public static BattleChrSTable Load(IAssetSource assets) => new(assets.Read("bin/chr_s.bin"));
    public int Count => data.Length / RecordSize;
    public byte[] Raw => data;

    /// <summary>The fields FUN_02077CB8 copies for (character, type).</summary>
    public BattleSupportData Entry(int character, int type)
    {
        int r = character * RecordSize, e = r + (type - 1) * 8;
        return new BattleSupportData(data[e], data[e + 1], (sbyte)data[e + 2], (sbyte)data[e + 3], data[e + 4],
            (short)(data[e + 5] << 6), BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(r + 0x10 + (type - 1) * 2)));
    }
}

/// <param name="Rank">+0 → node +0x13 (data +3: collision +0x175 low bits).</param>
/// <param name="Ground">+1 → node +0x2B (data +0x1B): 1 = FUN_02168CF4 puts the support on the owner's floor (FUN_0216E6D4);
/// ≠ 2 = deck code 8 refuses the call in the air.</param>
/// <param name="Dx">+2 (s8): FUN_02078110's x offset (px).</param>
/// <param name="Dy">+3 (s8): the y offset.</param>
/// <param name="Kind">+4 → node +0x2A (data +0x1A): the support object kind (tables 0x021726F8 / 0x02172720).</param>
/// <param name="Life">+5 &lt;&lt; 6 → node +0x16 (data +6): the support object's life (+0x20), taken down by its damage.</param>
/// <param name="SeArc">s16 +0x10 + (type − 1)·2 → node +0x30 (data +0x20): the note track's +0xA6 sound archive.</param>
public readonly record struct BattleSupportData(byte Rank, byte Ground, sbyte Dx, sbyte Dy, byte Kind, short Life, short SeArc);

/// <summary>
/// A support koma's CharaData (CharaData_Create main 0x02074580 → table 0x0209F1B8[type]: types 1 / 2 → FUN_02074CF4;
/// type 0 = help koma → 0x02075068, which returns at once: help koma have no CharaData). FUN_02074CF4: name and base from
/// the support table 0x02092700 + character·8 (JusTables "charaNames.help": the exporter's name for this table); +0x88 =
/// base &amp; 0xFFFF00, +0x8C = type, +0x8D = character; archives "chr/" + name + ".aar" and "chr/" + name + "_" + (type +
/// 1) + ".aar" (0x0209F198); the outer node +0xC plays motion set base + 0x020924A4[type]; its "SP01" child is +8; base
/// bit 0 → +0x8E. Its BattlePrmData (FUN_0215F578 → Battle_PrmDataInit 0x021702BC with 0x021714A4[type] = 1, i.e. the
/// same name table): chr/col/&lt;name&gt;.bin, chr/shot/&lt;name&gt;.bin. The effect templates (base + 0x38, base + 0x60 +
/// type·0x20 …) are not registered with the port's effect system.
/// </summary>
public sealed class BattleSupportChara
{
    public required string Name { get; init; }
    public required int Base { get; init; }
    public required int Type { get; init; }
    public required int Character { get; init; }
    public required DstxBank Bank { get; init; }
    public required AlmtMotionSet Motions { get; init; }
    /// <summary>+0x88 + 0x021710E8[+0x8C]: the motion FUN_02168CF4 plays (param 7 from FUN_021574CC).</summary>
    public required int Motion { get; init; }
    public BattleColWorks? ColWorks { get; init; }
    public BattleShotData? Shots { get; init; }
    /// <summary>+0x8E (base bit 0): the texture swap when flipped; not used by the port's sprite drawing.</summary>
    public bool Flag8E { get; init; }
    /// <summary>The node tree FUN_02010BB4(0, base + 0x020924A4[type], 0) builds the display node from (ALOD 'C'); its
    /// 'GN  ' nodes are the support's generator nodes. Null when the archive has none.</summary>
    public AlodFile? Tree { get; init; }
    /// <summary>The effect template ranges FUN_02074CF4 registers (FUN_020107F4(FUN_02074540, first, count)):
    /// base + 0x38 (0x28 ids, only when chr/&lt;name&gt;.aar exists) and base + type·0x20 + 0x60 (0x20 ids, from the
    /// type archive).</summary>
    public IReadOnlyList<int> EffectTemplates { get; init; } = [];

    /// <summary>FUN_02074CF4's loads for (character, type): "chr/&lt;name&gt;.aar" only when it exists (FUN_02033BB8; 24 support
    /// characters have none), "chr/&lt;name&gt;_&lt;type + 1&gt;.aar", the motion set and bank base + 0x020924A4[type], the motion
    /// base + 0x021710E8[type]; the PrmData files. chr/ChrArc.aar and chr/ChrBin.aar must be mounted. Null for a character
    /// outside the name table or a type other than 1 / 2.</summary>
    public static BattleSupportChara? Load(ResourceManager res, JusTables tables, int character, int type)
    {
        var names = tables.HelpCharaNames;
        if (names is null || (uint)character >= (uint)names.Length || type is not (1 or 2)) return null;
        var (name, raw) = names[character];
        int bas = (int)(raw & 0xFFFF00);
        int setOff = BinaryPrimitives.ReadInt32LittleEndian(tables.ReadRange(0x020924A4u + (uint)type * 4, 4));
        int motOff = BinaryPrimitives.ReadInt32LittleEndian(tables.ReadRange(0x021710E8u + (uint)type * 4, 4));
        bool common = true;
        try { res.Mount("chr/" + name + ".aar"); } catch (FileNotFoundException) { common = false; }   // FUN_02033BB8
        res.Mount("chr/" + name + "_" + (type + 1) + ".aar");
        AlodFile? tree = null;
        try { tree = new AlodFile(res.Read(bas + setOff, (byte)'C')); }
        catch (Exception e) when (e is FileNotFoundException or KeyNotFoundException or InvalidDataException) { }
        var templates = new List<int>();
        if (common) templates.Add(bas + 0x38);
        templates.Add(bas + type * 0x20 + 0x60);
        var motions = new AlmtMotionSet(res.Read(bas + setOff, (byte)'A'));
        var bank = new DstxBank(res.Read(bas + setOff, (byte)'@'), id => res.Read(id, (byte)'B'));
        byte[]? col = null;
        try { col = res.Read("chr/col/" + name + ".bin"); } catch (FileNotFoundException) { }
        BattleShotData? shots = null;
        try { shots = new BattleShotData(res.Read("chr/shot/" + name + ".bin")); } catch (FileNotFoundException) { }
        return new BattleSupportChara
        {
            Name = name, Base = bas, Type = type, Character = character, Bank = bank, Motions = motions, Motion = bas + motOff,
            ColWorks = new BattleColWorks(tables, col), Shots = shots, Flag8E = (raw & 1) != 0,
            Tree = tree, EffectTemplates = templates,
        };
    }
}

/// <summary>The support object's display node (CharaData +0xC with its "SP01" child +8): the sprite, the node scale
/// (node +0x50 → class 0x02096408, vfunc 0x28 → +0x34 and vfunc 0x2C → +0x38; FUN_020235DC's uniform scale writes both
/// through vfunc 0x24. +0x34 is x: the node matrix vfunc_19 0x0202A7C0 puts +0x34 in m._00 and +0x38 in m._11, and the OBJ
/// writer 0x0203F5C8 pairs m._00 with the h-flip +0x48 and m._11 with the v-flip +0x49), the motion
/// task's sleep (FUN_020282F4 / FUN_02028330) and the motion controller's marker calls.</summary>
public sealed class BattleSupportNode(Ov06CharaSprite sprite, AlmtMotionSet motions) : IBattleObjNode
{
    /// <summary>CharaData +0x8E (help table 0x02092704 bit 0, FUN_02074CF4). The support object's +0x20 is its CharaData
    /// (FUN_021690CC), so FUN_02083950 runs FUN_0207506C for it as for a character.</summary>
    public bool FacingSwap { get; init; }
    private int _starts;
    public Ov06CharaSprite Sprite => sprite;
    public AlmtMotionSet Motions => motions;
    public bool FacingLeft => sprite.Flipped;
    public void SetFacing(bool left) => sprite.SetFacing(left, FacingSwap);
    public bool Visible { get => sprite.Visible; set => sprite.Visible = value; }
    /// <summary>The motion task sleeps (the motion does not advance).</summary>
    public bool Paused { get; set; }
    /// <summary>The CharaData motion node's group (FUN_0215F3E0: a support entry gets 0x10 &lt;&lt; player, FUN_0215F578
    /// applies it with vfunc 0x94), set when the support is called.</summary>
    public uint? TaskGroup { get; set; }
    /// <summary>Node scale +0x34 / +0x38 (20.12).</summary>
    public int ScaleX { get; set; } = 0x1000;
    public int ScaleY { get; set; } = 0x1000;
    public (AlmtMotionSet Set, int MotionId, int Starts, int Frame)? CollisionMotion => (motions, sprite.MotionId, _starts, sprite.Frame);
    /// <summary>The GN generator nodes of the support's node tree (<see cref="BattleSupportChara.Tree"/>), bound to the
    /// motion set's GN targets; note commands 4 / 5 (FUN_0206C650 / FUN_0206C760 on track +0x88) act on them.</summary>
    public BattleGenerators? Generators { get; init; }

    /// <summary>The GN evaluation in the motion task (0xC0000, before the step), as for the characters.</summary>
    internal void StepGenerators(BattleEffects effects, BattleObj obj)
    {
        if (Generators is null || Paused || obj.Move is not { } move) return;
        Generators.Evaluate(sprite.MotionId, _starts, sprite.Frame, (node, id) =>
            BattleGenerators.Spawn(effects, node, id, () => (move.X >> 8, move.Y >> 8), () => sprite.Flipped));
    }
    public void StepMotion() { if (!Paused) sprite.Update(); }
    public bool AtEnd => sprite.Frame >= motions.Get(sprite.MotionId).Length;

    /// <summary>FUN_02023894(node, id, 0).</summary>
    public void Play(int id)
    {
        if (motions.Motions.All(m => m.Id != id)) return;
        sprite.SetMotion(id);
        _starts++;
    }

    /// <summary>Motion controller vfunc 0xEC (0x0201BFA0 → 0x0201F93C): jump to the Marker key with value n.</summary>
    public BattleMotionJump? JumpToMarker(int n)
    {
        var j = BattleNoteBranch.MarkerJump(motions, sprite.MotionId, n);
        if (j is { } jj) sprite.SetFrame(jj.Frame);
        return j;
    }

    /// <summary>Motion controller vfunc 0xE4 = 0x0201FD64: 0 without a keyed Marker track (+0x54), else the value of the
    /// key the current time is in (keys {u16 frame, u16 value}: back while the time is before the key, forward while the
    /// next key is not after it). Before the first key the walk would step outside the key data; here the first key's
    /// value is returned (no motion in the ROM starts a Marker track after frame 0 was checked: not verified).</summary>
    public int MarkerValue()
    {
        int prop = motions.PropertyIndex("Marker");
        if (prop < 0) return 0;
        foreach (var (_, t) in motions.MotionTracks(sprite.MotionId))
        {
            if (!t.Keyed || t.Property != prop) continue;
            var d = motions.Data;
            int value = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(t.Offset + 2));
            for (int p = t.Offset; ; p += 4)
            {
                int f = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p));
                if (f == 0xFFFF || f > sprite.Frame) return value;
                value = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p + 2));
            }
        }
        return 0;
    }

    private uint[]? _buf;

    public void Draw(IScreen screen, int x, int y)
    {
        if (!sprite.Visible) return;
        if (ScaleX == 0x1000 && ScaleY == 0x1000) { sprite.Draw(screen, x, y); return; }
        if (ScaleX <= 0 || ScaleY <= 0) return;
        // the scaled node: the sprite drawn at the buffer centre, then sampled about the node origin
        _buf ??= new uint[IScreen.Width * IScreen.Height];
        var tmp = new BufferScreen(_buf);
        tmp.Clear(0);
        const int cx = IScreen.Width / 2, cy = IScreen.Height / 2;
        sprite.Draw(tmp, cx, cy);
        var dst = screen.Pixels;
        for (int dy = 0; dy < IScreen.Height; dy++)
        {
            int sy = cy + (int)(((long)(dy - y) << 12) / ScaleY);
            if ((uint)sy >= IScreen.Height) continue;
            for (int dx = 0; dx < IScreen.Width; dx++)
            {
                int sx = cx + (int)(((long)(dx - x) << 12) / ScaleX);
                if ((uint)sx >= IScreen.Width) continue;
                uint c = _buf[sy * IScreen.Width + sx];
                if (c != 0) dst[dy * IScreen.Width + dx] = c;
            }
        }
    }

    private sealed class BufferScreen(uint[] px) : IScreen
    {
        public Span<uint> Pixels => px;
        public int Brightness { get; set; }
        public void Clear(uint bgra) => Array.Fill(px, bgra);
        public void DrawText(int x, int y, string text, uint bgra = 0xFFFFFFFF) { }
    }
}

/// <summary>One entry of the object control manager (0x4C bytes, pool of 10 at manager +0x1C).</summary>
public sealed class BattleSupportObject
{
    /// <summary>+8: the battle object (FUN_020834D4).</summary>
    public BattleObj? Obj;
    /// <summary>+0xC: the owner's object (chara +0x1A8).</summary>
    public BattleObj? Owner;
    /// <summary>+0x10 (with +0x18): the per-frame callback (FUN_02157958); false ends the object.</summary>
    public Func<BattleSupportObject, bool>? Callback;
    /// <summary>+0x14: the end callback (FUN_021696D0 = nothing; FUN_021574CC sets FUN_021579E0).</summary>
    public Action<BattleSupportObject>? EndCallback;
    /// <summary>+0x18: the owner character (its player number here).</summary>
    public int Player = -1;
    /// <summary>+0x1C: the kind (support data +0x1A).</summary>
    public int Kind;
    /// <summary>+0x20: the life (support data +6), − collision +0x134 (the damage taken) each frame.</summary>
    public int Life;
    /// <summary>+0x28 / +0x2C: the offset FUN_02169344 keeps (never used: +0x3A bit 4 is never set).</summary>
    public int Off28, Off2C;
    /// <summary>+0x30: the floor record kind 4 waits for (FUN_02169718).</summary>
    public short FloorRec30;
    /// <summary>+0x33: the target player of kind 4 (0xFF none; deck code 10 sets it).</summary>
    public byte Target33 = 0xFF;
    /// <summary>+0x34 / +0x36: kind 4's offset from the target (note command 0x1B).</summary>
    public short Off34, Off36;
    /// <summary>+0x38: the end state (0 alive; table 0x021726E8).</summary>
    public byte End38;
    /// <summary>+0x39: the vanish step (FUN_021694A4).</summary>
    public byte Count39;
    /// <summary>+0x3A: bit 2 life gone (kind 3), 4 hold the owner (never set), 8 kind 4 placed, 0x10 kind 4 floor pass
    /// (note command 0x1C).</summary>
    public byte Flags3A;
    /// <summary>+0x3C / +0x40: the last position used for the facing (FUN_02169CB0 / FUN_0216A604).</summary>
    public int LastX3C, LastY40;
    /// <summary>+0x44 (s16) timer, +0x46 sub-state, +0x47 counter, +0x48 mode (kinds 5–9).</summary>
    public short Timer44;
    public byte Sub46, Count47, Mode48;
    public BattleSupportChara? Chara;
    public BattleSupportNode? Node;
    /// <summary>+8 → +0x18: the object's note track (FUN_021574CC; null for objects made without it).</summary>
    public BattleNoteTrack? Notes;
    /// <summary>The note track's task sleeps (FUN_020282F4 on track +0x8C at the end).</summary>
    public bool NotesAsleep;
    public BattleMoveObject? Move => Obj?.Move;
    /// <summary>FUN_02155620(track): +0x90 bit 0x10000000, which the port also reports at the motion's end.</summary>
    public bool MotionEnded => Notes is not null && (Node?.AtEnd == true || (Notes.Flags & BattleNoteTrack.MotionStopped) != 0);
}

/// <summary>What the object control manager needs from the battle.</summary>
public interface IBattleSupportHost
{
    BattleObjManager Objects { get; }
    /// <summary>FUN_020836B4(x, y) ≠ 0: the stage cell at the point is clear (collision manager +0x10C = 0x0207E018).</summary>
    bool StageClear(int x, int y);
    /// <summary>FUN_02083788(x, y) → +0x114 = 0x0207E280: the y (box +4) of the floor record under the point
    /// (0x0207E06C + 0x0216293C); null when there is none.</summary>
    int? FloorTop(int x, int y);
    /// <summary>FUN_020837B0 → +0x110 = 0x0207E06C: the floor record under the point.</summary>
    short RecordAt(int x, int y);
    /// <summary>Collision +0x88 / +0x8C of an object: the distances to its floor's left / right end, written by the +0x100
    /// callback 0x0207F050 (the stage-edge pass). Null while that pass is not in the port.</summary>
    (int Left, int Right)? FloorEdges(BattleObj obj);
    /// <summary>Chara +0x18: the character's state.</summary>
    int CharaState(int player);
    /// <summary>Chara +0x1A8: the character's object.</summary>
    BattleObj? CharaObject(int player);
    /// <summary>FUN_0206C7FC(0x220007, 0, 0, 0) re-parented to the support's node (vfunc 0xD4).</summary>
    void VanishEffect(BattleSupportObject s);
    /// <summary>FUN_0207D370(colman, box, prev, {dx, dy}, out, &amp;hits, 0) → +0x148 = 0x0207E634 → FUN_0216220C on the stage
    /// map (<see cref="BattleStageCollision.Sweep"/>): the pushed edges and the raw hit bits (1 top, 2 right, 4 bottom,
    /// 8 left); null when the battle has no stage collision.</summary>
    (int[] Push, uint Hits)? SweepBox(int[] box, int[] prev, int dx, int dy) => null;
    void Log(string message);
}

/// <summary>
/// The object control manager: BattleObjCtrl.cpp, Battle_ObjCtrlManCreate ov06 0x02168B88 (0x314 bytes, battle +0x10C,
/// global 0x02172994): ten 0x4C-byte entries on a free list (+8), the live list (+0), the released list (+0x10); its task
/// FUN_021691CC runs at priority 0x87000 (between the note tracks 0x86000 and the shots 0x88000) and sleeps during the
/// hit-stop (main state 0x0214DBCC: FUN_02168CCC = FUN_020282F4(task), FUN_02168CE0 = FUN_02028330(task)).
/// <list type="bullet">
/// <item>FUN_02168CF4 = <see cref="Create"/>; the kind setters 0x021726F8; the states 0x02172720; the end states 0x021726E8.</item>
/// <item>FUN_02168F88 = <see cref="Release"/>; FUN_02169030 node shown / motion running.</item>
/// <item>FUN_02169344 (the owner held at the object, +0x3A bit 4) is not ported: nothing sets that bit (+0x3A is only
/// written in this file and by the note callback 0x0215807C, with bits 2 / 8 / 0x10).</item>
/// </list>
/// </summary>
public sealed class BattleSupportManager(IBattleSupportHost host)
{
    public const int PoolSize = 10;
    private readonly List<BattleSupportObject> _live = [];          // +0
    private readonly List<BattleSupportObject> _released = [];      // +0x10
    private int _free = PoolSize;                                    // +8
    /// <summary>DAT_0217298C[player]: kinds 8 / 9 saw the owner in state 0x10 when they started.</summary>
    private readonly bool[] _owner10 = new bool[4];
    private bool _loggedEdges, _loggedTarget;

    public IReadOnlyList<BattleSupportObject> Live => _live;
    public int Free => _free;
    /// <summary>The task sleeps (hit-stop).</summary>
    public bool Asleep { get; set; }

    /// <summary>
    /// FUN_02168CF4(sd, owner, dx, dy, facing, kind, motion offset, ground): x = owner x + dx (− dx when the owner faces
    /// left); when the stage is not clear 8 px to either side 4 px up (FUN_020836B4), the other side; with
    /// <paramref name="ground"/> FUN_0216E6D4 (see <see cref="GroundX"/>). Then a free entry: +0x33 = 0xFF, +0x1C = kind,
    /// the object FUN_020834D4(init 0x021690CC, p34 = owner +0x34 with its player nibble moved up (&lt;&lt; 4), p38 = 0x800,
    /// p3C = (owner +0x3C | its low nibble &lt;&lt; 4) &amp; 0xCFFFFFFF; kind 1: p34 0x100, p3C 0x7F0); none → null. The init
    /// FUN_021690CC puts the node at the position, scales 1.0. Then the node shown and running (FUN_02169030), collision
    /// +0x6C = the PrmData's records (+0x84), props reset (FUN_0207A878), +0x40 |= 8, the facing (vfunc 0x5C), motion
    /// CharaData +0x88 + offset, FUN_0207506C; the entry joins the live list, +0x14 = FUN_021696D0 and the kind setter
    /// runs.
    /// </summary>
    public BattleSupportObject? Create(BattleSupportChara sd, BattleObj owner, int dx, int dy, bool facing, int kind, bool ground)
    {
        var om = owner.Move;
        if (om is null || owner.Col is not { } oc) return null;
        bool left = owner.FacingLeft;                                                   // FUN_02168F6C
        int x = om.X + (left ? -dx : dx), y = om.Y + dy;
        int px;
        if (!host.StageClear(x + 0x800, y - 0x400) || !host.StageClear(x - 0x800, y - 0x400))
            px = left ? om.X + dx : om.X - dx;
        else px = om.X + (left ? -dx : dx);
        int py = y;
        if (ground) px = GroundX(owner, px, py);
        if (_free == 0) return null;
        uint o3C = owner.Col3C;
        uint p3C = o3C | (o3C & 0xF) << 4;
        uint p34 = oc.Flags34;
        if (kind == 1) { p34 = 0x100; p3C = 0x7F0; }
        var node = new BattleSupportNode(new Ov06CharaSprite(sd.Bank, sd.Motions, sd.Motion), sd.Motions)
        {
            Generators = new BattleGenerators(sd.Motions, sd.Tree),
            FacingSwap = sd.Flag8E,
        };
        var obj = host.Objects.Create(o => { o.SetNode(node); return sd; },
            p34 & 0xFFFFFFF0 | (p34 & 0xF) << 4, 0x800, p3C & 0xCFFFFFFF, 0, sd.ColWorks, _ => (px, py));
        if (obj is null) return null;
        _free--;
        var s = new BattleSupportObject { Obj = obj, Owner = owner, Kind = kind, Chara = sd, Node = node };
        node.Visible = true; node.Paused = false;                                       // FUN_02169030(sd, 1)
        obj.Props?.Reset();                                                             // FUN_0207A878
        obj.Col!.Flags40 |= 8;
        obj.SetFacing(facing);                                                          // vfunc 0x5C + FUN_0207506C
        node.Play(sd.Motion);                                                           // FUN_02023894(+0xC, +0x88 + offset, 0)
        _live.Add(s);
        s.EndCallback = null;                                                           // FUN_021696D0 returns
        switch (kind)                                                                   // 0x021726F8
        {
            case 5: case 9: s.Timer44 = 0x1E0; s.Sub46 = 0; s.Mode48 = 0; break;        // 0x02169A1C / 0x0216A06C
            case 6: s.Timer44 = 0x1E0; s.Sub46 = 0; s.Mode48 = 0; break;                // 0x02169E6C
            case 7: s.Timer44 = 0x1E0; s.Sub46 = 0; s.Mode48 = 1; s.Count47 = 0x3C; break;   // 0x02169A34
            case 8: s.Timer44 = 0x1E0; s.Sub46 = 0; s.Mode48 = 1; break;                // 0x0216A050
            // 0..4: 0x02169678 (nothing)
        }
        return s;
    }

    /// <summary>FUN_0216E6D4(owner, pos, out): the x stays when the floor top under (x, owner y) (FUN_02083788) is within
    /// 1 px of the owner's y; otherwise FUN_0216E730 moves it 4 px inside the owner's floor end on that side, from collision
    /// +0x88 / +0x8C (<see cref="IBattleSupportHost.FloorEdges"/>). Without those the x is kept (logged).</summary>
    public int GroundX(BattleObj owner, int x, int y)
    {
        var om = owner.Move!;
        // with no floor record under the point 0x0216293C reads record −1 (outside the table): not reproduced, x kept
        if (host.FloorTop(x, om.Y) is not { } top) return x;
        int d = om.Y - top;
        if (d < 0) d = -d;
        if (d < 0x101) return x;
        if (host.FloorEdges(owner) is not { } e)
        {
            if (!_loggedEdges) { host.Log("Battle: support placement FUN_0216E730 without collision +0x88 / +0x8C; x kept"); _loggedEdges = true; }
            return x;
        }
        int ox = om.X, l = ox - e.Left, r = ox + e.Right;                               // FUN_0216E730
        if (x < ox) return l + 0x400;
        if (ox < x) return r - 0x400;
        return r - ox < ox - l ? r - 0x400 : l + 0x400;
    }

    /// <summary>The task FUN_021691CC: the released entries go back to the free list, then per live entry: (+0x3A bit 4:
    /// FUN_02169344, never set); in a pit (collision +0x78 bit 0x400000) FUN_02169630; alive (+0x38 = 0): the kind's state
    /// and the callback (+0x10 with +0x18); either false → +0x38 = 1, the motion and the note track sleep, collision
    /// +0x3C |= 0x10000000 (FUN_0207CE7C: no hurt boxes), move +0x34 |= 0x400; ending: the end state +0x38.</summary>
    public void Update()
    {
        if (Asleep) return;
        _free += _released.Count;
        _released.Clear();
        foreach (var s in _live.ToArray())
        {
            if (!_live.Contains(s)) continue;
            var col = s.Obj!.Col!;
            if ((col.Flags78 & 0x400000) != 0) { Pit(s); continue; }
            if (s.End38 == 0)
            {
                bool alive = State(s);
                bool ok = s.Callback?.Invoke(s) ?? true;
                if (!alive || !ok)
                {
                    s.End38 = 1;
                    s.Node!.Paused = true;                                              // FUN_020282F4(motion task)
                    s.NotesAsleep = true;                                               // FUN_020282F4(track task)
                    HurtBits(s.Obj, 0x10000000);                                        // FUN_0207CE7C
                    col.Move.Flags |= 0x400;
                }
            }
            else EndState(s);
        }
    }

    /// <summary>FUN_02169630: the end callback, the motion and note track sleep, FUN_02168F88.</summary>
    private void Pit(BattleSupportObject s)
    {
        s.EndCallback?.Invoke(s);
        s.Node!.Paused = true;
        s.NotesAsleep = true;
        Release(s);
    }

    /// <summary>FUN_02168F88: the node hidden and its motion stopped (FUN_02169030(sd, 0); the motion controller's
    /// vfunc 0x68 / 0x70 stop is display state), the object removed (FUN_02083648), the entry to the released list.</summary>
    public void Release(BattleSupportObject s)
    {
        s.Node!.Visible = false;
        s.Node.Paused = true;
        host.Objects.Remove(s.Obj!);
        _live.Remove(s);
        _released.Add(s);
    }

    /// <summary>The end states 0x021726E8: 1 = 0x0216943C (effect 0x220007 on the node, → 2), 2 = 0x021694A4 (eight
    /// steps of node scale x 1.0 → 0.1 and y 1.0 → 1.25 from the statics 0x0217299C / 0x021729C4, initialised once in the
    /// function; past 7: scale x 0, hidden, → 3), 3 = 0x02169630.</summary>
    private void EndState(BattleSupportObject s)
    {
        switch (s.End38)
        {
            case 1:
                host.VanishEffect(s);
                s.End38++;
                break;
            case 2:
            {
                ReadOnlySpan<int> sx = [0x1000, 0xE66, 0xCCC, 0xB33, 0x999, 0x800, 0x666, 0x4CC, 0x333, 0x199];
                ReadOnlySpan<int> sy = [0x1000, 0x1066, 0x10CC, 0x1133, 0x1199, 0x1200, 0x1266, 0x12CC, 0x1333, 0x1400];
                int c = ++s.Count39;
                s.Node!.ScaleX = sx[c];
                s.Node.ScaleY = sy[c];
                if (c > 7)
                {
                    s.Node.ScaleX = 0;
                    s.Node.Visible = false;
                    s.End38++;
                }
                break;
            }
            case 3:
                Pit(s);
                break;
        }
    }

    private int Damage(BattleSupportObject s) => s.Obj!.Col!.Damage;               // collision +0x134

    /// <summary>The states 0x02172720[kind].</summary>
    private bool State(BattleSupportObject s) => s.Kind switch
    {
        0 or 1 or 2 => State0(s),
        3 => State3(s),
        4 => State4(s),
        5 or 7 => State5(s),
        6 => State6(s),
        8 or 9 => State8(s),
        _ => true,                                                                      // past the table: not reached (kinds 0–9 in chr_s.bin)
    };

    /// <summary>0x0216967C: no note track → alive; else alive while the motion runs and the life (− damage) is &gt; 0.</summary>
    private bool State0(BattleSupportObject s)
    {
        if (s.Notes is null) return true;
        if (s.MotionEnded) return false;
        s.Life -= Damage(s);
        return s.Life > 0;
    }

    /// <summary>0x021696D4: life − damage (&lt; 0 → +0x3A |= 2); alive while the motion runs.</summary>
    private bool State3(BattleSupportObject s)
    {
        s.Life -= Damage(s);
        if (s.Life < 0) s.Flags3A |= 2;
        return !s.MotionEnded;
    }

    /// <summary>0x02169718: life − damage ≤ 0 → ends. With a target (+0x33 ≠ 0xFF, once: +0x3A bit 8) the object moves
    /// to the target character + (+0x34, +0x36) with a swept stage test (<see cref="Place4"/>; the target comes from deck
    /// code 10, i.e. the deck's choice mode FUN_02078A04 / FUN_02076510). With +0x3A bit 0x10 (note command 0x1C), when the
    /// floor record 16 px above it (FUN_020837B0) equals +0x30, FUN_0207D11C(col, 0) and the bit is cleared. Alive while
    /// the motion runs.</summary>
    private bool State4(BattleSupportObject s)
    {
        bool ended = s.MotionEnded;
        s.Life -= Damage(s);
        if (s.Life < 1) return false;
        if ((s.Flags3A & 8) == 0 && s.Target33 != 0xFF) Place4(s);
        var m = s.Move!;
        if ((s.Flags3A & 0x10) != 0 && s.FloorRec30 == host.RecordAt(m.X, m.Y - 0x1000))
        {
            PassFloors(s.Obj!.Col!, false);
            s.Flags3A &= 0xEF;
        }
        return !ended;
    }

    /// <summary>
    /// 0x02169718's targeting (0x02169770…0x021699B0), once (+0x3A bit 8): T = the target's object (battle +0xDC[+0x33] →
    /// chara +0x1A8), d = (+0x34 · 0x100 · (1 − 2·T's facing FUN_02168F6C), +0x36 · 0x100), the destination = T's move
    /// position + d. Two boxes (1/256 px): at the destination x ± 0x400 with this object's body box (+0x70) y ± half
    /// height, and at T's position x ± 0x400 with T's body box. FUN_0207D370 → collision manager +0x148 = 0x0207E634
    /// (set by FUN_02161BBC) → FUN_0216220C(map, destination box, T's box, d, out, &amp;hits, 0) sweeps from T to the
    /// destination; FUN_0207D260 → +0x124 = 0x0207E338 case 6 maps the hits (1 top → 1, 4 bottom → 2, 8 left → 4, 2 right
    /// → 8). Top / bottom move y back by (box edge − pushed edge), left / right x. The move object's previous position =
    /// its current one, the current one = the result; facing = T's x − x &lt; 0 (FUN_02083950); collision +0x98 / +0x90 =
    /// −1 and +0x9C = 0 (both slots); with +0x3A bit 0x10: FUN_0207D11C(col, 1) and +0x30 = T's collision +0x90. Then
    /// +0x3A |= 8.
    /// </summary>
    private void Place4(BattleSupportObject s)
    {
        if (host.CharaObject(s.Target33) is not { } t || t.Move is not { } tm || s.Move is not { } m || s.Obj?.Col is not { } col)
            return;
        if (t.BodyBox is not { } tb || s.Obj.BodyBox is not { } sb)
        {
            if (!_loggedTarget) { host.Log("Battle: support kind 4 targeting without a body box (+0x70); not placed"); _loggedTarget = true; }
            return;
        }
        int dx = s.Off34 * 0x100 * (t.FacingLeft ? -1 : 1);
        int dy = s.Off36 << 8;
        int destX = tm.X + dx, destY = tm.Y + (s.Off36 << 8);
        int[] box = [destX - 0x400, destY + (sb.Y - sb.HalfHeight) * 0x100, destX + 0x400, destY + (sb.Y + sb.HalfHeight) * 0x100];
        int[] prev = [tm.X - 0x400, tm.Y + (tb.Y - tb.HalfHeight) * 0x100, tm.X + 0x400, tm.Y + (tb.Y + tb.HalfHeight) * 0x100];
        int x = destX, y = destY;
        if (host.SweepBox(box, prev, dx, dy) is { } r)
        {
            uint hits = r.Hits, mapped = 0;                                                  // 0x0207E338 case 6
            if ((hits & 1) != 0) mapped |= 1;
            if ((hits & 4) != 0) mapped |= 2;
            if ((hits & 8) != 0) mapped |= 4;
            if ((hits & 2) != 0) mapped |= 8;
            if ((mapped & 1) != 0) y = destY - (box[1] - r.Push[1]);
            if ((mapped & 2) != 0) y = destY - (box[3] - r.Push[3]);
            if ((mapped & 4) != 0) x = destX - (box[0] - r.Push[0]);
            if ((mapped & 8) != 0) x = destX - (box[2] - r.Push[2]);
        }
        else if (!_loggedTarget) { host.Log("Battle: support kind 4 targeting without the stage sweep (FUN_0216220C)"); _loggedTarget = true; }
        m.PrevX = m.X; m.PrevY = m.Y;
        m.X = x; m.Y = y;
        s.Obj.SetFacing(tm.X - x < 0);                                                       // FUN_02083950
        for (int i = 0; i < 2; i++)
        {
            col.FloorRec98[i] = -1;
            col.FloorRec90[i] = col.FloorRec98[i];
            col.FloorKind9C[i] = 0;
        }
        if ((s.Flags3A & 0x10) != 0)
        {
            PassFloors(col, true);                                                           // FUN_0207D11C(col, 1)
            s.FloorRec30 = t.Col?.FloorRec90[0] ?? -1;
        }
        s.Flags3A |= 8;
    }

    /// <summary>FUN_0207CE7C(col, bits): +0x3C |= bits and, on the hurt records (+0x14 bit 0x20000000), +0x1C and their
    /// engine node's mask.</summary>
    public static void HurtBits(BattleObj obj, uint bits)
    {
        obj.Col3C |= bits;
        foreach (var r in obj.Records)
            if ((r.Flags14 & BattleHitBox.HurtBox) != 0)
            {
                r.Flags1C |= bits;
                if (r.Node is { } n) n.Mask14 |= bits;
            }
    }

    /// <summary>FUN_0207D11C(col, on).</summary>
    private static void PassFloors(BattleHitObject col, bool on)
    {
        if (!on) { col.Flags78 &= 0xFFFDFFFF; return; }
        if ((col.Flags78 & 0x20000) != 0) return;
        for (int i = 0; i < 2; i++) col.FloorRec98[i] = col.FloorRec90[i];
        col.Flags78 |= 0x20000;
    }

    private void Jump(BattleSupportObject s, int n)
    {
        if (s.Node!.JumpToMarker(n) is { } j) s.Notes?.SyncFrame(j.Frame);
    }

    /// <summary>0x02169A58 (kinds 5 / 7): the floating helper that follows the owner (sub-states +0x46, marker sections
    /// 1 wait, 2 move, 3 act).</summary>
    private bool State5(BattleSupportObject s)
    {
        bool ended = s.MotionEnded;
        var col = s.Obj!.Col!;
        bool common = false, b = false;
        switch (s.Sub46)
        {
            case 0:
                col.Move.Flags |= 2;
                PassFloors(col, true);
                s.Sub46 = 1;
                break;
            case 1: Jump(s, 1); s.Sub46 = 2; common = true; break;
            case 2: common = true; break;
            case 3: Jump(s, 2); s.Sub46 = 4; b = true; break;
            case 4: b = true; break;
            case 5:
                Jump(s, 3); s.Sub46 = 6;
                goto case 6;
            case 6:
                if (s.Node!.MarkerValue() == 1) { Jump(s, 1); s.Sub46 = 1; s.Count47 = 0; }
                break;
        }
        if (common)
        {
            if (--s.Timer44 < 1) return false;
            if (!C48(s) && Cb0(s)) s.Sub46 = 3;
        }
        else if (b)
        {
            if (--s.Timer44 < 1) return false;
            if (!C48(s) && !Cb0(s)) s.Sub46 = 1;
        }
        s.Life -= Damage(s);
        if (s.Life < 1) return false;
        return !ended;
    }

    /// <summary>FUN_02169C48: after 60 frames (+0x47) → sub-state 5; mode 1 holds the count at 60 and waits for the
    /// owner's state 9.</summary>
    private bool C48(BattleSupportObject s)
    {
        int c = (sbyte)s.Count47;
        s.Count47++;
        if (s.Mode48 == 0)
        {
            if (c > 0x3C) { s.Sub46 = 5; return true; }
        }
        else if (c > 0x3C)
        {
            s.Count47 = 0x3C;
            if (host.CharaState(s.Player) == 9) { s.Sub46 = 5; return true; }
        }
        return false;
    }

    /// <summary>FUN_02169CB0: toward 32 px behind and 16 px above the owner (chara +0x1A8), a quarter of the distance,
    /// at most 4 px per axis; within 1/8 px... (|d| &lt; 0x20 both) it snaps there, takes the owner's facing and returns
    /// false. The facing follows x moves of more than 1 px (+0x3C). FUN_02169E48 sets the position (previous = current).</summary>
    private bool Cb0(BattleSupportObject s)
    {
        var m = s.Move!;
        if (host.CharaObject(s.Player) is not { Move: { } o } owner) return false;
        int off = owner.FacingLeft ? 0x2000 : -0x2000;
        int dx = Quarter(o.X + off - m.X), dy = Quarter(o.Y - 0x1000 - m.Y);
        int nx, ny;
        bool r;
        if (Math.Abs(dx) < 0x20 && Math.Abs(dy) < 0x20)
        {
            nx = o.X + off; ny = o.Y - 0x1000;
            s.Obj!.SetFacing(owner.FacingLeft);                                         // FUN_02083950
            r = false;
        }
        else
        {
            dx = Math.Clamp(dx, -0x400, 0x400);
            dy = Math.Clamp(dy, -0x400, 0x400);
            nx = dx + m.X; ny = dy + m.Y;
            if (Math.Abs(s.LastX3C - nx) > 0x100)
            {
                if (nx < s.LastX3C) s.Obj!.SetFacing(true);
                else if (s.LastX3C < nx) s.Obj!.SetFacing(false);
                s.LastX3C = nx;
            }
            r = true;
        }
        SetPos(m, nx, ny);
        return r;
    }

    private static int Quarter(int v) => (v + (int)((uint)(v >> 1) >> 0x1E)) >> 2;   // signed / 4 toward zero

    /// <summary>FUN_02169E48: previous = current, current = (x, y).</summary>
    private static void SetPos(BattleMoveObject m, int x, int y)
    {
        m.PrevX = m.X; m.PrevY = m.Y;
        m.X = x; m.Y = y;
    }

    /// <summary>0x02169E84 (kind 6): walks after the owner (collision +0x78 |= 0x4000000 first).</summary>
    private bool State6(BattleSupportObject s)
    {
        bool ended = s.MotionEnded;
        bool common = false;
        switch (s.Sub46)
        {
            case 0: s.Obj!.Col!.Flags78 |= 0x4000000; s.Sub46 = 1; break;                // FUN_02169420(obj, 1)
            case 1: Jump(s, 1); s.Sub46 = 2; common = true; break;
            case 2: common = true; break;
            case 3:
                Jump(s, 2); s.Sub46 = 4;
                goto case 4;
            case 4:
                if (!Fa0(s)) s.Sub46 = 1;
                break;
        }
        if (common && Fa0(s)) s.Sub46 = 3;
        if (--s.Timer44 < 1) return false;
        s.Life -= Damage(s);
        if (s.Life < 1) return false;
        return !ended;
    }

    /// <summary>FUN_02169FA0: d = (owner x − x) / 12 (FUN_0200D12C); |d| &lt; 0x100 → vx (+0x24) = 0, false; else
    /// clamped to ±0x20 into the input vx (+0x2C), facing by its sign, true.</summary>
    private bool Fa0(BattleSupportObject s)
    {
        var m = s.Move!;
        if (host.CharaObject(s.Player) is not { Move: { } o }) return false;
        int d = (o.X - m.X) / 0xC;
        if (Math.Abs(d) < 0x100) { m.Vx = 0; return false; }
        d = Math.Clamp(d, -0x20, 0x20);
        if (d < 0) s.Obj!.SetFacing(true);
        else if (d > 0) s.Obj!.SetFacing(false);
        m.InVx = (short)d;
        return true;
    }

    /// <summary>0x0216A084 (kinds 8 / 9): the helper that copies the owner's movement (sub-states 1/3/7/9/0xB play marker
    /// sections 1/2/3/4/5 by FUN_0216A604's answer; 5 = section 6 until marker 1; 0xD falls; it goes to 0xD when the
    /// owner is in state 0x10 and was not at the start, or after 40 frames).</summary>
    private bool State8(BattleSupportObject s)
    {
        bool ended = s.MotionEnded;
        var col = s.Obj!.Col!;
        int p = s.Player;
        int Dir(int a) => a switch { 0 => 1, 1 => 3, 2 => 7, 3 => 9, 4 => 0xB, _ => -1 };
        void Pick(int keep)
        {
            int a = A604(s);
            if (a == keep) return;
            int n = Dir(a);
            if (n >= 0) s.Sub46 = (byte)n;
        }
        switch (s.Sub46)
        {
            case 0:
                if ((uint)p < 4) _owner10[p] = host.CharaState(p) == 0x10;
                col.Move.Flags |= 2;
                PassFloors(col, true);
                col.Flags78 |= 0x4000000;
                s.Sub46 = 1;
                break;
            case 1:
                Jump(s, 1); s.Sub46 = 2;
                goto case 2;
            case 2:
                if (--s.Timer44 < 1) return false;
                if (!A568(s))
                {
                    int a = A604(s);
                    if (a != 0 && Dir(a) is var n && n >= 0) s.Sub46 = (byte)n;
                }
                break;
            case 3:
                Jump(s, 2); s.Sub46 = 4;
                goto case 4;
            case 4:
                if (--s.Timer44 < 1) return false;
                if (!A568(s)) Pick(1);
                break;
            case 5:
                Jump(s, 6); s.Sub46 = 6;
                goto case 6;
            case 6:
                if (s.Node!.MarkerValue() == 1) { Jump(s, 1); s.Sub46 = 1; s.Count47 = 0; }
                break;
            case 7:
                Jump(s, 3); s.Sub46 = 8;
                goto case 8;
            case 8:
                if (!A5D0(s)) Pick(2);
                break;
            case 9:
                Jump(s, 4); s.Sub46 = 10;
                goto case 10;
            case 10:
                if (!A5D0(s)) Pick(3);
                break;
            case 0xB:
                Jump(s, 5); s.Sub46 = 0xC;
                goto case 0xC;
            case 0xC:
            {
                int a = A604(s);
                if (a is >= 0 and <= 3) s.Sub46 = (byte)Dir(a);                        // 4 is never returned
                break;
            }
            case 0xD:
                if (--s.Timer44 < 1) return false;
                col.Move.Flags &= ~2u;
                break;
        }
        int c = s.Sub46;
        if (c is not (0xD or 1 or 9 or 0xA or 5 or 6)
            && ((uint)p < 4 && !_owner10[p] || s.Timer44 < 0x1B8) && host.CharaState(p) == 0x10)
            s.Sub46 = 0xD;
        s.Life -= Damage(s);
        if (s.Life < 1) return false;
        return !ended;
    }

    /// <summary>FUN_0216A568: like FUN_02169C48 with the owner's state 8.</summary>
    private bool A568(BattleSupportObject s)
    {
        int c = (sbyte)s.Count47;
        s.Count47++;
        if (s.Mode48 == 0)
        {
            if (c > 0x3C) { s.Sub46 = 5; return true; }
        }
        else if (c > 0x3C)
        {
            s.Count47 = 0x3C;
            if (host.CharaState(s.Player) == 8) { s.Sub46 = 5; return true; }
        }
        return false;
    }

    /// <summary>FUN_0216A5D0: mode 0 only, after 60 frames → sub-state 5.</summary>
    private bool A5D0(BattleSupportObject s)
    {
        if (s.Mode48 != 0) return false;
        int c = (sbyte)s.Count47;
        s.Count47++;
        if (c > 0x3C) { s.Sub46 = 5; return true; }
        return false;
    }

    /// <summary>FUN_0216A604: toward 16 px behind the owner at its height: dx = (target − x) / 3 (FUN_0200D12C), dy = the
    /// full difference; both within (0x10, 0x100) → snap, the owner's facing, 0. Else clamped to ±8 px; 1 when x moved
    /// more than 1 px since +0x3C (facing by direction), 2 / 3 when y moved up / down more than 1 px since +0x40 (y wins),
    /// else 0.</summary>
    private int A604(BattleSupportObject s)
    {
        var m = s.Move!;
        if (host.CharaObject(s.Player) is not { Move: { } o } owner) return 0;
        int off = owner.FacingLeft ? 0x1000 : -0x1000;
        int dx = (o.X + off - m.X) / 3, dy = o.Y - m.Y;
        int r = 0, nx, ny;
        if (Math.Abs(dx) < 0x10 && Math.Abs(dy) < 0x100)
        {
            nx = o.X + off; ny = o.Y;
            s.Obj!.SetFacing(owner.FacingLeft);
            SetPos(m, nx, ny);
            return 0;
        }
        dx = Math.Clamp(dx, -0x800, 0x800);
        dy = Math.Clamp(dy, -0x800, 0x800);
        nx = dx + m.X; ny = dy + m.Y;
        int t = s.LastX3C - nx;
        if (Math.Abs(t) > 0x100)
        {
            if (t > 0) s.Obj!.SetFacing(true);
            else if (t < 0) s.Obj!.SetFacing(false);
            r = 1;
        }
        s.LastX3C = nx;
        int t2 = s.LastY40 - ny;
        if (Math.Abs(t2) > 0x100) r = t2 > 0 ? 2 : 3;
        s.LastY40 = ny;
        SetPos(m, nx, ny);
        return r;
    }
}

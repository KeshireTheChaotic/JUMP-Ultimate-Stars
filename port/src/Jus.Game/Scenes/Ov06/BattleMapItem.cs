using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>What the item code needs from the battle (the battle work DAT_02172960, the effects, the sound).</summary>
public interface IBattleItemHost
{
    /// <summary>FUN_02031070 on *(0x020A0DA8) + 4 (the shared MT19937).</summary>
    IBattleRandom Random { get; }
    /// <summary>FUN_0207342C(arc, n).</summary>
    void PlaySe(int arc, int n);
    /// <summary>FUN_0206C7FC(id, x, y, 0) at world pixel (x, y).</summary>
    void Effect(uint id, int x, int y);
    /// <summary>FUN_0206C7FC(id, 0, 0, 0) re-parented to player p's character node (FUN_021544C8 with chara +0x1A8 → +8).</summary>
    void CharaEffect(int player, uint id);
    /// <summary>Battle work +0x158: the player count.</summary>
    int PlayerCount { get; }
    /// <summary>Battle work +0x4C + 4p: the rank (players ahead).</summary>
    int Rank(int player);
    /// <summary>Battle work +0xC8: the rules are active.</summary>
    bool RulesActive { get; }
    /// <summary>Battle work +0xAC: the score mode.</summary>
    int RuleMode { get; }
    /// <summary>Battle work +0x1C + 4p += 1 (p = −1 reaches +0x18, as the original's index does).</summary>
    void BumpScore(int player);
    /// <summary>FUN_0214FFA8(battle): +0xCA ? max(0, +0xC6 − Σ +0x1C[i] over +0x14 players) : 0.</summary>
    int RemainingTarget { get; }
}

/// <summary>An item's data block (BattleMapItem.cpp; 0x2C bytes, 0x60 of them at item work +0x164, free list +0x154, used
/// list +0x15C): +0xC the work, +0x10 update, +0x14 end, +0x18 pit, +0x1C current motion id, +0x20 s16 timer, +0x22 kind,
/// +0x23 spawn slot, +0x27 motion step, +0x28 out-of-world callback. The CPU reads +0x20 / +0x22
/// (<see cref="Ov11.AiFieldObject.Data20"/> / <see cref="Ov11.AiFieldObject.Data22"/>).</summary>
public sealed class BattleItem
{
    internal BattleItem(BattleMapItems work) => Work = work;
    public BattleMapItems Work { get; }
    public BattleObj? Obj { get; internal set; }
    internal Action<BattleObj, BattleItem> Update10 = static (_, _) => { };
    internal Action<BattleObj, BattleItem> End14 = static (_, _) => { };
    internal Action<BattleObj, BattleItem> Pit18 = static (_, _) => { };
    internal Action<BattleObj, BattleItem> Out28 = static (_, _) => { };
    public int Motion1C { get; internal set; }
    public short Timer20 { get; internal set; }
    public byte Kind22 { get; internal set; }
    public byte Slot23 { get; internal set; }
    public byte Step27 { get; internal set; }
}

/// <summary>
/// An item's 'SP01' node and 'GN01' child (BattleMapItemInit 0x021652D8). The motion is looked up in the item archives' motion sets
/// (FUN_02023894 → FUN_0201C170 finds it in any mounted set). Motion controller calls: vfunc 0x68 / 0x6C (ended flag),
/// 0xA0 / 0xB8 (time), 0xEC (marker jump, <see cref="BattleNoteBranch.MarkerJump"/>), 0xFC (0x0201C06C: next "Marker"
/// key whose value &amp; 0xFFF0 is 0xFF80) and 0x100 (0x0201C108: motion +0x32 |= 4; FUN_0201F7EC bypasses the next marker loop).
/// </summary>
public sealed class BattleItemNode(IReadOnlyList<(DstxBank Bank, AlmtMotionSet Set)> sources, int drawPrio = 0x4E000) : IBattleObjNode
{
    private Ov06CharaSprite? _sprite;
    private AlmtMotionSet? _set;
    private int _starts;
    private List<(int Frame, int Value)> _markers = [];
    private BattleGenerators? _generators;
    public int? DrawPrio => drawPrio;

    internal void StepGenerators(BattleEffects effects, BattleObj item)
    {
        if (_generators is null || _sprite is null || item.Move is not { } move) return;
        _generators.Evaluate(_sprite.MotionId, _starts, _sprite.Frame, (node, id) =>
            BattleGenerators.Spawn(effects, node, id, () => (move.X >> 8, move.Y >> 8), () => FacingLeft));
    }

    internal void ClearGenerators() => _generators?.RemoveAll();

    public bool FacingLeft => _sprite?.Flipped ?? false;
    public void SetFacing(bool left) { if (_sprite is not null) _sprite.Flipped = left; }
    public bool Visible { get; set; } = true;
    /// <summary>The motion's ended flag (+0x28: vfunc 0x68 reads it, vfunc 0x70 sets it, vfunc 0x6C clears it).</summary>
    public bool Ended { get; private set; }
    /// <summary>Motion +0x32 bit 2 (vfunc 0x100 = 0x0201C108).</summary>
    public bool Flag32Bit4 { get; private set; }
    internal bool LoopJumped { get; private set; }
    public int MotionId => _sprite?.MotionId ?? -1;
    public int Frame => _sprite?.Frame ?? 0;
    public (AlmtMotionSet Set, int MotionId, int Starts, int Frame)? CollisionMotion =>
        _sprite is null || _set is null ? null : (_set, _sprite.MotionId, _starts, _sprite.Frame);

    /// <summary>FUN_02023894(node, id, 0): time 0; a motion no loaded set has leaves the node as it is.</summary>
    public void Play(int id)
    {
        foreach (var (bank, set) in sources)
        {
            if (set.Motions.All(m => m.Id != id)) continue;
            bool flip = FacingLeft;
            if (_sprite is null || !ReferenceEquals(_set, set) || !ReferenceEquals(_sprite.Bank, bank))
                _sprite = new Ov06CharaSprite(bank, set, id) { Flipped = flip };
            else _sprite.SetMotion(id);
            if (!ReferenceEquals(_set, set))
            {
                _generators?.RemoveAll();
                _generators = BattleGenerators.Item(set);
            }
            _set = set;
            _markers = MarkerKeys(set, id);
            Flag32Bit4 = false;
            _starts++;
            return;
        }
    }

    /// <summary>vfunc 0x6C.</summary>
    public void ClearEnded() => Ended = false;
    /// <summary>vfunc 0xB8 (FUN_02155998 reads the time with vfunc 0xA0 before a motion change).</summary>
    public void SetFrame(int frame) => _sprite?.SetFrame(frame);
    /// <summary>vfunc 0x100.</summary>
    public void SetFlag32Bit4() => Flag32Bit4 = true;

    /// <summary>vfunc 0xEC(target).</summary>
    public void MarkerJump(int target)
    {
        if (_set is null || _sprite is null) return;
        if (BattleNoteBranch.MarkerJump(_set, _sprite.MotionId, target) is { } j) _sprite.SetFrame(j.Frame);
    }

    /// <summary>vfunc 0xFC = 0x0201C06C: from the current key index (vfunc 0x108 = 0x0201FCD0: the last key whose frame
    /// is ≤ the time) on, the first later key (vfunc 0x10C = count, 0x104 = value) with value &amp; 0xFFF0 == 0xFF80 sets the
    /// time to its frame (vfunc 0xF4 = 0x0201C01C → 0xF8 = 0x0201F9E8). Without a keyed "Marker" track nothing happens.</summary>
    public void MarkerNext()
    {
        if (_set is null || _sprite is null) return;
        var keys = MarkerKeys(_set, _sprite.MotionId);
        if (keys.Count == 0) return;
        int cur = 0;
        for (int i = 0; i < keys.Count; i++) if (keys[i].Frame <= _sprite.Frame) cur = i;
        for (int i = cur + 1; i < keys.Count; i++)
            if ((keys[i].Value & 0xFFF0) == 0xFF80) { _sprite.SetFrame(keys[i].Frame); return; }
    }

    internal static List<(int Frame, int Value)> MarkerKeys(AlmtMotionSet set, int motionId)
    {
        var list = new List<(int, int)>();
        int prop = set.PropertyIndex("Marker");
        if (prop < 0) return list;
        foreach (var (_, t) in set.MotionTracks(motionId))
        {
            if (!t.Keyed || t.Property != prop) continue;
            var d = set.Data;
            for (int p = t.Offset; ; p += 4)
            {
                int f = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p));
                if (f == 0xFFFF) break;
                list.Add((f, BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p + 2))));
            }
            break;
        }
        return list;
    }

    /// <summary>The motion task (FUN_0201C118 → FUN_0201BDEC): a non-looping motion whose time passes its length ends
    /// (vfunc 0x70) and holds.</summary>
    public void StepMotion()
    {
        LoopJumped = false;
        if (_sprite is null || _set is null) return;
        var m = _set.Get(_sprite.MotionId);
        if (!m.Loop && _sprite.Frame + 1 > m.Length) Ended = true;
        int before = _sprite.Frame;
        _sprite.Update();
        if (_sprite.Frame == before || _markers.Count == 0) return;
        // FUN_0201F7EC: the current FF8n marker jumps to FF0n. Bit 2
        // bypasses the next new loop marker once, allowing strike release.
        int MarkerAt(int frame)
        {
            int marker = -1;
            foreach (var key in _markers)
            {
                if (key.Frame > frame) break;
                marker = key.Value;
            }
            return marker;
        }
        int marker = MarkerAt(_sprite.Frame);
        if ((marker & 0xFFF0) != 0xFF80 || marker == MarkerAt(before)) return;
        if (Flag32Bit4) { Flag32Bit4 = false; return; }
        int target = marker & 0xF | 0xFF00;
        if (BattleNoteBranch.MarkerJump(_set, _sprite.MotionId, target) is { } jump)
        {
            _sprite.SetFrame(jump.Frame);
            LoopJumped = true;
            Ended = false;
        }
    }

    public void Draw(IScreen screen, int x, int y)
    {
        if (!Visible || _sprite is null) return;
        _sprite.Draw(screen, x, y);
    }
}

/// <summary>
/// BattleMapItem.cpp (overlay 6): the item work of BattleMapLoadItem 0x021644C4 (0x11E4 bytes, global 0x02172988), its task
/// FUN_021650D0 (priority 0x8A000, created by BattleMapInit 0x02161CB4 with callback 0x02162E54) and the item objects.
///
/// <para>Load (BattleMapLoadItem(mob item block, jpower = Battle_Add kind 0, symbol = FUN_02150F68(rule))): +0x14C spawn
/// points = block +1 when 0x020AFEBB (items on) else 0; archives item/item.aar, the stage's item archive (0x02172568[data
/// +0]: item/item01.aar / item02.aar, group 0x300000), item/J_Power.aar (0x3000A0) with jpower, item/symbolNN.aar
/// (0x3000C0, NN = 0x020AFEA4) with symbol (+0x86 = 1); the collision records chr/col/item.bin (Battle_PrmDataInit(2, 0),
/// work +0x20); +0x28 the box table (data +0x14, rule 0xC (0x020AFEA0): ov06 0x02172570 and +0x153 = 0x020AFEA4·2 + 8,
/// else +0x153 = −1); four box spawn tries; the weights +0x88 (4 rows × 12) from item/itemprob.ipf (4 × 6 s16) and the
/// block's rates (see <see cref="Weights"/>); +0x14E = data +2. The scene updates the shared item palettes
/// (CommonPaletteAnime kinds 3/4, +0x30…+0x7C).</para>
///
/// <para>Objects (BattleMapItemInit 0x021652D8 callback; update list 1; destroy FUN_02165528 returns the data block):
/// items FUN_02164D48 (category 1: +0x34 0x100; kinds 8–0x15 +0x38 0x4000, 0x18–0x1D 0x8000; 0x3D the bomb, category 3,
/// +0x34 0x400; 0xC0 the symbol coin, +0x3C | 0x40000000), boxes FUN_021657D4 (category 2, +0x34 0x200), and the strike
/// FUN_02166524 (kinds 0x34–0x39 used; +0x34 = the user's player bits, so category 9). Picking up is the collision
/// manager's FUN_02081DDC (<see cref="BattleHitResolver.DirectContacts"/>): both objects get +0x40 bit 0x800, the
/// picker the item record's data +4 / +5 (heal / gauge, read by FUN_02158B20 in BattleFighterLink.Ability.cs) and
/// +0x172 / +0x173 status starts (FUN_02158ED0).</para>
///
/// The 0x8A000 task is not gated by hit-stop: the map's FUN_02162D18 / FUN_02162D28 only set / clear map +0x3C bit 3,
/// which the conveyor readers FUN_021629A4 / FUN_02162A1C test, and the task callback 0x02162E54 tests nothing. The props
/// reset's deletion branch is translated (BattleColProps.Reset).
/// </summary>
public sealed class BattleMapItems
{
    public const int PoolSize = 0x60;
    /// <summary>ov06 data tables (JUS tables, range 021715F0): player bit → index 0x021715F0, row by count·4 + rank
    /// 0x021715F4, J Power items 0x02171608 (9 × {stat index, amount, effect}), item bases 0x02171624 and variant counts
    /// 0x02171630 (12 each).</summary>
    public const uint TableAddress = 0x021715F0, ArchiveTableAddress = 0x02172568, TutorialBoxTableAddress = 0x02172570;

    private readonly BattleObjManager _man;
    private readonly IBattleItemHost _host;
    private readonly BattleColWorks? _works;
    private readonly byte[] _mob;          // the .mob (spawn-point cooldowns +9 are written in place)
    private readonly int _data;            // work +0x24 = item block + 4
    private readonly byte[] _boxTable;     // work +0x28 (3 × 4 bytes)
    private readonly byte[] _tables;       // 0x021715F0 .. 0x0217163B
    private readonly List<(DstxBank Bank, AlmtMotionSet Set)> _sources = [];
    private readonly short[] _jpower;      // 0x020AFF3C: stage work +0x60 (s16 by index)
    private readonly Action<int, int>? _jpowerAdd;
    private int _free = PoolSize;

    /// <summary>Work +0x88: 4 rows × 12 weights (row stride 0x30).</summary>
    public int[,] Weights { get; } = new int[4, 12];
    /// <summary>+0x84 / +0x85 / +0x86.</summary>
    public bool JPower { get; }
    public bool Symbol { get; }
    public bool SymbolStart { get; private set; }
    /// <summary>+0x148: spawn points in use (bit per point).</summary>
    public uint Busy148 { get; private set; }
    /// <summary>+0x14C spawn-point count, +0x14D boxes, +0x14E interval, +0x150 coin timer, +0x152 coins, +0x153 forced kind.</summary>
    public int SpawnCount { get; }
    public int Boxes { get; private set; }
    public short Interval { get; private set; }
    public ushort CoinTimer { get; private set; }
    public int Coins { get; private set; }
    public sbyte ForcedKind { get; }
    public int FreeData => _free;
    /// <summary>The items' node sources (also registered with the effects so FUN_0206C7FC finds 0x3000xx).</summary>
    public IReadOnlyList<(DstxBank Bank, AlmtMotionSet Set)> Sources => _sources;

    private int SpawnBase => _data + 0x20;
    private int PowerBase => _data + 0x20 + _mob[_data - 3] * 0xC;   // work +0x80 = data +0x20 + block[1]·0xC
    private int PowerCount => _mob[_data + 0x10];

    /// <param name="mob">The stage .mob bytes.</param>
    /// <param name="itemBlock">Its item block offset (u32 at +4).</param>
    /// <param name="itemsOn">0x020AFEBB.</param>
    /// <param name="setupRule">0x020AFEA0.</param>
    /// <param name="symbolNumber">0x020AFEA4.</param>
    /// <param name="itemProb">item/itemprob.ipf (4 × 6 s16).</param>
    /// <param name="tables">ov06 0x021715F0 (0x4C bytes).</param>
    /// <param name="tutorialBoxes">ov06 0x02172570 (12 bytes).</param>
    public BattleMapItems(BattleObjManager man, IBattleItemHost host, BattleColWorks? works, byte[] mob, int itemBlock,
        bool jpower, bool symbol, bool itemsOn, int setupRule, int symbolNumber, byte[] itemProb, byte[] tables,
        byte[] tutorialBoxes, IEnumerable<(DstxBank, AlmtMotionSet)> sources, short[]? jpowerStats = null, Action<int, int>? jpowerAdd = null)
    {
        _man = man; _host = host; _works = works; _mob = mob; _tables = tables;
        _data = itemBlock + 4;
        JPower = jpower; Symbol = symbol;
        SymbolStart = symbol;
        _sources.AddRange(sources);
        _jpower = jpowerStats ?? new short[8];
        _jpowerAdd = jpowerAdd;
        SpawnCount = itemsOn ? mob[itemBlock + 1] : 0;
        _boxTable = mob.AsSpan(_data + 0x14, 12).ToArray();
        if (setupRule == 0xC)
        {
            ForcedKind = (sbyte)(symbolNumber * 2 + 8);
            _boxTable = tutorialBoxes;
        }
        else ForcedKind = -1;

        for (int i = 0; i < 4; i++)                                              // four box spawn tries
            if (PickSpawn(out int x, out int y, out int slot))
                SpawnBox(BoxType(), x, y, slot);

        int rate = (sbyte)mob[_data + 1], q = (sbyte)mob[_data + 0x11];
        var a = new int[12];
        for (int i = 0; i < 6; i++) a[i] = rate * (sbyte)mob[_data + 4 + i];
        for (int i = 0; i < 6; i++) a[6 + i] = q * (sbyte)mob[_data + 0xA + i] * 100;
        for (int r = 0; r < 4; r++)
            for (int i = 0; i < 6; i++)
            {
                int e = BinaryPrimitives.ReadInt16LittleEndian(itemProb.AsSpan((r * 6 + i) * 2));
                Weights[r, i] = (short)(a[i] + (short)((100 - rate) * e * 0x10000 >> 16));
            }
        if (!jpower || setupRule == 3)
        {
            for (int r = 0; r < 4; r++) for (int i = 0; i < 6; i++) Weights[r, i] *= 100;
        }
        else
            for (int r = 0; r < 4; r++)
            {
                for (int i = 0; i < 6; i++) Weights[r, i] *= 100 - q;
                for (int i = 6; i < 12; i++) Weights[r, i] = a[i];
            }
        Interval = (short)BinaryPrimitives.ReadUInt16LittleEndian(mob.AsSpan(_data + 2));
    }

    private uint Rand() => _host.Random.Next();
    /// <summary>FUN_0200D338(FUN_02031070(), 3) (FUN_0215D258, FUN_0215CA44).</summary>
    public uint RandomMod3() => Rand() % 3;
    /// <summary>FUN_0215B3E0(n): FUN_02031070() % n (unsigned).</summary>
    private uint RandMod(uint n) => n == 0 ? 0 : Rand() % n;

    private int SpawnX(int i) => BinaryPrimitives.ReadInt32LittleEndian(_mob.AsSpan(SpawnBase + i * 0xC));
    private int SpawnY(int i) => BinaryPrimitives.ReadInt32LittleEndian(_mob.AsSpan(SpawnBase + i * 0xC + 4));
    private ref byte Cooldown(int i) => ref _mob[SpawnBase + i * 0xC + 9];

    /// <summary>FUN_021663EC(x, y, category, d): an object of the category without +0x2C bits 1 / 8 within d of (x, y)
    /// on both axes (move position, 1/256 px).</summary>
    public bool Near(int x, int y, int category, uint d)
    {
        foreach (var o in _man.Category(category))
        {
            if ((o.Flags2C & 9) != 0 || o.Move is not { } m) continue;
            uint dx = (uint)Math.Abs(m.X - x), dy = (uint)Math.Abs(m.Y - y);
            if (dx <= d && dy <= d) return true;
        }
        return false;
    }

    /// <summary>FUN_021662C4: a random free spawn point (not busy, cooldown +9 at 0, no character (category 9) and no item
    /// (category 1) within 0x18 px); it becomes busy with cooldown 0xB4.</summary>
    private bool PickSpawn(out int x, out int y, out int slot)
    {
        x = y = slot = 0;
        var cand = new List<int>();
        for (int i = 0; i < SpawnCount; i++)
        {
            if ((Busy148 & (1u << i)) != 0 || Cooldown(i) != 0) continue;
            if (Near(SpawnX(i), SpawnY(i), 9, 0x1800) || Near(SpawnX(i), SpawnY(i), 1, 0x1800)) continue;
            cand.Add(i);
        }
        if (cand.Count == 0) return false;
        int j = cand[(int)(Rand() % (uint)cand.Count)];
        x = SpawnX(j); y = SpawnY(j);
        Cooldown(j) = 0xB4;
        Busy148 |= 1u << j;
        slot = j;
        return true;
    }

    /// <summary>FUN_0216646C: rand % 100 through the box table's probabilities (+0 of each 4-byte entry); none → 0.</summary>
    private int BoxType()
    {
        uint r = Rand() % 100;
        for (int i = 0; i < 3; i++)
        {
            uint p = _boxTable[i * 4];
            if (p > r) return i;
            r -= p;
        }
        return 0;
    }

    // ---- the task FUN_021650D0 (0x8A000) ----

    /// <summary>FUN_021650D0: with fewer than 4 boxes the interval counts down and a box is tried at 0 (again after
    /// 0x78 frames on failure, else data +2); spawn points with a box (category 2) within 0x18 px get cooldown 0xB4,
    /// the others count theirs down. Symbol mode: at the rules' start 0x020AFEA0 4 / 0x11 places 0x020AFEA8 coins, 5
    /// places one; afterwards while the coins on the field are fewer than FUN_0214FFA8, one coin every 0xB4 frames (0x5A
    /// after a failed try).</summary>
    public void Task(int setupRule, int setupArg)
    {
        if (Boxes < 4)
        {
            Interval--;
            if (Interval == 0)
            {
                bool ok = PickSpawn(out int x, out int y, out int slot) && SpawnBox(BoxType(), x, y, slot);
                Interval = ok ? (short)BinaryPrimitives.ReadUInt16LittleEndian(_mob.AsSpan(_data + 2)) : (short)0x78;
            }
            for (int i = 0; i < SpawnCount; i++)
            {
                if (Near(SpawnX(i), SpawnY(i), 2, 0x1800)) Cooldown(i) = 0xB4;
                else if (Cooldown(i) != 0) Cooldown(i)--;
            }
        }
        if (!Symbol) return;
        int n = _host.RemainingTarget;
        if (!SymbolStart)
        {
            if (Coins < n)
            {
                CoinTimer++;
                if (CoinTimer > 0xB4) CoinTimer = PlaceCoins(1, true) ? (ushort)0 : (ushort)0x5A;
            }
            else CoinTimer = 0;
        }
        else if (_host.RulesActive)
        {
            if (setupRule is 4 or 0x11) PlaceCoins((uint)setupArg, false);
            else if (setupRule == 5) PlaceCoins(1, false);
            SymbolStart = false;
        }
    }

    /// <summary>FUN_021668B4(work, count, check): the J Power points (work +0x80, data +0x10 entries of 8 bytes) are
    /// shuffled (swap i with FUN_0215B3E0(n)), then for each point i — skipped when <paramref name="check"/> and an item
    /// (category 1) is within 0x18 px of spawn point i (the code reads the normal spawn table at i, also past its end) — a
    /// coin 0xC0 at (x, y − 1) with vx = (r2 &amp; 0x3FF) − 0x200, vy = −0x500 − (r1 &amp; 0x3FF). True after count coins.</summary>
    public bool PlaceCoins(uint count, bool check)
    {
        int n = PowerCount;
        var pts = new (int X, int Y)[n];
        for (int i = 0; i < n; i++)
            pts[i] = (BinaryPrimitives.ReadInt32LittleEndian(_mob.AsSpan(PowerBase + i * 8)), BinaryPrimitives.ReadInt32LittleEndian(_mob.AsSpan(PowerBase + i * 8 + 4)));
        for (int i = 0; i < n; i++)
        {
            int j = (int)RandMod((uint)n);
            (pts[j], pts[i]) = (pts[i], pts[j]);
        }
        uint placed = 0;
        for (int i = 0; i < n; i++)
        {
            if (check && SpawnBase + i * 0xC + 8 <= _mob.Length && Near(SpawnX(i), SpawnY(i), 1, 0x1800)) continue;
            uint r1 = Rand(), r2 = Rand();
            Spawn(0xC0, pts[i].X, pts[i].Y - 1, (short)((int)(r2 & 0x3FF) - 0x200), (short)(-0x500 - (int)(r1 & 0x3FF)));
            placed++;
            if (count <= placed) return true;
        }
        return false;
    }

    // ---- object creation ----

    private BattleItem? TakeData()
    {
        if (_free == 0) return null;
        _free--;
        return new BattleItem(this);
    }

    /// <summary>FUN_02165528 (the objects' destroy callback, obj +0x28): the data block back to the free list.</summary>
    private void ReturnData(BattleObj obj)
    {
        if (obj.Data30 is not BattleItem it || it.Obj is null) return;
        Node(obj)?.ClearGenerators();                                               // FUN_02165528
        it.Obj = null;
        _free++;
        obj.Data30 = null;
    }

    /// <summary>BattleMapItemInit 0x021652D8 as the FUN_020834D4 init: data +0x10 = FUN_02165D4C (returns), +0x14 / +0x18 /
    /// +0x28 = FUN_02165D50; the 'SP01' node at (x, y) (FUN_02165438: node position = (x, y) &lt;&lt; 4); update list 1 =
    /// FUN_021656AC; destroy = FUN_02165528.</summary>
    private Func<BattleObj, object?> Init(BattleItem it, int drawPrio = 0x4E000)
    {
        return obj =>
        {
            it.Obj = obj;
            it.Update10 = static (_, _) => { };
            it.End14 = End; it.Pit18 = End; it.Out28 = End;
            obj.SetNode(new BattleItemNode(_sources, drawPrio));
            obj.Manager.SetUpdate(obj, Normal, 1);
            obj.Destroy = ReturnData;
            return it;
        };
    }

    private BattleObj? Create(BattleItem it, uint p34, uint p38, uint p3C, int x, int y, int drawPrio = 0x4E000)
    {
        // a failed creation keeps the data block taken (FUN_02164D48 moved it to the used list first); it comes back only
        // through the destroy callback when the init ran
        return _man.Create(Init(it, drawPrio), p34, p38, p3C, 0, _works, _ => (x, y));
    }

    private static BattleItemNode? Node(BattleObj obj) => obj.Node as BattleItemNode;

    /// <summary>FUN_0207A878 (props reset) + FUN_02023894(node, id, 0) + vfunc 0x6C.</summary>
    private static void PlayMotion(BattleObj obj, int id)
    {
        obj.Props?.Reset();
        if (Node(obj) is { } n)
        {
            n.Play(id);
            n.ClearEnded();
            // FUN_0201F11C: bind constant and time-zero collision tracks synchronously.
            if (n.CollisionMotion is { } cm) obj.Props?.Apply(cm.Set, cm.MotionId, cm.Starts, cm.Frame);
        }
    }

    /// <summary>FUN_02164D48(kind, x, y, vx, vy): an item (see the class remarks for the creator and flags per kind). After
    /// creation: move +0x30 / +0x32 = (vx, vy), +0x40 |= 0x40000000, friction x 0x14, motion 0x300000 + kind; kind 0xC0
    /// gets update FUN_02166780 and end FUN_0216682C / pit FUN_02166810 (+0x152 + 1); kind 0x3D end / out FUN_02165C3C,
    /// timer 0xB4, step 2; others timer 300, kinds 0x34–0x39 end / out FUN_02166AC8; all but 0xC0: +0x3C |= 0x10000000 on
    /// the hurt records (FUN_0207CE7C), +0x40 |= 8, update FUN_02165578.</summary>
    public bool Spawn(int kind, int x, int y, short vx, short vy)
    {
        if (TakeData() is not { } it) return false;
        BattleObj? obj;
        uint k = (uint)kind;
        if (k == 0xC0) obj = Create(it, 0x100, 0, 0x48AFC200, x, y);
        else if (k == 0x3D) obj = Create(it, 0x400, 0, 0x8AFC200, x, y);
        else if (k is >= 0x34 and <= 0x39) obj = Create(it, 0x100, 0, 0x8AFC200, x, y);
        else if (k is >= 0x18 and <= 0x1D) obj = Create(it, 0x100, 0x8000, 0x8AFC200, x, y);
        else if (k is >= 8 and <= 0x15) obj = Create(it, 0x100, 0x4000, 0x8AFC200, x, y);
        else obj = Create(it, 0x100, 0, 0x8AFC200, x, y);
        if (obj is null) return false;
        if (k == 0xC0)
        {
            _man.SetUpdate(obj, Coin, 1);
            it.End14 = CoinPicked;
            it.Pit18 = CoinGone;
            Coins++;
        }
        else if (k == 0x3D)
        {
            it.End14 = Explode; it.Out28 = Explode;
            it.Timer20 = 0xB4;
            it.Step27 = 2;
        }
        else
        {
            it.Timer20 = 300;
            if (k is >= 0x34 and <= 0x39) { it.End14 = Strike; it.Out28 = Strike; }
        }
        var m = obj.Move!;
        m.Ax = vx; m.Ay = vy;                                                     // FUN_02165074
        obj.Col!.Flags40 |= 0x40000000;                                          // FUN_02165088(obj, 1)
        m.FrictionX = 0x14;                                                       // FUN_021650A4(obj, 0x14)
        PlayMotion(obj, 0x300000 + kind);
        it.Kind22 = (byte)kind;
        it.Motion1C = 0x300000 + kind;
        if (k != 0xC0)
        {
            AddHurt3C(obj, 0x10000000);                                           // FUN_0207CE7C
            obj.Col.Flags40 |= 8;                                                 // FUN_021650B4(obj, 1)
            it.Update10 = WaitLanding;
        }
        return true;
    }

    /// <summary>FUN_021657D4(work, type, x, y, slot): a box (category 2) at (x, y − 1): +0x40 |= 0x40000000 | 8, friction
    /// x 0x14, motion 0x300000 + type·2; end FUN_02165944, out FUN_021661FC, pit FUN_02166288; kind = type, step 1,
    /// slot; +0x14D + 1.</summary>
    public bool SpawnBox(int type, int x, int y, int slot)
    {
        if (TakeData() is not { } it) return false;
        var obj = Create(it, 0x200, 0, 0x8AFC200, x, y - 1, 0x4F000); // FUN_021657D4
        if (obj is null) return false;
        var m = obj.Move!;
        m.Ax = 0; m.Ay = 0;
        obj.Col!.Flags40 |= 0x40000000 | 8;
        m.FrictionX = 0x14;
        int id = type * 2 + 0x300000;
        PlayMotion(obj, id);
        it.End14 = OpenBox; it.Out28 = BoxOut; it.Pit18 = BoxGone;
        it.Kind22 = (byte)type;
        it.Step27 = 1;
        it.Motion1C = id;
        it.Slot23 = (byte)slot;
        Boxes++;
        return true;
    }

    // ---- callbacks ----

    /// <summary>FUN_021656AC (update list 1): pit (+0x78 bit 0x400000) → +0x18; not hit (+0x40 bit 0x10 clear) and out
    /// (+0x2C bit 8) → +0x14; hit without +0x40 bit 0x10000, or by an attack with +0x150 &amp; 0x600 → +0x14; else knocked
    /// (FUN_02165ECC with the motion step); then +0x10.</summary>
    private void Normal(BattleObj obj)
    {
        if (obj.Data30 is not BattleItem it || obj.Col is not { } col) return;
        if ((col.Flags78 & 0x400000) != 0) { it.Pit18(obj, it); return; }
        if ((col.Flags40 & 0x10) == 0)
        {
            if ((obj.Flags2C & 8) != 0) { it.End14(obj, it); return; }
        }
        else
        {
            if ((col.Flags40 & 0x10000) == 0) { it.End14(obj, it); return; }
            if ((col.Received150 & 0x600) != 0) { it.End14(obj, it); return; }
            Knock(obj, it, true);
        }
        it.Update10(obj, it);
    }

    /// <summary>FUN_021657A4: pit → +0x18, else +0x10.</summary>
    private static void PitOrUpdate(BattleObj obj)
    {
        if (obj.Data30 is not BattleItem it || obj.Col is not { } col) return;
        if ((col.Flags78 & 0x400000) == 0) it.Update10(obj, it);
        else it.Pit18(obj, it);
    }

    /// <summary>FUN_02165ECC(obj, data, flag): the knock-back (+0x148 / +0x14A) as this frame's push (move stopped,
    /// FUN_02165D30), friction x 0; with flag the next motion (+0x1C + step, time kept); +0x3C, +0x34 |= the attacker's
    /// player bits (+0x150 &amp; 0xFF) and +0x34 |= 0x1000; update FUN_02165FE8.</summary>
    private void Knock(BattleObj obj, BattleItem it, bool next)
    {
        var col = obj.Col!;
        var m = obj.Move!;
        short kx = col.KnockX, ky = col.KnockY;
        Stop(m);
        m.Ax = kx; m.Ay = ky;
        m.FrictionX = 0;
        if (next && Node(obj) is { } n)
        {
            int t = n.Frame;
            PlayMotion(obj, it.Motion1C + it.Step27);
            n.SetFrame(t);
            it.Motion1C += it.Step27;
        }
        AddAll3C(obj, col.Received150 & 0xFF);                                    // FUN_0207CFE0
        Add34(obj, col.Received150 & 0xFF, 0);                                    // FUN_0207D064
        Add34(obj, 0x1000, 0);
        _man.SetUpdate(obj, Flying, 1);
    }

    /// <summary>FUN_02165FE8 (a knocked item): pit → +0x18; not hit and out → +0x28; hit without 0x10000 or with +0x150 &amp;
    /// 0xFFFF00 → +0x14 and <see cref="Restore"/>; another hit → bits cleared and knocked again; on landing (+0x78 bit 2)
    /// back to FUN_021656AC, friction 0x20, the previous motion (time kept), <see cref="Restore"/>; then +0x10.</summary>
    private void Flying(BattleObj obj)
    {
        if (obj.Data30 is not BattleItem it || obj.Col is not { } col) return;
        if ((col.Flags78 & 0x400000) != 0) { it.Pit18(obj, it); return; }
        if ((col.Flags40 & 0x10) == 0)
        {
            if ((obj.Flags2C & 8) != 0) { it.Out28(obj, it); return; }
        }
        else
        {
            if ((col.Flags40 & 0x10000) == 0 || (col.Received150 & 0xFFFF00) != 0)
            {
                it.End14(obj, it);
                Restore(obj);
                return;
            }
            ClearAll3C(obj, 0xFF);
            Clear34(obj, 0xFF, 0);
            Knock(obj, it, false);
        }
        if ((col.Flags78 & 2) != 0)
        {
            _man.SetUpdate(obj, Normal, 1);
            obj.Move!.FrictionX = 0x20;
            if (Node(obj) is { } n)
            {
                int t = n.Frame;
                PlayMotion(obj, it.Motion1C - it.Step27);
                n.SetFrame(t);
            }
            it.Motion1C -= it.Step27;
            Restore(obj);
        }
        it.Update10(obj, it);
    }

    /// <summary>FUN_0207CEC8(col, 0x10000000), FUN_0207D020(col, 0xFF), FUN_0207D0BC(col, 0x10FF, 0).</summary>
    private static void Restore(BattleObj obj)
    {
        ClearHurtBody3C(obj, 0x10000000);
        ClearAll3C(obj, 0xFF);
        Clear34(obj, 0x10FF, 0);
    }

    /// <summary>FUN_02165578: once grounded (+0x78 bit 2): +0x10 = FUN_021655E4, +0x3C &amp;= ~0x30000000 on the hurt / body
    /// records (FUN_0207CEC8), motion vfunc 0xEC(0xFF01).</summary>
    private static void WaitLanding(BattleObj obj, BattleItem it)
    {
        if ((obj.Col!.Flags78 & 2) == 0) return;
        it.Update10 = Timer;
        ClearHurtBody3C(obj, 0x30000000);
        Node(obj)?.MarkerJump(0xFF01);
    }

    /// <summary>FUN_021655E4: +0x20 counts down (the call that finds it at 0 acts): +0x10 = FUN_02165660, motion +0x1C + 1.</summary>
    private static void Timer(BattleObj obj, BattleItem it)
    {
        short t = it.Timer20;
        it.Timer20 = (short)(t - 1);
        if (t != 0) return;
        it.Update10 = WaitEnd;
        PlayMotion(obj, it.Motion1C + 1);
        it.Motion1C++;
    }

    /// <summary>FUN_02165660: when the motion has ended (vfunc 0x68) → +0x14.</summary>
    private static void WaitEnd(BattleObj obj, BattleItem it)
    {
        if (Node(obj) is { Ended: true }) it.End14(obj, it);
    }

    /// <summary>FUN_02166B14: the highest player bit of +0x158 &amp; 0xF (−1 when none).</summary>
    public static int Picker(BattleObj obj)
    {
        int p = -1;
        uint b = (obj.Col?.Dealt158 ?? 0) & 0xF;
        for (int i = 0; i < 4; i++, b >>= 1) if ((b & 1) != 0) p = i;
        return p;
    }

    /// <summary>FUN_02165E88(battle, p, mode): +0x1C[p] + 1 while the rules are active in score mode <paramref name="mode"/>.</summary>
    private void Score(int player, int mode)
    {
        if (!_host.RulesActive || _host.RuleMode != mode) return;
        _host.BumpScore(player);
    }

    /// <summary>FUN_02165D50 (end): when picked up (+0x40 bit 0x800): kinds 0x18–0x1D SE 0x7A/0x39; kinds outside
    /// 0xA0–0xBF score mode 2 when the kind is the forced one (+0x153); J Power kinds: when picked by player 0 (+0x158 bit 0)
    /// 0x020AFF3C[t.index] += t.amount, effect 0x300000 + t.effect at the item, SE 0x7A/0x53. Then the object is destroyed.</summary>
    private void End(BattleObj obj, BattleItem it)
    {
        var col = obj.Col;
        if (col is not null && (col.Flags40 & 0x800) != 0)
        {
            int kind = it.Kind22;
            if (kind is > 0x17 and < 0x1E) _host.PlaySe(0x7A, 0x39);
            if (kind is < 0xA0 or > 0xBF)
            {
                if (ForcedKind == kind) Score(Picker(obj), 2);
            }
            else
            {
                int t = (kind - 0xA0) / 2;
                int o = 0x18 + t * 3;
                if ((col.Dealt158 & 1) != 0)
                {
                    int idx = _tables[o], add = _tables[o + 1];
                    if (_jpowerAdd is not null) _jpowerAdd(idx, add);
                    else if (idx < _jpower.Length) _jpower[idx] = (short)(_jpower[idx] + add);
                }
                var m = col.Move;
                _host.Effect(0x300000u + _tables[o + 2], m.X >> 8, m.Y >> 8);
                _host.PlaySe(0x7A, 0x53);
            }
        }
        _man.Remove(obj);
    }

    /// <summary>FUN_02165C3C (the bomb 0x3D): SE 0x7A/0x3A, motion 0x300041, no gravity (FUN_02165D10(obj, 1)), stopped
    /// (FUN_02165D30), +0x10 = FUN_02165660, +0x14 = FUN_02165D50, +0x1C = 0x300041, update FUN_021657A4; +0x3C &amp;=
    /// ~0x10000000 on the hurt / body records, every record's +0x3C &amp;= ~0xFF and +0x34 &amp;= ~0x10FF (it hits everyone).</summary>
    private void Explode(BattleObj obj, BattleItem it)
    {
        _host.PlaySe(0x7A, 0x3A);
        PlayMotion(obj, 0x300041);
        obj.Move!.Flags |= 2;
        Stop(obj.Move);
        it.Update10 = WaitEnd;
        it.End14 = End;
        it.Motion1C = 0x300041;
        _man.SetUpdate(obj, PitOrUpdate, 1);
        ClearHurtBody3C(obj, 0x10000000);
        ClearAll3C(obj, 0xFF);
        Clear34(obj, 0x10FF, 0);
    }

    /// <summary>FUN_02166AC8 (kinds 0x34–0x39): when picked up, FUN_02166524(+0x158 &amp; 0xF, (kind − 0x34) / 2 + 0x3A);
    /// then destroyed.</summary>
    private void Strike(BattleObj obj, BattleItem it)
    {
        var col = obj.Col!;
        if ((col.Flags40 & 0x800) != 0)
            StrikeOthers(col.Dealt158 & 0xF, ((it.Kind22 - 0x34) / 2 + 0x3A) & 0xFF);
        _man.Remove(obj);
    }

    /// <summary>The motion sets that hold the strike motions 0x50000D + n (battle/marker_b.aar or marker_t.aar, group
    /// 0x500000, mounted by Battle_MarkerCreate).</summary>
    public List<(DstxBank Bank, AlmtMotionSet Set)> StrikeSources { get; } = [];

    /// <summary>FUN_02166524(bits, n): for every character (category 9) not gone, of another player (+0x34 &amp; 0xF ≠
    /// bits), without +0x38 bit 0x800, not on the user's team (bits &amp; +0x3C &amp; 0xF = 0) and with HP (+0x17C ≠ 0): an
    /// object with +0x34 = bits and +0x3C = bits | 0x8AFC200 (so it belongs to the user), +0x40 |= 0x40000000 | 8, friction x
    /// 0x14, no gravity, +0x78 floor bit (FUN_0207D11C(col, 1)), placed 0x50 px above the target (previous position = the
    /// creation position, move +0x34 |= 0x100), motion 0x50000D + n, timer 10, update FUN_02166A30, +0x3C |= 0x10000000 on
    /// the hurt records.</summary>
    public void StrikeOthers(uint bits, int n)
    {
        foreach (var t in _man.Category(9).ToArray())
        {
            if ((t.Flags2C & 9) != 0 || t.Col is not { } tc) continue;
            if (bits == (tc.Flags34 & 0xF) || (tc.Flags38 & 0x800) != 0 || (bits & t.Col3C & 0xF) != 0 || tc.Value17C == 0) continue;
            int tx = tc.Move.X, ty = tc.Move.Y;
            if (TakeData() is not { } it) continue;
            var obj = _man.Create(o =>
            {
                var r = Init(it)(o);
                Node(o)?.ClearGenerators();
                o.SetNode(new BattleItemNode(StrikeSources, 0xA3000));
                return r;
            }, bits, 0, bits | 0x8AFC200, 0, _works, _ => (tx, ty));          // created at the target (args +4 / +8)
            if (obj is null) continue;
            obj.Col!.Flags40 |= 0x40000000 | 8;
            var m = obj.Move!;
            m.FrictionX = 0x14;
            obj.Props?.Reset();
            m.Flags |= 2;                                                         // FUN_02165D10(obj, 1)
            FloorKeep(obj.Col);                                                   // FUN_0207D11C(col, 1)
            m.Ax = 0; m.Ay = 0;
            m.PrevX = m.X; m.PrevY = m.Y;
            m.X = tx; m.Y = ty;
            m.Flags |= 0x100;
            m.X = tx; m.Y = ty - 0x5000;
            PlayMotion(obj, 0x50000D + n);
            it.Timer20 = 10;
            it.Update10 = StrikeWait;
            it.Kind22 = (byte)n;
            it.Motion1C = 0x50000D + n;
            AddHurt3C(obj, 0x10000000);
        }
    }

    /// <summary>FUN_0207D11C(col, 1): unless +0x78 bit 0x20000, +0x98 = +0x90 and +0x78 |= 0x20000.</summary>
    private static void FloorKeep(BattleHitObject col)
    {
        if ((col.Flags78 & 0x20000) != 0) return;
        for (int i = 0; i < 2; i++) col.FloorRec98[i] = col.FloorRec90[i];
        col.Flags78 |= 0x20000;
    }

    /// <summary>FUN_02166A30: after the timer (the call that finds it at 0): +0x3C &amp;= ~0x10000000, motion vfunc 0x100,
    /// +0x10 = FUN_02166A9C, gravity on (FUN_02165D10(obj, 0)), SE 0x7A/0x51.</summary>
    private void StrikeWait(BattleObj obj, BattleItem it)
    {
        short t = it.Timer20;
        it.Timer20 = (short)(t - 1);
        if (t != 0) return;
        ClearHurtBody3C(obj, 0x10000000);
        Node(obj)?.SetFlag32Bit4();
        it.Update10 = static (o, d) => { if ((o.Col!.Flags78 & 2) != 0) d.End14(o, d); };   // FUN_02166A9C
        obj.Move!.Flags &= ~2u;
        _host.PlaySe(0x7A, 0x51);
    }

    /// <summary>FUN_02166780 (the coin's update, list 1): pit → +0x18; hit → the knock-back added to move +0x30 / +0x32;
    /// picked up (+0x40 bit 0x800) → +0x14.</summary>
    private static void Coin(BattleObj obj)
    {
        if (obj.Data30 is not BattleItem it || obj.Col is not { } col) return;
        if ((col.Flags78 & 0x400000) != 0) { it.Pit18(obj, it); return; }
        if ((col.Flags40 & 0x10) != 0)
        {
            var m = obj.Move!;
            m.Ax = (short)(m.Ax + col.KnockX);
            m.Ay = (short)(m.Ay + col.KnockY);
        }
        if ((col.Flags40 & 0x800) != 0) it.End14(obj, it);
    }

    /// <summary>FUN_02166810 (coin pit): +0x152 − 1, destroyed.</summary>
    private void CoinGone(BattleObj obj, BattleItem it)
    {
        Coins--;
        _man.Remove(obj);
    }

    /// <summary>FUN_0216682C (coin picked up): SE 0x7A/0x53, score mode 1 for the picker, effect 0x220011 on the picker's
    /// character, +0x152 − 1, destroyed.</summary>
    private void CoinPicked(BattleObj obj, BattleItem it)
    {
        int p = Picker(obj);
        _host.PlaySe(0x7A, 0x53);
        Score(p, 1);
        _host.CharaEffect(p, 0x220011);
        Coins--;
        _man.Remove(obj);
    }

    /// <summary>FUN_02165944 (a box was hit): motion vfunc 0xFC; drops = box table[kind] +1 items from the box position:
    /// the attacker (+0x150 &amp; 0xF → 0x021715F0) picks the weight row 0x021715F4[count·4 + rank] (rank 0 without one);
    /// per item r = rand % 1000000 through the row's 12 weights (none → 0), kind = 0x02171624[i] + FUN_0215B3E0(0x02171630[i])·2
    /// (or the forced kind +0x153); velocities: first (knock x, or rand &amp; 0x7FF when more than one; −0x500 − rand &amp;
    /// 0x3FF), then (knock x ± rand &amp; 0x7FF alternating, knock y − 0x500 − rand &amp; 0x3FF). Then +0x10 = FUN_02165660,
    /// +0x14 = FUN_02165C00, SE 0x7A/0x38, update FUN_021657A4.</summary>
    private void OpenBox(BattleObj obj, BattleItem it)
    {
        var node = Node(obj);
        node?.MarkerNext();
        var col = obj.Col!;
        uint who = col.Received150 & 0xF;
        var m = col.Move;
        int count = _boxTable[it.Kind22 * 4 + 1];
        int sign = 1;
        int rank = 0;
        if (who != 0) rank = _host.Rank(_tables[(int)who]);
        short kx = col.KnockX, ky = col.KnockY;
        short vx = kx;
        if (1 < count) vx = (short)(Rand() & 0x7FF);
        int vy = -0x500 - (int)(Rand() & 0x3FF);
        int row = _tables[4 + (rank & 0xFF) + _host.PlayerCount * 4];
        for (int i = 0; i < count; i++)
        {
            uint r = Rand() % 1000000;
            int kind = ForcedKind;
            if (kind == -1)
            {
                int pick = 0;
                for (int u = 0; u < 12; u++)
                {
                    uint w = (uint)Weights[row & 3, u];
                    if (r < w) { pick = u; break; }
                    r -= w;
                }
                kind = (_tables[0x34 + pick] + (int)RandMod(_tables[0x40 + pick]) * 2) & 0xFF;   // u8 arithmetic
            }
            Spawn(kind & 0xFF, m.X, m.Y, vx, (short)vy);
            uint r1 = Rand();
            int dx = sign * (int)(r1 & 0x7FF);
            uint r2 = Rand();
            sign = (sbyte)(sign * -0x1000000 >> 24);
            vy = ky + (short)(-0x500 - (int)(r2 & 0x3FF));
            vx = (short)(kx + (short)dx);
        }
        it.Update10 = WaitEnd;
        it.End14 = BoxDone;
        _host.PlaySe(0x7A, 0x38);
        _man.SetUpdate(obj, PitOrUpdate, 1);
    }

    /// <summary>FUN_021661FC (a box out of the world): motion vfunc 0xFC, SE 0x7A/0x38, +0x10 = FUN_02165660, +0x14 =
    /// FUN_02165C00, the bits of <see cref="Restore"/> but on +0x34 0x10FF, update FUN_021657A4.</summary>
    private void BoxOut(BattleObj obj, BattleItem it)
    {
        Node(obj)?.MarkerNext();
        _host.PlaySe(0x7A, 0x38);
        it.Update10 = WaitEnd;
        it.End14 = BoxDone;
        Restore(obj);
        _man.SetUpdate(obj, PitOrUpdate, 1);
    }

    /// <summary>FUN_02165C00 / FUN_02166288: destroyed, +0x14D − 1, spawn point +0x23 free again.</summary>
    private void BoxDone(BattleObj obj, BattleItem it)
    {
        _man.Remove(obj);
        Boxes--;
        Busy148 &= ~(1u << (sbyte)it.Slot23);
    }

    private void BoxGone(BattleObj obj, BattleItem it) => BoxDone(obj, it);

    /// <summary>FUN_02165490 (at the work's destruction FUN_02164CA8): every object of categories 2, 1, 3 is destroyed and
    /// its data returned.</summary>
    public void DestroyAll()
    {
        foreach (int c in new[] { 2, 1, 3 })
            foreach (var o in _man.Category(c).ToArray())
                if (o.Data30 is BattleItem)
                {
                    _man.Remove(o);
                    ReturnData(o);
                }
    }

    // ---- collision object flag helpers (main) ----

    /// <summary>FUN_02165D30: move +0x24 / +0x26 = 0, +0x34 |= 0x1000.</summary>
    private static void Stop(BattleMoveObject m)
    {
        m.Vx = m.Vy = 0;
        m.Flags |= 0x1000;
    }

    /// <summary>FUN_0207CE7C(col, bits): +0x3C |= bits, and on records with +0x14 bit 0x20000000 their +0x1C and node +0x14.</summary>
    internal static void AddHurt3C(BattleObj obj, uint bits)
    {
        obj.Col3C |= bits;
        foreach (var r in obj.Records)
            if ((r.Flags14 & 0x20000000) != 0) { r.Flags1C |= bits; if (r.Node is { } n) n.Mask14 |= bits; }
    }

    /// <summary>FUN_0207CEC8(col, bits): +0x3C &amp;= ~bits, and on records with +0x14 &amp; 0x60000000.</summary>
    internal static void ClearHurtBody3C(BattleObj obj, uint bits)
    {
        obj.Col3C &= ~bits;
        foreach (var r in obj.Records)
            if ((r.Flags14 & 0x60000000) != 0) { r.Flags1C &= ~bits; if (r.Node is { } n) n.Mask14 &= ~bits; }
    }

    /// <summary>FUN_0207CFE0 / FUN_0207D020: every record.</summary>
    internal static void AddAll3C(BattleObj obj, uint bits) => obj.AddCol3CBits(bits);
    internal static void ClearAll3C(BattleObj obj, uint bits) => obj.ClearCol3CBits(bits);

    /// <summary>FUN_0207D064(col, a, b): +0x34 |= a, +0x38 |= b, every record +0x14 |= a, +0x18 |= b, node +0x10 |= a.</summary>
    internal static void Add34(BattleObj obj, uint a, uint b)
    {
        var col = obj.Col!;
        col.Flags34 |= a; col.Flags38 |= b;
        foreach (var r in obj.Records) { r.Flags14 |= a; r.Flags18 |= b; if (r.Node is { } n) n.Mask10 |= a; }
    }

    /// <summary>FUN_0207D0BC(col, a, b): the reverse of <see cref="Add34"/>.</summary>
    internal static void Clear34(BattleObj obj, uint a, uint b)
    {
        var col = obj.Col!;
        col.Flags34 &= ~a; col.Flags38 &= ~b;
        foreach (var r in obj.Records) { r.Flags14 &= ~a; r.Flags18 &= ~b; if (r.Node is { } n) n.Mask10 &= ~a; }
    }

    /// <summary>FUN_02150F68(rule): the rules with symbol coins (2, 6, 0xB, 0xD, 0xE, 0x1A, 0x1D).</summary>
    public static bool SymbolRule(int rule) => rule is 2 or 6 or 0xB or 0xD or 0xE or 0x1A or 0x1D;
}

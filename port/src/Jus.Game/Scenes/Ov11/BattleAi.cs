using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov11;

/// <summary>
/// The battle CPU, overlay 11 (BattleAI.cpp). Battle_Add (ov06 0x0214CD20) builds it when battle work +0x16E is set:
/// <c>jus_Overlay_SelectSlot2(1)</c> (ov11), then <c>BattleAI_Create</c> 0x02172A60 → battle +0x128. Per player it
/// binds an AI object (0x02173024 → battle +0x12C + 4p) and, for CPU players, sets the difficulty (0x0217319C), the
/// mode (0x021731F0) and the behaviour-disable bits (0x0217329C).
///
/// <para><b>Root</b> (0x1FD8 bytes at 0x02181A60, magic 'AMAN'): +0x24 ai_param.bin, +0x34 CPU mask (bit p), +0x35/+0x36
/// lowest/highest rank, +0x37 the player with the lowest positive HP, +0x98 + 4p position pointers, +0xA8 + 0x10C·p
/// the AI objects ('AOBJ').</para>
///
/// <para><b>Tasks</b> (priority from FUN_02172E14 / vfunc 0xA0; lower runs first, newest first among equal ones):
/// root 0x8D000 (FUN_02173410), navigation 0x8E000 (FUN_021771D0, BattleAiNav.cs), per-player 0x8F000 (FUN_02173C54),
/// state 0x90000 (FUN_02179694), deck 0x91000 (FUN_0217569C), koma 0x92000 (FUN_02175AD0), move 0x93000
/// (FUN_02177444, BattleAiMove.cs), 0x96000 (FUN_0217EE38, BattleAiReact.cs). They all run after the characters
/// (0x85000) and note tracks (0x86000) and before the camera (0x99000). The virtual pads are latched before the task
/// list (<see cref="LatchDevices"/>), so a decision reaches the character on the next frame.</para>
///
/// <para><b>Translated</b>: create / bind / setters / destroy, the virtual pad and pointer, BattleAIState, the AI deck
/// analysis and tracking (<see cref="BattleAiDeck"/>), the root task (ranks, distances, nearest target, gimmick boxes,
/// field-object interest), the per-player task (floor sensing, jump-hold control FUN_0217FBCC, dispatch), state 0 idle
/// (0x02173F44), state 1 think (0x021796E0, including modes 2/3), state 3 (0x0217E39C, empty) and the think's action
/// inits; action state 2 (0x0217A608 with its step table 0x02181980), the command/branch nodes (0x95000/0x94000), the
/// jump sub-states 0x021815E0, the probe collision objects of BattleAI_Deck.cpp and the koma task 0x92000 are in
/// BattleAiAttack.cs / BattleAiProbe.cs; the navigation (BattleAI_Move.cpp) in BattleAiNav.cs / BattleAiMove.cs; action
/// states 5, 7–11 and the result rating 0x021793A8 in BattleAiActions.cs; task 0x96000 in BattleAiReact.cs. State 7's
/// sub-state 3 (0x02180D9C) reads stack it never wrote; the port emulates the values logged in melonDS (see Sub7Switch).</para>
/// </summary>
public sealed class BattleAi
{
    private readonly IBattleAiWorld _w;
    private readonly BattleAiTables _t;
    private readonly BattleAiParamFile _params;
    private readonly Mt19937 _rng;
    private readonly Action<string>? _log;
    private readonly HashSet<string> _logged = [];

    /// <summary>+0xA8 + 0x10C·p (created for p &lt; battle work +0x158).</summary>
    public BattleAiPlayer[] Players { get; }
    /// <summary>+0x34: CPU players (bit p); bit 0x10 is set by the root task for gimmick kinds 2/8/9.</summary>
    public byte Flags34 { get; set; }
    public sbyte LowRank = -1, HighRank = -1;   // +0x35 / +0x36
    public sbyte LowHpPlayer;                    // +0x37
    public int LastFrame;                        // +0x30
    /// <summary>Navigation obstacle boxes (pool 0x02183A3C + 0x30/+0x08, 0x30 entries of 0x1C bytes).</summary>
    public List<AiObstacle> Obstacles { get; } = [];
    /// <summary>+0x04: the field-object interest list (FUN_0217F244; pool of 0x60 entries of 0x38 bytes).</summary>
    public List<AiFieldInterest> FieldList { get; } = [];

    /// <summary>BattleAI_Create 0x02172A60. <paramref name="rng"/> is the global generator (0x020A0DA8 + 4).</summary>
    public BattleAi(IBattleAiWorld world, BattleAiTables tables, byte[]? aiParam, int playerCount, Mt19937 rng,
        Action<string>? log = null)
    {
        _w = world;
        _t = tables;
        _params = new BattleAiParamFile(aiParam ?? []);   // FUN_02033BB8 false → +0x24 = 0
        _rng = rng;
        _log = log;
        Players = new BattleAiPlayer[playerCount];
        for (int i = 0; i < playerCount; i++)
            Players[i] = new BattleAiPlayer(i);           // devices; +0xD4 |= i << 28, +0x108 = 1, +0x38/+0x10B = 0xFF
        // BattleAIObj_CreateCommandNode / _CreateBranchNode: BattleAiAttack (command / branch nodes, the attack state,
        // the jump sub-states) and BattleAiProbes (BattleAI_Deck.cpp probes); FUN_0217E2D8 (task 0x96000) is React.
        Probes = new BattleAiProbes(world, tables);
        Attack = new BattleAiAttack(this, world, tables, rng, Probes, playerCount, log);
        Actions = new BattleAiActions(this, world, tables, rng, log) { Attack = Attack, ProbeLatchedPosition = p => (p.Obj.LatchedX, p.Obj.LatchedY) };   // states 5/7–11
        Attack.Move = Actions;                                       // the attack state's navigation calls
        Nav = new BattleAiNav(world, Obstacles);                     // FUN_02176518 (end of BattleAI_Create)
    }

    /// <summary>0x02172FEC(root, stats): <c>0x021793A8(stats, root +0x24)</c> — the end-of-battle rating of the
    /// 0x30-byte stats record (ov06 Battle_CharaInfoPopularSet 0x0216002C), <see cref="BattleAiActions.Rate"/>.</summary>
    public int RateResult(ReadOnlySpan<byte> stats) => BattleAiActions.Rate(stats, _params.Data, _t, _w.SaveFlagA14);

    /// <summary>The navigation root (BattleAiNav.cs, FUN_02176518 / task FUN_021771D0).</summary>
    public BattleAiNav Nav { get; }
    /// <summary>Action states 5, 7, 8, 9, 10, 11 and the navigation hooks (BattleAiActions.cs).</summary>
    public BattleAiActions Actions { get; }
    /// <summary>+0x14: the objects the root task tracks (categories 0 with collision +0x34 bit 0x2000, and 5).</summary>
    public List<AiFieldObject> Tracked { get; } = [];
    /// <summary>The move task 0x93000 of every awake (or suspended) move object, newest first.</summary>
    private void MoveTasks()
    {
        for (int i = Players.Length - 1; i >= 0; i--)
            if (Players[i].Deck is { } d)
                foreach (var r in d.Battle.AsEnumerable().Reverse())
                    r.Move?.Task();
    }

    /// <summary>BattleAIMove_Create 0x0217693C for each battle koma of BattleAIDeck_Create 0x02174330 (record [2]):
    /// the move file from <see cref="BattleAiMove.FilePath"/> (stage 0x02092D08[battle +0x160], koma +0x10,
    /// koma +0x11 % 8 as the original's signed remainder).</summary>
    private void CreateMoves(BattleAiPlayer o)
    {
        foreach (var r in o.Deck!.Battle)
        {
            string? stage = _w.MoveStageName;
            string? path = stage is null ? null : BattleAiMove.FilePath(_t, stage, r.Node.S10, (sbyte)(r.Node.S11 % 8));
            byte[]? file = path is null ? null : _w.AiFile(path);
            if (file is null) Untranslated($"move file {path ?? "(no stage name)"} not found");
            r.Move = new BattleAiMove(_w, this, o, Nav, _rng, file);
        }
    }

    /// <summary>The probe collision objects (BattleAiProbe.cs).</summary>
    public BattleAiProbes Probes { get; }
    /// <summary>The attack state, command/branch nodes and jump sub-states (BattleAiAttack.cs).</summary>
    public BattleAiAttack Attack { get; }

    private void Untranslated(string what)
    {
        if (_logged.Add(what)) _log?.Invoke($"BattleAI: untranslated {what}");
    }

    // ---------------------------------------------------------------- setup (Battle_Add)

    /// <summary>FUN_02173144(deck, on): deck +0x24 bit 0 = on, and the current record's koma task (record +0x30, task
    /// 0x92000) is woken (FUN_02028330) or put to sleep (FUN_020282F4). The deck task itself (0x91000, BattleAIDeck_Create
    /// 0x02174330) is created awake and is not touched; corrected 2026-11-18 (it was read as the deck task's sleep, which
    /// left a human player's deck untracked, so the per-player task never ran for it).</summary>
    private static void DeckWake(BattleAiDeck d, bool on)
    {
        if (on) d.Flags24 |= 1; else d.Flags24 &= ~1u;
        if (d.Current is { } r) r.Probe.Awake = on;
    }

    /// <summary>0x02173004 / 0x02173014: the devices Battle_Add gives the character controller of a CPU player.</summary>
    public BattleAiPad Pad(int p) => Players[p].Pad;
    public BattleAiPointer Pointer(int p) => Players[p].Pointer;

    /// <summary>0x02173024(ai, chara, p, isCpu): binds player p's character (called for every player when +0x16E is set).</summary>
    public BattleAiPlayer Bind(int p, bool isCpu)
    {
        var o = Players[p];
        o.HasChara = true;                                  // +0x20 = chara; per-player task woken (FUN_02028330)
        if (isCpu) { o.FlagsD4 |= 1; Flags34 |= (byte)(1 << p); }   // FUN_0217D008: command node reset (not translated)
        else { o.FlagsD4 &= ~1u; Flags34 &= (byte)~(1 << p); }
        o.Action = 1;                                       // +0x105
        o.D8 = 0;
        o.Deck = new BattleAiDeck(_w, _t, p) { Probes = Probes };   // BattleAIDeck_Create (+0x24)
        CreateMoves(o);                                     // BattleAIMove_Create per battle koma (record [2])
        Attack.OnBind(o, isCpu);                            // FUN_0217D008 / FUN_0217D04C (branch node)
        DeckWake(o.Deck, isCpu);                            // FUN_02173144(deck, isCpu)
        int idx = _w.Kind == 5 ? 0 : _w.AiParamIndex(p);
        byte[] rec = idx < _params.Count ? _params.Record(idx) : new byte[BattleAiParamFile.RecordSize];
        o.State = new BattleAiState(rec, _rng, _t);         // BattleAIState_Create (+0x2C)
        o.Level = Math.Min(o.State.StartLevel, (byte)7);    // +0x104
        o.Flag109 = 0;
        return o;
    }

    /// <summary>0x0217319C(obj, level): 3 keeps the difficulty, ≥ 4 adds 3 (cap 7), ≤ 2 subtracts 3 (0 below 2; a
    /// difficulty of exactly 2 wraps to 0xFF, as the byte arithmetic does).</summary>
    public static void SetLevel(BattleAiPlayer o, int level)
    {
        if (level == 3) return;
        if (level >= 4)
        {
            int v = (byte)(o.Level + 3);
            o.Level = (byte)(v > 7 ? 7 : v);
        }
        else o.Level = o.Level < 2 ? (byte)0 : (byte)(o.Level - 3);
    }

    /// <summary>0x021731F0(obj, mode): +0x108 = mode; with a current koma the deck task is woken for mode 1 and put to
    /// sleep otherwise (the move task and FUN_02176D14 belong to the untranslated navigation); +0xD8 = 0.</summary>
    public static void SetMode(BattleAiPlayer o, int mode)
    {
        o.Mode = (sbyte)mode;
        if (o.Deck?.Current is not null) DeckWake(o.Deck, mode == 1);   // FUN_02173144(deck, mode == 1)
        if (o.Deck?.Current?.Move is { } mv)                // FUN_0217325C ≠ 0: FUN_02173270, and FUN_02176D14 when not 1
        {
            mv.Awake = mode == 1;
            if (mode != 1) mv.Reset();
        }
        o.D8 = 0;
    }

    /// <summary>0x0217329C(obj, mask, set): sets/clears behaviour-disable bits 0..0x15, then FUN_0217AAD4.</summary>
    public void SetDisabled(BattleAiPlayer o, uint mask, bool set)
    {
        if (o.State is null) return;
        for (int u = 0; u < 0x16; u++)
            if ((mask & (1u << u)) != 0)
                o.State.DisableBits = set ? o.State.DisableBits | 1u << u : o.State.DisableBits & ~(1u << u);
        // FUN_0217AAD4: +0x4C = attack numbers whose flag bit is set
        o.DisabledAttacks = 0;
        for (int i = 0; ; i++)
        {
            sbyte atk = _t.S8(BattleAiTables.DisabledAttack + (uint)i);
            if (atk < 0) break;
            if (o.State.Disabled(_t.S8(BattleAiTables.DisabledAttackFlag + (uint)i))) o.DisabledAttacks |= 1u << atk;
        }
    }

    // ---------------------------------------------------------------- frame

    /// <summary>Engine frame start (FUN_02028EE0 / FUN_02028F24 / FUN_02020C04): every AI pad and pointer.</summary>
    public void LatchDevices()
    {
        foreach (var o in Players) { o.Pad.Latch(); o.Pointer.Update(); }
    }

    /// <summary>The AI tasks in run-list order (see the class summary). Call it at the AI's place in the battle frame.</summary>
    public void RunTasks()
    {
        RootTask();                                                      // 0x8D000
        Nav.Update();                                                    // 0x8E000 FUN_021771D0
        Probes.RunFlipTasks();                                           // 0x8F000 probe works (newer than the players')
        for (int i = Players.Length - 1; i >= 0; i--)                    // 0x8F000, newest first
            if (Players[i].HasChara) PlayerTask(Players[i]);
        for (int i = Players.Length - 1; i >= 0; i--)                    // 0x90000
            Players[i].State?.Update();
        for (int i = Players.Length - 1; i >= 0; i--)                    // 0x91000
            Players[i].Deck?.Update(Players[i].Mode);                    // created awake, never put to sleep
        for (int i = Players.Length - 1; i >= 0; i--)                    // 0x92000 koma tasks, newest first
        {
            var o = Players[i];
            if (o.Deck is null) continue;
            foreach (var r in o.Deck.AllRecords.Reverse())
                if (r.Probe.Awake)
                    Probes.KomaTask(o, r, Attack.Attacking(i), Attack.Free(i, false), FieldList);   // FUN_02175AD0
        }
        MoveTasks();                                                     // 0x93000 move objects (FUN_02177444)
        for (int i = Players.Length - 1; i >= 0; i--)                    // 0x94000 branch nodes
            Attack.BranchTask(Players[i]);
        for (int i = Players.Length - 1; i >= 0; i--)                    // 0x95000 command nodes
            Attack.CommandTask(Players[i]);
        for (int i = Players.Length - 1; i >= 0; i--)                    // 0x96000 reactions (FUN_0217EE38)
            React.Task(Players[i]);
    }

    /// <summary>The reaction task 0x96000 (FUN_0217E2D8 / FUN_0217EE38, BattleAiReact.cs).</summary>
    public BattleAiReact React => _react ??= new BattleAiReact(_w, _t, this);
    private BattleAiReact? _react;

    // ---------------------------------------------------------------- root task FUN_02173410

    private bool Usable(int p) => p < Players.Length && Players[p].HasChara;

    private void RootTask()
    {
        if ((Flags34 & 0xF) == 0) return;
        sbyte lo = 0x7F, hi = -0x80;
        int lowHp = 0x200;
        bool ranked = false;
        for (int i = 0; ; i++)
        {
            int r = BitConverterS32(BattleAiTables.RankedRules + (uint)i * 4);
            if (r < 0) break;
            if (_w.RuleId == r) { ranked = true; break; }
        }
        HighRank = -1;
        LowRank = HighRank;
        for (int p = 0; p < 4; p++)
        {
            if (p >= Players.Length) continue;
            var o = Players[p];
            for (int j = 0; j < 4; j++) o.Dist[j] = -1;
            if (!o.HasChara) { o.Rank = -1; continue; }
            if (ranked)
            {
                o.Rank = (sbyte)_w.Rank(p);
                if (o.Rank >= 0 && o.Rank < 4)
                {
                    if (hi < o.Rank) { HighRank = o.Rank; hi = o.Rank; }
                    if (o.Rank < lo) { LowRank = o.Rank; lo = o.Rank; }
                }
            }
            else o.Rank = -1;
            int hp = o.Deck?.Current?.Hp ?? -1;            // FUN_02173C40
            if (hp > 0 && hp < lowHp) { LowHpPlayer = (sbyte)p; lowHp = hp; }
            int best = 0x7FFFFFFF;
            for (int j = 0; j < 4; j++)
            {
                if (j == p || !Usable(j)) continue;
                int d = Math.Abs(_w.PosX(p) - _w.PosX(j)) + Math.Abs(_w.PosY(p) - _w.PosY(j));
                o.Dist[j] = d;
                if (d < best && (_w.Kind == 5 || !_w.TeamBattle || _w.Team(p) != _w.Team(j)))
                {
                    o.Nearest = (byte)j;
                    best = d;
                }
            }
        }
        // opponent koma types → per-record +0xC6
        for (int p = 0; p < Players.Length; p++)
        {
            var deck = Players[p].Deck;
            if (deck is null) continue;
            var count = new int[256];   // local_2c is 4 bytes indexed by the raw type byte; types ≥ 4 do not occur
            for (int j = 0; j < Players.Length; j++)
                if (j != p && Players[j].Deck?.Current is { } c) count[c.Node.Type13]++;
            foreach (var r in deck.Battle)
            {
                r.TypeScore = 0;
                for (int k = 0; k < 3; k++)
                    r.TypeScore = (sbyte)(r.TypeScore + count[k] * _t.S8(BattleAiTables.TypeWeights + (uint)(k + r.Node.Type13 * 4)) * 2);
            }
        }
        Obstacles.Clear();                                                  // FUN_021768DC
        var tracked = Tracked;                                              // +0x14 list
        tracked.Clear();
        foreach (var obj in _w.FieldObjects(0))
            if ((obj.Flags2C & 9) == 0 && obj.Box is not null && (obj.Col34 & 0x2000) != 0) tracked.Add(obj);
        foreach (var obj in _w.FieldObjects(5))
            if ((obj.Flags2C & 9) == 0 && obj.Box is not null) tracked.Add(obj);
        foreach (var obj in tracked) GimmickBox(obj);
        foreach (var obj in _w.FieldObjects(3))
        {
            if ((obj.Flags2C & 9) != 0 || obj.Box is not { } b) continue;
            if (Obstacles.Count >= 0x30) continue;
            short m = obj.Data20 < 1 ? (short)0x30 : obj.Data20 < 0x3C ? (short)0x10 : (short)4;
            short px = (short)(obj.X >> 8), py = (short)(obj.Y >> 8);
            Obstacles.Add(AiObstacle.Make(0, (short)(b[0] + px - (b[2] + m)), (short)(b[1] + py - (b[3] + m)),
                (short)(b[0] + px + b[2] + m), (short)(b[1] + py + b[3] + m)));
        }
        FieldInterest();
        LastFrame = _w.FrameCounter;
    }

    private int BitConverterS32(uint a) =>
        (byte)_t.S8(a) | (byte)_t.S8(a + 1) << 8 | (byte)_t.S8(a + 2) << 16 | _t.S8(a + 3) << 24;

    /// <summary>The gimmick switch of FUN_02173410 (object +0x39).</summary>
    private void GimmickBox(AiFieldObject o)
    {
        short[] b = o.Box!;
        short px = (short)(o.X >> 8), py = (short)(o.Y >> 8);
        switch (o.Kind39)
        {
            case 1: case 3: case 0xB:
                Add(AiObstacle.Make(o.Kind39, (short)(b[0] - (b[2] + 8) + px), (short)(b[1] - (b[3] + 8) + py),
                    (short)(b[0] + b[2] + 8 + px), (short)(b[1] + b[3] + 8 + py)));
                break;
            case 2: case 8: case 9:
                Flags34 |= 0x10;
                break;
            case 6: case 7:
                Add(AiObstacle.Make(o.Kind39, (short)(b[0] + px - (b[2] + 0x10)), (short)(b[1] + py - (b[3] + 0x10)),
                    (short)(b[2] + 0x10 + b[0] + px), (short)(b[3] + 0x40 + b[1] + py)));
                break;
            case 5:
            {
                int x = o.X >> 8;
                foreach (var r in Obstacles)
                {
                    if (r.Kind != 5 || r.X0 > x || x > r.X1) continue;
                    int y = b[1] + (o.Y >> 8);
                    short l = (short)(b[0] + x - (b[2] + 0x10)), rr = (short)(b[2] + 0x10 + b[0] + x);
                    short t = (short)(y - (b[3] + 8)), bt = (short)(b[3] + 8 + y);
                    if (l < r.X0) r.X0 = l;
                    if (r.X1 < rr) r.X1 = rr;
                    if (t < r.Y0) r.Y0 = t;
                    if (r.Y1 < bt) r.Y1 = bt;
                    r.Recentre();
                    return;                                   // merged: no new box
                }
                Add(AiObstacle.Make(5, (short)(b[0] + px - (b[2] + 8)), (short)(b[1] + py - (b[3] + 8)),
                    (short)(b[2] + 8 + b[0] + px), (short)(b[3] + 8 + b[1] + py)));
                break;
            }
        }
    }

    private void Add(AiObstacle r)
    {
        if (Obstacles.Count < 0x30) Obstacles.Add(r);                       // FUN_02176834 / FUN_0217685C
    }

    /// <summary>FUN_0217F244: the field objects of categories 0x021814D8 and how much each player wants them.</summary>
    private void FieldInterest()
    {
        FieldList.Clear();
        for (int c = 0; ; c++)
        {
            sbyte cat = _t.S8(BattleAiTables.FieldCategories + (uint)c);
            if (cat < 0) break;
            foreach (var obj in _w.FieldObjects(cat))
            {
                if ((obj.Flags2C & 9) != 0 || FieldList.Count >= 0x60) continue;
                var e = new AiFieldInterest { Object = obj, Category = (byte)cat, Type = obj.Data22 };
                short w = (short)FieldWeight(cat, obj.Data22);
                int row = -1;
                if (cat == 2) row = 8;
                else
                    for (int r = 0; r < 8 && row < 0; r++)
                        for (int k = 0; _t.S8(BattleAiTables.FieldTypeRows + (uint)(r * 10 + k)) != -1; k++)
                            if ((sbyte)e.Type == _t.S8(BattleAiTables.FieldTypeRows + (uint)(r * 10 + k))) { row = r; break; }
                if (cat == 3)
                {
                    if (obj.Data20 < 0x3C) w -= 0x3C;
                    else if (obj.Data20 < 0xB4) w -= 0x14;
                }
                for (int p = 0; p < 4; p++)
                {
                    e.Interest[p] = w;
                    if (!Usable(p)) continue;
                    e.Dx[p] = obj.X - _w.PosX(p);
                    e.Dy[p] = obj.Y - _w.PosY(p);
                    int d = Math.Min(Math.Abs(e.Dx[p]) + Math.Abs(e.Dy[p]), 0x400);
                    e.Interest[p] = (short)(d * e.Interest[p] >> 10);
                    int mul = row switch
                    {
                        0 => (((0x100 - (Players[p].Deck?.Current?.HpRatio ?? 0)) >> 1) + 0x100) & 0xFFFF,
                        1 => (((0x100 - (ushort)(Players[p].Deck?.HpRatio34 ?? 0)) >> 1) + 0x100) & 0xFFFF,
                        _ => 0x100,
                    };
                    e.Interest[p] = (short)(mul * e.Interest[p] >> 8);
                }
                FieldList.Add(e);
            }
        }
        foreach (var a in FieldList)
            foreach (var b in FieldList)
            {
                if (ReferenceEquals(a, b)) continue;
                int d = Math.Abs(b.Object.X - a.Object.X) + Math.Abs(b.Object.Y - a.Object.Y);
                if (d >= 0x8000) continue;
                for (int k = 0; k < 4; k++)
                    b.Interest[k] += (short)((0x8000 - d) * a.Interest[k] / 0x8000);   // signed >> 15 rounding to 0
            }
    }

    /// <summary>FUN_0217F8A4(category, type).</summary>
    private int FieldWeight(int cat, int type)
    {
        if (cat == 2) return _t.S16(BattleAiTables.FieldWeight2 + (uint)type * 2);
        for (int i = 0; ; i++)
        {
            short t = _t.S16(BattleAiTables.FieldWeights + (uint)i * 4);
            if (t == -1) return -1;
            if (t == type) return _t.S16(BattleAiTables.FieldWeights + (uint)i * 4 + 2);
        }
    }

    // ---------------------------------------------------------------- per-player task FUN_02173C54

    /// <summary>FUN_02173318: the character's state is in the list 0x021810A8.</summary>
    private bool Busy(BattleAiPlayer o)
    {
        for (int i = 0; ; i++)
        {
            sbyte s = _t.S8(BattleAiTables.BusyStates + (uint)i);
            if (s < 0) return false;
            if (s == _w.State(o.Index)) return true;
        }
    }

    /// <summary>FUN_0217335C(obj, skipKnockdown): the state is in the list 0x021810EC (9/10/11 skipped when asked).</summary>
    private bool Hurt(BattleAiPlayer o, bool skip)
    {
        for (int i = 0; ; i++)
        {
            sbyte s = _t.S8(BattleAiTables.HurtStates + (uint)i);
            if (s < 0) return false;
            if ((!skip || (s != 9 && s != 10 && s != 11)) && s == _w.State(o.Index)) return true;
        }
    }

    /// <summary>FUN_021733DC: collision +0x3C bit 0x10000000 or +0x40 bits 0x18000000.</summary>
    private bool Untouchable(int p) => (_w.Col3C(p) & 0x10000000) != 0 || (_w.Col40(p) & 0x18000000) != 0;

    private void PlayerTask(BattleAiPlayer o)
    {
        int p = o.Index;
        if (o.Deck?.Current is not { } cur) return;
        int x = _w.PosX(p), y = _w.PosY(p);
        var f = _w.FloorAt(x, y);
        o.FloorRecord = f.Record;  // +0xC0
        o.FloorKind = f.Kind;      // +0xC4
        if (f.Record != -1) o.FloorY = f.FloorY;   // +0xB4 (out +4; FUN_02162AD4 leaves out alone when it returns −1)
        if (o.FloorRecord != o.FloorRecordPrev) o.FloorRecordPrev = o.FloorRecord;
        o.FlagsC5 = _w.FloorKindUsable(o.FloorKind) ? (byte)(o.FlagsC5 & 0xFE) : (byte)(o.FlagsC5 | 1);
        o.FlagsD4 &= 0xF0FFFFFF;
        if (_w.Col9C(p) == 0xB && (o.FlagsD4 & 2) == 0) o.FlagsD4 |= 0x1000000;
        if (o.FloorKind == 7)
        {
            o.FlagsD4 |= 0x2000000;
            if (((1 << _w.Kind) & 0x380) != 0) o.FlagsD4 |= 0x1000000;
            if (o.FloorY - y < 0x6000) o.FlagsD4 |= 0x4000000;
        }
        if ((o.FlagsD4 & 2) != 0 && o.FloorKind == 0xC)
        {
            var g = _w.FloorAt(x, y + 0x1000);
            if (g.Kind == 7 && g.FloorY - o.FloorY < 0x6000) o.FlagsD4 |= 0x4000000;
        }
        if (_w.FacingFlag(p)) o.FlagsD4 |= 0x80; else o.FlagsD4 &= ~0x80u;
        if (cur.Hp * 2 < cur.MaxHp) o.Param10A = o.State!.P(0x15);
        else if (o.Rank == 0) o.Param10A = o.State!.P(0x16);
        else o.Param10A = o.State!.P(0x14);

        if ((o.FlagsD4 & 1) == 0) { JumpControl(o, true); return; }
        if (o.D0 != 0) o.D0--;                                        // FUN_02180924
        if (Busy(o) && o.Action != 10)
        {
            BattleAiActions.MoveOf(o)?.Reset();                       // FUN_02176D14(FUN_0217325C(deck))
            ResetAttack(o);                                           // FUN_0217AA58
            o.F7C = 0; o.F7D = 0;                                     // FUN_0217E3A0
            o.F88 = 0; o.F94 = 0; o.F95 = 0;                          // FUN_0217F890
            if ((byte)(o.A0 - 1) > 1) { o.A0 = 0; o.A1 = 0; }         // FUN_0217FE30
            o.FA4 = 0; o.FA8 = 0; o.FA9 = 0;                          // FUN_02180BE4
            o.FAC = 0; o.FAD = 0;                                     // FUN_02180680
            o.Action = 1;
        }
        if ((o.Deck.Flags24 & 2) != 0 && BattleAiActions.MoveOf(o) is { } mv180)   // move +0x180 bit 1 = chara +0x128 bit 1
        {
            if ((_w.Chara128(p) & 2) == 0) mv180.Flags &= ~2u; else mv180.Flags |= 2;
        }
        if (o.Mode == 1) DodgeCheck(o);                                // FUN_0217F5B8
        if (!JumpControl(o, false))
        {
            RunState(o);
            o.Frames3C++;
            if (o.F52 != 0) o.F52--;
            if (o.F83 != 0) o.F83--;                                   // FUN_0217E2A4
            if (o.F84 != 0) o.F84--;
            if (o.F85 != 0) o.F85--;
        }
    }

    private void ResetAttack(BattleAiPlayer o) => Attack.Reset(o);   // FUN_0217AA58 (BattleAiAttack.cs)

    /// <summary>FUN_0217F5B8: reacts to the probe contacts +0x7C / +0x80 of the current koma (always 0 while the probes
    /// are not translated, so it only counts +0x96 down).</summary>
    private void DodgeCheck(BattleAiPlayer o)
    {
        if (o.F96 != 0) o.F96--;
        if (o.Action == 2) return;
        var cur = o.Deck!.Current!;
        if ((cur.Contact7C1 & 0x700) != 0 && !o.State!.Disabled(6) && o.F96 == 0)
        {
            o.F96 = 0x1E;
            if (!o.State.Check12()) return;
            int self = (int)(o.FlagsD4 >> 28);
            bool facing = (o.FlagsD4 & 0x80) != 0, hit = false;
            for (int j = 0; j < 4; j++)
            {
                if (j == self || !Usable(j)) continue;
                int dx = _w.PosX(j) - _w.PosX(self), dy = _w.PosY(j) - _w.PosY(self);
                if (facing ? dx < 1 : dy >= 0)
                {
                    if (Math.Abs(dx) < 0xA000 && Math.Abs(dy) < 0x4000) { hit = true; break; }
                }
            }
            if (hit) { StartAttack(o, 8); o.F88 = 0; o.F94 = 0; o.F95 = 0; BattleAiActions.MoveOf(o)?.Reset(); return; }
        }
        if ((cur.Contact7C0 & 0x300) == 0 || o.State!.Disabled(0)) return;
        if (o.State.Chance((byte)(o.Level + 1))) { StartAttack(o, 1); o.F88 = 0; o.F94 = 0; o.F95 = 0; BattleAiActions.MoveOf(o)?.Reset(); }
    }

    /// <summary>FUN_0217AB84(obj, attack): enter the attack state 2.</summary>
    internal static void StartAttack(BattleAiPlayer o, byte attack)
    {
        o.F39 = 2;
        if ((o.DisabledAttacks & (1u << attack)) != 0) attack = 0;
        o.F3E = 0;
        o.F3A = attack;
        o.Action = 2;
        o.FlagsD4 |= 0x400;
    }

    /// <summary>FUN_0217FBCC(obj, sensingOnly): the grounded flags and the Down hold while falling onto a floor, then
    /// (mode 1) the triggers of the sub-states +0xA0 (handlers 0x021815E0, not translated). True while a sub-state runs.</summary>
    private bool JumpControl(BattleAiPlayer o, bool sensingOnly)
    {
        int p = o.Index;
        uint d4 = o.FlagsD4;
        d4 = (d4 & 2) != 0 ? d4 | 0x10 : d4 & ~0x10u;
        o.FlagsD4 = d4;
        if ((_w.Col78(p) & 2) != 0)
        {
            o.FlagsD4 = d4 & 0xFFFFFFF3;
            if ((d4 & 2) == 0) { o.Pad.Held &= ~2u; o.FlagsD4 |= 4; }
            o.FlagsD4 |= 2;
        }
        else
        {
            o.FlagsD4 = d4 & ~2u;
            int dy = o.FloorY - _w.PosY(p);
            if ((o.FlagsC5 & 1) == 0 && dy >= 0)
            {
                // keep Down only when +0x7C == 5 (FUN_0217E424; task 0x96000) and the current koma's move object
                // is in mode 3 (+0x18B, read without a null check in the original)
                if (!(o.F7C == 5 && BattleAiActions.MoveOf(o)?.Mode == 3)) o.Pad.Held &= ~2u;
                if (dy < _w.MoveVy(p) * 4)
                {
                    o.FlagsD4 |= 8;
                    if (o.State!.Chance(o.Level)) o.Pad.Held |= 2;
                }
            }
        }
        if (sensingOnly || o.Mode != 1) return false;
        if (o.A0 == 0)
        {
            if (Busy(o) && (ushort)(_w.Chara100(p) - 5) < 2 && _w.Chara110(p) != 0) { o.A0 = 1; o.A1 = 0; }
            if (_w.State(p) == 0x10) { o.A0 = 3; o.A1 = 0; }
            if ((o.FlagsD4 & 0x5000000) != 0)
            {
                if (o.A2 == 0)
                {
                    if (o.State!.Chance((byte)(o.Level + 1))) { o.A0 = 4; o.A2 = 0; o.A1 = 0; o.A3 &= 0xFE; }
                    else o.A2 = 0x5A;
                }
                else o.A2--;
            }
        }
        else Attack.JumpState(o);                                      // table 0x021815E0 (BattleAiAttack.cs)
        return o.A0 != 0;
    }

    private void RunState(BattleAiPlayer o)
    {
        switch (o.Action)
        {
            case 0: Idle(o); break;            // 0x02173F44 (also entries 4 and 6)
            case 4: case 6: Idle(o); break;
            case 1: Think(o); break;           // 0x021796E0
            case 2: Attack.Run(o); break;      // 0x0217A608 (BattleAiAttack.cs)
            case 3: break;                     // 0x0217E39C
            default:
                if (!Actions.Run(o)) Untranslated($"action state {o.Action} (table 0x021816C8)");   // 5, 7–11
                break;
        }
    }

    /// <summary>0x02173F44: waits 0x29 frames, then thinks again; releases held buttons after 0x10 frames.</summary>
    private static void Idle(BattleAiPlayer o)
    {
        int old = o.D8++;
        if (old > 0x28) { o.D8 = 0; o.Action = 1; }
        if (o.Pad.Held == 0) return;
        if (o.D8 > 0x10) o.Pad.Held = 0;
    }

    // ---------------------------------------------------------------- think 0x021796E0

    private void Think(BattleAiPlayer o)
    {
        if (o.Mode != 1)
        {
            if (o.Mode == 2) ScriptCrouch(o);
            else if (o.Mode == 3) ScriptPressA(o);
            return;
        }
        var st = o.State!;
        var deck = o.Deck!;
        var cur = deck.Current!;
        int p = o.Index;
        o.Target = -1;
        Array.Clear(o.Scores);
        int kind = _w.Kind;
        if (kind != 7 && kind != 8 && kind != 9)
        {
            if (st.Check8()) { o.Action = 0; return; }
            if (!st.Disabled(0x15) && st.Check11() && o.D0 == 0 && (Flags34 & 0x10) != 0) { o.Action = 0xB; return; }
            if (!st.Disabled(0x13) && deck.Alive >= 2 && deck.FramesSinceChange >= 0xB4)
            {
                if ((deck.Flags28 & 0x800000) != 0 && (cur.Flags68 & 0x800000) == 0 && st.Try(0x22) && o.F83 == 0)
                {
                    o.Action = 8; o.F81 = 0; o.F82 = 3; o.F83 = 0x3C;      // FUN_0217E288
                    return;
                }
                if (st.Check10() && o.F84 == 0)
                {
                    o.Action = 8; o.F81 = 0; o.F82 = 2; o.F84 = 0x3C;      // FUN_0217E26C
                    return;
                }
            }
        }
        var s = new int[4];
        for (int j = 0; j < 4; j++)
        {
            if (!Usable(j)) { s[j] -= 0x1000; continue; }
            if (Untouchable(j)) s[j] -= 0x1000;
            if (o.Dist[j] <= 0x8000 && o.Dist[j] >= 0) o.Scores[2] += 0x32;
        }
        int self = (int)(o.FlagsD4 >> 28);
        int near = o.Nearest;
        if (o.Level < 3) s[near] += 100;
        else
        {
            s[near] += 10;
            for (int j = 0; j < 4; j++)
            {
                if (!Usable(j) || j == self) continue;
                int hp = Players[j].Deck?.Current?.Hp ?? -1;       // FUN_0217A590
                s[j] += hp < 1 ? -0x1000 : hp < 0x800 ? 0x78 : hp < 0xC00 ? 0x46 : hp < 0x1000 ? 0x1E : 10;
                s[j] += _t.S16(BattleAiTables.StatusWeightB + (uint)_w.StatusA(j) * 2);
                s[j] += _t.S16(BattleAiTables.StatusWeightB + (uint)_w.StatusB(j) * 2);
            }
            int rank = o.Rank;
            if (rank >= 0 && LowRank >= 0 && HighRank >= 0)   // (+0x35/+0x36 are valid whenever a rank is)
            {
                if (LowRank == self)
                {
                    s[HighRank] += 10;
                    for (int j = 0; j < 4; j++)
                        if (Usable(j) && j != self && Players[j].Rank == rank + 1) { s[j] += 0x50; break; }
                }
                else
                {
                    s[LowRank] += 100;
                    s[HighRank] += 0x32;
                    for (int j = 0; j < 4; j++)
                        if (Usable(j) && j != self && Players[j].Rank == rank - 1) { s[j] += 0x32; break; }
                }
            }
        }
        int best = -0x8000, sel = -1;
        for (int j = 0; j < 4; j++)
            if (j != self && Usable(j) && (kind == 5 || !_w.TeamBattle || _w.Team(j) != _w.Team(self)) && best < s[j])
            { sel = j; best = s[j]; }
        if (best < 0)
        {
            o.Scores[2] -= 0x100;
            o.Target = (sbyte)sel;
        }
        else
        {
            if (sel == -1 || sel == self)
            {
                do
                {
                    do sel = (int)(_rng.Next() & 3);
                    while (!Usable(sel) || sel == self);
                } while (kind != 5 && _w.TeamBattle && _w.Team(self) == _w.Team(sel));
            }
            o.Scores[2] += (short)(best >> 1);
            o.Target = (sbyte)sel;
        }
        int ownHp = cur.Hp;
        if (ownHp >= 0 && cur.HpRatio < _t.U8(BattleAiTables.HpLimitByLevel + o.Level))
        {
            if (!st.Disabled(0x13) && deck.Alive > 1 && st.CheckD() && o.F85 == 0)
            {
                o.Scores[8] += 200;
                o.F81 = 0; o.F82 = 1; o.F85 = 0x1E;                       // FUN_0217E250
            }
            if (!st.Disabled(0x12) && ((deck.Flags28 & 0x1000) != 0 || (deck.Flags28 & 0x2000) != 0) && deck.Deck5CD != 0)
            {
                int m = MinDist(o, self);
                if (m > 0x6000) o.Scores[7] += (short)((Math.Min((m >> 8) - 0x60, 0x100) * 0x3C) << 8 >> 16);
            }
            // the partner-support pull (score 7, +0xA4; BattleAiAttack.PartnerSupportPull). +0xA4 holds an AI-object
            // pointer in the original; the port keeps that object's player index + 1 (0 = none).
            int partner = Attack.PartnerSupportPull(o);
            if (partner >= 0) o.FA4 = partner + 1;
            if (!st.Disabled(0x11) && (cur.Flags68 & 0x80) != 0)
            {
                int ratio = cur.HpRatio;
                int m = MinDist(o, self);
                if (m < 0x6001) SupportScore(o);
                else
                {
                    int v = Math.Min((m >> 8) - 0x60, 0x100);
                    o.Scores[9] += (short)((v * 0x1E) >> 16);
                    o.Scores[9] += (short)(((0x100 - ratio) * 0x1E) << 8 >> 16);
                }
            }
            // (target −1 would make the original read root +0x94; the port skips that read)
            if (!st.Disabled(0x14) && o.Scores[8] == 0 && o.Scores[7] == 0 && o.Target >= 0)
            {
                int diff = _w.PosX(o.Target) - _w.PosX(self);
                foreach (var e in FieldList)
                {
                    int i = 0;
                    sbyte t;
                    while ((t = _t.S8(BattleAiTables.ItemList2 + (uint)i * 2)) >= 0 && (byte)t != e.Type) i++;
                    if (t < 0) continue;
                    int dx = e.Dx[self];
                    if ((diff > 0 && dx > 0) || (diff < 0 && dx < 0)) continue;
                    int v = Math.Min((Math.Abs(dx) + Math.Abs(e.Dy[self])) >> 8, 0x100);
                    o.Scores[5] += (short)((v * _t.S8(BattleAiTables.ItemList2 + (uint)i * 2 + 1)) << 8 >> 16);
                    break;
                }
            }
        }
        byte cd = deck.Deck5CD, cc = deck.Deck5CC;
        if (cd != cc)
        {
            if (!st.Disabled(0x14) && st.CheckF())
                foreach (var e in FieldList)
                {
                    int i = 0;
                    sbyte t;
                    while ((t = _t.S8(BattleAiTables.ItemList1 + (uint)i)) >= 0 && (byte)t != e.Type) i++;   // stride 1 (asm 0x0217A07C)
                    if (t < 0) continue;
                    int v = Math.Min((Math.Abs(e.Dx[self]) + Math.Abs(e.Dy[self])) >> 8, 0x100);
                    o.Scores[5] += (short)(((0x100 - v) * 0x14) << 8 >> 16);
                    o.Scores[5] += (short)(_t.S8(BattleAiTables.ItemList1 + (uint)i + 2) * (cc - cd));
                }
            if (!st.Disabled(0x11) && (cur.Flags68 & 0x100) != 0 && st.CheckF())
            {
                int m = MinDist(o, self);
                if (m < 0x6001) SupportScore(o);
                else
                {
                    int v = Math.Min((m >> 8) - 0x60, 0x100);
                    o.Scores[9] += (short)((v * 0x32) << 8 >> 16);
                    o.Scores[9] += (short)((cc - cd) * 10);
                }
            }
        }
        ushort sb = _w.StatusB(p);
        if (sb != 0)
        {
            if (sb == 0x1A) o.Scores[2] -= 0x1000;
            if (sb == 0x19) { o.Scores[6] -= 0x1000; o.Scores[7] -= 0x1000; }
            if (sb == 0x18) o.Scores[8] -= 0x1000;
            if ((deck.Flags28 & 0xC0210) != 0) o.Scores[7] += 0x50;
            if (_w.Status0215922C(p)) o.Scores[10] += 0x100;
        }
        ushort sa = _w.StatusA(p);
        if (sa != 0)
            o.Scores[2] += (short)((_t.S16(BattleAiTables.StatusWeightA + (uint)sa * 2) * _t.LevelWeight(o.Level)) << 8 >> 16);
        int mult = kind != 5 && _w.SetupMode == 0xC ? 0x300 : 0x100;
        int p13 = Math.Min((int)st.P(0x13), 0x20);
        foreach (var e in FieldList)
        {
            int w = FieldWeight(e.Category, e.Type);
            if (w < -1) continue;
            int v = Math.Min((Math.Abs(e.Dx[self]) + Math.Abs(e.Dy[self])) >> 8, 0x100);
            int t = (w * mult) << 8 >> 16;
            if (mult != 0x100) t = (t * p13) << 12 >> 16;
            o.Scores[5] += (short)((t * v) << 8 >> 16);
        }
        if (o.Avoid != -1)
        {
            o.Scores[o.Avoid] -= 0x1000;
            o.Avoid = -1;
        }
        int pick = -1;
        short max = 0;
        for (int k = 0; k < 12; k++)
            if (o.Scores[k] > max) { pick = k; max = o.Scores[k]; }
        o.Action = (byte)(pick < 0 ? 0 : pick);
        switch (o.Action)                                                  // init table 0x021812F4
        {
            case 2: ResetAttack(o); break;                                 // FUN_0217AA58
            case 3: o.F7C = 0; o.F7D = 0; break;                           // FUN_0217E3A0
            case 5: o.F88 = 0; o.F94 = 0; o.F95 = 0; break;                // FUN_0217F890
            case 7: o.FA4 = 0; o.FA8 = 0; o.FA9 = 0; break;                // FUN_02180BE4
            case 9: o.FAC = 0; o.FAD = 0; break;                           // FUN_02180680
        }
    }

    /// <summary>The minimum positive distance to another player (+0xDC, the asm's "d &gt; 0 &amp;&amp; m &gt; d").</summary>
    private static int MinDist(BattleAiPlayer o, int self)
    {
        int m = 0x7FFFFFFF;
        for (int j = 0; j < 4; j++)
            if (j != self && o.Dist[j] > 0 && m > o.Dist[j]) m = o.Dist[j];
        return m;
    }

    /// <summary>FUN_0217A5B8: score 4 += param (+0x15 below half HP ratio 0x80, else +0x16 for rank 0, else +0x14) · 0x14 / 256.</summary>
    private static void SupportScore(BattleAiPlayer o)
    {
        int r = o.Deck!.Current?.HpRatio ?? 0;
        int u = r < 0x80 ? o.State!.P(0x15) : o.Rank == 0 ? o.State!.P(0x16) : o.State!.P(0x14);
        o.Scores[4] += (short)(u * 0x14 >> 8);
    }

    /// <summary>Think mode 2 (asm 0x0217A418): hold Down once the character stands, keep it up to 0x7A frames.</summary>
    private void ScriptCrouch(BattleAiPlayer o)
    {
        if (o.D8 == 0) { if (Busy(o)) o.D8 = 1; return; }
        sbyte state = _w.State(o.Index);
        if (o.D8 == 1)
        {
            if (state == 0) { o.Pad.Held = 2; o.D8++; }
            else if (state == 3) o.D8 = 2;
            return;
        }
        if ((o.Pad.Held & 2) == 0) { o.D8 = 0; return; }
        if (state != 3) return;
        if ((_w.Col40(o.Index) & 0x1000) != 0) o.D8 = 2;
        if (o.D8 < 0x7A) { o.D8++; return; }
        o.Pad.Held &= ~2u;
        o.D8 = 0;
    }

    /// <summary>Think mode 3 (asm 0x0217A4EC): hold A for 10 frames every 0x79 frames.</summary>
    private static void ScriptPressA(BattleAiPlayer o)
    {
        if (o.D8 == 0) o.Pad.Held = 0x10;
        else if (o.D8 == 10) o.Pad.Held &= ~0x10u;
        int old = o.D8++;
        if (old >= 0x78) o.D8 = 0;
    }
}

/// <summary>One AI object (0x10C bytes at root +0xA8 + 0x10C·p). Offsets are the original fields.</summary>
public sealed class BattleAiPlayer(int index)
{
    public int Index { get; } = index;
    public BattleAiPad Pad { get; } = new();             // +0x14
    public BattleAiPointer Pointer { get; } = new();     // +0x18
    public bool HasChara;                                // +0x20 != 0
    public BattleAiDeck? Deck;                           // +0x24

    public BattleAiState? State;                         // +0x2C
    public sbyte Target = -1;                            // +0x38
    public byte F39, F3A, F3E;                           // +0x39 / +0x3A / +0x3E (attack sub-state)
    public short Frames3C;                               // +0x3C
    public uint DisabledAttacks;                         // +0x4C (FUN_0217AAD4)
    public byte F52;                                     // +0x52
    public byte F7C, F7D;                                // +0x7C / +0x7D
    public byte F81, F82, F83, F84, F85;                 // +0x81..+0x85 (koma-switch request and cooldowns)
    public int F88;                                      // +0x88
    public byte F94, F95, F96;                           // +0x94..+0x96
    public byte A0, A1, A2, A3;                          // +0xA0..+0xA3 (jump sub-state)
    public int FA4;                                      // +0xA4
    public byte FA8, FA9, FAC, FAD;                      // +0xA8 / +0xA9 / +0xAC / +0xAD
    public int FloorY;                                   // +0xB4
    public short FloorRecord, FloorRecordPrev;           // +0xC0 / +0xC2
    public sbyte FloorKind;                              // +0xC4
    public byte FlagsC5;                                 // +0xC5
    public short D0;                                     // +0xD0
    /// <summary>+0xD4: bit 0 CPU, 2 grounded, 4 landed, 8 near the floor, 0x10 grounded last frame, 0x80 facing,
    /// 0x400 attacking, 0x1000000.. pit/floor-kind flags, bits 28.. the player index.</summary>
    public uint FlagsD4 = (uint)index << 28;
    public int D8;                                       // +0xD8
    public int[] Dist { get; } = [-1, -1, -1, -1];       // +0xDC + 4j
    /// <summary>+0xEC: the think scores, 12 × s16 (index = the action state).</summary>
    public short[] Scores { get; } = new short[12];
    public byte Level;                                   // +0x104
    public byte Action = 1;                              // +0x105
    public sbyte Rank = -1;                              // +0x106
    /// <summary>+0x107 (u8: every reader is <c>ldrb</c>, e.g. 0x021807BC / 0x02179908 / 0x0217D258): the nearest opponent,
    /// written only at 0x021735E8 (FUN_02173410, j = 0..3). BattleAI_Create 0x02172A60 zeroes the work (FUN_020517FC(0x02181A60,
    /// 0, 0x1FD8); player p at 0x02181B08 + 0x10C·p), so it starts at 0 and is never outside 0..3: +0xDC + 4·(+0x107) is
    /// always one of the four distances (the own one, −1, while no opponent qualifies).</summary>
    public byte Nearest;
    public sbyte Mode = 1;                               // +0x108
    public byte Flag109;                                 // +0x109
    public byte Param10A;                                // +0x10A
    public sbyte Avoid = -1;                             // +0x10B
}

/// <summary>A navigation obstacle box (0x1C bytes: +8 x0, +0xA y0, +0xC x1, +0xE y1, +0x10/+0x12 centre, +0x14/+0x16
/// half sizes, +0x18 kind).</summary>
public sealed class AiObstacle
{
    public short X0, Y0, X1, Y1, CX, CY, HW, HH;
    public byte Kind;

    public static AiObstacle Make(byte kind, short x0, short y0, short x1, short y1)
    {
        var r = new AiObstacle { Kind = kind, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 };
        r.Recentre();
        return r;
    }

    /// <summary>FUN_0217685C's centre/half-size computation.</summary>
    public void Recentre()
    {
        HW = (short)((X1 - X0) >> 1);
        HH = (short)((Y1 - Y0) >> 1);
        CX = (short)(X0 + HW);
        CY = (short)(Y0 + HH);
    }
}

/// <summary>A field-object interest entry (0x38 bytes): +8 object, +0xC 4 × s16 interest per player, +0x14 category,
/// +0x15 type, +0x18 + 8p / +0x1C + 8p offset from player p.</summary>
public sealed class AiFieldInterest
{
    public required AiFieldObject Object { get; init; }
    public short[] Interest { get; } = new short[4];
    public byte Category, Type;
    public int[] Dx { get; } = new int[4];
    public int[] Dy { get; } = new int[4];
}

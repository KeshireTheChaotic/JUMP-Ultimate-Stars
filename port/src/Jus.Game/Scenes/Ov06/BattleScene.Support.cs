using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The support koma (deck kind 1) in battle: the object control manager (<see cref="BattleSupportManager"/>, Battle_ObjCtrlManCreate
/// 0x02168B88 in Battle_Add step 13, task 0x87000), the support CharaData (FUN_02074CF4, <see cref="BattleSupportChara"/>),
/// the support's note track with its callback FUN_02158034 → FUN_0215807C, the chr_s data on the deck nodes (FUN_02077CB8)
/// and the deck callback's code 7 / 8 / 10 (BattleFighterLink.Support.cs).
/// <list type="bullet">
/// <item>Frame: the support note tracks (0x86000; created later, so before the characters' tracks), the manager task
/// (0x87000, asleep during the hit-stop: FUN_02168CCC / FUN_02168CE0 of the main state), then the shots (0x88000). The
/// object itself (category 9, +0x38 0x800) goes through the object manager's hit pass, stage contact, motions and
/// drawing like the other objects.</item>
/// <item>Help koma (kind 2) have no CharaData (CharaData_Create's type-0 entry 0x02075068 returns), so they have no
/// object either; their help attacks are BattleAttack's rows 13 / 14.</item>
/// </list>
/// The support's GN generator nodes come from its node tree (FUN_02010BB4) and run in the motion task like the characters';
/// note commands 4 / 5 (FUN_0206C650 / FUN_0206C760 on track +0x88) destroy their effects, and FUN_02074CF4's effect
/// templates (base + 0x38, base + type·0x20 + 0x60) are registered when the support is created.
/// The support's note track and motion node are in group 0x10 &lt;&lt; player (FUN_021574CC → FUN_02155658, FUN_0215F3E0),
/// which the hit-stop mask never contains: both pause during every hit-stop (<see cref="BattleHitStop"/>). Note command 0 starts the deck's choice mode (FUN_02078A04, <see cref="BattleDeck.StartChoice"/>;
/// 2026-11-30), whose pick reaches the support as deck code 10 (kind 4's target, <see cref="BattleSupportManager"/>).
/// </summary>
public sealed partial class BattleScene
{
    private BattleSupportManager? _supports;
    private BattleChrSTable? _chrS;
    private bool _chrSLoaded;
    private readonly Dictionary<(int, int), BattleSupportChara?> _supportCharas = [];
    private readonly Dictionary<BattleSupportObject, BattleShot?[]> _supportShots = [];

    /// <summary>The object control manager (null before the objects exist).</summary>
    public BattleSupportManager? Supports => _supports;

    private BattleChrSTable? ChrS()
    {
        if (_chrSLoaded) return _chrS;
        _chrSLoaded = true;
        try { _chrS = BattleChrSTable.Load(_game.Platform.Assets); } catch (FileNotFoundException) { _game.Platform.Log("Battle: bin/chr_s.bin missing; no support koma"); }
        return _chrS;
    }

    /// <summary>FUN_02077CB8 for each support node of the decks (deck build), then Battle_ObjCtrlManCreate.</summary>
    private void InitSupports()
    {
        if (ChrS() is { } t)
            foreach (var d in _decks)
            {
                if (d is null) continue;
                foreach (var k in d.Nodes)
                {
                    int type = k.Node.Koma.ShapeGroup;
                    if (k.Kind != 1 || type is not (1 or 2) || k.Character >= t.Count) continue;
                    var e = t.Entry(k.Character, type);
                    k.MaxHp = k.Hp = e.Life;                                       // +0x16 / +0x18
                    k.Rank = e.Rank;                                               // +0x13
                    k.SupportArg0 = e.Dx;                                          // FUN_02078110: (s8) +2 / +3
                    k.SupportArg1 = e.Dy;
                }
            }
        if (_objMan is not null) _supports = new BattleSupportManager(new SupportHost(this));
    }

    /// <summary>FUN_02074CF4 (+ FUN_0215F578's PrmData) for a support koma, cached per (character, type).</summary>
    private BattleSupportChara? SupportChara(BattleDeckKoma k)
    {
        int c = k.Character, type = k.Node.Koma.ShapeGroup;
        if (_supportCharas.TryGetValue((c, type), out var sd)) return sd;
        _supportCharas[(c, type)] = null;
        if (_tables is null) return null;
        try { sd = BattleSupportChara.Load(_res, _tables, c, type); }
        catch (Exception e) when (e is IOException or KeyNotFoundException or InvalidDataException or NotSupportedException)
        {
            _game.Platform.Log($"Battle: support koma {k.Node.Koma.Id} not loaded ({e.Message})");
            sd = null;
        }
        return _supportCharas[(c, type)] = sd;
    }

    private BattleAbilityTable? _abilityTable;
    private readonly Dictionary<BattleDeck, BattleHelpEffects> _help = [];

    /// <summary>The help koma part of the deck build's FUN_02077768 (<see cref="BattleHelpKoma"/>): the targets' HP adds now,
    /// the appended ability ids through <see cref="HelpParams"/>.</summary>
    private void ApplyHelp(BattleDeck deck)
    {
        if (_abilityTable is null || _tables is null) return;
        var fx = BattleHelpKoma.Collect(deck, _abilityTable, _tables.ReadRange(0x02092E34, 8));
        fx.ApplyHp();
        _help[deck] = fx;
    }

    /// <summary>The params of battle koma <paramref name="k"/> with the ids its deck's help koma append; null when none do
    /// (the plain params apply).</summary>
    private BattleCharaParams? HelpParams(BattleDeck deck, BattleDeckKoma k)
    {
        if (!_help.TryGetValue(deck, out var fx) || fx.Abilities(k) is not { Count: > 0 } ids) return null;
        if (_chrB is null || _abilityTable is null || _tables?.BattleWalkSpeeds is not { } ws || _tables.BattleJumpSpeeds is not { } js
            || KomaOf(k) is not { } ko) return null;
        return new BattleCharaParams(_chrB, _abilityTable, ko.Character, ko.CharaType, ws, js, ids);
    }

    /// <summary>The support note tracks (task 0x86000, newest first; asleep once the object ends).</summary>
    private void SupportNotes()
    {
        if (_supports is null) return;
        var live = _supports.Live;
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var s = live[i];
            if (s.NotesAsleep || s.Notes is not { } t || s.Node is not { } n || s.Move is not { } m) continue;
            if (!_hitStop.Runs(0x10u << s.Player)) continue;                        // group 0x10 << player (FUN_02155658)
            t.Update(n.Sprite.Frame, m, n.FacingLeft);
        }
    }

    /// <summary>The support note callback FUN_02158034 → FUN_0215807C(track, chara, chara +0x1A0 +0x178, cmd, args) for
    /// the command notes (type 3 subtype 0), and the other note types through the shared handlers (types 2 / 3 / 4).</summary>
    private void SupportNote(int player, BattleSupportObject s, BattleNote n)
    {
        if (BattleNoteCommands.TryRead(n, out int cmd, out int a5))
        {
            SupportCommand(player, s, n, cmd, a5);
            return;
        }
        var t = s.Notes!;
        var node = s.Node!;
        int arg = n.S16(2);
        switch (n.Type, n.Subtype)
        {
            case (2, 0): _camera.Quake(n.U8(2), n.U8(3), n.U8(4)); break;                  // FUN_021520DC
            case (2, 1):                                                                    // 0x02156860
                if (arg == 0) { t.Flags |= 0x100000; node.Visible = false; }
                else { t.Flags &= ~0x100000u; node.Visible = true; }
                break;
            case (3, 1): node.Paused = true; t.Flags |= BattleNoteTrack.MotionStopped; break;   // 0x0215693C
            case (3, 2):                                                                    // 0x02156960
                if ((ushort)arg != 0) { t.Flags |= 0x400000; BattleSupportManager.HurtBits(s.Obj!, 0x20000000); }
                else ClearCol3C(s.Obj!, 0x20000000);
                break;
            case (4, 0): _game.Platform.Sound.PlayEffect(0x7A, arg); break;                 // 0x021569CC
            case (4, 1): if (t.SeArcA4 != 0) _game.Platform.Sound.PlayEffect(t.SeArcA4, arg); break;
            case (4, 2): if (t.SeArcA6 != 0) _game.Platform.Sound.PlayEffect(t.SeArcA6, arg); break;
        }
    }

    /// <summary>FUN_0207CEC8(col, bits): +0x3C &amp;= ~bits and on the records with +0x14 &amp; 0x60000000.</summary>
    private static void ClearCol3C(BattleObj o, uint bits)
    {
        o.Col3C &= ~bits;
        foreach (var r in o.Records)
            if ((r.Flags14 & 0x60000000) != 0)
            {
                r.Flags1C &= ~bits;
                if (r.Node is { } nd) nd.Mask14 &= ~bits;
            }
    }

    /// <summary>FUN_0215807C's commands (see the cases).</summary>
    private void SupportCommand(int player, BattleSupportObject s, BattleNote n, int cmd, int a5)
    {
        var f = _fighters.ElementAtOrDefault(player);
        var link = f?.Link;
        var deck = _decks.ElementAtOrDefault(player);
        var cur = link?.SupportObject;                                                  // chara +0x1AC
        switch (cmd)
        {
            case 0: deck?.StartChoice((short)a5); break;                               // FUN_02078A04(chara +0x1B4, a5): choice mode
            case 2: SupportShot(player, s, a5, n.S16(6), n.S16(8)); break;                // FUN_02158470
            case 3: ClearSupportShots(s); break;                                        // FUN_0215857C
            case 4: (s.Node as BattleSupportNode)?.Generators?.RemoveAll(); break;      // FUN_0206C650(track +0x88)
            case 5: (s.Node as BattleSupportNode)?.Generators?.RemoveOldest(); break;   // FUN_0206C760(track +0x88)
            case 6: s.Obj!.SetFacing(!s.Obj.FacingLeft); break;                         // FUN_02083950(track +0x7C, !flip)
            case 0xA: link?.SupportStatus(a5); break;                                   // FUN_02158ED0(chara, 0x0217215C[a5])
            case 0xB:                                                                   // FUN_021585D4: an item at the object
            {
                if (_items is null || _tables is null || (uint)(ushort)a5 >= 16 || s.Move is not { } m) break;
                int kind = _tables.ReadRange(0x0217214Cu + (uint)(ushort)a5, 1)[0];
                int dx = n.S16(6) * 0x100, vx = (sbyte)n.S16(0xA);
                if (s.Obj!.FacingLeft) { dx = -dx; vx = (short)-vx; }
                _items.Spawn(kind, dx + m.X, m.Y + n.S16(8) * 0x100, (short)(((sbyte)vx) << 8), (short)(((sbyte)n.S16(0xC)) << 8));
                break;
            }
            case 0xC:                                                                   // FUN_02157FB0 / FUN_02157FD8
                _flow?.Rules.AddScore(player, a5);                                      // +0x1C
                _flow?.Rules.AddKoPoints(player, a5);                                   // +0x2C (was +0x3C; corrected 2026-11-26)
                break;
            case 0xF: if (f?.Chara?.Slot.Id == 10) link!.SupportStatus(a5); break;
            case 0x10:                                                                  // FUN_02159C7C: chara +0xB4 = PrmData +0x14 [a5·8]
                if (link is null || s.Chara is not { } sd) break;
                try
                {
                    var eff = _res.Read("chr/effect/" + sd.Name + ".bin");
                    int o = a5 * 8;
                    if (o >= 0 && o + 4 <= eff.Length) link.Value0B4 = BinaryPrimitives.ReadUInt32LittleEndian(eff.AsSpan(o));
                }
                catch (FileNotFoundException) { }
                break;
            case 0x13:                                                                  // FUN_02078618: benched battle koma get up
                if (deck is null) break;
                foreach (var k in deck.Nodes)
                {
                    int fl = k.Flags;
                    if ((fl & 0x4000) == 0 && (fl & 0x2000) == 0 && k.Kind == 0 && (fl & 1) == 0) k.Flags = fl & ~0x1000;
                }
                break;
            case 0x14:                                                                  // FUN_0216650C(chara +0x1A8, 0x021710E4[a5])
                if (_items is null || _tables is null || FighterObject(player)?.Col is not { } oc || (uint)a5 >= 4) break;
                _items.StrikeOthers(oc.Flags34 & 0xF, _tables.ReadRange(0x021710E4u + (uint)a5, 1)[0]);
                break;
            case 0x17: if (link is not null) link.DeckHeal(link.Combat, a5); break;     // FUN_020783CC
            case 0x18: deck?.AddGauge(a5); break;                                       // FUN_020781E4
            case 0x1B: if (cur is not null) { cur.Off34 = (short)a5; cur.Off36 = n.S16(6); } break;
            case 0x1C: if (cur is not null) cur.Flags3A |= 0x10; break;
            case 0x1E:                                                                  // FUN_02078428
                if (deck is null) break;
                foreach (var k in deck.Nodes)
                    if (k.Kind == 0) k.Hp = a5 == 0 ? 1 : (short)(k.MaxHp * n.S16(6) / 100);
                break;
            case 0x1F:
                if (f?.Chara?.Slot.Id != 8 || link is null) break;
                link.SpawnEffect(0x220003, attached: true);                             // FUN_02159B8C(chara, 0x220003): chara +0xAC
                _game.Platform.Sound.PlayEffect(0x7A, 9);
                deck?.AddGauge(link.Combat.Shake112 * 0x600);                           // (u16) chara +0x112 · 0x600
                break;
        }
    }

    /// <summary>FUN_02158470(track, PrmData, n, x, y, (s8) chara +0x1E5, 0, cmd) for the support: no counter; record type
    /// 0xD only while slot +0x84 is empty.</summary>
    private void SupportShot(int player, BattleSupportObject s, int index, int x, int y)
    {
        if (_shots is null || s.Chara?.Shots is not { } data || data[index] is not { } rec || s.Obj is null || s.Notes is null) return;
        var slots = SupportSlots(s);
        var link = _fighters.ElementAtOrDefault(player)?.Link;
        sbyte target = link?.Target1E5 ?? 0;
        ushort a6 = (ushort)s.Notes.SeArcA6, a4 = (ushort)s.Notes.SeArcA4;
        if (rec.Type == 0xD)
        {
            if (slots[1] is null && _shots.Fire(s.Obj, data, index, x << 8, y << 8, null, target, a6, a4, null, 0) is { } sh) slots[1] = sh;
        }
        else if (_shots.Fire(s.Obj, data, index, x << 8, y << 8, null, target, a6, a4, null, 0) is { } sh2) slots[0] = sh2;
    }

    private BattleShot?[] SupportSlots(BattleSupportObject s)
    {
        if (!_supportShots.TryGetValue(s, out var a)) _supportShots[s] = a = new BattleShot?[2];
        return a;
    }

    /// <summary>FUN_0215857C on the support's track.</summary>
    private void ClearSupportShots(BattleSupportObject s)
    {
        var slots = SupportSlots(s);
        for (int i = 0; i < 2; i++)
        {
            if (slots[i] is { } sh) BattleShotManager.RequestEnd(sh);
            slots[i] = null;
        }
    }

    private sealed partial class KoWorld : IBattleSupportWorld
    {
        public BattleSupportData? SupportData(BattleDeckKoma koma)
        {
            int type = koma.Node.Koma.ShapeGroup;
            if (koma.Kind != 1 || type is not (1 or 2) || s.ChrS() is not { } t || koma.Character >= t.Count) return null;
            return t.Entry(koma.Character, type);
        }

        public BattleSupportObject? CreateSupport(int player, BattleDeckKoma koma, int dx, int dy, bool facing)
        {
            if (s._supports is not { } man || s.FighterObject(player) is not { } owner || SupportData(koma) is not { } d
                || s.SupportChara(koma) is not { } sd) return null;
            foreach (int id in sd.EffectTemplates) s.RegisterEffectTemplate(id, null);  // FUN_02074CF4's FUN_020107F4 calls
            return man.Create(sd, owner, dx, dy, facing, d.Kind, d.Ground == 1);
        }

        public void AttachSupportNotes(int player, BattleSupportObject sup, BattleSupportData data)
        {
            var sd = sup.Chara!;
            var track = new BattleNoteTrack(sd.Motions) { SeArcA6 = data.SeArc };       // +0xA6 = data +0x20
            sup.Notes = track;
            sup.Obj!.Notes = track;
            track.Watch = new BattleNoteWatchHost(() => sup.Obj?.Col?.Flags78 ?? 0,     // track +0x7C = the support object
                d => sup.Obj?.Col is { } c && BattleStageEdge.EdgeWithin(c, d), l => sup.Obj?.SetFacing(l));
            try
            {
                var table = s._tables?.ReadRange(BattleNoteBranch.TableAddress, BattleNoteBranch.TableLength);
                if (table is not null)
                {
                    track.Branch = new BattleNoteBranch(table);
                    track.BranchWorld = new SupportBranchWorld(s, sup, player);
                    track.JumpToMarker = target => sup.Node!.JumpToMarker(target);
                }
            }
            catch (KeyNotFoundException) { }
            track.Note += n => s.SupportNote(player, sup, n);
            track.Reset += old =>                                                       // FUN_021554E0's undo
            {
                if ((old & 0x100000) != 0) sup.Node!.Visible = true;
                if ((old & 0x200000) != 0 && sup.Move is { } m) m.Flags &= ~BattleMoveObject.FlagNoGravity;
                if ((old & 0x400000) != 0) ClearCol3C(sup.Obj!, 0x20000000);
            };
            track.SetMotion(sup.Node!.Sprite.MotionId);
            track.Update(sup.Node.Sprite.Frame, sup.Move!, sup.Node.FacingLeft);         // FUN_02155688 at creation
        }

        public void ClearSupportShots(BattleSupportObject sup) => s.ClearSupportShots(sup);
    }

    /// <summary>The support track's type-0 conditions: track +0x78 is 0 (no controller), +0x7C the support object; the
    /// callback FUN_0215807C answers 0x40 (no support object, or its +0x3A bit 2), 0x41 (the object's flip), 0x43 (track
    /// shots), 0x44 (support +0x3A bit 8), 0x46 (the object's +0x158 has the player's bit), 0x49 (arg ≤ (s8) deck +0x5DE);
    /// every other code false.</summary>
    private sealed class SupportBranchWorld(BattleScene s, BattleSupportObject sup, int player) : IBattleNoteBranchWorld
    {
        private BattleHitObject? Col => sup.Obj?.Col;
        public BattleInputController? Controller => null;
        public bool Flipped => sup.Node?.FacingLeft ?? false;
        public uint Contact78 => Col?.Flags78 ?? 0;
        public uint Flags40 => Col?.Flags40 ?? 0;
        public uint Dealt158 => Col?.Dealt158 ?? 0;
        public uint Dealt15C => Col?.Dealt15C ?? 0;
        public uint OwnerDealt164 => Col?.OwnerDealt164 ?? 0;
        public bool HasJoints => Col is { } c && c.Joints.Count != 0;                // condition 10: collision +0x28
        public bool? EdgeWithin(uint distance) => Col is { } c ? BattleStageEdge.EdgeWithin(c, distance) : null;   // FUN_020838C4
        public bool HasCallback => true;
        public bool Callback(int code, int arg)
        {
            var cur = s._fighters.ElementAtOrDefault(player)?.Link?.SupportObject;
            switch (code)
            {
                case 0x40: return cur is null || (cur.Flags3A & 2) != 0;
                case 0x41: return sup.Obj?.FacingLeft ?? true;
                case 0x43:
                {
                    var slots = s.SupportSlots(sup);
                    if (slots[0] is { } a) return (a.Flags & 0x80) != 0;
                    if (slots[1] is { } b) return (b.Flags & 0x80) != 0;
                    return false;
                }
                case 0x44: return cur is not null && (cur.Flags3A & 8) != 0;
                case 0x46: return ((Col?.Dealt158 ?? 0) & (1u << player)) != 0;
                case 0x49: return s._decks.ElementAtOrDefault(player) is { } d && arg <= (sbyte)d.Nibble1Count;
            }
            return false;
        }
        public uint Random() => s._game.BattleRandom.Next();
    }

    private sealed class SupportHost(BattleScene s) : IBattleSupportHost
    {
        public BattleObjManager Objects => s._objMan!;
        public bool StageClear(int x, int y)
        {
            if (s._stage is null || s._tables is null) return false;
            int kind = s._stage.KindAt(x, y);
            return s._tables.ReadRange(0x02171538u + (uint)(kind & 0xFF), 1)[0] == 0;      // 0x0207E018
        }
        public short RecordAt(int x, int y)
        {
            if (s._stage is null) return -1;
            short grid = s._stage.RecordBelow(x, y);
            if (s._floorCol is not { } fc) return grid;
            var st = s._stage;
            return fc.RecordUnder(x, y, grid, r => { Span<int> box = stackalloc int[4]; st.RecordBox(r, box); return box[1]; });
        }
        public int? FloorTop(int x, int y)
        {
            if (s._stage is null) return null;
            short r = RecordAt(x, y);
            if (r < 0 || r >= s._stage.RecordCount) return null;
            Span<int> box = stackalloc int[4];
            s._stage.RecordBox(r, box);
            return box[1];
        }
        public (int Left, int Right)? FloorEdges(BattleObj obj) => obj.Col is { } c ? (c.Edge88, c.Edge8C) : null;   // +0x88 / +0x8C (0x0207F050)
        public int CharaState(int player) => s._fighters.ElementAtOrDefault(player)?.Chara?.Slot.Id ?? 0;
        public BattleObj? CharaObject(int player) => s.FighterObject(player);
        public void VanishEffect(BattleSupportObject sup)
        {
            var m = sup.Move;
            s._effects.SpawnOnChara(0x220007, () => m is null ? (0, 0) : (m.X >> 8, m.Y >> 8), attached: true);
        }
        public void Log(string message) => s._game.Platform.Log(message);
        public (int[] Push, uint Hits)? SweepBox(int[] box, int[] prev, int dx, int dy)
        {
            if (s._stage is null) return null;
            var push = new int[4];
            s._stage.Sweep(box, prev, dx, dy, push, out uint hits, passFlag: false);     // FUN_0216220C(…, 0)
            return (push, hits);
        }
    }
}

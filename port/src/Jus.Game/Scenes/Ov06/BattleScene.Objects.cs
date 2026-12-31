using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The object manager (Battle_ObjManCreate main 0x02083204, battle +0x108, <see cref="BattleObjManager"/>) and the shots
/// (Battle_ObjShotManCreate ov06 0x0216A7BC, battle +0x110, <see cref="BattleShotManager"/>) wired into the battle frame.
/// The characters join the manager as category-9 objects (Battle_CharaCreate 0x02156A38 → FUN_02083624); shots fire from
/// the character note callback FUN_02157A44 command 2 (FUN_02158470) and command 3 (FUN_0215857C).
/// Task slots (see <c>StepWorld</c>): shots 0x88000 after the note tracks; object update lists 0x9C000 / 0x9F000; the hit
/// pass includes every collision object of the manager; the cleanup 0xA3000; the stage contact (collision manager task
/// FUN_0207FB60, 0xA5000) for the objects of list +0x28; the motions at 0xA0000.
/// The object control manager (Battle_ObjCtrlManCreate 0x02168B88, support koma objects) is BattleScene.Support.cs. The shot
/// slots' clears FUN_021585B8 (koma switch 0x02157328, attack exit 0x0215A6AC, damage 0x0215A978) run through
/// <see cref="BattleFighterLink.ShotSlotsClear"/>. Command 0x21 (0x02157E14) jumps the slot-+0x84 shot (always a record-type-0xD
/// = type-13 shot, the only one with its own note track) to a Marker key through its motion controller's vfunc 0xEC.
/// </summary>
public sealed partial class BattleScene
{
    private BattleObjManager? _objMan;
    private BattleShotManager? _shots;
    private BattleObj?[] _fighterObjs = [];
    /// <summary>Chara +0xE4 + attack: the shot counters of FUN_02157A44 command 2 (one per attack number). Attack numbers
    /// 15 / 16 are chara +0xF3 / +0xF4 (the cancel windows): those counters read and write
    /// <see cref="BattleFighterCombat.F3"/> / <see cref="BattleFighterCombat.F4"/>. Higher attack numbers would reach +0xF5…
    /// (other chara fields), which the port does not alias.</summary>
    private BattleShotCounter[][] _shotCounters = [];
    /// <summary>Note track +0x80 / +0x84 (FUN_02158470): the last shot of a non-0xD / 0xD record.</summary>
    private BattleShot?[][] _trackShots = [];
    private readonly Dictionary<string, BattleShotData?> _shotData = [];
    private BattleShotNodeLookup? _shotNodes;
    private readonly HashSet<string> _variantsMounted = [];

    public BattleObjManager? Objects => _objMan;
    public BattleShotManager? Shots => _shots;
    /// <summary>Chara +0x1A8: player p's character object.</summary>
    public BattleObj? FighterObject(int player) => _fighterObjs.ElementAtOrDefault(player);
    /// <summary>Player p's current shot data (chara +0x1A0 → +0x174 → +0xC → +0x10).</summary>
    public BattleShotData? ShotDataFor(int player) => _fighters.ElementAtOrDefault(player) is { } f ? ShotDataOf(f) : null;

    /// <summary>Battle_Add step 11 (Battle_ObjManCreate) and step 13 (Battle_ObjShotManCreate), with the characters'
    /// objects registered in player order.</summary>
    private void InitObjects()
    {
        _objMan ??= new BattleObjManager(_colMan, _moves);
        _shots = new BattleShotManager(_objMan, new ShotHost(this));
        int n = _fighters.Length;
        _fighterObjs = new BattleObj?[n];
        _shotCounters = [.. Enumerable.Range(0, n).Select(p => Enumerable.Range(0, 0x20).Select(a => a switch
        {
            15 => new BattleShotCounter(() => _fighters[p]?.Link?.Combat.F3 ?? 0, v => { if (_fighters[p]?.Link is { } l) l.Combat.F3 = v; }),
            16 => new BattleShotCounter(() => _fighters[p]?.Link?.Combat.F4 ?? 0, v => { if (_fighters[p]?.Link is { } l) l.Combat.F4 = v; }),
            _ => new BattleShotCounter(),
        }).ToArray())];
        _trackShots = [.. Enumerable.Range(0, n).Select(_ => new BattleShot?[2])];
        for (int i = 0; i < n; i++)
        {
            if (_fighters[i] is not { Col: { } col } f) continue;
            var o = _objMan.Register(new FighterNode(f, 1u << i), col, f.ColObj, f.ColProps, f.Records, () => f.Col3C, v => f.Col3C = v,
                f.Chara, l => f.SetFacing(l));
            o.Works = f.ColWorks;
            col.Flags40 |= 8;                                                         // Battle_CharaCreate: collision +0x40 |= 8
            _fighterObjs[i] = o;
        }
    }

    /// <summary>The note callback FUN_02157A44 for the shot commands: 2 → FUN_02158470(track, data, n, x, y, −1,
    /// counter chara +0xE4 + chara +0xCA), 3 → FUN_0215857C.</summary>
    private void SubscribeShotNotes(Fighter f)
    {
        var notes = f.Notes;
        // FUN_021554E0 issues command 3 through track +0x70 before clearing the
        // old motion. FUN_02157BE4 ends the shots this frame, before attack exit.
        notes.Reset += _ => ClearTrackShots(Array.IndexOf(_fighters, f));
        notes.Note += n =>
        {
            if (!BattleNoteCommands.TryRead(n, out int cmd, out int arg)) return;
            int p = Array.IndexOf(_fighters, f);
            if (p < 0) return;
            if (cmd == 2) NoteShot(p, f, arg, n.S16(6), n.S16(8));
            else if (cmd == 3) ClearTrackShots(p);
            else if (cmd == 0x19 && _trackShots[p][1] is { } s19 && _fighterObjs.ElementAtOrDefault(p) is { } o19)
                BattleShotManager.Attach(s19, o19);                                  // 0x02157DD8: FUN_0216FA9C(slot +0x84, chara +0x1A8)
            else if (cmd == 0x1A && _trackShots[p][1] is { } s1a) BattleShotManager.Detach(s1a);   // 0x02157DF0: FUN_0216FB04
            else if (cmd == 0x21 && _trackShots[p][1] is { Obj.Node: BattleShotNode n21, Notes: not null })
            {
                // 0x02157E14: FUN_02158000(slot +0x84) = shot +0x2C (the object), its note track +0x18 → +0x88 → +4 → +0x68,
                // vfunc 0xEC(arg); the controller sets the current and previous time (0x0201F9B8)
                n21.JumpToMarker(arg);
            }
        };
    }

    /// <summary>FUN_02158470(track, data, index, x, y, −1, counter): the record's limit +2 (when not 0) caps the counter
    /// (the shot is not fired at the limit, else the counter +1). Record type 0xD: only while slot +0x84 is empty, the shot
    /// goes there; others go to +0x80. A returned shot gets +0x14 = *(track +0x78). x / y are pixels (·256).</summary>
    private void NoteShot(int player, Fighter f, int index, int x, int y)
    {
        if (_shots is null || _fighterObjs.ElementAtOrDefault(player) is not { } obj || ShotDataOf(f) is not { } data) return;
        if (data[index] is not { } rec) return;
        int attack = f.Link?.Combat.Attack ?? 0;
        var counter = (uint)attack < (uint)_shotCounters[player].Length ? _shotCounters[player][attack] : null;
        if (counter is not null && rec.Max != 0)
        {
            if (rec.Max <= counter.Value) return;
            counter.Value++;
        }
        var slots = _trackShots[player];
        ushort se24 = (ushort)f.Notes.SeArcA6, se22 = (ushort)f.Notes.SeArcA4;
        Func<uint> pad = () => player < _padWords.Length ? _padWords[player] : 0;      // +0x14 = *(track +0x78) (chara +0x1C's device)
        if (rec.Type == 0xD)
        {
            if (slots[1] is null && _shots.Fire(obj, data, index, x << 8, y << 8, counter, -1, se24, se22, null, 0) is { } s) { s.Pad = pad; slots[1] = s; }
        }
        else if (_shots.Fire(obj, data, index, x << 8, y << 8, counter, -1, se24, se22, null, 0) is { } s2) { s2.Pad = pad; slots[0] = s2; }
    }

    /// <summary>The current word of each character's pad device (the one its controller chara +0x1C reads, game pad layout:
    /// the player's pad, the CPU's BattleAiPad, the tutorial's device), set as the characters update (StepWorld).</summary>
    private uint[] _padWords = new uint[4];

    private void SetPadWord(int player, uint word)
    {
        if ((uint)player < (uint)_padWords.Length) _padWords[player] = word;
    }

    /// <summary>FUN_0215857C: both slots get the end request (FUN_0216AC10) and are emptied.</summary>
    private void ClearTrackShots(int player)
    {
        if ((uint)player >= (uint)_trackShots.Length) return;
        var slots = _trackShots[player];
        for (int i = 0; i < 2; i++)
        {
            if (slots[i] is { } s) BattleShotManager.RequestEnd(s);
            slots[i] = null;
        }
    }

    /// <summary>BattlePrmData +0x10: <c>chr/shot/&lt;name&gt;.bin</c> (absent → no shots, FUN_02033BB8).</summary>
    private BattleShotData? ShotDataOf(Fighter f)
    {
        string name = Path.GetFileNameWithoutExtension(f.Archive);
        if (_shotData.TryGetValue(name, out var d)) return d;
        try { d = new BattleShotData(_res.Read("chr/shot/" + name + ".bin")); } catch (FileNotFoundException) { d = null; }
        return _shotData[name] = d;
    }

    /// <summary>The character task FUN_02156DDC's end (0x85000): collision +0x178 / +0x17C = the deck's current koma max HP
    /// / HP and +0x176 = level·100 + (gauge &gt;&gt; 8); the object's records follow a koma switch (+0x6C). Then the shot task
    /// FUN_0216AF04 (0x88000).</summary>
    private void ObjectsAfterNotes()
    {
        for (int i = 0; i < _fighters.Length; i++)
        {
            if (_fighters[i] is not { Col: { } col } f || _fighterObjs.ElementAtOrDefault(i) is not { } o) continue;
            o.Works = f.ColWorks;
            if (_decks.ElementAtOrDefault(i) is { } d)
            {
                if (d.Current is { } k) { col.Max178 = k.MaxHp; col.Value17C = k.Hp; }
                col.Value176 = (short)(d.GaugeLevel * 100 + (d.Gauge >> 8));
            }
        }
        _supports?.Update();                                                         // object control task 0x87000 (BattleScene.Support.cs)
        _shots?.Update();
    }

    private IEnumerable<BattleObj> OtherObjects => _objMan?.HitObjects.Where(o => o.Chara is null) ?? [];

    /// <summary>FUN_0207F480's reset for the manager's other collision objects: the hit fields (<see cref="BattleHitObject.BeginFrame"/>),
    /// +0x78 = +0x78 &amp; 0xECBFC800 | (+0x78 &amp; 0x30F) &lt;&lt; 4, the records' +0x20 / +0x22 and +0x2A bit 0.</summary>
    private void ObjectsBeginHitPass()
    {
        foreach (var o in OtherObjects)
        {
            var col = o.Col!;
            col.BeginFrame();
            col.Flags78 = col.Flags78 & 0xECBFC800 | (col.Flags78 & 0x30F) << 4;
            if (o.ColObj is { } at) (col.PixelX, col.PixelY) = (at.LatchedX, at.LatchedY);   // the node, not the move position
            col.FacingLeft = o.FacingLeft;
            foreach (var r in o.Records)
            {
                if (r.Node is { Count: 0 }) r.Flags2A &= 0xFE;
                r.Mask22 = 0;
                r.Mask20 = 0;
            }
            if ((col.Flags34 & 0x3000) == 0x2000 && o.ColObj is { } own) own.UpdateFieldBody(o.Records.Count > 0 ? o.Records[0].Node : null);
        }
    }

    /// <summary>The contacts of the other objects with +0x34 &amp; 0x10800 clear (FUN_0207F480's list +0x58) for FUN_0207FBD0.</summary>
    private void ObjectPairs(List<BattleHitPair> pairs)
    {
        foreach (var o in OtherObjects)
            if (o.ColObj is { } co && (o.Col!.Flags34 & 0x10800) == 0)
                foreach (var c in co.Contacts)
                    if (c.A.Record is { } ra && c.B.Record is { } rb)
                        pairs.Add(new BattleHitPair(ra, rb, c.Flags, c.RectA, c.RectB));
    }

    private void ObjectsSum()
    {
        if (_hits is null) return;
        // list +0x88 of FUN_0207F480: +0x34 & 0x6FF or +0x38 & 0x800. Switches and the other gimmicks (0x2000) are not in it.
        foreach (var o in OtherObjects)
            if ((o.Col!.Flags34 & 0x6FF) != 0 || (o.Col.Flags38 & 0x800) != 0) _hits.Sum(o.Col);
    }

    private void ObjectsEndHitPass()
    {
        foreach (var o in OtherObjects)
        {
            o.Col!.EndFrame();
            foreach (var r in o.Records)
            {
                if (r.Node is { Count: 0 }) r.Flags2A &= 0xFE;
                if(r.Node is {} node&&(node.Flags18&2)!=0)o.Col.Flags40|=0x200; // FUN_0207F480 tail
            }
        }
    }

    /// <summary>The stage contact 0x0207E864 for the other objects in the collision manager's list +0x28 (FUN_0207F480:
    /// +0x78 bit 0x10000 and +0x34 bit 0x800 clear), with the body node's box. A landing on a moving floor this pass
    /// (FUN_020802D0 line `+0x78 |= 0x202`, for any object of list +0x80, not only characters) goes in first, as for the
    /// fighters, so items resting on a moving floor are grounded.</summary>
    private void ObjectsStageContact()
    {
        if (_stage is null) return;
        foreach (var o in OtherObjects.ToArray())
        {
            var col = o.Col!;
            if ((col.Flags78 & 0x10000) != 0 || (col.Flags34 & 0x800) != 0) continue;
            var body = o.ColObj?.Body;
            uint landed = _floorCol?.LandedBits(col) ?? 0;                          // FUN_020802D0: +0x78 |= 0x202 on any object
            col.Flags78 = _stage.Contact(col.Move, body?.Cur, body?.Prev ?? body?.Cur, col.Flags78 | landed, out _, col, o.Records);
        }
    }

    /// <summary>The motions (0xA0000) of the other objects, newest first (a new task goes in front of equal ones):
    /// the collision tracks are evaluated, then the motion advances.</summary>
    private void ObjectMotions()
    {
        if (_objMan is null) return;
        var live = _objMan.Live;
        for (int i = live.Count - 1; i >= 0; i--)
        {
            var o = live[i];
            if (o.Chara is not null || o.Node is not { } node) continue;
            if (node.TaskGroup is { } g && !_hitStop.Runs(g)) continue;              // off the run list (BattleHitStop)
            if (node.Asleep) continue;
            o.Evaluate();
            node.StepMotion();
            if (node is BattleItemNode { LoopJumped: true } or BattleSupportNode { Sprite.LoopJumped: true }
                or BattleShotNode { Sprite.LoopJumped: true } or BattleStageObjNode { Sprite.LoopJumped: true })
            {
                o.Evaluate();
            }
        }
    }

    /// <summary>The shot node (FUN_02010BB4 / FUN_0201C170, <see cref="BattleShotNodeLookup"/>), with the character's
    /// type-variant archives <c>&lt;name&gt;_N.aar</c> mounted (FUN_02074728 loads "_" + (type + 1)).</summary>
    private IBattleObjNode? ShotNode(BattleObj shooter, int motion)
    {
        MountShooterVariants(shooter);
        _shotNodes ??= new BattleShotNodeLookup(_res, _game.Platform.Log);
        return _shotNodes.CreateNode(motion);                                       // a bare node when no set holds the motion
    }

    /// <summary>FUN_0206C7FC(id, x, y, 0) as a shot calls it (its end effect, FUN_0216E5A0; its shadow, FUN_0216ECE4): a
    /// CommonEffect group clone or a registered template (<see cref="BattleEffects.Spawn"/>), else a new 'SP01' widget
    /// bound to the motion from the mounted motion sets (the shooter's variant archives included) through
    /// <see cref="BattleShotNodeLookup.EffectSource"/>. Null when no set holds the motion.</summary>
    private BattleEffect? ShotEffect(BattleObj? shooter, int id, int x, int y)
    {
        if (_effects.Spawn((uint)id, x, y) is { } e) return e;
        if (shooter is not null) MountShooterVariants(shooter);
        _shotNodes ??= new BattleShotNodeLookup(_res, _game.Platform.Log);
        return _shotNodes.EffectSource(id) is { } src ? _effects.SpawnFrom(src.Bank, src.Set, (uint)id, x, y) : null;
    }

    private void MountShooterVariants(BattleObj shooter)
    {
        if (shooter.Chara is BattleCharacter && Array.Find(_fighters, f => f?.Chara == shooter.Chara) is { } f)
            for (int v = 1; v <= 9; v++)
            {
                string arc = f.Archive[..^4] + "_" + v + ".aar";
                if (!_variantsMounted.Add(arc)) continue;
                try { _res.Mount(arc); } catch (Exception e) when (e is FileNotFoundException or IOException) { }
            }
    }

    /// <summary>IBattleAiWorld.Shot(p, i): note track slot +0x80 + 4i → FUN_0216A8F0 → +0x10 → +0x5C position.</summary>
    internal Ov11.AiShot? AiShot(int player, int slot)
    {
        if ((uint)player >= (uint)_trackShots.Length || _trackShots[player][slot] is not { } s) return null;
        var o = BattleShotManager.CpuObject(s);                                    // FUN_0216A8F0
        return o?.Move is { } m ? new Ov11.AiShot { Kind = (sbyte)s.Type, X = m.X, Y = m.Y } : null;
    }

    private readonly Dictionary<BattleObj, Ov11.AiFieldObject> _aiObjs = [];

    /// <summary>FUN_0208369C returns live object pointers. Action 5 retains one across root updates.
    /// Keep one adapter per object lifetime and refresh every field, not just contact flags. An object that is out (+0x2C bit 3)
    /// stays in the list until task 0xA3000 frees it: the readers test +0x2C themselves (FUN_0217EE38 only bit 0).</summary>
    internal IReadOnlyList<Ov11.AiFieldObject> AiFieldObjects(int category)
    {
        if (_objMan is null) return [];
        foreach(var old in _aiObjs.Keys.Where(o=>!_objMan.Live.Contains(o)).ToArray())
        {
            var gone=_aiObjs[old];gone.Flags2C|=1;gone.Col78|=0x400000;_aiObjs.Remove(old);
        }
        var list=new List<Ov11.AiFieldObject>();
        foreach(var o in _objMan.Category(category))
        {
            if(!_aiObjs.TryGetValue(o,out var e))_aiObjs[o]=e=new();
            var col=o.Col;var box=o.ColObj?.Body?.Cur;                                // collision +0x70
            e.Flags2C=o.Flags2C;e.Box=box is {} b?[b.X,b.Y,b.HalfWidth,b.HalfHeight]:null;
            e.Col34=col?.Flags34??0;e.Col3C=o.Col3C;e.X=col?.Move.X??0;e.Y=col?.Move.Y??0;
            e.Kind39=o.Byte39;e.Col=col;e.Col78=col?.Flags78??0;
            e.Data20=o.Data30 is BattleItem it?it.Timer20:(short)0;
            e.Data22=o.Data30 is BattleItem item?item.Kind22:(byte)0;
            list.Add(e);
        }
        return list;
    }

    /// <summary>A character as an object node (its sprite is drawn and stepped by the scene itself).</summary>
    /// <summary>The fighter's object node (CharaData +8 through chara +0x1A0, FUN_021570EC → FUN_020839C0). Its group is
    /// 1 &lt;&lt; player: FUN_0215F578 sets it on the CharaData +0xC tree, whose vfunc 0x94 (FUN_020249D0, the node-tree
    /// classes such as jus_TagNDGR_0209c0b4) applies it to every child, the SP01 node +8 included. The shots copy it
    /// (BattleShotManager.CopyGroup).</summary>
    private sealed class FighterNode(Fighter f, uint group) : IBattleObjNode
    {
        public uint? TaskGroup => group;
        public bool FacingLeft => f.FacingLeft;
        public void SetFacing(bool left) => f.SetFacing(left);
        public bool Visible { get => f.Sprite.Visible; set => f.Sprite.Visible = value; }
        public (AlmtMotionSet Set, int MotionId, int Starts, int Frame)? CollisionMotion => null;
        public void StepMotion() { }
        public void Draw(IScreen screen, int x, int y) { }
    }

    private sealed class ShotHost(BattleScene s) : IBattleShotHost
    {
        private readonly BattleMtRandom _rng = new(s._game.BattleRandom);
        public IBattleObjNode? CreateNode(BattleObj shooter, int motion) => s.ShotNode(shooter, motion);
        public int StageKind(int x, int y) => s._stage?.KindAt(x, y) ?? 0;
        public void PlaySe(int arc, int n) => s._game.Platform.Sound.PlayEffect(arc, n);
        public void Effect(int id, int x, int y) => s.ShotEffect(null, id, x, y);
        public BattleEffect? EffectWidget(BattleObj? shooter, int id) => s.ShotEffect(shooter, id, 0, 0);
        public bool TaskRuns(uint group) => s._hitStop.Runs(group);
        public byte[]? NoteBranchTable { get; } = BranchTable(s);
        public IBattleRandom Random => _rng;
        public void Log(string message) => s._game.Platform.Log(message);
        public void Abort(string reason) => s._game.Halt(reason);
        // the shot types of BattleObjShotTypes.cs: the battle map queries through the collision manager (battle table
        // ov06 0x02161C68, installed by 0x02161BBC)
        private bool Table538(int kind) => s._tables is { } t && t.ReadRange(0x02171538u + (uint)(kind & 0xFF), 1)[0] != 0;
        public bool PointClear(int x, int y) => s._stage is null || !Table538(s._stage.KindAt(x, y));     // 0x0207E018
        public short CellRecord(int x, int y) => (short)(s._stage?.Record(BattleStageCollision.CellIndex(x, y)) ?? -1);   // 0x0207E318
        public sbyte RecordBox(int rec, Span<int> box) => s._stage?.RecordBox(rec, box) ?? -1;           // 0x0216293C
        public bool SolidKind(int kind) => Table538(kind);                                              // 0x0207E338 case 5
        /// <summary>0x0207E280: 0x0207E06C (the grid's 0x02162A80 and the object floors of list +0x98) → record +4.</summary>
        public (int Left, int Right)? Edges(BattleHitObject col) => (col.Edge88, col.Edge8C);              // +0x88 / +0x8C (0x0207F050)
        public int? FloorY(int x, int y)
        {
            if (s._stage is not { } st) return null;
            short rec = st.RecordBelow(x, y);
            if (rec != -1 && s._floorCol is { } fc)
                rec = fc.RecordUnder(x, y, rec, r => { Span<int> b = stackalloc int[4]; st.RecordBox(r, b); return b[1]; });
            Span<int> box = stackalloc int[4];
            return st.RecordBox(rec, box) == -1 ? null : box[1];
        }
        public BattleObj? PlayerObject(int player) => s.FighterObject(player);                          // chara +0x1A8
        /// <summary>FUN_021629A4: kind-6 cell, map +0x3C bit 3 clear → the conveyor of record +0x16 (map +0x20).</summary>
        public bool Conveyor(int x, int y, out byte a)
        {
            a = 0;
            if (s._stage is not { } st || s._stageObjects is not { } so) return false;
            int cell = BattleStageCollision.CellIndex(x, y);
            if (st.Kind(cell) != 6 || (st.MapFlags & 8) != 0) return false;
            int rec = st.Record(cell);
            if (rec < 0) return false;
            int i = so.RecordConveyor(rec);
            if ((uint)i >= (uint)so.Conveyors.Length) return false;
            a = so.Conveyors[i].P3;
            return so.Conveyors[i].Active;
        }
        public void Quake(short frames, byte ax, byte ay) => s._camera.Quake(frames, ax, ay);
        public byte? SegmentMotionIndex(int i)                                                         // ov06 0x021716BC
        {
            try { return s._tables?.ReadRange(0x021716BCu + (uint)(i & 1), 1)[0]; }
            catch (KeyNotFoundException) { return null; }
        }
    }
}

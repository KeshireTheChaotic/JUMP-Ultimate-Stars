using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The stage gimmicks (<see cref="BattleMapGimmicks"/>, BattleMapGimmick_Create 0x02163188, map +0x34), the trampoline
/// bounce (FUN_020805E8), the grips (<see cref="BattleMapGrips"/>, BattleMapGripLoad 0x02166B48, map +0x2C) and the quake
/// bit of the stage contact wired into the battle:
/// <list type="bullet">
/// <item>Created after the items (the original's BattleMapInit order is moving floors → items → grips → walls → gimmicks;
/// the walls made earlier in the port hand their grip states over once the grips exist).</item>
/// <item>The gimmick task FUN_021634FC (0x89000) between the shots (0x88000) and the items (0x8A000).</item>
/// <item>In the hit pass FUN_0207F480: FUN_020805E8 after the body passes (before FUN_020802D0), FUN_020826A0 (from
/// FUN_02080C28, after the sums FUN_020821C4) on list +0xA0.</item>
/// <item>The kind-2 joints in the joint task (0xA2000) before the kind-0 floor joints (FUN_0207C190's order).</item>
/// <item>The end of the stage contact 0x0207E864 (0x0207EFDC…0x0207F010): with map +0x3C bit 2 (the quake gimmick) every
/// object of list +0x88 (collision +0x34 &amp; 0x6FF or +0x38 &amp; 0x800) that is grounded (+0x78 bit 2) gets +0x78 |=
/// 0x10000000, which the character reads next frame (FUN_0215C2E0 → state 0x15).</item>
/// <item>Drawing: gimmicks and grips are object-manager objects with sprite nodes, drawn in the 3D layer (BattleScene.Draw.cs).</item>
/// </list>
/// The wall sprites (FUN_02167E10) are drawn on BG1 by BattleMapWallSprites.cs (2026-11-26). Not translated: the conveyor
/// switch's layer animations.
/// </summary>
public sealed partial class BattleScene
{
    private BattleStageObjects? _stageObjects;
    private BattleMapGimmicks? _gimmicks;
    private BattleMapGrips? _grips;

    public BattleMapGimmicks? Gimmicks => _gimmicks;
    public BattleMapGrips? Grips => _grips;

    private void InitGimmicks()
    {
        if (_mobFile is not { } mob || _objMan is null || _tables is null) return;
        byte[]? itemCol = null;
        try { itemCol = _res.Read("chr/col/item.bin"); } catch (FileNotFoundException) { }   // Battle_PrmDataInit(2, 0)
        var works = new BattleColWorks(_tables, itemCol);
        // BattleMapGripLoad(item work, mob + [8])
        if (_items is { } items)
        {
            _grips = BattleMapGrips.Load(mob, _objMan, items.Sources, works);
            if (_grips is not null) _grips.Pool = _jointPool;
            if (_grips is not null)
            {
                _grips.Effect = (id, x, y) => _effects.Spawn(id, x, y);
                _colMan.ReleaseHeld = col => _grips?.ReleaseHeld(col);                    // FUN_0207D858 → FUN_0207C070(+0x64)
                if (_stage?.Walls is { } walls)
                {
                    for (int i = 0; i < walls.GripEnabled.Length; i++)
                        if (!walls.GripEnabled[i]) _grips.SetEnabled(i, false);       // BattleMapInitWall's FUN_02166D04(…, 0)
                    walls.GripChanged = _grips.SetEnabled;
                }
            }
        }
        else if (mob.Grips.Count != 0) _game.Platform.Log("Battle: grips not created (no item work)");
        // BattleMapGimmick_Create(map, stage, mob + [0xC])
        bool on = _game.Globals.Battle.Raw[0x2C] != 0;                             // 0x020AFEBC
        if (on && mob.Gimmicks.Count != 0 && StageName is not null)
        {
            var sources = new List<(DstxBank, AlmtMotionSet)>();
            try
            {
                _res.Mount($"stage/{StageName}_gimmick.aar");
                var bank = new DstxBank(_res.Read(0x401200, (byte)'@'), t => _res.Read(t, (byte)'B'));
                var set = new AlmtMotionSet(_res.Read(0x401200, (byte)'A'));
                sources.Add((bank, set));
                _effects.Register(bank, set);                                         // FUN_0206C7FC finds 0x4012xx
            }
            catch (Exception e) when (e is IOException or KeyNotFoundException or InvalidDataException)
            {
                _game.Platform.Log($"Battle: gimmick archive not loaded ({e.Message})");
            }
            _gimmicks = BattleMapGimmicks.Create(on, mob, _objMan, new GimmickHost(this, sources), works, _tables.ReadRange);
        }
        if (_grips is not null || _gimmicks is not null)
        {
            var world = new GripWorld(this);
            foreach (var f in _fighters)
                if (f?.Link is { } l) l.GripWorld = world;
        }
    }

    /// <summary>The gimmick task FUN_021634FC (0x89000).</summary>
    private void GimmicksTask() { if (_hitStop.Runs(0x20000)) _gimmicks?.Task(); }   // group 0x20000 (0x02163188)

    /// <summary>FUN_020805E8.</summary>
    private void GimmicksBouncePass()
    {
        if (_objMan is null) return;
        BattleMapGimmicks.BouncePass(_objMan.HitObjects);
    }

    /// <summary>FUN_020826A0.</summary>
    private void GripHangPass(BattleHitResolver.Lists lists)
    {
        if (_grips is null || lists.Grip.Count == 0) return;
        _grips.HangPass(lists.Grip, ColObjOf);
    }

    private BattleColObj? ColObjOf(BattleHitObject col)
    {
        foreach (var f in _fighters) if (f?.Col == col) return f.ColObj;
        return _objMan?.HitObjects.FirstOrDefault(o => o.Col == col)?.ColObj;
    }

    /// <summary>The kind-2 joints (0xA2000).</summary>
    private void GripJoints() => _grips?.Step();

    /// <summary>The quake part at the end of 0x0207E864.</summary>
    private void QuakeAfterContact()
    {
        if (_stage is null || (_stage.MapFlags & 4) == 0) return;
        foreach (var f in _fighters)
            if (f?.Col is { } c && ((c.Flags34 & 0x6FF) != 0 || (f.Col38 & 0x800) != 0) && (c.Flags78 & 2) != 0) c.Flags78 |= 0x10000000;
        foreach (var o in OtherObjects)
            if (o.Col is { } c && ((c.Flags34 & 0x6FF) != 0 || (c.Flags38 & 0x800) != 0) && (c.Flags78 & 2) != 0) c.Flags78 |= 0x10000000;
    }

    private sealed class GripWorld(BattleScene s) : IBattleGripWorld
    {
        public void Detach(BattleHitObject col) => s._grips?.Detach(col);

        public void MarkBounce(BattleHitObject col)
        {
            if (s._objMan is null) return;
            foreach (var o in s._objMan.HitObjects)                                  // list +0xD0
            {
                if (o.Col is not { } oc || (oc.Flags34 & 0x80000) == 0 || o.ColObj is not { } co) continue;
                foreach (var c in co.Contacts)
                    if ((c.Flags & 4) != 0 && c.B.Obj.Owner == col) oc.Flags40 |= 0x80000000;
            }
        }
    }

    private sealed class GimmickHost(BattleScene s, IReadOnlyList<(DstxBank Bank, AlmtMotionSet Set)> sources) : IBattleGimmickHost
    {
        private readonly BattleMtRandom _rng = new(s._game.BattleRandom);
        public BattleStageObjNode? CreateNode() => sources.Count == 0 ? null : new BattleStageObjNode(sources);
        public void Fire(BattleObj shooter, BattleShotData data, BattleShotRecord rec, bool facingLeft, int x, int y, byte p6) =>
            s._shots?.FireAt(shooter, data, rec, facingLeft, x, y, p6, null, null, -1, 0, 0);
        public void PlaySe(int arc, int n) => s._game.Platform.Sound.PlayEffect(arc, n);
        public void Effect(uint id, int x, int y, bool flip)
        {
            if (s._effects.Spawn(id, x, y) is { } e) e.Flipped = flip;
        }
        public void Quake(short frames, byte ax, byte ay) => s._camera.Quake(frames, ax, ay);
        public uint MapFlags
        {
            get => s._stage?.MapFlags ?? 0;
            set { if (s._stage is not null) s._stage.MapFlags = value; }
        }
        /// <summary>FUN_02162CC0: conveyor +6, then animations +4 and +5 of the first layer (FUN_02084CB8(map +0x28, 0, n)
        /// pauses when off, FUN_02084D0C resumes when on).</summary>
        public void SetConveyor(int i, bool on)
        {
            if (s._stageObjects is not { } so || (uint)i >= (uint)so.Conveyors.Length) return;
            var conveyor = so.Conveyors[i];
            conveyor.Active = on;
            s._layerAnims?.SetPaused(0, conveyor.AnimA, !on); // FUN_02162CC0
            s._layerAnims?.SetPaused(0, conveyor.AnimB, !on);
        }
        public void SetFloorSolid(int i, bool on) => s._floors?.SetSolid(i, on);
        public IBattleRandom Random => _rng;
    }
}

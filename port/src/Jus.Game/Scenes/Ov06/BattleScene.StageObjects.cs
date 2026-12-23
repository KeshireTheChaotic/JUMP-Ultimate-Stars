using Jus.Game.Engine;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The stage objects of BattleMapInit 0x02161CB4 wired into the battle frame: the breakable walls (map +0x1C,
/// <see cref="BattleMapWalls"/>) and the moving floors as collision objects (<see cref="BattleMapFloorCollision"/>).
/// Items are in BattleScene.Items.cs; grips (BattleMapGripLoad 0x02166B48) and gimmicks (BattleMapGimmick_Create
/// 0x02163188) in BattleScene.Gimmicks.cs.
/// </summary>
public sealed partial class BattleScene
{
    private BattleMapFloorCollision? _floorCol;
    private BattleMapFloorSprites? _floorSprites;
    private readonly List<Widget> _floorOrder = [];
    /// <summary>The moving floors' sprites, null without moving floors.</summary>
    public BattleMapFloorSprites? FloorSprites => _floorSprites;
    private readonly Dictionary<int, AlmtMotionSet?> _floorMotions = [];
    private int[] _reactionScale = [];                                              // 0x0209FB64 (FUN_0207E664)

    /// <summary>The moving floors' collision objects (null without moving floors).</summary>
    public BattleMapFloorCollision? FloorCollision => _floorCol;
    /// <summary>The breakable walls (null when the stage has none).</summary>
    public BattleMapWalls? Walls => _stage?.Walls;

    private void SetUpStageObjects(JusGame game, ResourceManager res, JusTables tables, BattleMobFile? mob)
    {
        var stage = _stage!;
        _reactionScale = BattleHitTables.FromArm9(tables.ReadRange).ReactionScale;
        if (stage.WallCount != 0)                                                   // BattleMapInit: map info +0x2C ≠ 0
            stage.Walls = new BattleMapWalls(stage, game.BattleRandom, mob?.Grips.Count ?? 0)
            {
                PlaySe = (a, n) => game.Platform.Sound.PlayEffect(a, n),
                SpawnEffect = (id, x, y, flip) =>
                {
                    var e = _effects?.Spawn(id, x, y);                              // FUN_0206C7FC(id, x, y, 0)
                    if (e is null) return null;
                    if (flip is { } fl) e.Flipped = fl;
                    return () => !e.Dead;
                },
            };
        if (stage.Walls is not null) InitWallSprites(res);                         // FUN_02167E10's sprites (BattleScene.WallSprites.cs)
        if (_floors is { Floors.Count: > 0 } floors)
        {
            stage.MoveFloorAt = floors.OnFloor;                                     // map +0x30 → FUN_02085D00
            try { res.Mount($"stage/{StageName}_floor.aar"); } catch (FileNotFoundException) { }   // BattleMapMoveFloorCreate
            try
            {
                _floorSprites = new BattleMapFloorSprites(res, floors);
                foreach (var _ in floors.Floors) _floorOrder.Add(new Widget { DrawPrio = BattleMapFloorSprites.DrawPrio });
            }
            catch (Exception e) when (e is IOException or InvalidDataException or KeyNotFoundException)
            {
                game.Platform.Log($"Battle: floor sprites not made ({e.Message})");
            }
            _floorCol = new BattleMapFloorCollision(floors, _colMan, new BattleColWorks(tables, null), FloorMotions) { Pool = _jointPool };
        }
        AlmtMotionSet? FloorMotions(int id)
        {
            if (_floorMotions.TryGetValue(id, out var m)) return m;
            try { m = new AlmtMotionSet(res.Read(id, (byte)'A')); } catch (Exception e) when (e is FileNotFoundException or KeyNotFoundException) { m = null; }
            return _floorMotions[id] = m;
        }
    }

    /// <summary>The collision objects in creation order as the stage-object passes see them: the fighters, then the
    /// object manager's other hit objects (shots, help objects; BattleScene.Objects.cs).</summary>
    private IEnumerable<(BattleHitObject Col, BattleColObj? Obj, List<BattleHitBox> Records, BattleBox? Body)> PassObjects()
    {
        foreach (var f in _fighters)
            if (f?.Col is { } col) yield return (col, f.ColObj, f.Records, f.ColObj?.BodyNode?.Cur);
        foreach (var o in OtherObjects)
            if (o.Col is { } col) yield return (col, o.ColObj, o.Records, o.ColObj?.BodyNode?.Cur);
    }

    /// <summary>FUN_0207F480's floor part (list +0x98, +0x7C, the objects' +0x78 before and after the reset): before
    /// the other objects' reset rewrites their +0x78.</summary>
    private void StageObjectsCapture() => _floorCol?.BeginHitPass(PassObjects().Select(o => o.Col));

    /// <summary>FUN_0207F480's list +0x70 for the walls, after the records' +0x2A bit 0 reset.</summary>
    private void StageObjectsBeginHitPass()
    {
        if (_stage?.Walls is { } walls)
            foreach (var o in PassObjects()) walls.CollectAttacks(o.Col, o.Records);
    }

    /// <summary>The floor contacts of FUN_0207FBD0's second loop (FUN_02080660).</summary>
    private void StageObjectsRoute()
    {
        if (_floorCol is null) return;
        foreach (var o in PassObjects())
            if (o.Obj is { } obj) _floorCol.Route(o.Col, obj);
    }

    /// <summary>FUN_020802D0 (list +0x80), after the body passes.</summary>
    private void StageObjectsLand()
    {
        if (_floorCol is null || _stage is null) return;
        var stage = _stage;
        foreach (var o in PassObjects())
            _floorCol.Land(o.Col, o.Body, (r, box) => stage.RecordBox(r, box));
    }
}

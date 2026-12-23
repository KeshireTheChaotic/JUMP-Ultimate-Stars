using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The sprites of the moving floors, made for each floor by BattleMapMoveFloorInit 0x02085D74 through
/// FUN_02085AAC(obj, 0x401100, display 0x0203B3E4 +0x88, 0x400, 0xA3): bank and motions of stage/&lt;name&gt;_floor.aar, OBJ
/// of the main engine with DrawPrio 0xA3000 (OBJ priority 2, behind the characters at 0xA2000), object group 0x400
/// (vfunc 0x94), at the floor object's position. BattleMapMoveFloorCreate 0x02085704 plays motion 0x401100 + image and
/// stops it (vfunc 0x70) when the gimmicks are off (0x020AFEBC); the modes change it
/// (<see cref="BattleMoveFloor.CurrentMotion"/>), mode 1 each time it has ended (FUN_02086178, vfunc 0x68).
/// </summary>
public sealed class BattleMapFloorSprites
{
    public const int DrawPrio = 0xA3 << 12;
    public const uint TaskGroup = 0x400;

    private readonly BattleMapMoveFloors _floors;
    private readonly DstxBank _bank;
    private readonly Dictionary<int, AlmtMotionSet> _sets = [];
    private readonly SpriteActor[] _actors;

    /// <param name="res">Where stage/&lt;name&gt;_floor.aar is mounted: one 'A' resource per motion id, one bank.</param>
    public BattleMapFloorSprites(ResourceManager res, BattleMapMoveFloors floors)
    {
        _floors = floors;
        _bank = new DstxBank(res.Read(0x401100, (byte)'@'), t => res.Read(t, (byte)'B'));
        foreach (var f in floors.Floors)                       // the ids FUN_02086178 (+0, +1) and FUN_02086364 (+0 … +6) use
            for (int id = f.Motion; id <= f.Motion + (f.Mode switch { 1 => 1, 4 => 6, _ => 0 }); id++)
                if (!_sets.ContainsKey(id)) _sets[id] = new AlmtMotionSet(res.Read(id, (byte)'A'));
        _actors = [.. floors.Floors.Select(f => Make(f.CurrentMotion))];
        floors.MotionEnded = f => Of(f)?.Ended ?? false;
    }

    private SpriteActor Make(int id) => new(_bank, _sets[id], id);

    /// <summary>One sprite per floor, in the floors' order.</summary>
    public IReadOnlyList<SpriteActor> Actors => _actors;

    private SpriteActor? Of(BattleMoveFloor f)
    {
        for (int i = 0; i < _actors.Length; i++) if (ReferenceEquals(_floors.Floors[i], f)) return _actors[i];
        return null;
    }

    /// <summary>FUN_02023894 + vfunc 0x6C for a floor whose motion its mode has changed.</summary>
    public void Sync()
    {
        for (int i = 0; i < _actors.Length; i++)
            if (_actors[i].MotionId != _floors.Floors[i].CurrentMotion) _actors[i] = Make(_floors.Floors[i].CurrentMotion);
    }

    /// <summary>The motions (task 0xC0000).</summary>
    public void Step()
    {
        if (!_floors.GimmicksOn) return;                       // vfunc 0x70 at creation
        foreach (var a in _actors) a.Update();
    }
}

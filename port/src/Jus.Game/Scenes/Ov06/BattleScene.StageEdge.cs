namespace Jus.Game.Scenes.Ov06;

/// <summary>The floor-edge pass (collision manager +0x100 = 0x0207F050, <see cref="BattleStageEdge"/>) and the
/// characters' +0x78 rebuild of FUN_0207F480.</summary>
public sealed partial class BattleScene
{
    private readonly List<BattleHitObject> _list90 = [];

    /// <summary>FUN_0207F480 (0x9E000): list +0x90 is built from +0x78 as it is before the rebuild (0x0207F64C), then
    /// every object's +0x78 = +0x78 &amp; 0xECBFC800 | (+0x78 &amp; 0x30F) &lt;&lt; 4 (0x0207F8BC; the other objects get it
    /// in <c>ObjectsBeginHitPass</c>). Call after <c>StageObjectsCapture</c> (the floor work reads the old value) and
    /// before <c>ObjectsBeginHitPass</c>.</summary>
    private void BuildEdgeListAndRebuild78()
    {
        _list90.Clear();
        // (the pass treats each object on its own, so the order of the list does not change the result)
        foreach (var f in _fighters)
            if (f?.Col is { } col && BattleStageEdge.InList90(col)) _list90.Add(col);
        foreach (var o in OtherObjects)
            if (BattleStageEdge.InList90(o.Col!)) _list90.Add(o.Col!);
        foreach (var f in _fighters)
            if (f?.Col is { } col) col.Flags78 = col.Flags78 & 0xECBFC800 | (col.Flags78 & 0x30F) << 4;
    }

    /// <summary>The +0x100 pass of FUN_0207FB60 (0xA5000), between the walls (+0xFC) and the stage contact (+0x104).</summary>
    private void EdgePass()
    {
        if (_stage is null || _hits is null) return;
        Func<int, int, int, int, (int X, int Y)>? predict = _floors is { } fl
            ? (i, x, y, n) => i >= 0 && i < fl.Floors.Count ? fl.Floors[i].Predict(x, y, n) : (x, y)
            : null;
        BattleStageEdge.Pass(_stage, _list90, predict);
    }

    /// <summary>The conveyor push speeds, s32 × 3 at 0x0209FED8 (literal 0x0207F02C of the stage contact); null when the
    /// extracted data predates the range (re-run <c>jus extract</c>).</summary>
    private static int[]? ConveyorSpeedTable(Assets.JusTables? tables)
    {
        try
        {
            var b = tables?.ReadRange(0x0209FED8, 12);
            return b is null ? null : [.. Enumerable.Range(0, 3).Select(i => System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(i * 4)))];
        }
        catch (KeyNotFoundException) { return null; }
    }
}

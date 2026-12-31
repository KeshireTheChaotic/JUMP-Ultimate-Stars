namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// Dropping through a floor (ov06): FUN_0215DCAC and its state 0xE (0x0215DD48, exit 0x0215DDD4), with the double tap of
/// Down that starts it (the callback chain at chara +0x1D8).
/// </summary>
public sealed partial class BattleFighterLink
{
    private enum DropPhase { WaitDown, WaitRelease, WaitSecond, Window }
    private DropPhase _drop1D8;                                                  // chara +0x1D8 (FUN_0215DDEC at creation: 0x0215DDFC)
    private sbyte _drop1DF, _drop1E8;
    private Action<BattleCharacter>? _dropRun, _dropExit;

    /// <summary>Chara +0x1D8 = 0x0215DDFC: at creation (FUN_0215DDEC), on a jump's first frame (0x0215DBA4) and when the drop starts.</summary>
    public void ResetDrop(BattleCharacter c) => _drop1D8 = DropPhase.WaitDown;

    /// <summary>The +0x1D8 chain. 0x0215DDFC: Down held → counter +0x1DF = 0, 0x0215DE20. 0x0215DE20: Down not held → 0x0215DE4C; the
    /// counter goes up either way. 0x0215DE4C: counter + 1; under 12, Down again → counter 0, 0x0215DE9C; at 12 back to the start.
    /// 0x0215DE9C: true for 8 frames, then back to the start. Only 0x0215DE9C returns true.</summary>
    private bool RunDropDetector(uint bits)
    {
        bool down = (bits & BattleInputController.Down) != 0;
        switch (_drop1D8)
        {
            case DropPhase.WaitDown:
                if (down) { _drop1DF = 0; _drop1D8 = DropPhase.WaitRelease; }
                return false;
            case DropPhase.WaitRelease:
                if (!down) _drop1D8 = DropPhase.WaitSecond;
                _drop1DF++;
                return false;
            case DropPhase.WaitSecond:
                if (++_drop1DF >= 12) _drop1D8 = DropPhase.WaitDown;
                else if (down) { _drop1DF = 0; _drop1D8 = DropPhase.Window; }
                return false;
            default:
                if (_drop1DF++ < 8) return true;
                _drop1D8 = DropPhase.WaitDown;
                return false;
        }
    }

    /// <summary>FUN_0215DCAC: on a floor that can be passed (collision +0x78 &amp; 0x300) and without status 0x22 (FUN_02159930), Down
    /// tapped twice or Down + A starts state 0xE. The double tap is only read while standing on such a floor.</summary>
    public bool TryDropThrough(BattleCharacter c)
    {
        if (c.Status1 == 0x22 || (Combat.Col.Flags78 & 0x300) == 0) return false;
        const uint both = BattleInputController.Down | BattleInputController.APress;
        if (!RunDropDetector(c.Input.Bits) && (c.Input.Bits & both) != both) return false;
        c.Request(0xE, _dropRun ??= Drop, _dropExit ??= _ => Combat.Col.PassFloors(false), 0);   // exit 0x0215DDD4
        return true;
    }

    /// <summary>State 0xE, 0x0215DD48: motion 6, floors let through (FUN_0207D11C), vy = 0; from the fifth frame on fall or land.</summary>
    private void Drop(BattleCharacter c)
    {
        if (c.Slot.FirstFrame())
        {
            c.SetMotion(6);
            ResetDrop(c);
            Combat.Col.PassFloors(true);
            Combat.Col.Move.Vy = 0;                                              // move +0x26
            _drop1E8 = 0;
        }
        if (++_drop1E8 < 5) return;
        if (!c.CheckFall()) c.Land();
    }
}

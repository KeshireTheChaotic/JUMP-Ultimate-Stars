namespace Jus.Game.Scenes.Ov06;

/// <summary>What the bounce and grip states need from the stage objects (BattleScene.Gimmicks.cs).</summary>
public interface IBattleGripWorld
{
    /// <summary>FUN_0207D180(col): the joint (+0x64) released and +0x40 &amp;= ~6.</summary>
    void Detach(BattleHitObject col);
    /// <summary>FUN_0207D3A0(col): every object of list +0xD0 (the trampolines) with a node contact with this object
    /// gets +0x40 bit 0x80000000.</summary>
    void MarkBounce(BattleHitObject col);
}

/// <summary>
/// The stage-object states of the character (ov06):
/// <list type="bullet">
/// <item>FUN_0215E470 (<see cref="TryGrip"/>, the hook the fall states call first): collision +0x40 bit 0x400 (set by
/// FUN_020805E8 when the character lands on a trampoline, BattleMapGimmick.cs) → state 0xF, 0x0215E4AC: on entry vy = 0,
/// input vy = +0xBA · 2, +0xD9 / +0xDC / +0xDA = 0, motion 4, FUN_0207D3A0 (the trampoline's +0x40 bit 0x80000000),
/// +0xDB = 0; then FUN_0215DEC8 (fall) or FUN_0215D2E4 (land).</item>
/// <item>FUN_0215E534 (<see cref="TryWall"/>): collision +0x40 bits 6 (a grip holds the character, BattleMapGrip.cs) → face
/// the grip (FUN_02083950 with bit 4), +0xCE = 10, state 0x10 = 0x0215E5C0 / exit 0x0215E828: hang (motion 0x14, 10 frames,
/// FUN_0207D11C(col, 1)); forward (FUN_0215A824) → +0x1E7 = 1, Up → 2; Down or 0x78 frames → let go (FUN_0207D180, fall /
/// land); otherwise with +0x1E7 set → 0x0215E724: climb (motion 0x15, collision +0x3C |= 0x10000000 | 0x20000000), at the
/// motion's end let go, then 0x0215E854 / exit 0x0215E938 (+0x1E7 = 1: motion 0x16, +0x78 |= 0x4000000, 0xF frames of input
/// vx ±0x90) or 0x0215E94C / exit 0x0215E988 (+0x1E7 = 2: motion 8 until it ends, then land). The exits clear what was set:
/// 0x0215E828 FUN_0207D11C(col, 0) and +0x3C bit 0x10000000, 0x0215E938 +0x78 bit 0x4000000, 0x0215E988 +0x3C bit
/// 0x20000000.</item>
/// </list>
/// FUN_0207D11C's bit 0x20000 (traced 2026-12-16): its own guard (copy +0x90 → +0x98 once) and the stage contact's
/// pass-through test (+0x78 &amp; 0xE0000, 0x0207E864) read it; the hit pass's rebuild (&amp; 0xECBFC800) keeps it, and the
/// grab joints set / clear it too (FUN_0207C190's kind-1 loop, FUN_0207C070).
/// </summary>
public sealed partial class BattleFighterLink
{
    /// <summary>Set by the scene when the stage has trampolines or grips.</summary>
    public IBattleGripWorld? GripWorld { get; set; }

    private Action<BattleCharacter>? _bounce, _hang, _hangExit, _climb, _hop, _hopExit, _pull, _pullExit;
    private byte _grip1E7, _grip1E8, _grip1E9;

    private BattleHitObject GCol => Combat.Col;

    private void InitGripStates()
    {
        if (_bounce is not null) return;
        _bounce = _ => Bounce();
        _hang = _ => Hang();
        _hangExit = _ => HangExit();
        _climb = _ => Climb();
        _hop = _ => Hop();
        _hopExit = _ => GCol.Flags78 &= 0xFBFFFFFF;                                // 0x0215E938 → FUN_0215E900(obj, 0)
        _pull = _ => Pull();
        _pullExit = _ => SetObjectFlags(Combat, 0x20000000, false);                  // 0x0215E988 → FUN_0207CEC8
    }

    /// <summary>FUN_0215E470.</summary>
    private bool TryBounce()
    {
        if ((GCol.Flags40 & 0x400) == 0) return false;
        InitGripStates();
        Chara.Request(0xF, _bounce!, null, 0);
        return true;
    }

    /// <summary>State 0xF, 0x0215E4AC.</summary>
    private void Bounce()
    {
        if (Chara.Slot.FirstFrame())
        {
            var m = _f.Move;
            m.Vy = 0;
            m.InVy = (short)(Chara.JumpSpeed << 1);
            Chara.AirActions = 0;                                                     // +0xD9
            Chara.WallKicks = 0;                                                      // +0xDC
            Chara.AirCount = 0;                                                       // +0xDA
            Chara.SetMotion(4);
            GripWorld?.MarkBounce(GCol);                                              // FUN_0207D3A0
            Chara.LandingFrames = 0;                                                  // +0xDB
        }
        if (!Chara.CheckFall()) Chara.Land();
    }

    private bool HangBits => (GCol.Flags40 & 6) != 0;                               // FUN_0215E5A8

    /// <summary>FUN_0215E534.</summary>
    private bool TryHang()
    {
        if (!HangBits) return false;
        InitGripStates();
        _f.SetFacing((GCol.Flags40 & 4) != 0);                                        // FUN_02083950
        Combat.Invincible = 10;                                                       // +0xCE
        Chara.Request(0x10, _hang!, _hangExit, 0x10);
        return true;
    }

    /// <summary>0x0215E5C0.</summary>
    private void Hang()
    {
        if (!HangBits)
        {
            if (!Chara.CheckFall()) Chara.Land();
            return;
        }
        if (Chara.Slot.FirstFrame())
        {
            Chara.SetMotion(0x14);
            _grip1E8 = 10;
            _grip1E7 = 0;
            _grip1E9 = 0;
            PassFloors(true);                                                         // FUN_0207D11C(col, 1)
        }
        if (_grip1E8 != 0) { _grip1E8--; return; }
        uint bits = Chara.Bits;
        bool forward = _f.FacingLeft ? (bits & 4) != 0 : (bits & 8) != 0;           // FUN_0215A824
        if (forward) _grip1E7 = 1;
        if ((bits & 1) == 1) _grip1E7 = 2;
        if ((bits & 2) == 2 || ++_grip1E9 > 0x77)
        {
            GripWorld?.Detach(GCol);                                                  // FUN_0207D180
            if (!Chara.CheckFall()) Chara.Land();
        }
        else if (_grip1E7 != 0)
        {
            Chara.Request(0x10, _climb!, _hangExit, 0x10);
            PassFloors(true);
        }
    }

    /// <summary>0x0215E828 (exit of 0x0215E5C0 and 0x0215E724).</summary>
    private void HangExit()
    {
        PassFloors(false);
        SetObjectFlags(Combat, 0x10000000, false);                                   // FUN_0207CEC8
    }

    /// <summary>0x0215E724.</summary>
    private void Climb()
    {
        if (!HangBits)
        {
            if (!Chara.CheckFall()) Chara.Land();
            return;
        }
        if (Chara.Slot.FirstFrame())
        {
            Chara.SetMotion(0x15);
            SetObjectFlags(Combat, 0x10000000, true);                                // FUN_0207CE7C
            SetObjectFlags(Combat, 0x20000000, true);
        }
        if (!_f.NodeMotionFinished) return;                                          // FUN_0215D4FC
        GripWorld?.Detach(GCol);
        PassFloors(false);
        if (_grip1E7 == 1) Chara.Request(0x10, _hop!, _hopExit, 0x10);
        else if (_grip1E7 == 2) Chara.Request(0x10, _pull!, _pullExit, 0x10);
    }

    /// <summary>0x0215E854.</summary>
    private void Hop()
    {
        if (Chara.Slot.FirstFrame())
        {
            Chara.SetMotion(0x16);
            GCol.Flags78 |= 0x4000000;                                                // FUN_0215E900(obj, 1)
            _grip1E9 = 0xF;
        }
        if (_grip1E9 == 0)
        {
            Chara.Request(0x10, _pull!, _pullExit, 0);
            return;
        }
        _grip1E9--;
        _f.Move.InVx = (short)(_f.FacingLeft ? -0x90 : 0x90);                        // FUN_0215E91C: node flip
    }

    /// <summary>0x0215E94C.</summary>
    private void Pull()
    {
        if (Chara.Slot.FirstFrame()) Chara.SetMotion(8);
        if (_f.NodeMotionFinished) Chara.Land();
    }

    /// <summary>FUN_0207D11C(col, on).</summary>
    private void PassFloors(bool on)
    {
        var col = GCol;
        if (!on) { col.Flags78 &= 0xFFFDFFFF; return; }
        if ((col.Flags78 & 0x20000) != 0) return;
        for (int i = 0; i < 2; i++) col.FloorRec98[i] = col.FloorRec90[i];
        col.Flags78 |= 0x20000;
    }
}

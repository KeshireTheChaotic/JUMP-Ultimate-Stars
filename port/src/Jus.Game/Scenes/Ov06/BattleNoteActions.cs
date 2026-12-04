namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The note handlers of types 3 and 4 other than the command callback (handler tables ov06 0x02172000 / 0x02171FF4,
/// reached through the type table 0x0217200C):
/// <list type="bullet">
/// <item>type 4 = sound: sub 0 0x021569CC FUN_0207342C(0x7A, s16 +2); sub 1 0x021569E0 FUN_0207342C(track +0xA4,
/// s16 +2) and sub 2 0x021569FC FUN_0207342C(track +0xA6, s16 +2), each skipped when that archive id is 0. The ids
/// are the koma data's +0x1E / +0x20 (FUN_02157114: CharaData entry +8 = deck entry + 0x10, FUN_0215F3E0), i.e. deck
/// entry +0x2E / +0x30 = <see cref="BattleCharaParams.Entry2E"/> / <see cref="BattleCharaParams.Entry30"/>.</item>
/// <item>type 3 sub 2 0x02156960: with a collision object (track +0x7C), s16 +2 ≠ 0 → +0x90 |= 0x400000 and
/// FUN_0207CE7C(col, 0x20000000) (no body contact), else FUN_0207CEC8(col, 0x20000000).</item>
/// </list>
/// <item>type 3 sub 1 0x0215693C: FUN_020282F4 pauses the sprite's motion (track +0x88 widget), +0x90 |= 0x10000000
/// (the note track stops and FUN_02155620 reports the motion as ended); FUN_02155688 resumes it (FUN_02028330) when
/// the motion changes.</item>
/// <item>type 2 (0x02171FEC): sub 0 0x02156844 tail-calls the pointer at 0x0215685C = FUN_021520DC (camera quake) with
/// (u8 +2 frames, u8 +3, u8 +4); sub 1 0x02156860 with the widget: s16 +2 = 0 → +0x90 |= 0x100000 and vfunc 0xD8(0)
/// (hide), else clear the bit and vfunc 0xD8(1).</item>
/// <item><see cref="Reset"/>: FUN_021554E0's undo on a motion change.</item>
/// Type 0 (motion branches, table 0x02172084) is <see cref="BattleNoteBranch"/>, run by <see cref="BattleNoteTrack"/> itself.
/// </summary>
public static class BattleNoteActions
{
    /// <remarks>Type 0 is handled by <see cref="BattleNoteBranch"/> (2026-11-18): slots 0x021710A8, conditions 0x02172040,
    /// the marker jump vfunc 0xEC = 0x0201F93C, the controller queries and the FUN_02157A44 query codes.</remarks>
    public static bool Run(BattleNote n, BattleNoteTrack track, BattleScene.Fighter f, Action<int, int> playSe,
        Action<short, byte, byte>? quake = null)
    {
        int arg = n.S16(2);
        switch (n.Type, n.Subtype)
        {
            case (2, 0): quake?.Invoke(n.U8(2), n.U8(3), n.U8(4)); return true;     // FUN_021520DC
            case (2, 1):
                if (arg == 0) { track.Flags |= 0x100000; f.Sprite.Visible = false; }
                else { track.Flags &= ~0x100000u; f.Sprite.Visible = true; }
                return true;
            case (3, 1):
                f.Paused = true;                                                   // FUN_020282F4
                track.Flags |= BattleNoteTrack.MotionStopped;
                return true;
            case (4, 0): playSe(0x7A, arg); return true;
            case (4, 1): if (track.SeArcA4 != 0) playSe(track.SeArcA4, arg); return true;
            case (4, 2): if (track.SeArcA6 != 0) playSe(track.SeArcA6, arg); return true;
            case (3, 2):
                if (f.Col is null) return true;
                if ((ushort)arg != 0)
                {
                    track.Flags |= 0x400000;
                    f.Col3C |= 0x20000000;                                           // FUN_0207CE7C
                }
                else f.Col3C &= ~0x20000000u;                                       // FUN_0207CEC8
                return true;
        }
        return false;
    }

    /// <summary>FUN_021554E0's undo, from the old +0x90 (see <see cref="BattleNoteTrack.Reset"/>).</summary>
    public static void Reset(uint old, BattleScene.Fighter f)
    {
        if ((old & 0x100000) != 0) f.Sprite.Visible = true;                          // vfunc 0xD8(1)
        if ((old & 0x200000) != 0) f.Move.Flags &= ~BattleMoveObject.FlagNoGravity;  // move +0x34 &= ~2
        if ((old & 0x400000) != 0 && f.Col is not null) f.Col3C &= ~0x20000000u;     // FUN_0207CEC8(col, 0x20000000)
    }
}

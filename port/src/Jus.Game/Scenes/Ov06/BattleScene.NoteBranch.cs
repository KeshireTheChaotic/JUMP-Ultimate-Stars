namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// Note type 0 for the characters (<see cref="BattleNoteBranch"/>): Battle_CharaCreate 0x02156A38 gives the character's
/// note track +0x78 = chara +0x1C (the input controller), +0x7C = the character object and the callback FUN_02157A44
/// (+0x74 = chara). The motion jump is the sprite's motion controller vfunc 0xEC.
/// </summary>
public sealed partial class BattleScene
{

    private static byte[]? BranchTable(BattleScene s)
    {
        try { if (s._tables?.ReadRange(BattleNoteBranch.TableAddress, BattleNoteBranch.TableLength) is { } t) return t; }
        catch (KeyNotFoundException) { }
        s._game.Platform.Log("Battle: note type-0 tables 0x02171098 not exported (re-run jus extract); motion branches off");
        return null;
    }

    /// <summary>Arms the type-0 notes of a fighter's (new) note track.</summary>
    private void AttachBranch(Fighter f)
    {
        if (BranchTable(this) is not { } table) return;
        var notes = f.Notes;
        notes.Branch = new BattleNoteBranch(table);
        notes.BranchWorld = new FighterBranchWorld(this, f, table);
        notes.JumpToMarker = target =>
        {
            var j = BattleNoteBranch.MarkerJump(f.Motions, f.Sprite.MotionId, target);
            if (j is { } jj) { if (f.Sprite.SetFrame(jj.Frame, jj.CurrentOnly)) f.Evaluate(); }     // vfunc 0xB8 / 0xBC → 0xCC
            return j;
        };
    }

    /// <summary>The character's side of the type-0 conditions, and the query codes of FUN_02157A44.</summary>
    private sealed class FighterBranchWorld(BattleScene s, Fighter f, byte[] table) : IBattleNoteBranchWorld
    {
        private int Player => Array.IndexOf(s._fighters, f);

        public BattleInputController? Controller => f.Chara?.Input;
        public bool Flipped => f.Sprite.Flipped;
        public uint Contact78 => f.Col?.Flags78 ?? f.Contact;
        public uint Flags40 => f.Col?.Flags40 ?? 0;
        public uint Dealt158 => f.Col?.Dealt158 ?? 0;
        public uint Dealt15C => f.Col?.Dealt15C ?? 0;
        public uint OwnerDealt164 => f.Col?.OwnerDealt164 ?? 0;
        /// <summary>Collision +0x28 (the grab / join joints, BattleColJoint.cs) is not empty (condition 10,
        /// 0x02156504).</summary>
        public bool HasJoints => f.Col is { } c && c.Joints.Count != 0;

        /// <summary>FUN_020838C4 on the fighter's collision object (+0x88 / +0x8C from 0x0207F050, BattleStageEdge.cs).</summary>
        public bool? EdgeWithin(uint distance) => f.Col is { } c ? BattleStageEdge.EdgeWithin(c, distance) : false;

        public bool HasCallback => true;

        /// <summary>FUN_02157A44's query codes (the cases that return a value; every other code answers false).</summary>
        public bool Callback(int code, int arg)
        {
            int p = Player;
            switch (code)
            {
                case 0x41: return f.Sprite.Flipped;                                  // FUN_0215793C(track +0x7C)
                case 0x42:                                                           // arg ≤ (s8) deck +0x5DF
                    return s._decks.ElementAtOrDefault(p) is { } d && arg <= (sbyte)d.Nibble01Count;
                case 0x43:                                                           // track +0x80, else +0x84: +0x26 bit 0x80
                {
                    var slots = p >= 0 && p < s._trackShots.Length ? s._trackShots[p] : null;
                    if (slots?[0] is { } a) return (a.Flags & 0x80) != 0;
                    if (slots?[1] is { } b) return (b.Flags & 0x80) != 0;
                    return false;
                }
                case 0x45:                                                           // chara +0x88 == (s8) 0x021710E0[arg]
                    if ((uint)arg >= 4 || f.Chara is not { } c) return false;
                    return (ushort)c.Status0 == (ushort)(short)(sbyte)table[0x48 + arg];
                case 0x47:                                                           // FUN_02157A44: record (me, i) +0x158 / +0x170
                    return s._hits?.HitOpponentWith1700(p, s._setup.PlayerCount) ?? false;
                case 0x48:                                                           // track +0x84 → FUN_02158000 → its object's collision +0x28
                {
                    var slots = p >= 0 && p < s._trackShots.Length ? s._trackShots[p] : null;
                    if (slots?[1] is not { } sh) return false;
                    if (sh.Type is 1 or 5 or 0xE || (byte)(sh.Type - 0x17) < 3) return false;   // FUN_02158000: no object for these types
                    return sh.Obj?.Col is { } sc && sc.Joints.Count != 0;
                }
            }
            return false;
        }

        public uint Random() => s._game.BattleRandom.Next();
    }
}

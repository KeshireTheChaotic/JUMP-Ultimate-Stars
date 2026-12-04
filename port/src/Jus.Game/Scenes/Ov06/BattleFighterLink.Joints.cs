namespace Jus.Game.Scenes.Ov06;

/// <summary>The character's side of the grab / join joints (BattleColJoint.cs): the pit entry FUN_0215C360 releases
/// the grip (FUN_0207D180) and the +0x28 joints (FUN_0207D418) in BattleHitReaction.CheckPit; the pit states 0x0215C488 /
/// 0x0215C5D4 release the +0x28 joints every frame (after the first-frame block); the damage state 0x0215AF34 holds a
/// held character in 0x0215B568 / 0x0215B648 (BattleHitReaction.cs).</summary>
public sealed partial class BattleFighterLink
{
    /// <summary>The scene's joint manager (null = no hit pass).</summary>
    public BattleColJoints? Joints
    {
        get => _reaction.Joints;
        set => _reaction.Joints = value;
    }

    /// <summary>"if (collision +0x28 ≠ 0) FUN_0207D418(collision)" of the pit states.</summary>
    private void ReleaseGrabJoints()
    {
        if (Combat.Col.Joints.Count != 0) Joints?.ReleaseAll(Combat.Col);
    }
}

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The scene side of the grab / join joints (BattleColJoint.cs): the joint manager (Battle_ColJointManCreate 0x0207BD40,
/// task 0xA2000) is created with the hit resolver; FUN_02082780 / FUN_02082984 run after FUN_020826A0 in the hit pass,
/// the kind-1 loop of FUN_0207C190 after the kind-2 (grips) and kind-0 (moving floors) loops, and the released objects'
/// joints go at the end of FUN_0207FB60 (0xA5000).
/// </summary>
public sealed partial class BattleScene
{
    private BattleColJoints NewJoints() => new() { Grips = () => _grips };

    /// <summary>The kind-1 joints (for tests and the CPU).</summary>
    public IReadOnlyList<BattleColJoint> GrabJoints => _hits?.Joints?.Joints ?? [];
}

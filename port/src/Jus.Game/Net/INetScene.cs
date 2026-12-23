namespace Jus.Game.Net;

/// <summary>What several machines run together under a <see cref="RollbackSession"/>: the battle
/// (<see cref="Scenes.Ov06.BattleScene"/>) and the J Quiz battle (<see cref="Scenes.Ov04.JQuizBattleMain"/>).</summary>
public interface INetScene
{
    bool Finished { get; }
    /// <summary>FUN_02086C4C: the communication has failed; the scene ends by itself.</summary>
    bool CommunicationError { get; set; }
    /// <summary>One frame with every player's input.</summary>
    void RunNetFrame(ReadOnlySpan<NetInput> inputs, bool draw);
    /// <summary>A hash of everything that has to be equal on all machines.</summary>
    ulong SyncHash();
}

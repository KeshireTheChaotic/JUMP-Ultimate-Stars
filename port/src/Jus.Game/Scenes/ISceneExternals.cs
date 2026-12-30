namespace Jus.Game.Scenes;

/// <summary>What the console tells the game at the start.</summary>
public interface ISceneExternals
{
    /// <summary>0x0206DD30: the word at 0x027FFC20 is not 0 (started for communication, e.g. by download play).</summary>
    bool BootedForCommunication { get; }
}

/// <summary>The Windows port is always started normally; a soft reset passes its own parameter
/// (<see cref="JusGame.RequestSoftReset"/>).</summary>
public sealed class WindowsExternals : ISceneExternals
{
    public bool BootedForCommunication => false;
}

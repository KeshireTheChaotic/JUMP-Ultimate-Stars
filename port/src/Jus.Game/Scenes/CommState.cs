using Jus.Game.Net.Comm;

namespace Jus.Game.Scenes;

/// <summary>FUN_02087724, the machine's part in the communication: 0 outside a session (0x020AFEB8 and FUN_0208C51C both 0)
/// and for slot 0, 1 for slots 1..3, 2 for a watcher. The translation is <see cref="CommWrappers.Role"/>.</summary>
public static class CommState
{
    public static int Fun02087724(CommSession comm) => (int)comm.Wrappers.Role;
}

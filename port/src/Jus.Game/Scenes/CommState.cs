namespace Jus.Game.Scenes;

/// <summary>
/// FUN_02087724: the communication state. 0 when 0x020AFEB8 (battle setup +0x28) is 0 and FUN_0208C51C
/// (DAT_0214CCF8 != 0) is false; otherwise FUN_020876AC twice (FUN_0208C11C: a byte of the wireless session work
/// DAT_0214CCEC, or ov10 0x0219B620 over Wi-Fi): 0 when the first result is 0, else 1 below 4 and 2 from 4 on (2 =
/// watching a wireless battle).
/// <para>0x020AFEB8 is set to 1 only by CommGame::CommInit 0x0208B644 and FUN_02086CF4, and cleared by the communication
/// shutdown FUN_0208B784; DAT_0214CCF8 is written only by overlay 10 (WiFiGame). Neither runs in the port (the
/// communication scenes 36 / 37 / 41 / 43 are not ported), so both stay 0 as in the original outside a session,
/// and the result is 0.</para>
/// </summary>
public static class CommState
{
    public static int Fun02087724(BattleSetupWork battle, Action<string>? log = null)
    {
        if (battle.Raw[0x28] == 0) return 0;                       // DAT_0214CCF8 is 0 as well (overlay 10 not ported)
        // only CommInit sets the byte; the session work FUN_020876AC reads does not exist without it
        log?.Invoke("FUN_02087724: battle setup +0x28 set without a communication session (CommInit is not ported); 0 used");
        return 0;
    }
}

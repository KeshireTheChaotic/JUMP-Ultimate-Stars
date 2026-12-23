using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov07;

/// <summary>The CommonWindow a communication page lends to the Wi-Fi session (func_0x021A3228).</summary>
public sealed class CommuWindow(Ov05MessageWindow window) : IWiFiWindow
{
    public void Show(int id, int number = 0) => window.ShowNumber(id, number);        // FUN_021BAC28(id, number)
    public void RequestClose() => window.RequestClose();                               // FUN_021BACE0
    public bool Closed => window.Closed;                                               // FUN_021BAD2C
    public bool Open => window.Open;                                                   // FUN_021BACF4
    public bool Yes => window.Answer == 0;                                             // FUN_021BACFC
    public void ShowBusy() => window.WaitIndicator = true;                             // FUN_021BAD88(1)

    /// <summary>FUN_021516F0: write the save under message <paramref name="id"/> (0x14 frames, RecordSave, 10 frames), then wait
    /// until the window has closed. A save that fails ends the game: message 0x11, 0x14 frames, FUN_0206DD40.</summary>
    public static IEnumerable<int> Save(JusGame game, Ov05MessageWindow window, int id)
    {
        var g = game.Globals;
        g.SoftResetEnabled = false;                                                    // FUN_0206DCDC(0)
        window.Show(id);
        window.WaitIndicator = true;
        for (int i = 0; i < 0x14; i++) yield return 0;                                 // FUN_021517C4
        bool ok = g.Save.Save(game.Platform.Save).Ok;                                  // Record::RecordSave
        for (int i = 0; i < 10; i++) yield return 0;
        window.RequestClose();
        while (!window.Closed) yield return 0;
        if (!ok)
        {
            window.Show(0x11);
            for (int i = 0; i < 0x14; i++) yield return 0;
            game.Platform.Sound.StopAll();                                             // FUN_0206DD40
            game.Comm.Close();
            game.Halt("the end after a save that failed (FUN_0206DD40)");
            yield break;
        }
        g.SoftResetEnabled = true;                                                     // FUN_0206DCDC(1)
    }
}

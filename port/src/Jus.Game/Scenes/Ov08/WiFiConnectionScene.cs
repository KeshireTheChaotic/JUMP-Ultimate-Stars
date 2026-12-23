using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov08;

/// <summary>
/// Scene 41, WiFiConnection.cpp (WiFi_ConnectionAdd 0x02167960, task 0x02167A68): fade to white, start the DS's own
/// connection settings (0x02157418, Nintendo's DWC middleware: access points and the console's Wi-Fi user data) and restart
/// the game with parameter 1, which goes straight to the communication menu (FUN_0206E134).
/// <para>The settings program is not part of the port: a PC's network is set up in Windows. The scene goes on as if the
/// player had left it at once. Message 0x25 (0x02199E58: FUN_0206950C = 3, the console's settings were damaged) needs those
/// settings as well and cannot appear.</para>
/// </summary>
public sealed class WiFiConnectionScene : ISceneTask
{
    private readonly JusGame _game;
    private int _frames;

    public WiFiConnectionScene(JusGame game)
    {
        _game = game;
        game.Fade.Start(FadeKind.ToWhite, 1);                                          // FUN_02073EBC(1, 1)
    }

    /// <summary>The scene has no end of its own: the restart takes it away.</summary>
    public bool Finished => false;

    public void Update()
    {
        if (!_game.Fade.Step()) return;                                                // FUN_0207382C
        if (_frames == 0) _game.Globals.SoftResetEnabled = false;                      // FUN_0206DCDC(0)
        if (_frames++ < 4) return;                                                     // two frames in FUN_02073284, two here
        _game.Platform.Log("Wi-Fi connection settings: the network is set up in Windows; back to the communication menu");
        _game.RequestSoftReset(1);                                                     // FUN_0206DCEC(1)
    }
}

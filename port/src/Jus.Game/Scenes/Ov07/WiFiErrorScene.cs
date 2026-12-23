using Jus.Game.Net.Comm;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// Scene 42 with a Wi-Fi session (CommuMenuError_WiFi_Add, the second half of 0x02165158; task 0x02165380). When only the
/// group has broken up the friends or strangers can meet again at once (exit codes 4 and 5: back to the deck select);
/// otherwise the error page tells what has happened, and the menu opens again on the Wi-Fi menu (2, 3) or, without a
/// session, on its first page (1).
/// </summary>
public sealed class WiFiErrorScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly CommuWiFiErrorPage? _page;
    private readonly int _code;

    public WiFiErrorScene(JusGame game)
    {
        _game = game;
        bool strangers = game.Comm.Wrappers.WiFiMode == 1;                             // FUN_02087770
        if (game.Comm.WiFi is WiFiGame { HasError: true } wifi)                        // 0x0219A884
        {
            _code = strangers ? 4 : 5;
            wifi.ClearGroupError();                                                    // 0x0219A8C4
            return;
        }
        _code = strangers ? 2 : 3;
        _page = new CommuWiFiErrorPage(game, null);
    }

    public ISceneTask? Page => _page;
    public bool Finished { get; private set; }

    public void Update()
    {
        if (Finished) return;
        if (_page is { Finished: false })
        {
            _page.Update();
            if (!_page.Finished) return;
        }
        _game.Globals.Director.ExitCode = _game.Comm.WiFi is null ? 1 : _code;         // 0x021A315C
        Finished = true;
    }
}

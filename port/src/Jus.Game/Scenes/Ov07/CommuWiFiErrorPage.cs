using Jus.Game.Engine;
using Jus.Game.Net.Comm;
using Jus.Game.Net.Wfc;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu page 0x18, CommuMenuWiFiError.cpp (Add 0x02164EE8): the page the menu opens when the Wi-Fi session has an error
/// that no window has shown (0x021A3264). It lends the session a window and waits until there is no session any more (page
/// 1) or it is connected again (page 0xE). It ends without a fade. Scene 42 shows it too, without a menu.
/// </summary>
public sealed class CommuWiFiErrorPage : CommuPage
{
    private readonly CommuMenuScene? _menu;
    private readonly bool _fatal;                           // 0x0219A9CC = 7: the page stays black

    public CommuWiFiErrorPage(JusGame game, CommuMenuScene? menu) : base(game)
    {
        _menu = menu;
        _fatal = game.Comm.WiFi is WiFiGame { Error.Kind: WfcErrorKind.Fatal };
        if (_fatal) game.Globals.SoftResetEnabled = false;                             // FUN_0206DCDC(0)
        game.Fade.Start(FadeKind.FromBlack, 1);
        Run(Main());
    }

    private IEnumerable<int> Main()
    {
        foreach (int f in Fade()) yield return f;                                      // 0x021650BC
        InputOn = true;
        var wifi = Game.Comm.WiFi as WiFiGame;
        wifi?.Window.Attach(new CommuWindow(Window), 0xFF, false);                     // 0x021A3228(window, 0xFF, 0)
        for (; ; )
        {
            yield return 0;                                                            // 0x02165100
            int next;
            if (wifi is null or { IsOver: true }) next = CommuMenuScene.PageTop;
            else if (wifi.Window.IsConnected)
            {
                wifi.Window.Detach();                                                  // 0x021A3248
                next = 0xE;
            }
            else continue;
            if (_menu is not null) _menu.Page = next;
            Finished = true;                                                           // FUN_02165018
            yield break;
        }
    }

    protected override void DrawBase(IScreen screen)
    {
        if (_fatal) screen.Clear(0xFF000000);
        else base.DrawBase(screen);
    }

    protected override void DrawTop(IScreen screen) => DrawBase(screen);
}

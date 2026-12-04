using Jus.Game.Engine;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// A CommuMenu page that needs DS wireless or Nintendo WFC (every page of the table at 0x021689B4 except
/// CommuMenuTop and CommuMenuWiFiError). The page itself is NOT translated: its screen, sounds and fades
/// are unknown here, so this is a labelled debug panel that only names the page and asks
/// <see cref="ICommLink"/> for a partner (the native link finds none). On A, B or a touch (debug input,
/// not the game's) it sets the next page the way those pages do when the player cancels or nobody is
/// found: page 1, CommuMenuTop (FUN_0214DD60(menu, 1) in the cancel paths 0x0215B060 WrlsLeaderSel,
/// 0x02162174 DwldMemberEnt, 0x02163464 QuizLeaderSel, 0x0215CAB4 Suretigai), which reopens with the
/// cursor on the item that led here (+0x14). No sound effect and no fade are played (none are known for
/// this debug panel); the screens are shown at full brightness so the panel can be read.
/// </summary>
public sealed class CommuStubPage : ISceneTask
{
    private readonly JusGame _game;
    private readonly CommuMenuScene _menu;
    private readonly string _name;
    private readonly int _address;
    private readonly string? _partner;

    public int PageIndex { get; }
    public bool Finished { get; private set; }

    public CommuStubPage(JusGame game, CommuMenuScene menu, int page, string name, int address)
    {
        _game = game;
        _menu = menu;
        PageIndex = page;
        _name = name;
        _address = address;
        _partner = menu.Comm.FindPartner(page);
        game.Platform.Log($"CommuMenu page 0x{page:X2} {name} (0x{address:X8}): not translated (communication), debug panel");
    }

    public void Update()
    {
        if (Finished) return;
        var input = _game.Platform.Input;
        if ((input.Trigger & (PadButtons.A | PadButtons.B)) != 0 || input.TouchTrigger)
        {
            _menu.Page = CommuMenuScene.PageTop;
            Finished = true;
        }
        Draw();
    }

    private void Draw()
    {
        var p = _game.Platform;
        var top = p.TopScreen;
        var bottom = p.BottomScreen;
        top.Brightness = 0;
        bottom.Brightness = 0;
        top.Clear(0xFF101828);
        top.DrawText(8, 8, $"CommuMenu page 0x{PageIndex:X2}");
        top.DrawText(8, 28, _name);
        top.DrawText(8, 44, $"0x{_address:X8}  (not translated)", 0xFF9AA4B2);
        bottom.Clear(0xFF0B1220);
        bottom.DrawText(8, 8, "No DS wireless / Wi-Fi in this port");
        bottom.DrawText(8, 28, _partner is null ? "No partner found." : $"Found: {_partner}", 0xFFFFD166);
        bottom.DrawText(8, 60, "A / B / touch: back (debug)", 0xFF9AA4B2);
    }
}

/// <summary>
/// Page 0x18, CommuMenuWiFiError (CommuMenuWiFiError_Add 0x02164EE8, tasks 0x021650BC / 0x02165100).
/// Create: fade from black (FUN_02073EBC(2, 1)) with CommonWindow (func_0x021BA49C). 0x021650BC waits for
/// the fade (FUN_0207382C), enables input (func_0x021B65CC) and hands the window to ov10
/// (func_0x021A3228(win, 0xFF, 0)), which shows the error (ov10's WFC state machine, not translated).
/// 0x02165100 then polls each frame: not connected (func_0x021A315C = 0) → next page 1; connected and
/// done (func_0x021A32FC ≠ 0) → func_0x021A3248, page 0xE; else keep waiting. Both end the page at
/// once (FUN_02165018, no fade out).
/// Both base BGs use CMMenuCmn_BaseBG_Create (0x021509AC). Not translated: the
/// func_0x0219A9CC = 7 branch (FUN_0206DCDC(0)).
/// </summary>
public sealed class CommuWiFiErrorPage : ISceneTask
{
    private readonly JusGame _game;
    private readonly CommuMenuScene _menu;
    private bool _faded, _handedOver;
    private readonly TileBackground _baseBg;
    private int _baseCounter;

    public int PageIndex => CommuMenuScene.PageWiFiError;
    public bool Finished { get; private set; }

    public CommuWiFiErrorPage(JusGame game, CommuMenuScene menu)
    {
        _game = game;
        _menu = menu;
        var res = new ResourceManager(game.Platform.Assets);
        res.Mount("Commu/commu_pack.aar");
        var image = DsigImage.Load(res, "info/bg.dig");
        CommuMenuTopPage.ApplyNcl(image, res.Read("Commu/com_bg.ncl"));
        _baseBg = new TileBackground(image, AltmMap.Load(res, "info/bg.atm"));
        game.Fade.Start(FadeKind.FromBlack, 1);
    }

    public void Update()
    {
        if (Finished) return;
        // 0x02164EE8: CMMenuCmn_BaseBG_Create on both BG3 layers.
        // 0x0215095C: scrolling position changes every four frames.
        int s = ++_baseCounter >> 2;
        _baseBg.ScrollX = -s;
        _baseBg.ScrollY = s;
        _baseBg.Draw(_game.Platform.TopScreen);
        _baseBg.Draw(_game.Platform.BottomScreen);
        if (!_faded)
        {
            _faded = _game.Fade.Step();                                       // 0x021650BC
            if (_faded)
            {
                _menu.Comm.ShowErrorWindow();                                 // func_0x021A3228(win, 0xFF, 0)
                _handedOver = true;
            }
            return;
        }
        if (!_handedOver) return;
        var comm = _menu.Comm;
        if (!comm.Connected)                                                  // 0x02165100
        {
            _menu.Page = CommuMenuScene.PageTop;
            Finished = true;
            return;
        }
        if (!comm.ConnectionFinished) return;                                 // func_0x021A32FC
        comm.ClearConnectionState();                                          // func_0x021A3248
        _menu.Page = 0xE;
        Finished = true;
    }
}

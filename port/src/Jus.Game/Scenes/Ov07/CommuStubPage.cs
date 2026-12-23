using Jus.Game.Engine;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// A CommuMenu page of the table at 0x021689B4 that is not translated: a labelled debug panel that only names the page. On A,
/// B or a touch (debug input, not the game's) it sets the next page the way those pages do when the player cancels or
/// nobody is found: page 1, CommuMenuTop (FUN_0214DD60(menu, 1) in 0x02162174 DwldMemberEnt, 0x02163464 QuizLeaderSel), which
/// reopens with the cursor on the item that led here (+0x14).
/// </summary>
public sealed class CommuStubPage : ISceneTask
{
    private readonly JusGame _game;
    private readonly CommuMenuScene _menu;
    private readonly string _name;
    private readonly int _address;

    public int PageIndex { get; }
    public bool Finished { get; private set; }

    public CommuStubPage(JusGame game, CommuMenuScene menu, int page, string name, int address)
    {
        _game = game;
        _menu = menu;
        PageIndex = page;
        _name = name;
        _address = address;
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
        bottom.DrawText(8, 8, "Not in the port yet");
        bottom.DrawText(8, 60, "A / B / touch: back (debug)", 0xFF9AA4B2);
    }
}

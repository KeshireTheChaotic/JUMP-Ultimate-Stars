using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes;

/// <summary>What the boot shows when the save cannot be used: FUN_02075DF0 (AutoSaveLoad.cpp) and the save after it in
/// FUN_0206DF9C. The scene director does not exist yet; the original waits in loops around the engine frame (DAT_020A0E18).
/// <list type="bullet">
/// <item><see cref="SaveLoadResult.BadChecksum"/> (3, both copies damaged): fade from black (2, 1), a CommonWindow (0x021BA49C(1, 1, 1))
/// with message 0x13 until it has closed, 2 frames; it returns 0, so AutoSave_Add(1) follows at once: the reset save is
/// written over both copies ("save in progress", then message 0x7B), and the boot goes on when that task has ended.</item>
/// <item><see cref="SaveLoadResult.ReadError"/> (4): message 0x14 and no end; nothing is ever written.</item>
/// </list>
/// The other results show nothing (no data = a new game). The 2 frames FUN_02075DF0 waits after those too are left out:
/// the screens are black.</summary>
public sealed class BootLoadTask : ISceneTask
{
    private readonly JusGame _game;
    private readonly Ov05MessageWindow _window;
    private readonly IEnumerator<int> _task;
    private AutoSaveTask? _save;

    public BootLoadTask(JusGame game, SaveLoadResult result)
    {
        _game = game;
        var assets = game.Platform.Assets;
        game.Fade.Start(FadeKind.FromBlack, 1);
        _window = new Ov05MessageWindow(game, CommWinMessages.Load(assets), AlftFont.Load(assets, "font/jskfont.aft"));
        _window.Show(result == SaveLoadResult.ReadError ? 0x14 : 0x13);
        _task = Run(result == SaveLoadResult.ReadError).GetEnumerator();
    }

    /// <summary>Only for the results that stop the boot.</summary>
    public static bool Needed(SaveLoadResult result) => result is SaveLoadResult.BadChecksum or SaveLoadResult.ReadError;

    public bool Finished { get; private set; }

    /// <summary>The message on screen, null when no window is open (for tests).</summary>
    public int? Message => _save is { } s ? s.Message : _window.Open ? _window.MessageId : null;

    private IEnumerable<int> Run(bool forEver)
    {
        while (forEver || !_window.Closed)
        {
            _game.Fade.Step();                                           // FUN_0207382C
            yield return 0;
        }
        for (int i = 0; i < 2; i++) yield return 0;
        _save = new AutoSaveTask(_game, 1);
        while (!_save.Finished) yield return 0;
    }

    public void Update()
    {
        if (Finished) return;
        if (_save is null)
        {
            _window.Update();
            _game.Platform.TopScreen.Clear(0xFF000000);
            _game.Platform.BottomScreen.Clear(0xFF000000);
            _window.Draw(_game.Platform.BottomScreen);
        }
        else _save.Update();
        if (!_task.MoveNext()) Finished = true;
    }
}

using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes;

/// <summary>AutoSaveLoad::AutoSave_Add 0x02075A84 (main module, AutoSaveLoad.cpp; work 0x1C, +0x18 = arg == 1):
/// soft reset off (FUN_0206DCDC(0)), a CommonWindow (0x021BA49C(1, 1, 1), the bottom screen) with message 0x10 and the wait
/// mark (0x021BAD88(w, 1)), fade from black (2, 1).
/// <list type="bullet">
/// <item>Task 0x02075BC0, once the fade is done: 4 frames, Record::RecordSave, the wait mark off, 8 frames, close the
/// window and wait for it; soft reset on. Then fade to black (3, 1), or with arg 1 message 0x7B and the task
/// 0x02075D00: SE 0x78/0xB after 8 frames, the fade when the window has closed.</item>
/// <item>A save that failed: message 0x11, 0x14 frames, FUN_0206DD40 (stop the sound, end the communication, halt).</item>
/// <item>Task 0x02075D64, once the fade is done: the end.</item>
/// </list>
/// RecordSave is <see cref="SaveWork.Save"/>: the task waits one frame per chunk it wrote (FUN_02034C94 runs a whole engine
/// frame after each write). Secret_Create 0x020758F4 only loads bin/secret.bin here; nothing of it is used or shown.</summary>
public sealed class AutoSaveTask : ISceneTask
{
    private readonly JusGame _game;
    private readonly Ov05MessageWindow _window;                          // +0x0C
    private readonly IEnumerator<int> _task;

    public AutoSaveTask(JusGame game, int arg)
    {
        _game = game;
        game.Globals.SoftResetEnabled = false;
        var assets = game.Platform.Assets;
        _window = new Ov05MessageWindow(game, CommWinMessages.Load(assets), AlftFont.Load(assets, "font/jskfont.aft"));
        _window.Show(0x10);
        _window.WaitIndicator = true;
        game.Fade.Start(FadeKind.FromBlack, 1);
        _task = Run(arg == 1).GetEnumerator();
    }

    public bool Finished { get; private set; }

    /// <summary>The message on screen, null when the window is closed (for tests).</summary>
    public int? Message => _window.Open ? _window.MessageId : null;

    private IEnumerable<int> Run(bool message)
    {
        while (!_game.Fade.Step()) yield return 0;                       // 0x02075BC0
        for (int i = 0; i < 4; i++) yield return 0;                      // FUN_02026FD0
        var (ok, frames) = _game.Globals.Save.Save(_game.Platform.Save);
        for (int i = 0; i < frames; i++) yield return 0;
        _window.WaitIndicator = false;
        for (int i = 0; i < 8; i++) yield return 0;
        _window.RequestClose();                                          // 0x021BACE0
        while (!_window.Closed) yield return 0;
        if (!ok)
        {
            _window.Show(0x11);
            for (int i = 0; i < 0x14; i++) yield return 0;
            _game.Platform.Sound.StopAll();                              // FUN_0206DD40
            _game.Comm.Close();
            _game.Halt("the end after a save that failed (FUN_0206DD40)");
            while (true) yield return 0;
        }
        _game.Globals.SoftResetEnabled = true;
        if (message)
        {
            _window.Show(0x7B);
            for (int counter = 8; ;)                                     // 0x02075D00
            {
                yield return 0;
                if (counter != 0 && --counter == 0) _game.Platform.Sound.PlayEffect(0x78, 0xB);
                if (_window.Closed) break;
            }
        }
        _game.Fade.Start(FadeKind.ToBlack, 1);
        do yield return 0; while (!_game.Fade.Step());                   // 0x02075D64
    }

    public void Update()
    {
        if (Finished) return;
        _window.Update();
        if (!_task.MoveNext()) Finished = true;
        var bottom = _game.Platform.BottomScreen;
        bottom.Clear(0xFF000000);
        _window.Draw(bottom);
    }
}

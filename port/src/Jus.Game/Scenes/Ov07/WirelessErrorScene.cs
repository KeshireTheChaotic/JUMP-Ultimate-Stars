using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov07;

/// <summary>Scene 42 without a Wi-Fi session: ov07 0x02165158 / 0x0216535C, arm9 FUN_0208C310. With one it is
/// <see cref="WiFiErrorScene"/>.</summary>
public sealed class WirelessErrorScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly SpriteActor _error;
    private int _phase;
    public bool Finished { get; private set; }

    public WirelessErrorScene(JusGame game)
    {
        _game = game;
        game.Comm.Close();                                        // FUN_0208B784(1)
        game.Comm.Wrappers.SleepAllowed = true;                   // FUN_02086C24
        var res = new ResourceManager(game.Platform.Assets);
        res.Mount("Commu/error_2d.aar");
        var bank = new DstxBank(res.Read(0x8FF000, (byte)'@'));
        var motions = new AlmtMotionSet(res.Read(0x8FF000, (byte)'A'));
        _error = new SpriteActor(bank, motions, 0x8FF002) { X = 128, Y = 96 };
        game.Platform.Sound.PlayEffect(0x78, 0xB);
        game.Fade.Start(FadeKind.FromBlack, 1);
    }

    public void Update()
    {
        if (Finished) return;
        var p = _game.Platform;
        p.TopScreen.Clear(0xFF000000);
        p.BottomScreen.Clear(0xFF000000);
        _error.Update();
        _error.Draw(p.BottomScreen); // FUN_02043264(1): main OBJ engine on touch screen
        switch (_phase)
        {
            case 0:
                if (_game.Fade.Step()) _phase = 1;
                break;
            case 1:
                // FUN_0208BCC4 mask 0x10 or touch vfunc +0x128.
                if ((p.Input.Held & PadButtons.A) != 0 || p.Input.Touching)
                {
                    _game.Fade.Start(FadeKind.ToBlack, 1);
                    _phase = 2;
                }
                break;
            case 2:
                if (_game.Fade.Step())
                {
                    _game.Globals.Director.ExitCode = 0; // 0x0216535C
                    Finished = true;
                }
                break;
        }
    }
}

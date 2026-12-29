using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov03;

/// <summary>The "A" button of jobs 0xD and 0xE (0x021532C8, 0x021561BC): sprite 0x510014 at (256, 192) on the touch screen,
/// DrawPrio 0x20, key A, touch box 0x0215E160 / 0x0215E46C. A press plays SE 0x78/0 and locks all input (0x0215499C,
/// 0x02158670); when its motion 0x510015 has ended, the page's end handler runs, waits 4 frames (DAT_020A0E18) and starts the
/// fade to black.</summary>
public sealed class JArenaPageButton
{
    private readonly JusGame _game;
    private readonly Stage _stage = new();
    private readonly SpriteWidget _button;
    private int _wait;

    /// <summary>Takes input (+0xA8 clear).</summary>
    public bool Enabled { get; set; }
    /// <summary>The button would take a press now.</summary>
    public bool Ready => Enabled && !AlWidgetState.InputLockAll && (_button.State.Flags & 4) == 0;
    /// <summary>The fade to black runs.</summary>
    public bool Leaving { get; private set; }

    /// <param name="ended">What the end handler does before its four frames.</param>
    public JArenaPageButton(JusGame game, ResourceManager resources, Action? ended = null)
    {
        _game = game;
        var art = VsSceneArt.Bank(resources, 0x510000);
        _button = _stage.Add(new SpriteWidget(art.Item1, art.Item2, 0x510014) { DrawPrio = 0x20 << 12 });
        _button.SetPixelPosition(0x100, 0xC0);
        _button.State.SetIdleMotion(0x510014);
        _button.State.SetPressedMotion(0x510015);
        _button.State.OnStart(4, () => { _game.Platform.Sound.PlayEffect(0x78, 0); AlWidgetState.InputLockAll = true; });
        _button.State.OnEnd(4, () => { ended?.Invoke(); _wait = 4; });
    }

    /// <summary>Key A or a touch on the button; <paramref name="touchTaken"/> when another control has the touch.</summary>
    public bool Handle(InputState input, bool touchTaken = false)
    {
        if (!Ready || (input.Trigger & PadButtons.A) == 0 && (touchTaken || !JArenaScene.TouchesButton(input))) return false;
        _button.State.SetState(_button, 4);
        return true;
    }

    public void Update()
    {
        if (_wait > 0 && --_wait == 0)
        {
            _game.Fade.Start(FadeKind.ToBlack, 1);                            // FUN_02073EBC(3, 1)
            Leaving = true;
        }
        _stage.Update();
    }

    public void Draw(IScreen screen) => _stage.Draw(screen);
}

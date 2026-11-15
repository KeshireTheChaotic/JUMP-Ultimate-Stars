using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// Scenes 13 and 45 both call Result::Result_Add 0x02165EA4; scene 13 wrapper 0x0206EFF0 passes its parameter
/// byte, scene 45 wrapper 0x0207037C passes 4 (work +0x94). Cleanup 0x02166414 writes work +0x95 to the exit
/// code DAT_020AFCB8.
///
/// Translated:
/// - music (Result_Add): player x = battle setup +8 (FUN_02166078); its flag is stage work +0x0E[x]
///   (0x020AFEEA, FUN_02166068) when battle setup +0x2D (FUN_02166058) is set, else stage work +0x0A[x]
///   (0x020AFEE6, FUN_02166088); flag 0 → BGM 0x30, otherwise 0x31 (FUN_020734E0 + FUN_0207361C);
/// - fade in FUN_02073EBC(2, 1), waited by 0x02166098;
/// - the timeline (OS tick at the end of Result_Add, work +0x80): 0x021660FC waits until more than 0xD8FAC
///   ticks have passed (then ResultRank step FUN_02169034 and the input lock is released), 0x02166140 until
///   more than 0xE1808 (two "Position" tweens), 0x02166250 counts 14 frames, 0x02166284 sets the per-player
///   badges (0x19 / 0x1A from the same flags as the music), 0x021663B0 counts 180 frames and then enables the
///   next button (work +0x30, vfunc 0x14C(8)) unless FUN_02087724 returns 2;
/// - the next button (built in 0x02166778: shortcut key 0x10 = A via FUN_021B77A8, callback 0x02167644):
///   SE 0x78/0; with work +0x94 == 0 it calls 0x021665B4 (fade 3, speed 1) and the cleanup 0x02166414
///   (BGM 0x30/0x31 faded out with FUN_0207367C(8), FUN_020735E4) leaves with +0x95 = 0.
/// - FUN_02087724 is 0 when battle setup +0x28 (0x020AFEB8) is clear and FUN_0208C51C (communication) is 0.
///
/// Not translated (unknown here): everything that depends on communication — work +0x94 ≠ 0 (scene 45, and
/// scene 13 with a nonzero parameter): the SelectStandbyBar (0x021651CC) and its callbacks 0x02167688 /
/// 0x021676A0 / 0x021676E8 / 0x021676FC, the next button's comm branch (0x020876F8 / 0x02165C6C), the
/// battle bookkeeping 0x02166558, and FUN_02087724 when battle setup +0x28 is set (the button stays off);
/// the ResultRank / ResultMission graphics (0x02167724 / 0x02168548) and the tweens; touch. Rank and score
/// numbers are never fabricated: the screens show plain labels.
/// </summary>
public sealed class ResultScene : ISceneTask
{
    private enum Phase { FadeIn, WaitRank, WaitTween, Count14, Count180, Ready, FadeOut }

    /// <summary>0x021660FC / 0x02166140: the scene waits until more than these OS ticks have passed.</summary>
    public static readonly TimeSpan RankDelay = OsTicks.ToTime(0xD8FAC), TweenDelay = OsTicks.ToTime(0xE1808);

    private readonly JusGame _game;
    private readonly AlftFont _font;
    private readonly int _mode;
    private readonly TimeSpan _start;
    private Phase _phase = Phase.FadeIn;
    private int _counter, _frames;

    public ResultScene(JusGame game, int mode)
    {
        _game = game;
        _mode = mode & 0xFF;                                        // +0x94
        _font = AlftFont.Load(game.Platform.Assets, "font/jskfont.aft");
        _game.Fade.Start(FadeKind.FromBlack, 1);
        Music = PlayerFlag(BitConverter.ToInt32(game.Globals.Battle.Raw, 8)) == 0 ? 0x30 : 0x31;
        game.PlayMusic(Music, 0);
        if (_mode != 0)
            game.Platform.Log("Result: communication result mode (+0x94 != 0) is not translated; the scene cannot be left");
        _start = game.Platform.Clock;                               // OS_GetTick → +0x80
    }

    /// <summary>Stage work +0x0E[i] when battle setup +0x2D is set, else +0x0A[i] (FUN_02166058/68/88).</summary>
    private int PlayerFlag(int i)
    {
        var stage = _game.Globals.Stage.Raw;
        return (sbyte)(_game.Globals.Battle.Raw[0x2D] != 0 ? stage[0x0E + i] : stage[0x0A + i]);
    }

    public int Mode => _mode;
    public int Music { get; }
    public bool Finished { get; private set; }
    public int DisplayFrames => _frames;
    /// <summary>0x02166284 has run (badges set).</summary>
    public bool BadgeRevealed => _phase >= Phase.Count180;
    /// <summary>0x021663B0 has finished counting.</summary>
    public bool BadgePresentationFinished => _phase >= Phase.Ready;
    /// <summary>The next button (+0x30) is enabled.</summary>
    public bool NextEnabled { get; private set; }

    public void Update()
    {
        if (Finished) return;
        var elapsed = _game.Platform.Clock - _start;
        switch (_phase)
        {
            case Phase.FadeIn:
                if (_game.Fade.Step()) _phase = Phase.WaitRank;     // 0x02166098
                break;
            case Phase.WaitRank:
                if (elapsed > RankDelay) _phase = Phase.WaitTween;      // 0x021660FC
                break;
            case Phase.WaitTween:
                if (elapsed > TweenDelay) { _counter = 0; _phase = Phase.Count14; }   // 0x02166140
                break;
            case Phase.Count14:
                if (_counter < 14) _counter++;                       // 0x02166250
                else { _counter = 0; _phase = Phase.Count180; }     // 0x02166284
                break;
            case Phase.Count180:
                if (_counter < 180) _counter++;                      // 0x021663B0
                else
                {
                    _phase = Phase.Ready;
                    NextEnabled = CommState() != 2;
                }
                break;
            case Phase.Ready:
                if (NextEnabled && _game.Platform.Input.Trigger.HasFlag(PadButtons.A)) Next();
                break;
            case Phase.FadeOut:
                if (_game.Fade.Step())                               // 0x02166414
                {
                    if (Music is 0x30 or 0x31) _game.Platform.Sound.FadeOutMusic(8);   // FUN_0207367C(8)
                    _game.Platform.Sound.FadeOutMusic(0);           // FUN_020735E4
                    _game.Globals.Director.ExitCode = 0;            // +0x95
                    Finished = true;
                }
                break;
        }
        if (_phase > Phase.FadeIn) _frames++;
        Draw();
    }

    /// <summary>FUN_02087724 as far as it is translated: 0 without communication (battle setup +0x28 clear);
    /// with it, unknown (treated as 2: the button stays off).</summary>
    private int CommState() => _game.Globals.Battle.Raw[0x28] == 0 ? 0 : 2;

    /// <summary>0x02167644.</summary>
    private void Next()
    {
        _game.Platform.Sound.PlayEffect(0x78, 0);
        if (_mode != 0) return;                                     // comm branch: not translated
        _game.Fade.Start(FadeKind.ToBlack, 1);                      // 0x021665B4
        _phase = Phase.FadeOut;
    }

    private void Draw()
    {
        var top = _game.Platform.TopScreen;
        var bottom = _game.Platform.BottomScreen;
        top.Clear(0xFF000000);
        bottom.Clear(0xFF000000);
        var rank = new TextCanvas(_font, 248, 96);
        rank.Print("Result");
        rank.NewLine();
        rank.Print("(ResultRank graphics not translated)");
        rank.Draw(top, 8, 16);
        if (NextEnabled && _phase == Phase.Ready)
        {
            var control = new TextCanvas(_font, 248, 24);
            control.Print("A");
            control.Draw(bottom, 8, 162);
        }
    }
}

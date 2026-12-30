using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov07;

/// <summary>CommuMenu page 22, CommuMenuFrndCode.cpp (Add 0x02152F5C): the own friend code. Back returns to page 19.</summary>
public sealed class CommuFriendCodePage : CommuPage
{
    private readonly CommuMenuScene _menu;
    private readonly TileBackground _map;
    private readonly Widget _container;
    private readonly RecordedMotionPlayer _slide;
    private readonly SpriteWidget _figure;
    private bool _leaving;

    public string Code { get; }

    public CommuFriendCodePage(JusGame game, CommuMenuScene menu) : base(game, "Common/button.aar", "Commu/code_obj_3d.aar")
    {
        _menu = menu;
        _map = new TileBackground(DsigImage.Load(Res, "Commu/code.dig"), AltmMap.Load(Res, "Commu/code.atm"));
        AddTitle(0x810000);
        AddBack(BackReleased);                                                         // 0x021535EC
        _container = Stage.Add(new Widget { Y = -0xC0000 });
        _slide = new RecordedMotionPlayer(_container);
        _slide.Add(new RecordedMotion(1, [(0, 0, -0xC0000), (8, 0, 0)], [(0, true)], linear: true));
        _slide.Play(1);
        _figure = Place(_container, Sprite(0x810000, 1, 0x7E), 0x40, 0x34);
        _figure.Visible = false;
        Place(_container, Sprite(0x810000, 0xD, 0x7E), 0xB8, 0x3B);
        var digits = WiFiGame.CodeText(WiFiGame.OwnCode(game));                        // 0x0219C380
        Code = System.Text.Encoding.ASCII.GetString(digits);
        for (int i = 0; i < digits.Length; i++) Place(_container, Sprite(0x810000, digits[i] - '0' + 3, 0x80), 0x57 + i * 0xB, 0x88);

        Info = new CommonInfo(game, 0x10, title: 0, background: BaseImage);                                   // CommonInfo_Create(0x10, 0, 1, -1)
        Info.Show(0x72);
        game.PlayMusic(5, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
        Run(Enter());
    }

    /// <summary>0x0215353C, 0x021535A8.</summary>
    private IEnumerable<int> Enter()
    {
        while (_slide.Playing) yield return 0;
        _figure.Visible = true;
        _figure.SetMotion(0x810001);
        do yield return 0;
        while (!_figure.Actor.Ended);
        _figure.SetMotion(0x810002);
        InputOn = true;
    }

    private void BackReleased()
    {
        if (_leaving) return;
        _leaving = true;
        InputOn = false;
        Effect(Game, 1);
        _menu.Page = 0x13;
        Run(End());
    }

    /// <summary>0x02153404.</summary>
    private IEnumerable<int> End()
    {
        foreach (int f in Frames(4)) yield return f;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        foreach (int f in Fade()) yield return f;
        Game.Platform.Sound.ReleaseSceneSoundData();                                   // FUN_020735E4
        Finished = true;
    }

    protected override void Step() => _slide.Step();
    protected override void DrawBottom(IScreen screen) => DrawMap(screen, _map, _container);
}

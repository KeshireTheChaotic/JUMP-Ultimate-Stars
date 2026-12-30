using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu page 19, CommuMenuFrndTop.cpp (Add 0x02153644): the friend menu. Item 5 opens the friend list (page 20), item 6
/// ends the menu with code 0xA (type in a code), item 7 shows the own friend code (page 22; grey and message 0x31 while the
/// account has none), item 8 ends the menu with code 0xB (message 0x33 while all fifty entries are taken). Back saves when
/// the friends have changed and returns to page 1.
/// </summary>
public sealed class CommuFriendMenuPage : CommuPage
{
    private const int First = 5, List = 5, EnterCode = 6, OwnCode = 7, Last = 8;

    private readonly CommuMenuScene _menu;
    private readonly TileBackground _map;
    private readonly Widget _container;                     // +0x2C
    private readonly RecordedMotionPlayer _slide;
    private readonly SpriteWidget _figure, _cursor;         // +0x40; the focus skin 0x02154320
    private readonly SpriteWidget[] _items = new SpriteWidget[4];                      // +0x44
    private readonly RecordedMotionPlayer[] _motions = new RecordedMotionPlayer[4];
    private readonly bool _hasCode;                         // +0x6C
    private int _focus;                                     // +0x68
    private bool _entered, _leaving;

    /// <param name="start">Menu +0x18 (veneer 0x0214DA7C): 1 to 4 = the item to start on.</param>
    public CommuFriendMenuPage(JusGame game, CommuMenuScene menu, int start) : base(game, "Common/button.aar", "Commu/friend_co_obj_3d.aar")
    {
        _menu = menu;
        _focus = start is >= 1 and <= 4 ? start + 4 : First;
        _hasCode = WiFiGame.OwnCode(game) != 0;                                        // 0x0219ADCC
        _map = new TileBackground(DsigImage.Load(Res, "Commu/friend_co00.dig"), AltmMap.Load(Res, "Commu/friend_co00.atm"));
        AddTitle(0x810000);
        AddBack(BackReleased);                                                         // 0x021542B4

        _container = Stage.Add(new Widget { X = -0x100000 });
        _slide = new RecordedMotionPlayer(_container);
        _slide.Add(new RecordedMotion(1, [(0, -0x100000, 0), (8, 0, 0)], [(0, true)], linear: true));
        _slide.Play(1);
        _figure = Place(_container, Sprite(0x810000, 1, 0x7E), 0x46, 0x2E);
        _figure.Visible = false;
        for (int i = 0; i < _items.Length; i++)
        {
            int x = 0x28 + i * 0x3B;
            var w = _items[i] = Place(_container, Sprite(0x810000, i + First == OwnCode && !_hasCode ? 8 : i + 3, 0x80), 0x11C, 0x7D);
            w.TouchBox = (-0x1C, -0x28, 0x1C, 0x28);                                   // 0x02169B7C
            w.Visible = false;
            var m = _motions[i] = new RecordedMotionPlayer(w);
            m.Add(new RecordedMotion(5, [(0, 0x11C000, 0x7D000), (8 * i, 0x11C000, 0x7D000), (8 * (i + 1), x << 12, 0x7D000)], [(0, true)], linear: true));
            m.Add(new RecordedMotion(6, [(0, x << 12, 0x7D000)], [(0, true)], linear: true));
        }
        _cursor = Stage.Add(Sprite(0x810000, 7, 0x7F));
        _cursor.Visible = false;
        AddGlow(0x810000, 0x11, 0xF);

        Info = new CommonInfo(game, 0xE, title: 0, background: BaseImage);                                    // CommonInfo_Create(0xE, 0, 1, -1)
        ShowInfo();
        game.PlayMusic(5, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
        Run(Enter());
    }

    public int Focus => _focus;

    private SpriteWidget Focused => _items[_focus - First];

    /// <summary>0x02154074 and 0x02154144: the items come in, or a key puts everything in its place.</summary>
    private IEnumerable<int> Enter()
    {
        bool key = false;
        while (_slide.Playing && !(key = Game.Platform.Input.Trigger != 0)) yield return 0;
        key |= Game.Platform.Input.Trigger != 0;
        _figure.Visible = true;
        if (!key)
        {
            _figure.SetMotion(0x810001);
            foreach (var m in _motions) m.Play(5);                                     // FUN_02154248(5)
            do yield return 0;
            while (!(key = Game.Platform.Input.Trigger != 0) && !_figure.Actor.Ended);
        }
        _figure.SetMotion(0x810002);
        if (key) foreach (var m in _motions) m.Play(6);                                // 0x0215401C
        yield return 0;
        _entered = true;
        InputOn = true;
    }

    /// <summary>0x02153E94.</summary>
    private IEnumerable<int> End(bool save)
    {
        if (save && WiFiGame.TakeAccountChanged(Game.Globals) | Game.Comm.TakeWiFiFlag())   // 0x02153E74, 0x0219AD4C
            foreach (int f in CommuWindow.Save(Game, Window, 0x10)) yield return f;
        foreach (int f in Frames(4)) yield return f;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        foreach (int f in Fade()) yield return f;
        Game.Platform.Sound.ReleaseSceneSoundData();                                   // FUN_020735E4
        Finished = true;
    }

    private void Leave(bool save)
    {
        if (_leaving) return;
        _leaving = true;
        InputOn = false;
        Run(End(save));
    }

    private void BackReleased()
    {
        Effect(Game, 1);
        _menu.Page = CommuMenuScene.PageTop;
        Leave(save: true);
    }

    protected override void Step()
    {
        _slide.Step();
        foreach (var m in _motions) m.Step();
        _cursor.Visible = _entered && Focused.Visible;
        if (_cursor.Visible) (_cursor.X, _cursor.Y) = Focused.WorldPosition;           // 0x0215436C
    }

    protected override void Keys(uint trigger, uint repeated)
    {
        if ((repeated & (uint)PadButtons.Right) != 0) SetFocus((_focus - First + 1) % 4 + First);
        else if ((repeated & (uint)PadButtons.Left) != 0) SetFocus((_focus - First + 3) % 4 + First);
        else if ((trigger & (uint)PadButtons.A) != 0) Decide();
    }

    protected override bool Touch(int x, int y)
    {
        for (int i = 0; i < _items.Length; i++)
            if (_items[i].Contains(x, y))
            {
                if (_focus == i + First) Decide();
                else SetFocus(i + First);
                return true;
            }
        return false;
    }

    /// <summary>0x021543D0.</summary>
    private void SetFocus(int id)
    {
        _focus = id;
        ShowInfo();
        Effect(Game, 3);
    }

    private void ShowInfo() => Info!.Show(0x6E + _focus - First);                      // 0x02168AA8

    /// <summary>0x0215441C, 0x021544D8, 0x0215452C.</summary>
    private void Decide()
    {
        int refused = _focus == OwnCode && !_hasCode ? 0x31 : _focus == Last && WiFiGame.ListIsFull(Game) ? 0x33 : 0;
        if (refused != 0)
        {
            Effect(Game, 2);
            Run(Refuse(refused));                                                      // 0x02154580
            return;
        }
        Effect(Game, 0);
        switch (_focus)
        {
            case List:
                _menu.Arg18 = 1;                                                       // FUN_0214DD8C
                _menu.Page = 0x14;
                break;
            case EnterCode:
                _menu.EndWith(0xA);
                break;
            case OwnCode:
                _menu.Arg18 = 3;
                _menu.Page = 0x16;
                break;
            default:
                _menu.EndWith(0xB);
                break;
        }
        Leave(save: false);
    }

    private IEnumerable<int> Refuse(int message)
    {
        Locked = true;
        foreach (int f in ShowAndWait(message)) yield return f;
        Locked = false;
    }

    protected override void DrawBottom(IScreen screen) => DrawMap(screen, _map, _container);
}

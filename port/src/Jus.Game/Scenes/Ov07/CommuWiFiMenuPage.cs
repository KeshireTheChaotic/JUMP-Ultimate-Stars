using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Net.Comm;
using Jus.Game.Scenes.Ov00;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov07;

/// <summary>
/// CommuMenu page 14, CommuMenuWiFiMatchSel.cpp (Add 0x0215C274): the menu of the Wi-Fi connection. Item 4 leads to page 15
/// (strangers), item 5 to page 16 (friends); with item 5 the player can also say whether to use voice chat (X or the sign
/// above the item, own personal data +0x35 bit 0). Back asks whether to end the connection (0x0219BD9C).
/// </summary>
public sealed class CommuWiFiMenuPage : CommuPage
{
    private const int Strangers = 4, Friends = 5;

    private readonly CommuMenuScene _menu;
    private readonly WiFiGame? _wifi;
    private readonly TileBackground _map;
    private readonly Widget _mapHolder;                     // +0x2C
    private readonly RecordedMotionPlayer _slide;
    private readonly SpriteWidget[] _items = new SpriteWidget[2];                      // +0x48, +0x4C: ids 4 and 5
    private readonly RecordedMotionPlayer[] _itemMotions = new RecordedMotionPlayer[2];
    private readonly SpriteWidget _cursor, _voiceSign;
    private readonly Widget _voiceBox;                      // +0x50, id 6
    private readonly FocusFollow<SpriteWidget> _follow = new();
    private readonly bool _hasDeck;                         // +0x7F
    private int _focus;                                     // the item with flag 1
    private bool _ready;                                    // +0x74
    private bool _voice, _voicePressed;                     // +0x75, +0x6C
    private bool _backPressed, _asked, _save;               // +0x7C, +0x7D, +0x7E
    private bool _leaving;

    /// <param name="start">Menu +0x1C (veneer 0x0214DA60): 1 or 2 = the item to start on.</param>
    public CommuWiFiMenuPage(JusGame game, CommuMenuScene menu, int start) : base(game, "Common/button.aar", "Commu/battle_sel_obj_3d.aar")
    {
        _menu = menu;
        _wifi = game.Comm.WiFi as WiFiGame;
        _focus = start is 1 or 2 ? start + 3 : Strangers;                              // +0x68
        game.Globals.Battle.SetDefaults();                                             // FUN_02070414
        game.Comm.Wrappers.ClearRecords();                                             // FUN_02087688
        _voice = _wifi?.Own.Voice ?? false;                                            // 0x0219B14C
        _hasDeck = CommuMenuTopPage.HasUsableDeck(game.Globals.Save.Image.Data,        // FUN_021517F4
            new ComicDeck(KomaTable.Load(game.Platform.Assets), KomaShapes.Load(game.Platform.Assets)));

        _map = new TileBackground(DsigImage.Load(Res, "Commu/battle_sel.dig"), AltmMap.Load(Res, "Commu/battle_sel.atm"));
        AddTitle(0x810000);
        AddBack(BackReleased);                                                         // 0x0215CD5C

        _mapHolder = Stage.Add(new Widget { X = -0xC0000 });
        _slide = new RecordedMotionPlayer(_mapHolder);
        _slide.Add(new RecordedMotion(1, [(0, -0xC0000, 0), (8, 0, 0)], [(0, true)], linear: true));
        _slide.Play(1);
        for (int i = 0; i < 2; i++)
        {
            int x = i == 0 ? 0x4C : 0xB4;
            var w = _items[i] = Place(null, Sprite(0x810000, _hasDeck ? i + 1 : i + 8, 0x80), 0x132, 0x6E);
            w.TouchBox = (-0x30, -0x30, 0x30, 0x30);                                   // 0x0216A39C
            var m = _itemMotions[i] = new RecordedMotionPlayer(w);
            m.Add(new RecordedMotion(5, [(0, 0x132000, 0x6E000), (8 * i, 0x132000, 0x6E000), (8 * (i + 1), x << 12, 0x6E000)], [(0, true)], linear: true));
            m.Play(5);
        }
        _voiceBox = Place(null, new Widget { TouchBox = (-0x28, -0x20, 0x2C, -5) }, 0xCC, 0x4C);   // 0x0216A38C
        _voiceSign = Place(_voiceBox, Sprite(0x810000, 5, 0x70), 0, 0);
        _voiceSign.Visible = false;
        _cursor = Stage.Add(Sprite(0x810000, 3, 0x7F));                                // the focus skin, 0x0215CDA0
        _cursor.Visible = false;
        AddGlow(0x810000, 0x21, 0xF);

        Info = new CommonInfo(game, 0xC, title: 0, background: BaseImage);                                    // CommonInfo_Create(0xC, 0, 1, -1)
        ShowInfo();
        _follow.Request(Focused);
        _wifi?.Window.Attach(new CommuWindow(Window), 0, false);                       // 0x021A3228(window, 0, 0)
        game.PlayMusic(5, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
        Run(Main());
    }

    public int Focus => _focus;
    public bool Voice => _voice;

    private SpriteWidget Focused => _items[_focus - Strangers];

    /// <summary>0x0215CA98 (the fade), then 0x0215CAB4 every frame.</summary>
    private IEnumerable<int> Main()
    {
        foreach (int f in Fade()) yield return f;
        for (; ; )
        {
            yield return 0;
            if (_leaving) yield break;
            bool there = _wifi is { IsOver: false };
            if (there && _wifi!.Window.HasError) break;                                // the menu opens page 0x18 then
            if (_wifi is { Window.IsLeft: true } || !there && _asked)
            {
                foreach (int f in ToTop()) yield return f;
                break;
            }
            if (there && (_wifi!.IsClosed || _wifi.IsLeaving)) continue;
            if (_asked)                                                                // the answer was no
            {
                Locked = false;
                InputOn = true;
                _asked = false;
            }
            if (!_backPressed) continue;
            if (!there)
            {
                foreach (int f in ToTop()) yield return f;
                break;
            }
            _wifi!.AskToLeave();                                                       // 0x0219BD9C
            _backPressed = false;
            _asked = true;
            _save = _wifi.NeedsSave;                                                   // 0x0219AD8C
            Locked = true;
        }
        Leave();
    }

    private IEnumerable<int> ToTop()
    {
        _menu.Page = CommuMenuScene.PageTop;                                           // FUN_0214DD60
        bool changed = _wifi is { IsOver: false } && WiFiGame.TakeAccountChanged(Game.Globals);   // 0x0219AD4C
        changed |= Game.Comm.TakeWiFiFlag();
        return changed || _save || Game.Globals.Save.AutoSaveRequested ? CommuWindow.Save(Game, Window, 0x10) : [];
    }

    /// <summary>0x0215CBCC.</summary>
    private void Leave()
    {
        if (_leaving) return;
        _leaving = true;
        InputOn = false;
        Run(End());
    }

    private IEnumerable<int> End()
    {
        foreach (int f in Frames(4)) yield return f;
        Game.Fade.Start(FadeKind.ToBlack, 1);
        foreach (int f in Fade()) yield return f;
        Game.Platform.Sound.ReleaseSceneSoundData();                                   // FUN_020735E4
        _wifi?.Window.Detach();                                                        // 0x021A3248
        Finished = true;
    }

    private void BackReleased()
    {
        Effect(Game, 1);
        _menu.Page = CommuMenuScene.PageTop;
        _backPressed = true;
    }

    protected override void Step()
    {
        _slide.Step();
        foreach (var m in _itemMotions) m.Step();
        if (!_ready && !_itemMotions[1].Playing)                                       // 0x0215CBB8
        {
            _ready = true;
            InputOn = true;
        }
        _follow.Update(Follow);
        if (_cursor.Visible) PutCursor();
        StepVoice();
    }

    /// <summary>The skin's follow function 0x0215CDEC. The skin hangs on the widget (0x021B8AEC).</summary>
    private void Follow(SpriteWidget item, bool jump)
    {
        if (!Locked && InputOn) Effect(Game, 3);
        _cursor.Visible = true;
    }

    private void PutCursor() => (_cursor.X, _cursor.Y) = Focused.WorldPosition;

    /// <summary>0x0215D0C0.</summary>
    private void StepVoice()
    {
        bool shown = _focus == Friends && _ready;
        if (shown)
        {
            if (!_asked && (Game.Platform.Input.Trigger & PadButtons.X) != 0) _voicePressed = true;
            if (_voicePressed)
            {
                _voice = !_voice;
                Effect(Game, 3);
                _voicePressed = false;
            }
        }
        _voiceSign.Visible = shown;
        _voiceSign.SetMotion(0x810000 | (_voice ? 4 : 5));
        if (_wifi is not null) _wifi.Own.Voice = _voice;                               // 0x0219B174
    }

    protected override bool Touch(int x, int y)
    {
        if (_focus == Friends && _voiceBox.Contains(x, y))                             // pressed without the focus (+0xAA)
        {
            if (_ready) _voicePressed = true;                                          // 0x0215D084
            return true;
        }
        for (int i = 0; i < 2; i++)
            if (_items[i].Contains(x, y))
            {
                if (_focus == i + Strangers) Decide();
                else SetFocus(i + Strangers);
                return true;
            }
        return false;
    }

    protected override void Keys(uint trigger, uint repeated)
    {
        if (_focus == Strangers && (repeated & (uint)PadButtons.Right) != 0) SetFocus(Friends);
        else if (_focus == Friends && (repeated & (uint)PadButtons.Left) != 0) SetFocus(Strangers);
        else if ((trigger & (uint)PadButtons.A) != 0) Decide();
    }

    private void SetFocus(int id)
    {
        _focus = id;
        ShowInfo();
        _follow.Request(Focused);
    }

    /// <summary>The focus handler 0x0215D038.</summary>
    private void ShowInfo() => Info!.Show(_focus == Strangers ? 0x69 : 0x6A);

    /// <summary>0x0215CE58.</summary>
    private void Decide()
    {
        if (!_hasDeck)
        {
            Effect(Game, 2);
            Run(NoDeck());
            return;
        }
        Effect(Game, 0);
        if (_focus == Strangers && _wifi is { IsOver: false, Own.HasSubstituteName: true }) Run(AskName());   // 0x0219A5E8
        else Go();
    }

    private IEnumerable<int> NoDeck()
    {
        Locked = true;
        foreach (int f in ShowAndWait(0x50)) yield return f;
        Locked = false;
    }

    /// <summary>Strangers see another name: is that all right?</summary>
    private IEnumerable<int> AskName()
    {
        Locked = true;
        Window.Show(0x3C, _wifi!.SubstituteNameText);                                  // 0x0219A62C
        while (!Window.Closed) yield return 0;
        if (Window.Answer != 0)
        {
            Locked = false;
            _wifi.PickSubstituteName();                                                // 0x0219A588
            yield break;
        }
        Go();
    }

    private void Go()
    {
        _menu.Arg1C = _focus - 3;                                                      // FUN_0214DD98
        _menu.Page = _focus + 0xB;                                                     // FUN_0214DD60: 15 or 16
        Leave();
    }

    protected override void DrawBottom(IScreen screen) => DrawMap(screen, _map, _mapHolder);
}

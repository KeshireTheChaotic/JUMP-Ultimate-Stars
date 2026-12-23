using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov00;

namespace Jus.Game.Scenes.Ov05;

/// <summary>Scene 29: jus_Scene29_Create 0x0206FB4C (FUN_0207062C resets the session slots when director +0x17 is 0,
/// i.e. unless coming back from J Power, which sets it) → JPowerKomaList_Add ov05 0x02166994 (work 0x1C): input
/// locked (0x021B65BC), ComicDeckCreate(1, 1), KomaList_Create(mode 1, deck, Arg, FUN_02070684 state, 0, 0) with the
/// callback 0x02166B10, CommonInfo func_0x021BCF1C(0x17, −1, 0, −1) + message 0x44, music FUN_020734E0(4) +
/// FUN_0207361C(4, 0), fade from black (2, 1). Task 0x02166B80 waits for the fade, unlocks (0x021B65CC) and turns
/// the list on (FUN_0214FE78). The callback: event 0 with arg 0 → +0x18 = −1 and close; event 1 → handled; event 2 →
/// +0x18 = FUN_0214E084(entry) (komatxt.bin +8 of the koma, unchecked) and close. Close FUN_02166CC0: list off
/// (FUN_0214FE54), the next frame 0x02166BC8 starts the fade to black (3, 1), and 0x02166BF0 at its end stores the
/// list state (FUN_021539E8), frees everything, FUN_020735E4, director exit code 0x020AFCB8 = +0x18, unlocks.
/// The list rows mark a koma when its tree has something new (FUN_02162378 = <see cref="JPowerTreeData.HasNew"/>,
/// tree = komatxt +8). FUN_02041F7C(DAT_020A0F64, 1) only assigns VRAM banks (0x02041E08), which the port doesn't have.</summary>
public sealed class JPowerKomaListScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly TileBackground _bg;
    private readonly CommonInfo _info;
    private int _phase, _exit;
    public KomaListPanels Panels { get; }
    public KomaList List { get; }
    public bool Finished { get; private set; }
    public bool Ready => _phase == 1;

    public JPowerKomaListScene(JusGame game, int selection)
    {
        _game = game;
        if (game.Globals.Director.Unk17 == 0) game.Globals.Session.ResetSlots();   // jus_Scene29_Create → FUN_0207062C
        AlWidgetState.InputLockAll = true;                                   // 0x021B65BC
        var a = game.Platform.Assets;
        var deck = new ComicDeck(KomaTable.Load(a), KomaShapes.Load(a));
        var names = KomaText.Load(a);
        var font = AlftFont.Load(a, "font/jskfont.aft");
        var res = new ResourceManager(a);
        foreach (var path in new[] { "deckmake/deckmake.aar", "Common/title_icon_2d.aar", "Common/button.aar", "deckmake/list_obj.aar", "deckmake/list_koma1.aar" }) res.Mount(path);
        _bg = VsSceneArt.Background(res, "deckmake/list00");
        var trees = new JPowerTreeData(game);
        List = new KomaList(game, deck, names, font, 1, selection, game.Globals.Session, res, jpowerAvailable: trees.HasNew);
        Panels = new(game, List, res, font);
        List.SetCallback((ev, arg, k) =>                                     // 0x02166B10
        {
            if (ev == 0) { if (arg != 0) return false; Close(-1); return true; }
            if (ev == 1) return true;
            if (ev == 2 && k is { } entry) { Close(names.Value8(entry.Id)); return true; }   // FUN_0214E084
            return false;
        });
        _info = new CommonInfo(game, 0x17, -1, -1, engine: 0); _info.Show(0x44);
        game.PlayMusic(4, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);
    }

    /// <summary>FUN_02166CC0: list off; the fade starts on the next frame (0x02166BC8).</summary>
    private void Close(int code) { _exit = code; List.Disable(); _phase = 2; }

    public void Update()
    {
        if (Finished) return;
        if (_phase != 1 || !Panels.Update(_game.Platform.Input)) List.Update();
        if (_phase == 0 && _game.Fade.Step()) { _phase = 1; AlWidgetState.InputLockAll = false; List.Enable(); }   // 0x02166B80
        else if (_phase == 2) { _game.Fade.Start(FadeKind.ToBlack, 1); _phase = 3; }                               // 0x02166BC8
        else if (_phase == 3 && _game.Fade.Step())                                                                 // 0x02166BF0
        {
            List.StoreState(_game.Globals.Session);
            _game.Platform.Sound.ReleaseSceneSoundData();                    // FUN_020735E4
            _game.Globals.Director.ExitCode = _exit;
            AlWidgetState.InputLockAll = false;
            Finished = true;
            return;
        }
        _info.Update(); _info.Draw(_game.Platform.TopScreen);
        List.DrawRowsBackground(_bg, _game.Platform.BottomScreen); List.Draw(_game.Platform.BottomScreen, Panels.Mode == 0); Panels.Draw(_game.Platform.BottomScreen);
    }
}

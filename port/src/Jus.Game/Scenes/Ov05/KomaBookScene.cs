using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// Scene 33, KomaIBook.cpp (overlay 5): KomaBook_Add 0x0215EFA0, reached through jus_Scene33_Create 0x0206FCA8
/// (which first runs FUN_0207062c = <c>Session.ResetSlots()</c>). The exit (0x0206E5D0) continues to Next and
/// reads no exit code.
///
/// Translated (work 0x1C; task steps one per frame): input locked (func_0x021B65BC), ComicDeckCreate(1, 1)
/// (mode 1 → owned-koma filter 0x0214D5C0, save +0x8F4), an empty deck (FUN_02076908), the
/// <see cref="KomaList"/> in mode 2 (KomaList_Create(2, deck, 0, 0, 0, 0): no saved list state, no session
/// koma; buttons B, Y, R, L) with the callback FUN_0215F0FC; music 6 (FUN_020734e0(6), FUN_0207361c(6, 0)); fade
/// from black, speed 1; FUN_0215f1c4 waits for it, unlocks input (func_0x021B65CC), enables the list
/// (FUN_0214FE78), then idles (FUN_0215f208). Callback FUN_0215F0FC (<see cref="ListEvent"/>): event 0 arg 0 (B)
/// → list off (FUN_0214FE54), next step FUN_0215f20c (fade to black, speed 1) → FUN_0215f234 (destroy, release
/// the scene sound data FUN_020735e4, unlock), returns 1; arg 2 (Y) = KomaState page (FUN_02154efc), returns 1; event 1 =
/// the cursor moved, KomaState shows that koma (FUN_02155064), returns 0; event 2 (A on a koma) returns 0, so the
/// list just ends the press (FUN_021516B4).
///
/// KomaState uses the original page table and assets.
/// </summary>
public sealed class KomaBookScene : ISceneTask
{
    private readonly JusGame _game;
    private KomaListPanels? _panels;
    private KomaList? _list;
    private readonly TileBackground? _listBg;
    private Action? _step;
    private readonly KomaStateView _state;
    public int StatePage=>_state.Page;
    public KomaListPanels? Panels=>_panels;
    public (int Base,int Effective,int SP,int FaceMotion)? Status=>_state.Status;
    /// <summary>The motion of the character on the koma page (KomaState +0x3B4), or null.</summary>
    public int? StateCharaMotion=>_state.CharaMotion;

    public KomaBookScene(JusGame game)
    {
        _game = game;
        var assets = game.Platform.Assets;
        AlWidgetState.InputLockAll = true;                     // func_0x021b65bc
        var deck = new ComicDeck(KomaTable.Load(assets), KomaShapes.Load(assets));   // FUN_02076908
        var names = KomaText.Load(assets);
        var font = AlftFont.Load(assets, "font/jskfont.aft");
        var res = new ResourceManager(assets);
        try
        {
            res.Mount("deckmake/deckmake.aar");
            _listBg = new TileBackground(DsigImage.Load(res, "deckmake/list00.dig"), AltmMap.Load(res, "deckmake/list00.atm"));
            foreach (var a in new[] { "Common/title_icon_2d.aar", "Common/button.aar", "deckmake/list_obj.aar", "deckmake/list_koma1.aar" })
                res.Mount(a);                                  // KomaList_Create: archives 0x0216F4F4
        }
        catch (Exception e) when (e is FileNotFoundException or InvalidDataException)
        {
            game.Platform.Log($"KomaBook: list art unavailable ({e.Message})");
        }
        _state=new KomaStateView(game,deck,deck.Shapes,names,font,2);
        _list = new KomaList(game, deck, names, font, 2, 0, null, res);
        _panels=new(game,_list,res,font,2);
        _list.SetCallback((ev, arg, entry) => {if(ev==1)_state.Select(entry??_list.Current);return ListEvent(ev,arg);});  // FUN_0214fdb0(list, FUN_0215f0fc, work)
        game.PlayMusic(6, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);                // FUN_02073ebc(2, 1)
        _step = () =>                                          // FUN_0215f1c4
        {
            if (!_game.Fade.Step()) return;
            AlWidgetState.InputLockAll = false;                // func_0x021b65cc
            _list?.Enable();                                   // FUN_0214fe78
            _step = null;                                      // → FUN_0215f208
        };
    }

    public bool Finished { get; private set; }
    public KomaList? List => _list;
    public int Cursor => _list?.Cursor ?? 0;
    public IReadOnlyList<KomaRecord> OwnedKoma => _list?.Entries ?? [];
    /// <summary>The scene idles (FUN_0215f208).</summary>
    public bool Idle => _step is null && !Finished;

    public void Update()
    {
        if (Finished) return;
        if(_step is not null||_panels?.Update(_game.Platform.Input)!=true)_list?.Update();
        _step?.Invoke();
        _state.Update();Draw();
    }

    /// <summary>FUN_0215f0fc(list, work, event, arg). Returns its result.</summary>
    public bool ListEvent(int ev, int arg)
    {
        if (ev != 0) return false;                             // event 1: the constructor's callback selects the koma (FUN_02155064)
        if (arg == 0)
        {
            _list?.Disable();                                  // FUN_0214fe54
            _step = () =>                                      // FUN_0215f20c
            {
                _game.Fade.Start(FadeKind.ToBlack, 1);
                _step = () =>                                  // FUN_0215f234
                {
                    if (!_game.Fade.Step()) return;
                    _list = null;                              // FUN_0214fa38
                    _game.Platform.Sound.ReleaseSceneSoundData();      // FUN_020735e4
                    AlWidgetState.InputLockAll = false;        // func_0x021b65cc
                    _step = null;
                    Finished = true;
                };
            };
            return true;
        }
        if (arg == 2)
        {
            _state.NextPage();
            return true;
        }
        return false;
    }

    private void Draw()
    {
        var p = _game.Platform;
        _state.Draw(p.TopScreen);
        var s = p.BottomScreen;
        s.Clear(0xFF000000);
        if(_listBg is {} bg&&_list is {} list)list.DrawRowsBackground(bg,s);
        _list?.Draw(s,_panels?.Mode==0);_panels?.Draw(s);
    }
}

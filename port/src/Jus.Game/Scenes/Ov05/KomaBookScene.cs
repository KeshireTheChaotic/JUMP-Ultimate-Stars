using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// Scene 33, KomaIBook.cpp (overlay 5): KomaBook_Add 0x0215EFA0, reached through jus_Scene33_Create 0x0206FCA8
/// (which first runs FUN_0207062c = <c>Session.ResetSlots()</c>). The exit (0x0206E5D0) continues to Next and
/// reads no exit code.
///
/// Translated (work 0x1C; task steps one per frame): ComicDeckCreate(1, 1) (mode 1 → owned-koma filter
/// 0x0214D5C0, save +0x8F4), an empty deck (FUN_02076908), KomaState and KomaList both in mode 2 (the koma
/// book); music 6 (FUN_020734e0(6), FUN_0207361c(6, 0)); fade from black, speed 1; FUN_0215f1c4 waits for it,
/// then idles (FUN_0215f208). KomaList callback FUN_0215f0fc (<see cref="ListEvent"/>): event 0 arg 0 →
/// next step FUN_0215f20c (fade to black, speed 1) → FUN_0215f234 (stop the music FUN_020735e4, free
/// everything), returns 1; arg 2 = KomaState page (FUN_02154efc), returns 1; event 1 = the cursor moved,
/// KomaState shows that koma (FUN_02155064), returns 0.
///
/// Not translated (unknown here), so the scene takes no player input: the KomaList / KomaState UIs (see
/// <see cref="DeckMakeScene"/>), including which list widget emits event 0. The screens show a labelled
/// placeholder: the owned koma names in table order.
/// </summary>
public sealed class KomaBookScene : ISceneTask
{
    private readonly JusGame _game;
    private readonly KomaText _names;
    private readonly AlftFont _font;
    private readonly List<KomaRecord> _owned;
    private Action? _step;

    public KomaBookScene(JusGame game)
    {
        _game = game;
        var assets = game.Platform.Assets;
        var komas = KomaTable.Load(assets);
        _names = KomaText.Load(assets);
        _font = AlftFont.Load(assets, "font/jskfont.aft");
        _owned = [.. komas.Records.Where(k => game.Globals.Save.KomaOwned(k.Index))];
        game.Platform.Log("KomaBook: KomaList/KomaState are not translated; no player input");
        game.PlayMusic(6, 0);
        game.Fade.Start(FadeKind.FromBlack, 1);                // FUN_02073ebc(2, 1)
        _step = () => { if (_game.Fade.Step()) _step = null; };   // FUN_0215f1c4 → FUN_0215f208
    }

    public bool Finished { get; private set; }
    /// <summary>Kept for callers; the KomaList cursor is not translated (always 0).</summary>
    public int Cursor => 0;
    public IReadOnlyList<KomaRecord> OwnedKoma => _owned;
    /// <summary>The scene idles (FUN_0215f208).</summary>
    public bool Idle => _step is null && !Finished;

    public void Update()
    {
        if (Finished) return;
        _step?.Invoke();
        Draw();
    }

    /// <summary>FUN_0215f0fc(list, work, event, arg). Returns its result.</summary>
    public bool ListEvent(int ev, int arg)
    {
        if (ev != 0) return false;                             // event 1: KomaState FUN_02155064 (not translated)
        if (arg == 0)
        {
            _step = () =>                                      // FUN_0215f20c
            {
                _game.Fade.Start(FadeKind.ToBlack, 1);
                _step = () =>                                  // FUN_0215f234
                {
                    if (!_game.Fade.Step()) return;
                    _game.Platform.Sound.FadeOutMusic(0);      // FUN_020735e4
                    _step = null;
                    Finished = true;
                };
            };
            return true;
        }
        if (arg == 2)
        {
            _game.Platform.Log("KomaBook: KomaState page (FUN_02154efc) not translated");
            return true;
        }
        return false;
    }

    private void Draw()
    {
        var p = _game.Platform;
        p.TopScreen.Clear(0xFF202020);
        var s = p.BottomScreen;
        s.Clear(0xFF000000);
        for (int i = 0; i < Math.Min(_owned.Count, 10); i++)
        {
            var c = new TextCanvas(_font, 200, 16);
            c.Print(_names.NameBytes(_owned[i].Index));
            c.Draw(s, 32, 8 + i * 17);
        }
    }
}

using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov02;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov07;

/// <summary>A deck on the top screen as the passing-by page and scene 37 show it: deckselect/deck_base, ComicDeckCreate(1, 1),
/// ComicDeck_DispCreate(1, 0, 3, 1, 1), FUN_0207903C(disp, 8, 0) and FUN_02079C30(disp, 0x60).</summary>
public sealed class CommuDeckView
{
    private readonly JusGame _game;
    private readonly TileBackground _base;
    private readonly BattleAbilityTable _abilities;
    private readonly KomaTable _komas;
    private readonly KomaShapes _shapes;
    private Stage _objs = new();
    private ComicDeckDisp? _panels;

    public CommuDeckView(JusGame game, ResourceManager res)
    {
        _game = game;
        var assets = game.Platform.Assets;
        _base = new TileBackground(DsigImage.Load(res, "deckselect/deck_base.dig"), AltmMap.Load(res, "deckselect/deck_base.atm"));
        _komas = KomaTable.Load(assets);
        _shapes = KomaShapes.Load(assets);
        _abilities = BattleAbilityTable.Load(assets);
    }

    public void Show(byte[] record)
    {
        var tables = _game.Tables ?? throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");
        var assets = _game.Platform.Assets;
        var page = new ComicDeck(_komas, _shapes);
        page.Load(record);
        var deck = new BattleDeck(page);
        _panels = new ComicDeckDisp(assets, deck, c => (uint)c < (uint)tables.SeriesCodes.Length ? tables.SeriesCodes[c] : null,
            deckMake: true, originX: 8);
        _objs = new Stage();
        _ = new ComicDeckDispObjs(assets, _objs, page, deck, _abilities,
            tables.ReadRange(0x02092E34, 8), tables.ReadRange(0x02092E3C, 8), 0x60, _game.Platform.Log);
    }

    public void Draw(IScreen screen)
    {
        _base.Draw(screen);
        _panels?.Draw(screen);
        _objs.Draw(screen);
    }
}

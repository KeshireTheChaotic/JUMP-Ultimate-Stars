using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov02;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// DeckSelect's deck view on the top screen: the ComicDeckDisp object of DeckSelect_Add (ComicDeck_DispCreate(0, 1, 2,
/// 1, 1) main 0x02078CD4, FUN_0207903C(disp, 8, 0), FUN_02079C30(disp, 0xA1)), filled by DeckSelectPersonal's FUN_0215F3F0
/// (from 0x0215A778): disp +0 = deck, +4 = 0, FUN_020797E4 (the seal / help OBJs, <see cref="ComicDeckDispObjs"/>), deck
/// +0x5F2 bit 4 cleared, task FUN_0215F430.
/// <list type="bullet">
/// <item>FUN_0215F430 (next frame): FUN_0207974C clears the panel widgets; +4 = the first node of the deck's list
/// (+0x558); task FUN_0215F480, or the empty task FUN_0215F73C when there is none.</item>
/// <item>FUN_0215F480, once per frame for node +4: mounts koma/koma.aar, the art koma/&lt;series code&gt;_&lt;NN&gt;.dtx
/// (FUN_02032A1C), then the same 20-step walk from the node's origin cell as FUN_020790F0: a step whose shape byte is set
/// and whose page cell is this node gets a widget if the cell has none yet, showing block cell n (+0x4A = n, n counting
/// the node's matching steps) at (column·0x30 + disp +0xCC, row·0x30 + disp +0xCE) = (column·48 + 8, row·48). Then +4 =
/// the next node; at the end the task becomes FUN_0215F73C (empty).</item>
/// </list>
/// Unlike the battle's FUN_020790F0 (<see cref="ComicDeckDisp"/>) this path neither fills free cells with
/// koma/dt_20.dtx nor applies the palette fix-up: the art's colour 0 stays transparent. 0x0215A778 rebuilds it for the
/// cursor's deck (FUN_0207974C + FUN_0215F3F0), or clears it (FUN_02076C18, FUN_0207907C with the empty deck) when the
/// list is empty or the cursor is past it.
/// </summary>
public sealed class DeckSelectDeckDisp
{
    private readonly IAssetSource _assets;
    private readonly Func<int, string?> _series;
    private readonly List<(DstxBank Bank, byte[] Raw, int Cell, int X, int Y)> _cells = [];
    private readonly bool[] _used = new bool[20];
    private readonly Stage _stage;
    private BattleDeck? _deck;
    private ComicDeckDispObjs? _objs;
    private int _next = -1;                     // +4 (index into the node list; −1 = FUN_0215F73C)
    private bool _cleared;                      // FUN_0215F430 still to run

    public DeckSelectDeckDisp(IAssetSource assets, Func<int, string?> series, Stage stage)
    {
        _assets = assets;
        _series = series;
        _stage = stage;
    }

    /// <summary>The panels built so far: (cell index, x, y).</summary>
    public IEnumerable<(int Cell, int X, int Y)> Cells => _cells.Select(c => (c.Cell, c.X, c.Y));
    public ComicDeckDispObjs? Objs => _objs;
    /// <summary>Whether the per-frame build has finished.</summary>
    public bool Built => !_cleared && _next < 0;

    /// <summary>FUN_0207974C + FUN_0215F3F0 for <paramref name="page"/>, or (null) the cleared display.</summary>
    public void Show(ComicDeck? page, BattleAbilityTable abilities, JusTables tables, Action<string>? log)
    {
        _cells.Clear();
        Array.Clear(_used);
        _objs?.Node.Destroy();
        _objs = null;
        _deck = null;
        _next = -1;
        _cleared = false;
        if (page is null) return;
        _deck = new BattleDeck(page);
        _objs = new ComicDeckDispObjs(_assets, _stage, page, _deck, abilities,
            tables.ReadRange(0x02092E34, 8), tables.ReadRange(0x02092E3C, 8), 0xA1, log);    // FUN_020797E4, FUN_02079C30(0xA1)
        _cleared = true;                                                                     // task FUN_0215F430
    }

    /// <summary>One frame of the display task.</summary>
    public void Update()
    {
        if (_deck is null) return;
        if (_cleared)
        {
            _cleared = false;                                                                // FUN_0215F430
            _next = _deck.Nodes.Count > 0 ? 0 : -1;
            return;
        }
        if (_next < 0) return;                                                               // FUN_0215F73C
        var k = _deck.Nodes[_next];                                                          // FUN_0215F480
        var res = new ResourceManager(_assets);
        res.Mount("koma/koma.aar");
        var raw = res.Read(ComicDeckDisp.ArtPath(k.Node.Koma, _series));
        var bank = new DstxBank(raw);
        var n = k.Node;
        int col = n.X, row = n.Y, part = 0;
        for (int j = 0; j < 20; j++)
        {
            int p = n.Y * 5 + n.X + j;
            if (n.Shape.Cells[j] != 0 && p < 20 && _deck.At(p % 5, p / 5) == k)
            {
                if (!_used[p])
                {
                    _used[p] = true;
                    _cells.Add((bank, raw, part, col * 0x30 + ComicDeckDisp.OffsetX, row * 0x30 + ComicDeckDisp.OffsetY));
                }
                part++;
            }
            if (col < 4) col++;
            else { col = 0; row++; }
        }
        _next = _next + 1 < _deck.Nodes.Count ? _next + 1 : -1;
    }

    /// <summary>Draw the panels (a BG layer: colour 0 transparent). The widgets are BG sprite blocks like the battle's
    /// panels: jus_TagSPDB::vfunc_07 0x02040250 writes the block's map entries at the widget's tile position
    /// (<see cref="DstxBgBlock"/>).</summary>
    public void Draw(IScreen screen)
    {
        foreach (var (bank, raw, cell, ox, oy) in _cells)
        {
            if ((uint)cell >= (uint)bank.Blocks.Count) continue;
            DstxBgBlock.Draw(screen, bank, cell, DstxBgBlock.ReadEntry(raw, cell), ox, oy, bank.Texture.Palette);
        }
    }
}

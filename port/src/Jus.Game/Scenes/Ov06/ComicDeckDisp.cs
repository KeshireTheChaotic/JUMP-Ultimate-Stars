using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The koma panels of the battle deck screen: ComicDeckDisp.cpp. It is created by Battle_ComicDeckCreate (ov06
/// 0x02152110) as <c>ComicDeck_DispCreate(1, 0, 3, 0, 0)</c>, followed by <c>FUN_0207907C(disp, deck)</c> and
/// <c>FUN_0207903C(disp, 8, 0)</c>.
/// <para>What runs in the battle:</para>
/// <list type="bullet">
/// <item><b>ComicDeck_DispCreate</b> (main 0x02078CD4; work 0xD4 bytes).
///   <list type="bullet">
///   <item>Layer: param 1 = 1 → the bottom engine's BG layer FUN_0203B424(0), kept at +0x10.</item>
///   <item>The layer set-up branch (mode FUN_0203D0B4(1), …) runs only when ComicDeck manager +0x18E4 ≠ 0. That is
///   ComicDeckCreate's first argument (main 0x02075FBC stores it at +0x18E4), and the battle (ov06 0x0214CD20)
///   passes 0.</item>
///   <item>Node +0xC8 (FUN_02020D90) is placed at (+0xCC, +0xCE); FUN_0207903C makes that (8, 0).</item>
///   <item><c>deckmake/deckmake.aar</c> is mounted and released again without creating anything from it.</item>
///   <item><c>deckmake/cdeck_obj.aar</c> gives five 0x6F0000 OBJ widgets (FUN_02079CBC: hidden, DrawPrio 0x1F000,
///   children of node +0xC8). The 16 extra widgets at +0x78 need param 5 (+0xD1), which is 0 here.</item>
///   </list></item>
/// <item><b>FUN_02079094</b> (deck at +0): FUN_020797E4 places the cdeck_obj OBJs.
///   <list type="bullet">
///   <item>The two at +0x64/+0x68 depend on deck +0x5D6. No writer of +0x5D6 was found in any program, and the
///   deck object is cleared on creation, so they stay hidden.</item>
///   <item>The three seal OBJs need +0xD0 (param 4 = 0). The +0xD1 OBJs are not created.</item>
///   <item>So none of the cdeck_obj OBJs is ever visible in the battle, and they are not drawn here.</item>
///   </list></item>
/// <item><b>FUN_020790F0</b>, the panel build (called once directly by FUN_0207907C; the task then reverts to the
/// empty FUN_02078F84).
///   <list type="bullet">
///   <item>Mounts <c>koma/koma.aar</c>.</item>
///   <item>For each deck node in list order: the art <c>koma/&lt;series code&gt;_&lt;tens&gt;&lt;ones&gt;.dtx</c>. The code is
///   0x0209E840[record +4]; the digits are of record +5 (FUN_0200D12C by 10).</item>
///   <item>Then 20 steps over the page from the node's origin cell (+0xE). A step whose shape byte is non-zero and
///   whose page cell (deck +8 grid) is this node gets a widget at disp +0x14 + cell·4, if it has none yet.</item>
///   <item>That widget shows block cell n of the art (FUN_020796B8 sets BoundsIndex). n counts the node's matching
///   steps.</item>
///   <item>It is placed at (column·48 + 8, row·48) and detached from node +0xC8 (FUN_0202A5A4 on widget +0x50),
///   so the position is absolute.</item>
///   <item>The palette fix-up, for the first widget of an art (palette colour 0 &amp; 0x7FFF ≠ 0): colour 0 = 0,
///   colour 1 = 0x8000, and in the pixel data from byte 0x20 on, nibble values 0 and 1 swap. The art's green key
///   area therefore takes colour 1, and its black lines become transparent.</item>
///   <item>Every page cell still without a widget gets <c>koma/dt_20.dtx</c> cell 0. It is a child of node +0xC8 at
///   (column·48, row·48), so it lands at the same (column·48 + 8, row·48).</item>
///   </list></item>
/// <item><b>FUN_020796C8 / FUN_02079A0C</b> (<see cref="SetVisible"/>): show or hide the 20 cell widgets. FUN_02079A0C
/// touches only the cdeck_obj OBJs (+0x5D6 / +0xD0 / +0xD1), which are never visible here.</item>
/// </list>
/// The widgets on a BG layer are BG sprite parts: see <see cref="DstxBgBlock"/> for the placement rule.
/// <para>Supplied by BattleComicDeck (FUN_021527EC / FUN_02152974), not by this class:</para>
/// <list type="bullet">
/// <item>The CommonHSV tint (<see cref="CommonHsv"/>, CommonHSV_Create(panel, 8) on the widget of the node's first
/// part, only for kind ≠ 2), with the values (+0x4C, +0x50). +0x4C scales V and +0x50 scales S.</item>
/// <item>Palette colour 1, which FUN_02152974 writes each normal frame.</item>
/// </list>
/// Both are read when drawing, because the hardware shows the palette as it is after all of a frame's tasks.
/// </summary>
public sealed class ComicDeckDisp : IComicDeckPanels, IComicDeckPanelsVisibility
{
    /// <summary>FUN_0207903C(disp, 8, 0) from Battle_ComicDeckCreate: node +0xC8 position.</summary>
    public const int OffsetX = 8, OffsetY = 0;
    public const int CellSize = 0x30;

    /// <summary>One koma's art (all of a koma's cell widgets share the resource, so one palette).</summary>
    public sealed class Art
    {
        public required BattleDeckKoma Koma { get; init; }
        public required string Path { get; init; }
        public required DstxBank Bank { get; init; }
        public required byte[] Raw { get; init; }
        /// <summary>CommonHSV on the first-part widget (null for help koma, kind 2).</summary>
        public CommonHsv? Hsv { get; set; }
    }

    /// <summary>A cell widget (disp +0x14 + (column + row·5)·4).</summary>
    public readonly record struct Cell(Art? Koma, int BoundsIndex, int X, int Y);

    private readonly Cell?[] _cells = new Cell?[20];
    private readonly List<Art> _arts = [];
    private readonly DstxBank? _empty;
    private readonly byte[]? _emptyRaw;
    private readonly Func<BattleDeckKoma, (int Hsv4C, int Hsv50)>? _tint;
    private readonly Func<BattleDeckKoma, ushort>? _colour1;
    private readonly uint[] _scratch = new uint[256];
    private readonly int _originX;

    public BattleDeck Deck { get; }
    public IReadOnlyList<Art> Arts => _arts;
    /// <summary>The widget of page cell (column, row), or null.</summary>
    public Cell? At(int column, int row) => _cells[row * 5 + column];
    /// <summary>Visibility of the 20 cell widgets (FUN_020796C8); shown after the build.</summary>
    public bool Visible { get; private set; } = true;

    /// <param name="seriesCode">The series-code table arm9 0x0209E840 (<see cref="JusTables.SeriesCodes"/>).</param>
    /// <param name="tint">The CommonHSV values (+0x4C, +0x50) of a koma (BattleComicDeck's entry), per frame.</param>
    /// <param name="colour1">Palette colour 1 of a koma's art as BattleComicDeck writes it each normal frame; null
    /// leaves the 0x8000 from the build.</param>
    /// <param name="deckMake">ComicDeckCreate's first argument (manager +0x18E4).</param>
    /// <param name="originX">With it: x of the parent node +0xC8 (FUN_0207903C).</param>
    public ComicDeckDisp(IAssetSource assets, BattleDeck deck, Func<int, string?> seriesCode,
        Func<BattleDeckKoma, (int Hsv4C, int Hsv50)>? tint = null, Func<BattleDeckKoma, ushort>? colour1 = null,
        bool deckMake = false, int originX = 0)
    {
        Deck = deck;
        _originX = originX;
        _tint = tint;
        _colour1 = colour1;
        var res = new ResourceManager(assets);
        var koma = res.Mount("koma/koma.aar");
        foreach (var k in deck.Nodes) Build(res, k, seriesCode, deckMake);
        if (!deckMake)
        {
            _emptyRaw = res.Read("koma/dt_20.dtx");
            _empty = new DstxBank(_emptyRaw);
            for (int i = 0; i < 20; i++)
                _cells[i] ??= new Cell(null, 0, i % 5 * CellSize + OffsetX, i / 5 * CellSize + OffsetY);
        }
        res.Unmount(koma);
        // FUN_021527EC: CommonHSV_Create(widget of the first part, 8) for kind != 2 (the palette is shared by the koma's cells)
        foreach (var a in _arts)
            if (a.Koma.Kind != 2 && _cells[a.Koma.FirstRow * 5 + a.Koma.FirstColumn]?.Koma == a)
                a.Hsv = new CommonHsv(a.Bank.Texture.Palette555, a.Bank.Texture.Palette555.Length >> 4, 8);
    }

    /// <summary>The art file name of a koma record (FUN_020790F0).</summary>
    public static string ArtPath(KomaRecord r, Func<int, string?> seriesCode)
    {
        string code = seriesCode(r.Series) ?? throw new InvalidDataException($"series code {r.Series} missing (arm9 0x0209E840; re-run jus extract)");
        int ones = r.Number % 10, tens = r.Number / 10 % 10;
        return $"koma/{code}_{(char)('0' + tens)}{(char)('0' + ones)}.dtx";
    }

    private void Build(ResourceManager res, BattleDeckKoma k, Func<int, string?> seriesCode, bool deckMake)
    {
        var node = k.Node;
        string path = ArtPath(node.Koma, seriesCode);
        var raw = res.Read(path);
        var art = new Art { Koma = k, Path = path, Bank = new DstxBank(raw), Raw = raw };
        _arts.Add(art);
        int col = node.X, row = node.Y, part = 0;
        for (int j = 0; j < 20; j++)
        {
            int p = node.Y * 5 + node.X + j;
            if (node.Shape.Cells[j] != 0 && p < 20 && Deck.At(p % 5, p / 5) == k)
            {
                if (_cells[p] is null)
                {
                    // FUN_020790F0 branches on manager +0x18E4 (ComicDeckCreate's first arg).
                    // DeckMake passes 1 and positions its parent at (0, 0), leaving the palette intact.
                    if (!deckMake) FixPalette(art.Bank.Texture);
                    int x = col * CellSize + (deckMake ? _originX : OffsetX);
                    _cells[p] = new Cell(art, part, x, row * CellSize);
                }
                part++;
            }
            if (col < 4) col++;
            else { col = 0; row++; }
        }
    }

    /// <summary>The palette fix-up of FUN_020790F0 (0x02079300…0x020793F0).</summary>
    public static void FixPalette(DsigImage tex)
    {
        var pal = tex.Palette555;
        if ((pal[0] & 0x7FFF) == 0) return;
        pal[0] = 0;                                                    // FUN_020790D4(pal, 0, 0)
        pal[1] = 0x8000;                                               // FUN_020790D4(pal, 1, 0x8000)
        var t = tex.Tiles;
        for (int i = 0x20; i < t.Length; i++)
        {
            int v = t[i];
            if ((v & 0xF) == 0) v = (v & 0xF0) | 1;
            else if ((v & 0xF) == 1) v &= 0xF0;
            if (v >> 4 == 0) v = (v & 0xF) | 0x10;
            else if (v >> 4 == 1) v &= 0xF;
            t[i] = (byte)v;
        }
        tex.Refresh();
    }

    /// <summary>FUN_02078F84: the panel task after the build does nothing.</summary>
    public void Update() { }

    /// <summary>FUN_020796C8(disp, v) + FUN_02079A0C(disp, v).</summary>
    public void SetVisible(bool visible) => Visible = visible;

    /// <summary>The palette (BGR555) of an art as shown: the fixed-up palette, the CommonHSV tint, then colour 1.</summary>
    public ushort[] ShownPalette(Art a)
    {
        var pal = a.Bank.Texture.Palette555.ToArray();
        if (a.Hsv is not null && _tint is not null)
        {
            var (v, s) = _tint(a.Koma);
            a.Hsv.Apply(pal, v, s);
        }
        if (_colour1 is not null && pal.Length > 1) pal[1] = _colour1(a.Koma);
        return pal;
    }

    /// <summary>The panel layer (bottom BG0): colour 0 is transparent, so the caller clears to the backdrop first.</summary>
    public void Draw(IScreen screen) => Draw(screen, 0);

    /// <summary><see cref="Draw(IScreen)"/> with the layer's node (+0xC8, FUN_02079034) at y.</summary>
    public void Draw(IScreen screen, int y)
    {
        if (!Visible) return;
        foreach (var a in _arts)
        {
            var pal = ShownPalette(a);
            int n = Math.Min(pal.Length, _scratch.Length);
            for (int i = 0; i < n; i++) _scratch[i] = DsigImage.Bgr555(pal[i]);
            for (int p = 0; p < 20; p++)
                if (_cells[p] is { } c && c.Koma == a)
                    DstxBgBlock.Draw(screen, a.Bank, c.BoundsIndex, DstxBgBlock.ReadEntry(a.Raw, c.BoundsIndex), c.X, c.Y + y, _scratch.AsSpan(0, n));
        }
        if (_empty is null || _emptyRaw is null) return;
        for (int p = 0; p < 20; p++)
            if (_cells[p] is { Koma: null } c)
                DstxBgBlock.Draw(screen, _empty, 0, DstxBgBlock.ReadEntry(_emptyRaw, 0), c.X, c.Y + y, _empty.Texture.Palette);
    }
}

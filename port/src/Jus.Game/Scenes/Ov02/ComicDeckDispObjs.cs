using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// The cdeck_obj OBJs of ComicDeckDisp.cpp that the battle never shows (<see cref="ComicDeckDisp"/> covers the panels):
/// ComicDeck_DispCreate (main 0x02078CD4) with param 4 (+0xD0) and param 5 (+0xD1) set, as DeckCheck creates it
/// (<c>ComicDeck_DispCreate(1, 0, 3, 1, 1)</c>).
/// <list type="bullet">
/// <item>Bank 0x6F0000 from <c>deckmake/cdeck_obj.aar</c> (nested in <c>deckmake/deckmake.aar</c>), on the display of
/// param 1 (1 → 0x0203B3F4, the sub engine). Each OBJ is made by FUN_02079CBC: hidden, DrawPrio 0x1F000, position (0, 0),
/// a child of node +0xC8 (placed at (+0xCC, +0xCE) = (8, 0) by FUN_0207903C(disp, 8, 0)). Five at +0x64 always, sixteen
/// at +0x78 when +0xD1 is set.</item>
/// <item>FUN_02079C30(disp, p): DrawPrio p &lt;&lt; 12 on the five, (p − 1) &lt;&lt; 12 on the sixteen (DeckCheck passes 0x60).</item>
/// <item>FUN_020797E4 (from FUN_02079094) places them; FUN_02079D34(obj, m, x, y) = motion 0x6F0000 + m, position (x, y),
/// shown; FUN_02079DB0(obj, 0) = hidden.
///   <list type="bullet">
///   <item>+0x64/+0x68: deck +0x5D6 = 0 → hidden. No writer of +0x5D6 was found (see <see cref="ComicDeckDisp"/>), so
///   they are always hidden and not modelled.</item>
///   <item>+0x6C + i·4 (i = 0..2), when +0xD0 is set: deck +0x5D7 + i (x) = 0xFF → hidden; else motion i + 4 at
///   x·0x30 + 0x1C, y·0x30 + 0x1C for i = 0 (the leader seal) and x·0x30 + 0x10, y·0x30 + 8 for i = 1, 2 (asm
///   0x0207989C…0x020798E8), with y = deck +0x5DA + i. These cells are FUN_02077AA8's (<see cref="ComicDeck.LeaderCell"/>,
///   <see cref="ComicDeck.Seal20Cell"/>, <see cref="ComicDeck.Seal40Cell"/>).</item>
///   <item>+0x78 + n·4, when +0xD1 is set: for each node in list order (+0x558), its first-part cell (x, y) = +0xE nibbles +
///   (+0x43, +0x44); when FUN_02077584(deck, x, y) (FUN_020775A0 on the koma covering that cell: kind 2, and its
///   bin/ability.bin entry (0x0214BD80 +0x50, index = character) has type ≠ 2 or sub 3 / 5 / 6) and its direction
///   d = (+0xF &amp; 0xF) − 1 ≥ 0, the next OBJ gets motion d + 7 when FUN_020779CC finds a battle-koma target
///   (<see cref="BattleHelpKoma.Target"/>), else d + 0xB, at (x·0x30 + 0x18 + dx, y·0x30 + 0x18 + dy) with {s8 dx, s8 dy}
///   = 0x02092E3C[d] (asm 0x02079934…0x020799CC). The rest are hidden.</item>
///   </list></item>
/// </list>
/// A direction above 4 would read past the 4 entries of 0x02092E3C; such an arrow is logged and skipped (not seen in data).
/// </summary>
public sealed class ComicDeckDispObjs
{
    public const int Bank = 0x6F0000;
    public readonly record struct Obj(int Motion, int X, int Y, int DrawPrio);

    private readonly List<SpriteWidget> _widgets = [];
    private readonly List<Obj> _objs = [];

    /// <summary>The OBJs shown, with their motion (offset from 0x6F0000) and their position relative to node +0xC8.</summary>
    public IReadOnlyList<Obj> Shown => _objs;
    /// <summary>Node +0xC8 (FUN_0207903C).</summary>
    public Widget Node { get; } = new();

    // The port's extra motions share FUN_020797E4's object list, origin, priority and
    // FUN_02079D34 placement with the existing shoulder seals. Battle only needs the stamps.
    internal ComicDeckDispObjs(Stage stage, BattleDeck deck, int drawPrio)
    {
        Node.SetPixelPosition(ComicDeckDisp.OffsetX, ComicDeckDisp.OffsetY);
        stage.Add(Node);
        AddCombinations(deck, drawPrio, showCartridgeSeals: false);
    }

    private void AddCombinations(BattleDeck deck, int drawPrio, bool showCartridgeSeals)
    {
        if (!deck.Seals.Any) return;
        foreach (var k in deck.Nodes)
        {
            int slot = deck.Seals.FaceOf(k.Node);
            if (slot < 0) continue;
            bool stacked = showCartridgeSeals && (k.Node.Flags & 0x60) != 0;
            ShowShoulder(KomaSealArt.Bank, KomaSealArt.Motions, KomaSealArt.Badge - Bank + slot,
                k.FirstColumn, k.FirstRow, drawPrio, stacked);
        }
    }

    private void ShowShoulder(DstxBank bank, AlmtMotionSet motions, int motion, int x, int y, int prio, bool stacked = false) =>
        Show(bank, motions, motion, x * 0x30 + 0x10, y * 0x30 + 8 + (stacked ? 14 : 0), prio << 12);

    public ComicDeckDispObjs(IAssetSource assets, Stage stage, ComicDeck page, BattleDeck deck, BattleAbilityTable abilities,
        ReadOnlySpan<byte> targetOffsets, ReadOnlySpan<byte> arrowOffsets, int drawPrio, Action<string>? log = null)
    {
        Node.SetPixelPosition(ComicDeckDisp.OffsetX, ComicDeckDisp.OffsetY);       // FUN_0207903C(disp, 8, 0)
        stage.Add(Node);
        var res = new ResourceManager(assets);
        res.Mount("deckmake/deckmake.aar");                                         // ComicDeck_DispCreate
        res.Mount("deckmake/cdeck_obj.aar");
        var bank = new DstxBank(res.Read(Bank, (byte)'@'));
        var motions = new AlmtMotionSet(res.Read(Bank, (byte)'A'));

        // seals (+0x6C.., +0xD0)
        (int X, int Y)[] cells = [page.LeaderCell, page.Seal20Cell, page.Seal40Cell];
        for (int i = 0; i < 3; i++)
        {
            var (cx, cy) = cells[i];
            if (cx == 0xFF) continue;
            if (i == 0) Show(bank, motions, 4, cx * 0x30 + 0x1C, cy * 0x30 + 0x1C, drawPrio << 12);
            else ShowShoulder(bank, motions, i + 4, cx, cy, drawPrio);
        }
        AddCombinations(deck, drawPrio, showCartridgeSeals: true);

        // help arrows (+0x78.., +0xD1)
        foreach (var k in deck.Nodes)
        {
            var n = k.Node;
            int x = n.X + n.FirstPart.X, y = n.Y + n.FirstPart.Y;
            if (!HelpShown(deck.At(x, y), abilities)) continue;                      // FUN_02077584 → FUN_020775A0
            var target = BattleHelpKoma.Target(deck, k, targetOffsets);               // FUN_020779CC
            int d = (n.Flags & 0xF) - 1;
            if (d < 0) continue;
            if (d > 3) { log?.Invoke($"ComicDeckDisp: help direction {d + 1} is outside 0x02092E3C"); continue; }
            int m = target is not null ? d + 7 : d + 0xB;
            Show(bank, motions, m, x * 0x30 + 0x18 + (sbyte)arrowOffsets[d * 2], y * 0x30 + 0x18 + (sbyte)arrowOffsets[d * 2 + 1],
                (drawPrio - 1) << 12);
        }
    }

    /// <summary>FUN_020775A0 for the koma covering the cell.</summary>
    public static bool HelpShown(BattleDeckKoma? k, BattleAbilityTable abilities)
    {
        if (k is null || k.Kind != 2) return false;
        if (k.Character >= abilities.Count) return false;
        var (type, sub, _) = abilities[k.Character];
        return type != 2 || sub is 3 or 5 or 6;
    }

    private void Show(DstxBank bank, AlmtMotionSet motions, int m, int x, int y, int prio)
    {
        var w = Node.Add(new SpriteWidget(bank, motions, Bank + m) { DrawPrio = prio });      // FUN_02079D34
        w.SetPixelPosition(x, y);
        _widgets.Add(w);
        _objs.Add(new Obj(m, x, y, prio));
    }
}

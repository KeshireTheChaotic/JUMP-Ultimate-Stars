using Jus.Game.Assets;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov06;

/// <summary>The battle fields of one deck node (ComicDeck.cpp, 0x50 bytes; the page layout comes from
/// <see cref="DeckNode"/>). HP, rank and regeneration come from the battle data tables (FUN_02077C0C battle /
/// FUN_02077CB8 support, from the chr_b/chr_s data at 0x0214BD80 +0x40/+0x48), which are read elsewhere, so
/// the battle sets them.</summary>
public sealed class BattleDeckKoma(DeckNode node, int index)
{
    /// <summary>+0x3C bits: 1 in play (set with 0x100 by FUN_02077E70/FUN_02078110), 2 switch locked,
    /// 0x10 / 0x20 the pending-switch handshake (FUN_02076510), 0x100 current, 0x1000 knocked out
    /// (recovering), 0x2000 no recovery, 0x4000 no update (the names are ours, from their use).</summary>
    public const int FlagInPlay = 0x1, FlagLocked = 0x2, FlagPendingReady = 0x10, FlagPendingGo = 0x20,
        FlagCurrent = 0x100, FlagDown = 0x1000, FlagNoRecover = 0x2000, FlagFrozen = 0x4000;

    public DeckNode Node => node;
    /// <summary>+0x40: 0 battle, 1 support, 2 help.</summary>
    public int Kind => node.Kind;
    /// <summary>+0x41.</summary>
    public int Character => node.Koma.Character;
    /// <summary>+0x42: the per-kind index (FUN_02076E38 → 0x0209F528[kind]: battle counter +0x5E3, support
    /// counter +0x5E4, help 0).</summary>
    public int Index => index;
    /// <summary>The page cell of the koma's first part (+0xE nibbles + +0x43/+0x44).</summary>
    public int FirstColumn => node.X + node.FirstPart.X;
    public int FirstRow => node.Y + node.FirstPart.Y;
    /// <summary>FUN_02078CB8: koma +0xB high nibble ≠ 3 (picks the "_b" window icon, 0x5F2000).</summary>
    public bool AltIcon => node.Koma.HighNibble != 3;
    /// <summary>+0x13, the koma's type (power, knowledge, laughter: the window's sprite 0x5F001A + type, the affinities, what a KO drops,
    /// a mission's condition): the koma's own when it has one (<see cref="AltIcon"/>, FUN_02076E38), else the character's.</summary>
    public int Class => AltIcon ? node.Koma.HighNibble : CharacterClass;
    /// <summary>chr_b +0 (FUN_02077C0C) or the support data's +0 (FUN_02077CB8).</summary>
    public int CharacterClass { get; set; }

    /// <summary>+0x16 / +0x18 (s16).</summary>
    public int MaxHp { get; set; }
    public int Hp { get; set; }
    public int Flags { get; set; }
    /// <summary>+0x49: HP regained per frame while benched (FUN_02077D40); +0x4A per frame while in play
    /// after request 0xC; +0x4B/+0x4C (s8) gauge added then.</summary>
    public int Regen { get; set; }
    public int RegenInPlay { get; set; }
    public int GaugeInPlayA { get; set; }
    public int GaugeInPlayB { get; set; }
    /// <summary>Support koma: bytes +2/+3 of its support-data entry (0x0214BD80 +0x48, char·0x14 + (type−1)·8),
    /// passed with request 7 (FUN_02078110).</summary>
    public int SupportArg0 { get; set; }
    public int SupportArg1 { get; set; }
}

/// <summary>The deck's callback (deck +0x5E8 with +0x5EC; in battle FUN_021574CC). Codes seen in the deck
/// code: 1 switched to koma (index, 1 when its HP is higher than the old one's), 2 may switch to koma
/// (non-zero = refused), 4 re-selected / queued koma (index), 7 call support (index, arg0, arg1), 8 may call
/// support (non-zero = refused), 0xB not enough gauge, 0xC in-play update allowed. Code names are ours.</summary>
public interface IBattleDeckHook
{
    int Request(BattleDeck deck, int code, BattleDeckKoma? koma, int a, int b);
}

/// <summary>
/// One player's deck in battle: the touch → koma switch logic of the main-module deck object
/// (ComicDeck.cpp). Translated:
/// <list type="bullet">
/// <item>FUN_02076510 (the comic deck manager's per-frame pass, one deck, the normal branch):
/// pending-switch handshake, queued touch retry (+0x578), touch-down edge on the 5×4 page (cells of 48 px from
/// x = 8; koma = page grid +8), cooldown +0x5FA, hand cursor +0x5F7..+0x5F9, then the per-node update.</item>
/// <item>Handlers 0x0209F510[kind]: battle FUN_02077E70, support FUN_02078110 (check FUN_02078038, cost
/// FUN_0207834C), help 0x020781BC (always refused).</item>
/// <item>FUN_02078A70 (cancel pending), FUN_02077BB4 (seal shortcut → virtual touch), the chara task's input
/// copy (FUN_02156DDC: chara +0x74/+0x75/+0x76 → deck +0x5F5/+0x5F6/+0x5F3; input bit 0x4000 → shortcut 1,
/// else 0x8000 → shortcut 2).</item>
/// <item>Per-node update 0x0209F51C[kind]: battle FUN_02077D40 (regeneration, KO recovery); the others are
/// empty (0x02077E6C). Gauge: FUN_020781E4 (add), FUN_0207830C / FUN_02078328 (level −/+).</item>
/// </list>
/// The "choice" branch of FUN_02076510 (deck +0x5FB ≠ 0, started by FUN_02078A04 from the support note command 0, ended
/// by FUN_02078A30): a touch on a screen quadrant (table 0x0209F534) or, when the timer runs out, the MT19937 picks another
/// player, passed to the callback as code 10 (<see cref="ChoiceStep"/>; translated 2026-11-30).
/// </summary>
public sealed class BattleDeck
{
    private readonly BattleDeckKoma?[] _grid = new BattleDeckKoma?[ComicDeck.Columns * ComicDeck.Rows];
    private readonly List<BattleDeckKoma> _nodes = [];
    private readonly (int X, int Y)[] _shortcut = new (int, int)[3];

    public IBattleDeckHook? Hook { get; set; }
    public KomaSeals Seals { get; }

    public BattleDeckKoma? SealTarget(int face)
    {
        int id = Seals[face];
        if (id >= 0)
            foreach (var k in _nodes)
                if (k.Kind is 0 or 1 && k.Node.Koma.Id == id) return k;
        return null;
    }
    /// <summary>The deck's koma in list order (+0x558).</summary>
    public IReadOnlyList<BattleDeckKoma> Nodes => _nodes;
    public IEnumerable<BattleDeckKoma> BattleKoma => _nodes.Where(n => n.Kind == 0);

    /// <summary>+0x56C current battle koma, +0x570 active support, +0x574 pending switch, +0x578 queued touch.</summary>
    public BattleDeckKoma? Current { get; set; }
    public BattleDeckKoma? Support { get; set; }
    public BattleDeckKoma? Pending { get; set; }
    public BattleDeckKoma? Queued { get; set; }

    /// <summary>+0x5C8 gauge (0..0x63FF), +0x5CC level limit, +0x5CD level, +0x5CE infinite, +0x5CF free.</summary>
    public int Gauge { get; set; }
    public int GaugeLevelMax { get; set; }
    public int GaugeLevel { get; set; }
    public bool GaugeInfinite { get; set; }
    public bool GaugeFree { get; set; }
    /// <summary>+0x5D0: one bit per battle-koma index already switched through the handshake.</summary>
    public int Mask { get; set; }

    /// <summary>+0x5F3 touch down, +0x5F4 previous, +0x5F5 x, +0x5F6 y (bytes).</summary>
    public bool TouchDown { get; set; }
    public bool TouchPrevious { get; set; }
    public int TouchX { get; set; }
    public int TouchY { get; set; }
    /// <summary>+0x5F7 hand cursor (0 hidden, 1 shown), +0x5F8 / +0x5F9 its cell centre.</summary>
    public int Hand { get; set; }
    public int HandX { get; set; }
    public int HandY { get; set; }
    /// <summary>+0x5FA frames before touches count again.</summary>
    public int Cooldown { get; set; }
    /// <summary>+0x5FB: the choice mode (while set, <see cref="ChoiceStep"/> replaces the normal pass).</summary>
    public bool ChoiceMode { get; set; }
    /// <summary>Comic deck manager +0x1912 (set by FUN_0214DA44 when the HUD comes on): node updates run and
    /// support koma may be called.</summary>
    public bool BattleRunning { get; set; }

    /// <summary>Builds the deck object as FUN_020769CC does (through <see cref="ComicDeck.Load"/>), assigns the
    /// per-kind indices and makes the first battle koma current (FUN_02077E70 with the load-time callback
    /// FUN_02076984, which accepts everything: +0x56C = node, +0x3C |= 0x101).</summary>
    public BattleDeck(ComicDeck page)
    {
        Seals = page.Seals;
        int battle = 0, support = 0;
        foreach (var n in page.Placed)
        {
            int index = n.Kind switch { 0 => battle++, 1 => support++, _ => 0 };
            _nodes.Add(new BattleDeckKoma(n, index));
        }
        for (int y = 0; y < ComicDeck.Rows; y++)
            for (int x = 0; x < ComicDeck.Columns; x++)
                if (page.At(x, y) is { } dn) _grid[y * ComicDeck.Columns + x] = _nodes.First(k => k.Node == dn);
        _shortcut[0] = page.LeaderCell;
        _shortcut[1] = page.Seal20Cell;
        _shortcut[2] = page.Seal40Cell;
        CountKoma();                                                             // FUN_020769CC → FUN_02077610
        if (_nodes.FirstOrDefault(k => k.Kind == 0) is { } first)
        {
            first.Flags |= BattleDeckKoma.FlagInPlay | BattleDeckKoma.FlagCurrent;
            Current = first;
        }
    }

    /// <summary>+0x5DD list nodes, +0x5DE nodes with koma +0xB low nibble 1 (node +0x12), +0x5DF nodes whose low nibble
    /// is neither 2 nor 3, +0x5E0 / +0x5E1 / +0x5E2 battle / support / help koma (FUN_02077610).</summary>
    public int ListCount { get; private set; }
    public int Nibble1Count { get; private set; }
    public int Nibble01Count { get; private set; }
    public int BattleCount { get; private set; }
    public int SupportCount { get; private set; }
    public int HelpCount { get; private set; }

    /// <summary>FUN_02077610 (called by the deck build FUN_020769CC and the deck edits): every node whose koma +0xB low
    /// nibble is not 3 and whose kind is not 2 raises the gauge level limit +0x5CC by 1, a battle koma by 1 more (each
    /// step capped at 0x10); then the counts above. Without the limit, FUN_020781E4 zeroes the gauge after every add
    /// (limit ≤ level), so the special gauge could never fill.</summary>
    private void CountKoma()
    {
        GaugeLevelMax = 0;
        ListCount = Nibble1Count = Nibble01Count = BattleCount = SupportCount = HelpCount = 0;
        foreach (var k in _nodes)
        {
            ListCount++;
            int low = k.Node.Koma.LowNibble;
            if (low != 3 && k.Kind != 2)
            {
                GaugeLevelMax = Math.Min(GaugeLevelMax + 1, 0x10);
                if (k.Kind == 0) GaugeLevelMax = Math.Min(GaugeLevelMax + 1, 0x10);
            }
            if (low != 2 && low != 3) Nibble01Count++;
            switch (k.Kind)
            {
                case 0: BattleCount++; break;
                case 1: SupportCount++; break;
                case 2: HelpCount++; break;
            }
            if (low == 1) Nibble1Count++;
        }
    }

    public static BattleDeck Load(IAssetSource assets, byte[] deckRecord)
    {
        var page = new ComicDeck(KomaTable.Load(assets), KomaShapes.Load(assets));
        page.Load(deckRecord);
        return new BattleDeck(page);
    }

    /// <summary>The koma covering page cell (column, row) (deck +8 + (row·5 + column)·4).</summary>
    public BattleDeckKoma? At(int column, int row) =>
        column is >= 0 and < ComicDeck.Columns && row is >= 0 and < ComicDeck.Rows ? _grid[row * ComicDeck.Columns + column] : null;

    private int Request(int code, BattleDeckKoma? koma = null, int a = 0, int b = 0) => Hook?.Request(this, code, koma, a, b) ?? 0;

    /// <summary>The input part of the chara task FUN_02156DDC (unless the chara is in state 0x1B): touch
    /// state from the controller (chara +0x76 down, +0x74 x, +0x75 y), then the seal shortcuts by input bits
    /// 0x4000 (shortcut 1) / 0x8000 (shortcut 2).</summary>
    public void ApplyInput(bool down, int x, int y, int inputBits = 0)
    {
        TouchDown = down;
        TouchX = x & 0xFF;
        TouchY = y & 0xFF;
        if ((inputBits & 0x4000) != 0) Shortcut(1);
        else if ((inputBits & 0x8000) != 0) Shortcut(2);
    }

    /// <summary>FUN_02077BB4: a virtual touch on seal cell <paramref name="i"/> (x = column·48 + 8, y =
    /// row·48); false when that seal is not on the page (0xFF).</summary>
    public bool Shortcut(int i)
    {
        var (x, y) = _shortcut[i];
        if ((sbyte)x == -1) return false;
        TouchDown = true;
        TouchX = (x * 0x30 + 8) & 0xFF;
        TouchY = (y * 0x30) & 0xFF;
        return true;
    }

    /// <summary>FUN_02076510 for this deck: one frame.</summary>
    public void Step()
    {
        if (ChoiceMode) { ChoiceStep(); return; }                 // 0x02076538…0x02076690, then the next deck
        bool handled = false;
        if (Pending is not null && Current is { } cur && (cur.Flags & BattleDeckKoma.FlagPendingGo) != 0)
        {
            cur.Flags &= ~BattleDeckKoma.FlagPendingReady;
            cur.Flags &= ~BattleDeckKoma.FlagLocked;
            var pending = Pending;
            if (SwitchBattle(pending) == 0)
            {
                Mask |= 1 << pending.Index;
                Current!.Flags |= BattleDeckKoma.FlagPendingReady;   // +0x56C is re-read: the new current koma
                Current.Flags &= ~BattleDeckKoma.FlagPendingGo;
                Pending = null;
            }
            else CancelPending();
            handled = true;
            Current!.Flags |= BattleDeckKoma.FlagLocked;
        }
        if (!handled && !RetryQueued())
        {
            BattleDeckKoma? target = null;
            if (Cooldown == 0)
            {
                if (TouchDown && !TouchPrevious)
                {
                    int x = TouchX - 8;
                    if (x >= 0 && x < 0xF0) target = At(x / 0x30, TouchY / 0x30);
                }
                TouchPrevious = TouchDown;
            }
            else Cooldown--;
            if (target is not null && Touch(target) != 0)
            {
                // refused: show the hand on the koma's first cell; a living battle koma that is not current
                // is queued and retried every frame
                Hand = 1;
                HandX = target.FirstColumn * 0x30 + 0x18;
                HandY = target.FirstRow * 0x30 + 0x18;
                if (target.Kind == 0 && (target.Flags & BattleDeckKoma.FlagDown) == 0 && Current != target) Queued = target;
            }
            if (!TouchDown) Hand = 0;
        }
        if (BattleRunning)
            foreach (var n in _nodes)
                if (n.Kind == 0) UpdateBattleKoma(n);              // 0x0209F51C: kinds 1/2 are empty
    }

    /// <summary>+0x5F0: the deck's player (Battle_CharaCreate 0x02156A38 stores its player argument).</summary>
    public int Player { get; set; }
    /// <summary>Comic deck manager +0x1911: the player count (ComicDeckCreate 0x02075FBC's second argument, battle +0x158).</summary>
    public int PlayerCount { get; set; }
    /// <summary>+0x5F1 (s8): the player picked by touch in the choice mode (−1 none).</summary>
    public sbyte Choice { get; set; } = -1;
    /// <summary>+0x5FC (s16): the choice mode's frames left before a random pick.</summary>
    public short ChoiceTimer { get; set; }
    /// <summary>The words at 0x0209F534 FUN_02076510 indexes with a touch: [(x &gt;&gt; 7)·2 + y / 0x60] (2 × 2 s32 = the
    /// screen quadrants → player 0 / 2 / 1 / 3, then 0x0209F544 for a row of 2); null without the JUS table (touches then
    /// pick nothing, only the timer does).</summary>
    public int[]? ChoiceTable { get; set; }
    /// <summary>FUN_02031070(*(0x020A0DA8) + 4): the game's MT19937.</summary>
    public Func<uint>? Random { get; set; }

    /// <summary>FUN_02078A04(deck, frames) (support note command 0, FUN_0215807C): +0x5FB = 1, +0x5FC = frames, +0x5FA = 8,
    /// +0x5F1 = −1, then the tail call FUN_02078A70 (<see cref="CancelPending"/>).</summary>
    public void StartChoice(short frames)
    {
        ChoiceMode = true;
        ChoiceTimer = frames;
        Cooldown = 8;
        Choice = -1;
        CancelPending();
    }

    /// <summary>FUN_02078A30: +0x5FB = 0, +0x5FA = 8. Its only callers are FUN_02156FA4 (a veneer, literal 0x02156FB0) and
    /// FUN_02156FB4, both from Battle_Add's sudden-death start (BattleScene.SuddenDeath.cs).</summary>
    public void EndChoice()
    {
        ChoiceMode = false;
        Cooldown = 8;
    }

    /// <summary>
    /// The choice branch of FUN_02076510 (deck +0x5FB ≠ 0, asm 0x02076538…0x02076690):
    /// <list type="bullet">
    /// <item>+0x5FA ≠ 0: it counts down, no pick.</item>
    /// <item>Else a new touch (+0x5F3 set, +0x5F4 clear) reads the quadrant word [(x &gt;&gt; 7)·2 + y / 0x60] (FUN_0200D12C);
    /// the deck's own player (+0x5F0) or a value ≥ the player count (manager +0x1911) gives −1, anything else becomes
    /// +0x5F1. While touching (or with +0x5F1 = −1) +0x5F4 = +0x5F3 and there is no pick; on the release the pick is
    /// +0x5F1.</item>
    /// <item>Then +0x5FC − 1; below 0 the pick is FUN_02031070() % count (FUN_0200D338), + 1 when it is the own player, 0
    /// when that reaches the count — replacing a touch pick of the same frame.</item>
    /// <item>A pick ends the mode (+0x5FC = 0, +0x5FB = 0) and calls the deck callback with code 10 and the player
    /// (<c>blx r5</c> at 0x0207668C: r3 = the pick, both stack arguments 0).</item>
    /// </list>
    /// No node updates run in this mode (the branch goes straight to the next deck, 0x020768E4).
    /// </summary>
    private void ChoiceStep()
    {
        int pick;
        if (Cooldown != 0)
        {
            Cooldown--;
            pick = -1;
        }
        else
        {
            if (TouchDown && !TouchPrevious && ChoiceTable is { Length: >= 5 } t)
            {
                int row = (TouchY & 0xFF) / 0x60;                                   // FUN_0200D12C (u8, positive)
                int v = t[((TouchX & 0xFF) >> 7) * 2 + row];
                if (v == (sbyte)Player) v = -1;
                if (v >= (sbyte)PlayerCount) v = -1;
                if (v != -1) Choice = (sbyte)v;
            }
            if (TouchDown || (pick = Choice) == -1)
            {
                TouchPrevious = TouchDown;
                pick = -1;
            }
        }
        ChoiceTimer--;
        if (ChoiceTimer < 0)
        {
            int n = (sbyte)PlayerCount;
            uint r = Random?.Invoke() ?? 0;
            pick = n == 0 ? 0 : (int)(r % (uint)n);                                // FUN_0200D338 (unsigned remainder; the count is ≥ 1 in battle)
            if (pick == (sbyte)Player) pick++;
            if (pick >= n) pick = 0;
        }
        if (pick == -1) return;
        ChoiceTimer = 0;
        ChoiceMode = false;
        Request(10, null, pick, 0);
    }

    /// <summary>The queued-touch part of FUN_02076510; true when it consumed the frame.</summary>
    private bool RetryQueued()
    {
        if (Queued is not { } q) return false;
        if ((q.Flags & BattleDeckKoma.FlagDown) != 0) { Queued = null; return false; }
        if (SwitchBattle(q) != 0) return false;
        Queued = null;
        return true;
    }

    /// <summary>0x0209F510[kind]: 0 = accepted, non-zero = refused.</summary>
    public int Touch(BattleDeckKoma koma) => koma.Kind switch
    {
        0 => SwitchBattle(koma),
        1 => CallSupport(koma),
        _ => 1,                                                    // 0x020781BC
    };

    /// <summary>FUN_02077E70: make a battle koma current.</summary>
    public int SwitchBattle(BattleDeckKoma koma)
    {
        if ((koma.Flags & BattleDeckKoma.FlagDown) != 0) return 1;
        var cur = Current;
        if (cur is not null)
        {
            bool pending = false;
            if ((cur.Flags & BattleDeckKoma.FlagPendingReady) != 0 && Pending is null && Request(2, koma) == 0)
            {
                if (cur == koma || (Mask & 1 << koma.Index) != 0) CancelPending();
                else
                {
                    Pending = koma;
                    Request(4, koma, koma.Index);
                    pending = true;
                }
            }
            if (pending) return 0;
            if ((Current!.Flags & BattleDeckKoma.FlagLocked) != 0) return 1;
            cur = Current;
        }
        if (cur == koma) Request(4, koma, koma.Index);
        else
        {
            if (Request(2, koma) != 0) return 1;
            int higher = 0;
            if (Current is { } old)
            {
                old.Flags &= ~(BattleDeckKoma.FlagInPlay | BattleDeckKoma.FlagPendingReady | BattleDeckKoma.FlagPendingGo | BattleDeckKoma.FlagCurrent);
                if (old.Hp < koma.Hp) higher = 1;
            }
            koma.Flags |= BattleDeckKoma.FlagInPlay | BattleDeckKoma.FlagCurrent;
            Current = koma;
            Request(1, koma, koma.Index, higher);
        }
        return 0;
    }

    /// <summary>FUN_02078110: call a support koma.</summary>
    public int CallSupport(BattleDeckKoma koma)
    {
        if (SupportRefused(koma)) return 1;
        if (!PaySupport()) return 1;
        Request(7, koma, koma.SupportArg0, koma.SupportArg1);
        koma.Flags |= BattleDeckKoma.FlagInPlay | BattleDeckKoma.FlagCurrent;
        Support = koma;
        return 0;
    }

    /// <summary>FUN_02078038: true when the support koma may not be called now.</summary>
    public bool SupportRefused(BattleDeckKoma koma) => CheckSupport(koma) != SupportState.Ready;

    // Keep the original check order and single request 8 (FUN_021574CC). The HUD
    // can now distinguish a missing gauge level from a refused input.
    internal SupportState CheckSupport(BattleDeckKoma koma)
    {
        if (!BattleRunning || (koma.Flags & BattleDeckKoma.FlagDown) != 0) return SupportState.Blocked;
        if (Support == koma) return SupportState.Active;
        if (Request(8, koma) != 0 || Support is not null) return SupportState.Blocked;
        return GaugeInfinite || GaugeFree || GaugeLevel >= 1 ? SupportState.Ready : SupportState.Charging; // FUN_020782F4
    }

    /// <summary>FUN_0207834C(deck, 1): pay one gauge level (free with +0x5CE/+0x5CF); request 0xB when short.</summary>
    private bool PaySupport()
    {
        if (GaugeInfinite || GaugeFree) return true;
        if (TakeLevels(1)) return true;
        Request(0xB);
        return false;
    }

    /// <summary>FUN_02077178(deck, koma, slots): partner links of a battle koma. For each page cell the koma covers and
    /// each of the four neighbour offsets (0x02092E34, {s8 dx, s8 dy}), a koma on that cell (not this one) whose
    /// record +2 (person) equals a still unmatched partner id of the character (chr_b +8 / +0xA / +0xC) fills that
    /// partner slot. Returns how many slots were filled (0 for non-battle koma).</summary>
    public int PartnerLinks(BattleDeckKoma koma, ReadOnlySpan<byte> chrBRecord, ReadOnlySpan<byte> offsets)
    {
        if (koma.Kind != 0) return 0;
        Span<int> partner = [BitConverter.ToInt16(chrBRecord[8..]), BitConverter.ToInt16(chrBRecord[10..]), BitConverter.ToInt16(chrBRecord[12..])];
        Span<bool> filled = stackalloc bool[3];
        int n = 0;
        for (int row = 0; row < ComicDeck.Rows; row++)
            for (int col = 0; col < ComicDeck.Columns; col++)
            {
                if (_grid[row * ComicDeck.Columns + col] != koma) continue;              // a cell of this koma's shape
                for (int d = 0; d < 4; d++)
                {
                    int x = col + (sbyte)offsets[d * 2], y = row + (sbyte)offsets[d * 2 + 1];
                    if (At(x, y) is not { } other || other == koma) continue;
                    for (int s = 0; s < 3; s++)
                        if (!filled[s] && (short)other.Node.Koma.Person == partner[s]) { filled[s] = true; n++; }
                }
            }
        return n;
    }

    /// <summary>The HP part of the deck creation FUN_020769CC: FUN_020772E4 sets each battle koma's max HP +0x16 and
    /// HP +0x18 to (chr_b +0x10 + 4·(type − 3) + 8·links) &lt;&lt; 6, capped at 0x4000, where links =
    /// <see cref="PartnerLinks"/> + 1 with the leader seal (+0xF bit 0x10); then FUN_02077768 applies the
    /// character's HP abilities (0x0209F544 sub 3, FUN_02077974: +param·0x40, max 0x4000, see
    /// <see cref="BattleCharaParams.HpAbilityAdds"/>).</summary>
    public void InitBattleHp(BattleChrBTable chrB, Func<BattleDeckKoma, BattleCharaParams?> prm, ReadOnlySpan<byte> offsets)
    {
        foreach (var k in _nodes)
        {
            if (k.Kind != 0) continue;
            var r = chrB.Record(k.Character);
            int links = PartnerLinks(k, r, offsets);
            if ((k.Node.Flags & 0x10) != 0) links++;
            int hp = (int)((uint)(r[0x10 + (k.Node.Koma.ShapeGroup - 3) * 4] + links * 8) * 0x400000) >> 0x10;
            if (hp > 0x4000) hp = 0x4000;
            if (prm(k) is { } p)
                foreach (int add in p.HpAbilityAdds) hp = Math.Min((int)(short)(hp + add * 0x40), 0x4000);
            k.MaxHp = k.Hp = (short)hp;
            k.CharacterClass = r[0];                                             // FUN_02077C0C
        }
    }

    /// <summary>The rest of the deck creation FUN_020769CC: FUN_02077C0C's +0x49 for each battle koma (chr_b, see
    /// <see cref="BattleCharaParams.Entry49"/>), FUN_02077768 — every node's +0x4A / +0x4B / +0x4C cleared, then each battle
    /// koma's own type-2 abilities (sub 4: +0x5CC + 1, max 0x10, FUN_020779A4; sub 5 / 6 / 7: +0x4A / +0x4B / +0x4C), then
    /// the help koma (<see cref="BattleHelpEffects"/>: subs 5 / 6 on their target, sub 4 on the deck, sub 7 on the help node,
    /// whose per-node update 0x02077E6C reads nothing) — and last the gauge level +0x5CD = min(0x10, +0x5CC). Battle_Add
    /// 0x0214CD20 builds every deck this way, and nothing else writes +0x5CD before the battle starts.</summary>
    public void InitAbilityEntries(Func<BattleDeckKoma, BattleCharaParams?> prm, BattleHelpEffects? help)
    {
        foreach (var k in _nodes)
        {
            k.RegenInPlay = k.GaugeInPlayA = k.GaugeInPlayB = 0;
            if (k.Kind != 0 || prm(k) is not { } p) continue;
            k.Regen = p.Entry49;
            k.RegenInPlay = p.Entry4A;                                           // u8 (FUN_02077D40 reads a byte)
            k.GaugeInPlayA = (sbyte)p.Entry4B;                                   // s8
            k.GaugeInPlayB = (sbyte)p.Entry4C;
            for (int i = 0; i < p.LimitAdds; i++) GaugeLevelMax = Math.Min(GaugeLevelMax + 1, 0x10);
        }
        if (help is not null)
        {
            foreach (var (t, v) in help.Entry4A) t.RegenInPlay = v;
            foreach (var (t, v) in help.Entry4B) t.GaugeInPlayA = (sbyte)v;
            foreach (var (h, v) in help.Entry4C) h.GaugeInPlayB = (sbyte)v;
            for (int i = 0; i < help.LimitAdds; i++) GaugeLevelMax = Math.Min(GaugeLevelMax + 1, 0x10);
        }
        GaugeLevel = Math.Min(0x10, GaugeLevelMax);
    }

    /// <summary>FUN_02078660(deck, doSwitch, notCurrent): the first battle koma (+0x40 == 0) in list order that is not
    /// down (+0x3C bit 0x1000). Without <paramref name="doSwitch"/> it only reports whether one exists. With it, a
    /// koma other than the current one (or any, unless <paramref name="notCurrent"/>) becomes current: the old
    /// current's +0x3C &amp;= 0xFFFFF000, the new one |= 0x101, then the callback (code 1, its index, 0).</summary>
    public bool NextBattleKoma(bool doSwitch, bool notCurrent)
    {
        foreach (var k in _nodes)
        {
            if (k.Kind != 0 || (k.Flags & BattleDeckKoma.FlagDown) != 0) continue;
            if (!doSwitch) return true;
            if (notCurrent && k == Current) continue;
            if (Current is { } c) c.Flags &= unchecked((int)0xFFFFF000);
            k.Flags |= BattleDeckKoma.FlagInPlay | BattleDeckKoma.FlagCurrent;
            Current = k;
            Request(1, k, k.Index, 0);
            return true;
        }
        return false;
    }

    /// <summary>FUN_02078564(deck, noRecover): the current koma is down (+0x3C |= 0x1000, and 0x2000 when
    /// <paramref name="noRecover"/>).</summary>
    public void MarkCurrentDown(bool noRecover)
    {
        if (Current is not { } c) return;
        c.Flags |= BattleDeckKoma.FlagDown;
        if (noRecover) c.Flags |= BattleDeckKoma.FlagNoRecover;
    }

    /// <summary>FUN_0207858C: every koma is down (the player is out).</summary>
    public void MarkAllDown()
    {
        foreach (var k in _nodes) k.Flags |= BattleDeckKoma.FlagDown;
    }

    /// <summary>FUN_0207871C(deck, keepLeader) (Battle_Add's sudden-death start, rules 3 / 7, 0x0214D89A / 0x0214D8B4): every
    /// battle koma (+0x40 = 0) is down and frozen (+0x3C |= 0x5000) with HP +0x18 = 0, except — with
    /// <paramref name="keepLeader"/> — the leader-sealed one (+0xF bit 0x10): down bit cleared, 0x4000 set, HP = max HP +0x16 / 2
    /// (truncating toward zero: add the sign bit, asr 1). Then level +0x5CD = 0, gauge +0x5C8 = 0, queued touch +0x578 = 0.</summary>
    public void SuddenDeathReset(bool keepLeader)
    {
        foreach (var k in _nodes)
        {
            if (k.Kind != 0) continue;
            if ((k.Node.Flags & 0x10) == 0 || !keepLeader)
            {
                k.Flags |= BattleDeckKoma.FlagDown | BattleDeckKoma.FlagFrozen;
                k.Hp = 0;
            }
            else
            {
                k.Flags = (k.Flags & ~BattleDeckKoma.FlagDown) | BattleDeckKoma.FlagFrozen;
                k.Hp = (short)(k.MaxHp / 2);
            }
        }
        GaugeLevel = 0;
        Gauge = 0;
        Queued = null;
    }

    /// <summary>FUN_020785B8(deck, divisor): in list order up to the first koma with +0x3C bit 0x2000, clear the down
    /// bit and set battle koma HP to max·100 / <paramref name="divisor"/> (FUN_0200D12C, truncating; the KO wait
    /// state passes 100 = full HP).</summary>
    public void Refill(int divisor)
    {
        foreach (var k in _nodes)
        {
            if ((k.Flags & BattleDeckKoma.FlagNoRecover) != 0) return;
            k.Flags &= ~BattleDeckKoma.FlagDown;
            if (k.Kind == 0) k.Hp = (short)(k.MaxHp * 100 / divisor);
        }
    }

    /// <summary>FUN_020784B8(deck, n): raise the current koma's max HP +0x16 by n, up to 0x4000; false when it is
    /// already 0x4000 or more.</summary>
    public bool RaiseMaxHp(int n)
    {
        if (Current is not { } c || c.MaxHp > 0x3FFF) return false;
        c.MaxHp = Math.Min(c.MaxHp + n, 0x4000);
        return true;
    }

    /// <summary>FUN_020783DC: the HP of every battle koma that is not in play changes by <paramref name="delta"/> (FUN_02078488).</summary>
    public void HealBenched(int delta)
    {
        foreach (var k in _nodes)
            if (k.Kind == 0 && (k.Flags & BattleDeckKoma.FlagInPlay) == 0) k.Hp = Math.Min(Math.Max(0, k.Hp + delta), k.MaxHp);
    }

    /// <summary>FUN_02078618: the battle koma that are down get up, but for the one in play and those with +0x3C bit 0x2000 or
    /// 0x4000.</summary>
    public void BenchedUp()
    {
        foreach (var k in _nodes)
            if (k.Kind == 0 && (k.Flags & (0x6000 | BattleDeckKoma.FlagInPlay)) == 0) k.Flags &= ~BattleDeckKoma.FlagDown;
    }

    /// <summary>FUN_02078A70.</summary>
    public void CancelPending()
    {
        Mask = 0;
        if (Current is { } c) c.Flags &= ~(BattleDeckKoma.FlagPendingReady | BattleDeckKoma.FlagPendingGo);
        Pending = null;
    }

    /// <summary>FUN_0207830C.</summary>
    public bool TakeLevels(int n)
    {
        int v = (sbyte)GaugeLevel - n;
        if (v >= 0) GaugeLevel = v;
        return v >= 0;
    }

    /// <summary>FUN_02078328.</summary>
    public bool AddLevels(int n)
    {
        int v = (sbyte)GaugeLevel + n;
        bool ok = v <= (sbyte)GaugeLevelMax;
        if (ok) GaugeLevel = v;
        return ok;
    }

    /// <summary>FUN_020781E4: add to the gauge (0x6400 per level).</summary>
    public void AddGauge(int n)
    {
        if (n >= 0)
        {
            Gauge += n;
            while (Gauge > 0x63FF) Gauge = AddLevels(1) ? Gauge - 0x6400 : 0;
            if ((sbyte)GaugeLevelMax <= (sbyte)GaugeLevel) Gauge = 0;
            return;
        }
        if (GaugeFree) return;
        Gauge += n;
        while (Gauge < 0) Gauge = TakeLevels(1) ? Gauge + 0x6400 : 0;
    }

    /// <summary>FUN_02077D40: a battle koma's frame (benched regeneration, KO recovery at twice the rate).</summary>
    private void UpdateBattleKoma(BattleDeckKoma n)
    {
        int f = n.Flags;
        if ((f & BattleDeckKoma.FlagFrozen) != 0) return;
        if ((f & BattleDeckKoma.FlagDown) == 0)
        {
            if ((f & BattleDeckKoma.FlagInPlay) == 0)
            {
                n.Hp = Math.Min((short)(n.Hp + n.Regen), n.MaxHp);
            }
            else if (Request(0xC) != 0)
            {
                if (n.RegenInPlay != 0) n.Hp = Math.Min((short)(n.Hp + n.RegenInPlay), n.MaxHp);
                if (n.GaugeInPlayA != 0 || n.GaugeInPlayB != 0) AddGauge(n.GaugeInPlayA + n.GaugeInPlayB);
            }
        }
        else if ((f & BattleDeckKoma.FlagNoRecover) == 0 && ((f & BattleDeckKoma.FlagInPlay) == 0 || Request(0xC) != 0))
        {
            n.Hp = (short)(n.Hp + n.Regen * 2);
            if (n.Hp > n.MaxHp)
            {
                n.Hp = n.MaxHp;
                n.Flags &= ~BattleDeckKoma.FlagDown;
            }
        }
    }
}

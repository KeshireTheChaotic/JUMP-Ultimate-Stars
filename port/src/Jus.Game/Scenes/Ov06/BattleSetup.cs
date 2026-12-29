using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>What Battle_Add (0x0214CD20) reads to set up a battle.
/// <list type="bullet">
/// <item><see cref="Kind"/>: Battle_Add's argument (work +0x154). Scene 11 passes 5 (jus_Scene11_Create),
/// scene 44 passes 6 (jus_Scene44_Create, after FUN_02070878), scene 12 passes director +0x80 (or 9/7/8 for a
/// retry, see <see cref="KindForScene12"/>).</item>
/// <item>From the battle setup block 0x020AFE90: +0 player count (work +0x158), +8 local player
/// (+0x15C), +0xC stage id (+0x160; kind 5 uses stage 0xD), +0x10 rule selector (0x020AFEA0).</item>
/// <item><see cref="Decks"/>: per player the 0x5C-byte deck at 0x020B0134 + i*0x5C (FUN_02070CA4; kind 5
/// uses 0x020AFF4C + i*0x5C, FUN_02070D14). Those copies are filled before the battle by FUN_020708E4
/// (source 0: save deck 0x020B0DBC + n*0x5C; 2: 0x020B2E8C + n*0x5C; 1/6/7/8: <c>deck/Deck.aar</c>
/// "deck/&lt;group&gt;/NNN.bin", group from the arm9 string table 0x0209E590) — called from the create
/// wrappers (see <see cref="Scene12"/>; the copies are kept in <see cref="BattleDeckCopies"/>).</item>
/// </list></summary>
public sealed record BattleSetup(int Kind, int PlayerCount, int LocalPlayer, int Stage, int Rule, IReadOnlyList<byte[]?> Decks)
{
    /// <summary>FUN_02086BD4 ≠ 0: a battle between several machines. Battle_Add then gives every player that is not a CPU
    /// the communication pad and pointer (FUN_020875B0 / FUN_020875D8) instead of the console's own.</summary>
    public bool Net { get; init; }

    /// <summary>FUN_0208C51C ≠ 0: over Wi-Fi. The CPU flag +0x16E is 0 then (Battle_Add 0x0214CD20).</summary>
    public bool WiFi { get; init; }

    /// <summary>FUN_02087724() == 2: this machine only watches.</summary>
    public bool Watching { get; init; }

    /// <summary>Kind 5: battle +0x16F, the items setting 0x020AFEBB that the end of the battle puts back (0x0214E12A);
    /// −1 for the other kinds.</summary>
    public int RestoreItems { get; init; } = -1;

    /// <summary>Battle_Add's team flag [sp+0x18]: 0x020AFEBD, but 0 for kind 5 (0x0214CFA4). Used for the markers
    /// (Battle_MarkerCreate) and for the players' team masks (0x0214D57E).</summary>
    public bool Teams(JusGame game) => Kind != 5 && game.Globals.Battle.Raw[0x2D] != 0;

    /// <summary>jus_Scene12_Create (0x0206ECE0): a retry (director +0x16 set by exit code 4) clears the flag
    /// and passes 9 (kind 1), 7 (kind 6) or 8 (others); otherwise director +0x80. The deck fills of the wrapper are
    /// in <see cref="Scene12"/>.</summary>
    public static int KindForScene12(DirectorWork d)
    {
        int kind = d.BattleKind;
        if (d.Unk16 != 0)
        {
            d.Unk16 = 0;
            return kind == 1 ? 9 : kind == 6 ? 7 : 8;
        }
        return kind;
    }

    /// <summary>jus_Scene12_Create 0x0206ECE0 in full: the deck copies the create wrapper fills (a retry and kind 1 fill
    /// none; kinds 0/2/3 0x0207069C; kind 6 0x02070714; 4/5/others FUN_02070758), then the setup Battle_Add reads.</summary>
    public static BattleSetup Scene12(JusGame game, DirectorWork d)
    {
        bool retry = d.Unk16 != 0;
        int kind = KindForScene12(d);
        if (!retry)
        {
            switch (kind)
            {
                case 1: break;                                                    // 0x0206ED70 directly
                case 0: case 2: case 3: Fill069C(game); break;
                case 6: Fill0714(game); break;
                default: Fill0758(game); break;
            }
        }
        return FromGlobals(game, kind);
    }

    /// <summary>The setup from the global blocks as Battle_Add reads it: count +0, local +8, stage +0xC, rule +0x10 of
    /// 0x020AFE90 (kind 5: 2, 0, 0xD), decks from the battle copies 0x020B0134 + i·0x5C (<see cref="BattleDeckCopies"/>;
    /// a copy the port has not filled is null). Kind 5 (the deck editor's test battle, 0x0214CF96..0x0214CFEE) loads the
    /// opponent (FUN_020708E4(1, 6, s8 0x020AFF4A)), takes the temporary decks 0x020AFF4C + i·0x5C (FUN_02070D14), and
    /// switches the items on (0x020AFEBB = 1), keeping the old value for the end (<see cref="RestoreItems"/>). The count
    /// is limited to 0..4 only to keep the arrays in range.</summary>
    public static BattleSetup FromGlobals(JusGame game, int kind)
    {
        var b = game.Globals.Battle;
        int count = b.I32(0), local = b.I32(8), stage = b.I32(0xC);
        if (kind == 5) { count = 2; local = 0; stage = 0xD; }       // Battle_Add case 5 (+0x158 = 2, +0x15C = 0, +0x160 = 0xD)
        if (count is < 0 or > 4)
        {
            game.Platform.Log($"Battle: player count {count} in 0x020AFE90 is out of range");
            count = Math.Clamp(count, 0, 4);
        }
        int items = -1;
        if (kind == 5)
        {
            FillCopy(game, 1, 6, game.Globals.Stage.S8(0x6E));
            items = b.Raw[0x2B];
            b.Raw[0x2B] = 1;
        }
        var copies = BattleDeckCopies.Of(game.Globals);
        var decks = new byte[]?[count];
        for (int i = 0; i < count; i++)
        {
            decks[i] = kind == 5 ? Ov05.DeckSaveData.TempDeck(game.Globals, i) : copies[i];
            if (decks[i] is null) game.Platform.Log($"Battle: player {i} has no deck copy (nothing filled it)");
        }
        var comm = game.Comm.Wrappers;
        return new BattleSetup(kind, count, local, stage, b.I32(0x10), decks)
        {
            Net = comm.IsActive,                                    // FUN_02086BD4
            WiFi = comm.IsWiFi,                                     // FUN_0208C51C
            Watching = CommState.Fun02087724(game.Comm) == 2,
            RestoreItems = items,
        };
    }

    /// <summary>0x0207069C (not a function in the export; read from the arm9 bytes): 0x020AFEBA (+0x2A) = 0; the local
    /// player's copy (+8) from (s8 +0x20, u8 +0x24); then players count − (s8 +0x33) .. count − 1: +0x32 |= 1 &lt;&lt; i and
    /// FUN_020708E4(i, s8 +0x20 + i, u8 +0x24 + i).</summary>
    public static void Fill069C(JusGame game)
    {
        var r = game.Globals.Battle.Raw;
        r[0x2A] = 0;
        FillCopy(game, game.Globals.Battle.I32(8), (sbyte)r[0x20], r[0x24]);
        int count = game.Globals.Battle.I32(0);
        for (int i = count - (sbyte)r[0x33]; i < count; i++)
        {
            r[0x32] |= (byte)(1 << i);
            FillCopy(game, i, (sbyte)r[0x20 + i], r[0x24 + i]);
        }
    }

    /// <summary>0x02070714 (read from the arm9 bytes): +0x2A = 0 and +0x32 |= 1 &lt;&lt; i for players count − (s8 +0x33) ..
    /// count − 1; no deck copies (wireless).</summary>
    public static void Fill0714(JusGame game)
    {
        var r = game.Globals.Battle.Raw;
        r[0x2A] = 0;
        int count = game.Globals.Battle.I32(0);
        for (int i = count - (sbyte)r[0x33]; i < count; i++) r[0x32] |= (byte)(1 << i);
    }

    /// <summary>FUN_02070758: count = (s8 +0x33, 0 → 1) + 1 into +0, local +8 = 0; player 0 from (s8 +0x20, u8 +0x24),
    /// players 1.. with +0x32 |= 1 &lt;&lt; i from (s8 +0x20 + i, u8 +0x24 + i), each through FUN_020708E4.</summary>
    public static void Fill0758(JusGame game)
    {
        var b = game.Globals.Battle;
        var r = b.Raw;
        int cpu = (sbyte)r[0x33];
        if (cpu == 0) cpu = 1;
        BitConverter.TryWriteBytes(r.AsSpan(0), cpu + 1);
        BitConverter.TryWriteBytes(r.AsSpan(8), 0);
        FillCopy(game, 0, (sbyte)r[0x20], r[0x24]);
        for (int i = 1; i < cpu + 1; i++)
        {
            r[0x32] |= (byte)(1 << i);
            FillCopy(game, i, (sbyte)r[0x20 + i], r[0x24 + i]);
        }
    }

    /// <summary>FUN_020708E4(player, source, index) for the 0x5C-byte deck copy 0x020B0134 + player·0x5C: source 0 = save
    /// deck FUN_02071F10 (save +0xB04 + index·0x5C); 2 = FUN_02072070 (save +0x2BD4 + index·0x5C); 1 and 3/4/5/7/8 =
    /// FUN_02070A28 (<c>deck/Deck.aar</c>: "deck/" + folder 0x0209E590[source] + "/000.bin" with the index's three
    /// decimal digits written at string offsets 10..12, 0x5C bytes; source 1 first copies the save deck, which this
    /// overwrites). Source 6 reads deck/test into 0x020AFFA8, the second temporary deck (0x02070A10: the test battle's opponent).
    /// The 0x4C-byte companion records 0x020B0004 + player·0x4C (<see cref="GameGlobals.PlayerRecords"/>, read from the
    /// assembly 0x020708E4): source 0 copies 0x4C bytes from save +0xAB8 (FUN_02071F08, no index); 2 from save +0x1CFC +
    /// index·0x4C (FUN_02072050, which also marks that range dirty, as FUN_02072070 does for the deck at +0x2BD4);
    /// 1/7/8 FUN_02070B5C (clear 0x40 bytes, then 0x40 bytes of "deck/" + folder + "/p000.bin", digits at offsets
    /// 11..13); 3/4/5 leave the record alone.</summary>
    public static void FillCopy(JusGame game, int player, int source, int index)
    {
        if (player is < 0 or > 3) return;
        var copies = BattleDeckCopies.Of(game.Globals);
        var saveWork = game.Globals.Save;
        var save = saveWork.Image.Data;
        var rec = game.Globals.PlayerRecords.Of(player);
        byte[]? Save(int o) => o >= 0 && o + Ov06Deck.Size <= save.Length ? save.AsSpan(o, Ov06Deck.Size).ToArray() : null;
        switch (source)
        {
            case 0:
                copies[player] = Save(0xB04 + index * Ov06Deck.Size);                       // 0x020B0DBC − 0x020B02B8
                save.AsSpan(0xAB8, PlayerRecordWork.Size).CopyTo(rec);                      // FUN_02071F08 = 0x020B0D70
                return;
            case 2:
                saveWork.Dirty.Add((0x2BD4 + index * Ov06Deck.Size, Ov06Deck.Size));         // FUN_02072070 → FUN_02073114
                copies[player] = Save(0x2BD4 + index * Ov06Deck.Size);                     // 0x020B2E8C − 0x020B02B8
                saveWork.Dirty.Add((0x1CFC + index * PlayerRecordWork.Size, PlayerRecordWork.Size)); // FUN_02072050
                save.AsSpan(0x1CFC + index * PlayerRecordWork.Size, PlayerRecordWork.Size).CopyTo(rec); // 0x020B1FB4
                return;
            case 6:
                if (ReadDeck(game, 6, index) is { } test) test.CopyTo(Ov05.DeckSaveData.TempDeck(game.Globals, 1), 0);
                return;
        }
        if (source is < 0 or > 8) return;                                                  // the switch's default: nothing
        if (source is 1 or 7 or 8 && game.Tables is { } t) FillPlayerRecord(game, rec, t.DeckFolders[source], index);
        if (ReadDeck(game, source, index) is { } deck) copies[player] = deck;
    }

    /// <summary>FUN_02070A28(buffer, source, index): a built-in deck, or null (with a log line) when the data is missing.</summary>
    public static byte[]? ReadDeck(JusGame game, int source, int index)
    {
        if (game.Tables is not { } t) { game.Platform.Log("JUS tables missing, no deck folder for source " + source); return null; }
        var path = ("deck/" + t.DeckFolders[source] + "/000.bin").ToCharArray();
        path[12] = (char)('0' + index % 10);                                               // FUN_0200D12C remainders, digits from the right
        path[11] = (char)('0' + index / 10 % 10);
        path[10] = (char)('0' + index / 100 % 10);
        var res = new ResourceManager(game.Platform.Assets);
        res.Mount("deck/Deck.aar");
        try { return res.Read(new string(path)).AsSpan(0, Ov06Deck.Size).ToArray(); }
        catch (FileNotFoundException) { game.Platform.Log($"{new string(path)} not found"); return null; }
    }

    /// <summary>FUN_02070B5C(record, source, index) for sources 1/7/8: the first 0x40 bytes are cleared (FUN_020517FC), then
    /// "deck/" + folder + "/p000.bin" (index digits at string offsets 11..13) is copied over them (0x40 bytes).</summary>
    private static void FillPlayerRecord(JusGame game, Span<byte> rec, string folder, int index)
    {
        rec[..0x40].Clear();
        var path = ("deck/" + folder + "/p000.bin").ToCharArray();
        path[13] = (char)('0' + index % 10);
        path[12] = (char)('0' + index / 10 % 10);
        path[11] = (char)('0' + index / 100 % 10);
        var res = new ResourceManager(game.Platform.Assets);
        res.Mount("deck/Deck.aar");
        try { res.Read(new string(path)).AsSpan(0, 0x40).CopyTo(rec); }
        catch (FileNotFoundException) { game.Platform.Log($"Battle: {new string(path)} not found"); }
    }
}

/// <summary>The battle deck copies 0x020B0134 + i·0x5C (4 × 0x5C bytes of main .bss) kept with the game's globals until
/// <see cref="GameGlobals"/> mirrors them; null = not filled by translated code.</summary>
public static class BattleDeckCopies
{
    // keyed on the battle setup block, which GameGlobals.Reboot replaces (a reboot clears .bss)
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BattleSetupWork, byte[]?[]> Table = new();
    public static byte[]?[] Of(GameGlobals globals) => Table.GetValue(globals.Battle, _ => new byte[]?[4]);
}

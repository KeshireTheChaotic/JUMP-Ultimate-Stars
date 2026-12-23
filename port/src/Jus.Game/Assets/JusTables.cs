using System.Text.Json;

namespace Jus.Game.Assets;

/// <summary>
/// The JUS game tables exported from the player's ROM by <c>jus extract</c> (Jus.Nds.JusTablesExport) into
/// <c>Data/jus/arm9tables.json</c>; see that class for the addresses. JUS-specific game data only.
/// </summary>
public sealed class JusTables
{
    public const string FileName = "jus/arm9tables.json";

    public required string[] SeriesCodes { get; init; }
    public required int[] SeriesSort { get; init; }
    public required (string Name, int Music, int Seq)[] Stages { get; init; }
    public required string[] DeckFolders { get; init; }
    /// <summary>CharaData name/base tables: battle 0x020924B0 (74), help 0x02092700 (193); null in older data.</summary>
    public (string Name, uint Base)[]? BattleCharaNames { get; init; }
    public (string Name, uint Base)[]? HelpCharaNames { get; init; }
    public required int[][] JArenaJobs { get; init; }
    public required string DefaultDeckName { get; init; }
    /// <summary>0x02092440: 3 × 4 arguments for scenes 4, 6, 7 and 13 (FUN_0207003C); null in older data.</summary>
    public int[]? CommuBattleArgs { get; init; }
    /// <summary>*0x020A020C: the 0x14-byte UTF-16 name of CPU players (FUN_0208865C); null in older data.</summary>
    public byte[]? CpuPlayerName { get; init; }
    /// <summary>The game's names on the Wi-Fi service (overlays 7 and 10); null in older data.</summary>
    public Net.Comm.WiFiTables? WiFi { get; init; }
    public required string CommonInfoRandom { get; init; }
    public required string OptionClose { get; init; }
    public (int[] Left, int[] Right)? CommuTopInfo { get; init; }
    public (byte[] Background, byte[] Window)? CommonInfoTitles { get; init; }
    /// <summary>ov01 0x0216A108 (ov04 0x02160568 is a copy): 14 bytes of UTF-16 per player.</summary>
    public byte[]? ResultCpuNames { get; init; }
    public byte[] ResultCpuName(int player) => ResultCpuNames is { } n ? n[(player * 14)..(player * 14 + 14)] : [];
    /// <summary>ov07 0x0216AC7C and 0x0216AC74 (UTF-16): what scene 43 writes while it waits.</summary>
    public byte[]? CommunicationWait { get; init; }
    public byte[]? CommunicationWaitDot { get; init; }
    // ov12 0x021D0118/0x021D0120 (words), 0x021D0128 (halfwords).
    public int[]? CommonWindowTiles { get; init; }
    /// <summary>Battle stage collision tables (ov06 0x02171528…, corner order 0x021714E8, masks 0x02171524,
    /// default body box 0x02092E50); null in data extracted before they were added.</summary>
    public BattleCollisionTables? BattleCollision { get; init; }
    /// <summary>Battle walk / jump speeds by rank (ov06 0x02171108 / 0x02171118, FUN_02158A10); null in older data.</summary>
    /// <summary>Battle hit/attack tables: raw byte ranges by start address (see JusTablesExport "battleHit");
    /// empty in older data.</summary>
    public IReadOnlyDictionary<uint, byte[]> BattleHitRanges { get; init; } = new Dictionary<uint, byte[]>();

    /// <summary>ov05 KomaList tables as raw byte ranges by start address (see JusTablesExport "ov05"); kept apart
    /// from the other ranges because overlay addresses overlap between overlays. Empty in older data.</summary>
    public IReadOnlyDictionary<uint, byte[]> Ov05Ranges { get; init; } = new Dictionary<uint, byte[]>();
    /// <summary>ov05 0x0216F504: the 9 KomaList name pad strings (Shift-JIS bytes); null in older data.</summary>
    public byte[][]? Ov05PadStrings { get; init; }
    /// <summary>ARM9 0x0209E740: FUN_02074374's ten digit strings (Shift-JIS bytes, exported under "ov05"); null in
    /// older data.</summary>
    public byte[][]? DigitStrings { get; init; }
    /// <summary>Input (ov05): the key rows 0x02170A84 (3 pages × 10 rows of 10 glyphs, empty = null pointer), the
    /// mark glyphs 0x021709EC / 0x021709F0 and their {from, to} pairs 0x02170AFC (mark 0) / 0x02170A34 (mark 1); null
    /// in older data.</summary>
    public byte[][]? InputKeyRows { get; init; }
    public byte[][]? InputMarks { get; init; }
    public byte[][]? InputMarkA { get; init; }
    public byte[][]? InputMarkB { get; init; }
    /// <summary>ov12 0x021D4324: the deck-password alphabet, 16 rows of 16 glyphs; null in older data.</summary>
    public byte[][]? PasswordAlphabet { get; init; }

    /// <summary>Bytes [address, address + n) of an exported ov05 range, or null when not exported.</summary>
    public byte[]? ReadOv05(uint address, int n)
    {
        foreach (var (start, bytes) in Ov05Ranges)
            if (address >= start && address + (uint)n <= start + (uint)bytes.Length)
                return bytes.AsSpan((int)(address - start), n).ToArray();
        return null;
    }

    /// <summary>Bytes [address, address + n) from an exported range that contains them (for readers written as
    /// <c>Func&lt;uint, int, byte[]&gt;</c>, e.g. BattleHitTables.FromArm9).</summary>
    public byte[] ReadRange(uint address, int n)
    {
        foreach (var (start, bytes) in BattleHitRanges)
            if (address >= start && address + (uint)n <= start + (uint)bytes.Length)
                return bytes.AsSpan((int)(address - start), n).ToArray();
        throw new KeyNotFoundException($"JUS table range 0x{address:X8}+{n} not exported (re-run jus extract)");
    }

    /// <summary>Battle HUD tables (ov06 0x02171070 / 0x0217163C / 0x02171040); null in older data.</summary>
    public Scenes.Ov06.BattleHudTables? BattleHud { get; init; }
    /// <summary>Battle rule / pause / demo tables (ov06 0x02170D88…, 0x0217104C); null in older data.</summary>
    public Scenes.Ov06.BattleRuleTables? BattleRules { get; init; }
    /// <summary>Moving-floor speeds by index (arm9 0x02092EA8); null in older data.</summary>
    public short[]? BattleMoveFloorSpeeds { get; init; }
    public short[]? BattleWalkSpeeds { get; init; }
    public short[]? BattleJumpSpeeds { get; init; }

    public sealed record BattleCollisionTables(int[] BlockFromBelow, int[] FloorContact, int[] PassThrough,
        int[] SoloFloor, int[] WallFlag, int[] CornerMask, int[] CornerOrder, int[] DefaultBox);

    private static byte[][]? Hexes(JsonElement root, string section, string name) =>
        root.TryGetProperty(section, out var o) && o.TryGetProperty(name, out var a)
            ? [.. a.EnumerateArray().Select(x => Convert.FromHexString(x.GetString() ?? ""))] : null;
    private static Net.Comm.WiFiTables ReadWiFi(JsonElement e)
    {
        string S(string n) => e.GetProperty(n).GetString() ?? "";
        return new(new(e.GetProperty("productId").GetInt32(), S("gameName"), S("gameKey"), S("gameCode")),
            S("matchKey"), S("matchValue"), S("matchFilter"), Convert.FromHexString(S("substituteName")),
            Convert.FromHexString(S("substituteNameText")));
    }

    private static int[] Ints(JsonElement e, string name) => [.. e.GetProperty(name).EnumerateArray().Select(x => x.GetInt32())];

    public static JusTables Parse(byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        string[] Strings(string n) => [.. r.GetProperty(n).EnumerateArray().Select(e => e.GetString() ?? "")];
        static (string, uint)[] Names(JsonElement a) => [.. a.EnumerateArray().Select(e =>
            (e.GetProperty("name").GetString() ?? "", e.GetProperty("base").GetUInt32()))];
        return new JusTables
        {
            SeriesCodes = Strings("seriesCodes"),
            SeriesSort = [.. r.GetProperty("seriesSort").EnumerateArray().Select(e => e.GetInt32())],
            Stages = [.. r.GetProperty("stages").EnumerateArray().Select(e =>
                (e.GetProperty("name").GetString() ?? "", e.GetProperty("music").GetInt32(), e.GetProperty("seq").GetInt32()))],
            DeckFolders = Strings("deckFolders"),
            BattleCharaNames = r.TryGetProperty("charaNames", out var cn) ? Names(cn.GetProperty("battle")) : null,
            HelpCharaNames = r.TryGetProperty("charaNames", out var cn2) ? Names(cn2.GetProperty("help")) : null,
            JArenaJobs = [.. r.GetProperty("jarenaJobs").EnumerateArray().Select(a => a.EnumerateArray().Select(e => e.GetInt32()).ToArray())],
            DefaultDeckName = r.GetProperty("defaultDeckName").GetString() ?? "",
            CommuBattleArgs = r.TryGetProperty("commuBattleArgs", out var cba) ? [.. cba.EnumerateArray().Select(e => e.GetInt32())] : null,
            CpuPlayerName = r.TryGetProperty("cpuPlayerName", out var cpn) ? Convert.FromHexString(cpn.GetString() ?? "") : null,
            WiFi = r.TryGetProperty("wifi", out var wf) ? ReadWiFi(wf) : null,
            CommonInfoRandom = r.GetProperty("strings").GetProperty("commonInfoRandom").GetString() ?? "",
            OptionClose = r.GetProperty("strings").GetProperty("optionClose").GetString() ?? "",
            CommuTopInfo = r.TryGetProperty("commuTopInfo", out var cti) ? (Ints(cti, "left"), Ints(cti, "right")) : null,
            CommonWindowTiles = r.TryGetProperty("commonWindowTiles", out var cwt) ? cwt.EnumerateArray().Select(e => e.GetInt32()).ToArray() : null,
            ResultCpuNames = r.TryGetProperty("resultCpuNames", out var rcn) ? Convert.FromHexString(rcn.GetString() ?? "") : null,
            CommunicationWait = r.TryGetProperty("communicationWait", out var cw) ? Convert.FromHexString(cw.GetString() ?? "") : null,
            CommunicationWaitDot = r.TryGetProperty("communicationWaitDot", out var cwd) ? Convert.FromHexString(cwd.GetString() ?? "") : null,
            CommonInfoTitles = r.TryGetProperty("commonInfoTitles", out var cit)
                ? (Convert.FromHexString(cit.GetProperty("background").GetString() ?? ""),
                   Convert.FromHexString(cit.GetProperty("window").GetString() ?? "")) : null,
            Ov05Ranges = r.TryGetProperty("ov05", out var o5)
                ? o5.GetProperty("ranges").EnumerateObject().ToDictionary(x => Convert.ToUInt32(x.Name, 16), x => Convert.FromHexString(x.Value.GetString() ?? ""))
                : new Dictionary<uint, byte[]>(),
            Ov05PadStrings = r.TryGetProperty("ov05", out var o5p)
                ? [.. o5p.GetProperty("padStrings").EnumerateArray().Select(x => Convert.FromHexString(x.GetString() ?? ""))]
                : null,
            InputKeyRows = Hexes(r, "ov05", "inputKeyRows"),
            InputMarks = Hexes(r, "ov05", "inputMarks"),
            InputMarkA = Hexes(r, "ov05", "inputMarkA"),
            InputMarkB = Hexes(r, "ov05", "inputMarkB"),
            PasswordAlphabet = r.TryGetProperty("passwordAlphabet", out var pa)
                ? [.. pa.EnumerateArray().Select(x => Convert.FromHexString(x.GetString() ?? ""))] : null,
            DigitStrings = r.TryGetProperty("ov05", out var o5d) && o5d.TryGetProperty("digitStrings", out var ds)
                ? [.. ds.EnumerateArray().Select(x => Convert.FromHexString(x.GetString() ?? ""))]
                : null,
            BattleHitRanges = r.TryGetProperty("battleHit", out var bh)
                ? bh.EnumerateObject().ToDictionary(x => Convert.ToUInt32(x.Name, 16), x => Convert.FromHexString(x.Value.GetString() ?? ""))
                : new Dictionary<uint, byte[]>(),
            BattleHud = r.TryGetProperty("battleHud", out var bhud) ? Scenes.Ov06.BattleHudTables.Parse(bhud) : null,
            BattleRules = r.TryGetProperty("battleRules", out var brl) ? new Scenes.Ov06.BattleRuleTables(
                Ints(brl, "ruleSelect"), Ints(brl, "rows"), Ints(brl, "cpuLevels"), Ints(brl, "pauseMenus"),
                [.. brl.GetProperty("demo").EnumerateArray().Select(d => new Scenes.Ov06.BattleDemoRow(d.GetProperty("archive").GetString() ?? "",
                    d.GetProperty("resource").GetInt32(), d.GetProperty("cell").GetInt32(), d.GetProperty("se").GetInt32()))]) : null,
            BattleMoveFloorSpeeds = r.TryGetProperty("battleMoveFloorSpeeds", out var bmf) ? [.. bmf.EnumerateArray().Select(e => (short)e.GetInt32())] : null,
            BattleWalkSpeeds = r.TryGetProperty("battleChara", out var bch) ? [.. bch.GetProperty("walkSpeed").EnumerateArray().Select(e => (short)e.GetInt32())] : null,
            BattleJumpSpeeds = r.TryGetProperty("battleChara", out var bch2) ? [.. bch2.GetProperty("jumpSpeed").EnumerateArray().Select(e => (short)e.GetInt32())] : null,
            BattleCollision = r.TryGetProperty("battleCollision", out var bc) ? new BattleCollisionTables(
                Ints(bc, "blockFromBelow"), Ints(bc, "floorContact"), Ints(bc, "passThrough"), Ints(bc, "soloFloor"),
                Ints(bc, "wallFlag"), Ints(bc, "cornerMask"), Ints(bc, "cornerOrder"), Ints(bc, "defaultBox")) : null,
        };
    }

    /// <summary>The tables from the asset source, or null when the data was extracted before they existed
    /// (scenes then fall back to their logged stand-ins).</summary>
    public static JusTables? TryLoad(IAssetSource assets)
    {
        try { return Parse(assets.Read(FileName)); }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>J Arena scenes 23/24/27: the job for a scene Arg (tables 0x02092424/28/2C).</summary>
    public int JArenaJob(int table, int arg) => JArenaJobs[table][arg];
}

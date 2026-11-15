using System.Text.Json;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// The J Galaxy game tables (key <c>jgalaxy</c> of <c>jus/arm9tables.json</c>, written by
/// Jus.Nds.JusTablesExport from the player's ROM; nothing is copied into the source):
/// - <see cref="Music"/>: BGM per galaxy, ov02 0x0215AFE0 (FUN_0214D394 plays it with FUN_020734E0 / FUN_0207361C);
/// - <see cref="StageInfoMusic"/>: the ov01 copy 0x02169CE0 (JGalaxyStageInfo_Add 0x0214CD20, indexed by galaxy);
/// - <see cref="StageLinks"/>: ov02 0x0215B024, stage focus links by stage count (FUN_0215202C reads
///   [count·0x10 + slot·4 + k], k = 0 left (key 8, FUN_02152F98), 1 up (key 1, FUN_02152F20), 2 right (key 4,
///   FUN_02152FD4), 3 down (key 2, FUN_02152F5C); −1 = none; only used when the planet has more than one stage);
/// - <see cref="Backgrounds"/>: ov02 0x0215C570, per galaxy {BG2 map, BG3 map or null} (JGalaxyBack_Create 0x021566E0).
/// </summary>
public sealed class JGalaxyTables
{
    public required byte[] Music { get; init; }
    public required byte[] StageInfoMusic { get; init; }
    public required sbyte[] StageLinks { get; init; }
    public required (string Bg2, string? Bg3)[] Backgrounds { get; init; }

    /// <summary>0x0215B024[count·0x10 + slot·4 + dir], dir 0 left, 1 up, 2 right, 3 down.</summary>
    public int StageLink(int count, int slot, int dir) => StageLinks[count * 0x10 + slot * 4 + dir];

    public static JGalaxyTables Parse(byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("jgalaxy", out var j))
            throw new InvalidDataException("jus/arm9tables.json has no J Galaxy tables: re-run `jus extract`");
        return new JGalaxyTables
        {
            Music = [.. j.GetProperty("music").EnumerateArray().Select(e => (byte)e.GetInt32())],
            StageInfoMusic = [.. j.GetProperty("stageInfoMusic").EnumerateArray().Select(e => (byte)e.GetInt32())],
            StageLinks = [.. j.GetProperty("stageLinks").EnumerateArray().Select(e => (sbyte)e.GetInt32())],
            Backgrounds = [.. j.GetProperty("backgrounds").EnumerateArray().Select(e =>
            {
                var a = e.EnumerateArray().ToArray();
                return (a[0].GetString() ?? "", a[1].ValueKind == JsonValueKind.Null ? null : a[1].GetString());
            })],
        };
    }

    /// <summary>Loads the tables from the game's data (throws with a hint when the data predates them).</summary>
    public static JGalaxyTables Load(IAssetSource assets) => Parse(assets.Read(JusTables.FileName));
}

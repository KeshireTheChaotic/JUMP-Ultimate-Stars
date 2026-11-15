using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Jus.Nds;

/// <summary>
/// Exports the JUS game's own data tables from the ARM9 image and overlays into a JSON data file
/// (<c>jus/arm9tables.json</c>), so the port reads them as data: no table is written into the source and
/// no ARM binary ships with the game. Only JUS-specific game tables are exported (authorised by the
/// owner 2026-11-10); nothing from the Nintendo SDK.
///
/// Tables (addresses in the AJUJ image):
/// - seriesCodes  0x0209E840: 43 × char* (FUN_0214E008 indexes it below 0x2B), the per-series file stem
///   (koma art koma/xx_NN.dtx, CommonInfo bin/info/xx.bin, jgalaxy/xx_planet.aar); entry 0 is "".
/// - seriesSort   0x02092470: 43 bytes, the per-series rank in the koma list sort (DeckMake).
/// - stages       0x02092D08: 36 × {char* name, s16 music (FUN_020734E0), s16 music (FUN_0207361C)}.
/// - deckFolders  0x0209E590: 9 × char*, deck type → deck/&lt;folder&gt; (FUN_02070A28).
/// - jarenaJobs   0x02092424 / 0x02092428 / 0x0209242C: 3 × 4 bytes, scene 23/24/27 Arg → J Arena job.
/// - defaultDeckName 0x02092454 (FUN_02078B08).
/// - strings: ov12 0x021D4084 (the CommonInfo "random" entry), ov00 0x02161674 (the Option "close" entry).
/// </summary>
public static class JusTablesExport
{
    public const string FileName = "jus/arm9tables.json";

    public static byte[] Build(NdsRom rom)
    {
        byte[] a9 = rom.Arm9Binary;
        uint load = rom.Arm9.RamAddress;
        uint U32(uint a) => BinaryPrimitives.ReadUInt32LittleEndian(a9.AsSpan((int)(a - load)));
        short S16(uint a) => BinaryPrimitives.ReadInt16LittleEndian(a9.AsSpan((int)(a - load)));
        string Str(byte[] img, uint baseAddr, uint a)
        {
            int o = (int)(a - baseAddr);
            int e = Array.IndexOf(img, (byte)0, o);
            return ShiftJis.GetString(img, o, e - o);
        }
        string A9Str(uint a) => Str(a9, load, a);
        int[] OvBytes(int ov, uint a, int n)
        {
            var info = rom.Arm9Overlays[ov];
            return rom.ReadOverlay(info).AsSpan((int)(a - info.RamAddress), n).ToArray().Select(x => (int)x).ToArray();
        }
        int[] OvS16(int ov, uint a, int n)
        {
            var info = rom.Arm9Overlays[ov];
            var img = rom.ReadOverlay(info);
            return Enumerable.Range(0, n).Select(i => (int)BinaryPrimitives.ReadInt16LittleEndian(img.AsSpan((int)(a - info.RamAddress) + 2 * i))).ToArray();
        }
        byte[] OvRaw(int ov, uint a, int n)
        {
            var info = rom.Arm9Overlays[ov];
            return rom.ReadOverlay(info).AsSpan((int)(a - info.RamAddress), n).ToArray();
        }
        static string Hex(ReadOnlySpan<byte> b) => Convert.ToHexString(b);
        string OvStr(int ov, uint a)
        {
            var info = rom.Arm9Overlays[ov];
            return Str(rom.ReadOverlay(info), info.RamAddress, a);
        }

        var doc = new Dictionary<string, object>
        {
            ["source"] = "JUS (AJUJ) ARM9 image and overlays; JUS game tables only",
            ["seriesCodes"] = Enumerable.Range(0, 43).Select(i => A9Str(U32(0x0209E840u + (uint)i * 4))).ToArray(),
            ["seriesSort"] = a9.AsSpan((int)(0x02092470u - load), 43).ToArray().Select(b => (int)b).ToArray(),
            ["stages"] = Enumerable.Range(0, 36).Select(i =>
            {
                uint e = 0x02092D08u + (uint)i * 8;
                return new Dictionary<string, object> { ["name"] = A9Str(U32(e)), ["music"] = S16(e + 4), ["seq"] = S16(e + 6) };
            }).ToArray(),
            ["deckFolders"] = Enumerable.Range(0, 9).Select(i => A9Str(U32(0x0209E590u + (uint)i * 4))).ToArray(),
            ["jarenaJobs"] = new[] { 0x02092424u, 0x02092428u, 0x0209242Cu }
                .Select(t => a9.AsSpan((int)(t - load), 4).ToArray().Select(b => (int)b).ToArray()).ToArray(),
            ["defaultDeckName"] = A9Str(0x02092454u),
            // battle stage collision (BattleCol / FUN_0216220C, FUN_0207E864): 16-entry kind tables and the
            // corner order/masks in overlay 6, and the default body box {x, y, half-w, half-h} at 0x02092E50
            ["battleCollision"] = new Dictionary<string, object>
            {
                ["blockFromBelow"] = OvBytes(6, 0x02171528u, 16),
                ["floorContact"] = OvBytes(6, 0x02171548u, 16),
                ["passThrough"] = OvBytes(6, 0x02171558u, 16),
                ["soloFloor"] = OvBytes(6, 0x02171568u, 16),
                ["wallFlag"] = OvBytes(6, 0x02171578u, 16),
                ["cornerMask"] = OvBytes(6, 0x02171524u, 4),
                ["cornerOrder"] = OvBytes(6, 0x021714E8u, 12),
                ["defaultBox"] = Enumerable.Range(0, 4).Select(i => (int)S16(0x02092E50u + (uint)i * 2)).ToArray(),
            },
            // battle walk/jump speed tables by rank (FUN_02158A10 → chara +0xB8 / +0xBA), overlay 6
            ["battleChara"] = new Dictionary<string, object>
            {
                ["walkSpeed"] = OvS16(6, 0x02171108u, 8),
                ["jumpSpeed"] = OvS16(6, 0x02171118u, 8),
            },
            // battle hit/attack tables as raw byte ranges by address (BattleHitTables.FromArm9 / BattleAttackTable /
            // BattleHitReaction read them): main crit masks, element kinds, affinity, reaction scale, hit effects;
            // ov06 attack table, reaction motions, heavier reaction, stun by state
            ["battleHit"] = new Dictionary<string, string>
            {
                ["02092E58"] = Hex(a9.AsSpan((int)(0x02092E58u - load), 16)),
                // FUN_02077178 (koma partner links): 4 neighbour offsets {s8 dx, s8 dy}
                ["02092E34"] = Hex(a9.AsSpan((int)(0x02092E34u - load), 8)),
                // FUN_0207D440 collision works: type flags 0x0209FB84/FBBC/FBF4 (14 × u32 each), built-in records
                // 0x0209FC2C (14 × 0x14), per-bit flags 0x0209FD44/DC4/E44 (32 × u32 each)
                ["0209FB84"] = Hex(a9.AsSpan((int)(0x0209FB84u - load), 0x340)),
                ["02092E68"] = Hex(a9.AsSpan((int)(0x02092E68u - load), 16)),
                ["0209FEF4"] = Hex(a9.AsSpan((int)(0x0209FEF4u - load), 0x40)),
                ["0209FB64"] = Hex(a9.AsSpan((int)(0x0209FB64u - load), 20)),
                ["0209FEE4"] = Hex(a9.AsSpan((int)(0x0209FEE4u - load), 16)),
                ["021712B8"] = Hex(OvRaw(6, 0x021712B8u, 18 * 12)),
                ["021713E8"] = Hex(OvRaw(6, 0x021713E8u, 32 * 4)),
                ["02171478"] = Hex(OvRaw(6, 0x02171478u, 16)),
                ["02171488"] = Hex(OvRaw(6, 0x02171488u, 32)),
                ["02160FD0"] = Hex(OvRaw(0, 0x02160FD0u, 8)),      // ov00 movie stream fade volumes (task 0x021524C4)
            },
            // battle HUD (ov06): window sprites 0x02171070 (5 × {u32 motion, s16 x, s16}), marker edges 0x0217163C
            // (11 × {u32 motion base, s16 dx, s16 dy}), missing-player deck colours 0x02171040 (6 × u16)
            ["battleHud"] = new Dictionary<string, object>
            {
                ["windowSprites"] = OvBytes(6, 0x02171070u, 40),
                ["markerEdges"] = OvBytes(6, 0x0217163Cu, 0x58),
                ["deckPalette"] = OvBytes(6, 0x02171040u, 12),
            },
            // battle rules (ov06): rule select 0x02170D9C (22 × {rule, row} by 0x020AFEA0), rows 0x02170D88 (10 × {pause
            // kind, window kind}), CPU levels 0x02170DC8, pause menus 0x02170DCC (7 × 0x20), demo rows 0x0217104C
            // (3 × {char* archive, s32 resource, s16 cell, s16 se})
            ["battleRules"] = new Dictionary<string, object>
            {
                ["ruleSelect"] = OvBytes(6, 0x02170D9Cu, 44),
                ["rows"] = OvBytes(6, 0x02170D88u, 20),
                ["cpuLevels"] = OvBytes(6, 0x02170DC8u, 4),
                ["pauseMenus"] = OvBytes(6, 0x02170DCCu, 7 * 0x20),
                ["demo"] = Enumerable.Range(0, 3).Select(i =>
                {
                    uint row = 0x0217104Cu + (uint)i * 12;
                    var raw = OvRaw(6, row, 12);
                    return new Dictionary<string, object>
                    {
                        ["archive"] = OvStr(6, BinaryPrimitives.ReadUInt32LittleEndian(raw)),
                        ["resource"] = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(4)),
                        ["cell"] = (int)BinaryPrimitives.ReadInt16LittleEndian(raw.AsSpan(8)),
                        ["se"] = (int)BinaryPrimitives.ReadInt16LittleEndian(raw.AsSpan(10)),
                    };
                }).ToArray(),
            },
            // battle moving-floor speeds by index (arm9 0x02092EA8, 4 × s16; BattleMapMoveFloorCreate)
            ["battleMoveFloorSpeeds"] = Enumerable.Range(0, 4).Select(i => (int)S16(0x02092EA8u + (uint)i * 2)).ToArray(),
            // J Quiz (ov04): question counts by top-menu item 0x021603E4 (3 × u32, FUN_0214F518 / FUN_0214F554),
            // story-mode categories 0x02160520 (10 × s16, JQuizJGalaxyMode_Add 0x0215A128)
            ["jquiz"] = new Dictionary<string, string>
            {
                ["021603E4"] = Hex(OvRaw(4, 0x021603E4u, 12)),
                ["02160520"] = Hex(OvRaw(4, 0x02160520u, 20)),
            },
            // J Galaxy (ov01/ov02): BGM per galaxy ov02 0x0215AFE0 (FUN_0214D394) and its ov01 copy 0x02169CE0
            // (JGalaxyStageInfo_Add); stage focus links ov02 0x0215B024 (5 × 4 × {left, up, right, down}, indexed by
            // stage count, FUN_0215202C); backgrounds ov02 0x0215C570 (5 × {char* BG2, char* BG3}, JGalaxyBack_Create)
            ["jgalaxy"] = new Dictionary<string, object>
            {
                ["music"] = OvBytes(2, 0x0215AFE0u, 5),
                ["stageInfoMusic"] = OvBytes(1, 0x02169CE0u, 5),
                ["stageLinks"] = OvRaw(2, 0x0215B024u, 0x50).Select(b => (int)(sbyte)b).ToArray(),
                ["backgrounds"] = Enumerable.Range(0, 5).Select(i =>
                {
                    var raw = OvRaw(2, 0x0215C570u + (uint)i * 8, 8);
                    uint a = BinaryPrimitives.ReadUInt32LittleEndian(raw), b = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(4));
                    return new[] { a == 0 ? null : OvStr(2, a), b == 0 ? null : OvStr(2, b) };
                }).ToArray(),
            },
            ["strings"] = new Dictionary<string, string>
            {
                ["commonInfoRandom"] = OvStr(12, 0x021D4084u),
                ["optionClose"] = OvStr(0, 0x02161674u),
            },
        };
        return JsonSerializer.SerializeToUtf8Bytes(doc, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static readonly Encoding ShiftJis = CreateShiftJis();

    private static Encoding CreateShiftJis()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(932);
    }
}

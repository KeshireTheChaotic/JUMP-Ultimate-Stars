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
/// - charaNames   0x020924B0 (74 battle) / 0x02092700 (193 help): {char* name, u32 base} (CharaData_Create).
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
        static int[] ReadWords(byte[] bytes) => Enumerable.Range(0, bytes.Length / 4)
            .Select(i => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(i * 4, 4))).ToArray();
        // A char* table of the overlay: each entry's first `size` bytes as hex, "" for a null pointer.
        string[] OvPointerBytes(int ov, uint table, int count, int size)
        {
            var info = rom.Arm9Overlays[ov];
            var img = rom.ReadOverlay(info);
            return Enumerable.Range(0, count).Select(i =>
            {
                uint p = BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan((int)(table - info.RamAddress) + 4 * i));
                return p == 0 ? "" : Hex(img.AsSpan((int)(p - info.RamAddress), size));
            }).ToArray();
        }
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
            // CharaData name/base tables (FUN_02074728 battle: 0x020924B0 + c·8, 74 entries up to 0x02092700;
            // FUN_02074CF4 help: 0x02092700 + c·8, 193 entries up to the stage table 0x02092D08): {char* name, u32 base}
            ["charaNames"] = new Dictionary<string, object>
            {
                ["battle"] = Enumerable.Range(0, 74).Select(i => new Dictionary<string, object> {
                    ["name"] = A9Str(U32(0x020924B0u + (uint)i * 8)), ["base"] = U32(0x020924B4u + (uint)i * 8) }).ToArray(),
                ["help"] = Enumerable.Range(0, 193).Select(i => new Dictionary<string, object> {
                    ["name"] = A9Str(U32(0x02092700u + (uint)i * 8)), ["base"] = U32(0x02092704u + (uint)i * 8) }).ToArray(),
            },
            ["jarenaJobs"] = new[] { 0x02092424u, 0x02092428u, 0x0209242Cu }
                .Select(t => a9.AsSpan((int)(t - load), 4).ToArray().Select(b => (int)b).ToArray()).ToArray(),
            ["defaultDeckName"] = A9Str(0x02092454u),
            // CommuMenuTop focus messages (ov07 FUN_0214F784).
            ["commuTopInfo"] = new Dictionary<string, object>
            {
                ["left"] = ReadWords(OvRaw(7, 0x02168A20u, 3 * 4)),
                ["right"] = ReadWords(OvRaw(7, 0x02168A3Cu, 8 * 4)),
            },
            // CommonInfo_Create copies a 15-tile title strip into each of two BG maps.
            ["commonWindowTiles"] = ReadWords(OvRaw(12, 0x021D0118u, 16))
                .Concat(Enumerable.Range(0, 4).Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(OvRaw(12, 0x021D0128u + (uint)(i*2), 2)))).ToArray(),
            ["commonInfoTitles"] = new Dictionary<string, object>
            {
                ["background"] = Hex(OvRaw(12, 0x021D019Au, 2 * 0x1E)),
                ["window"] = Hex(OvRaw(12, 0x021D0140u, 2 * 0x1E)),
            },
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
                // the conveyor push speeds (s32 × 3) the stage contact 0x0207E864 reads through literal 0x0207F02C
                ["0209FED8"] = Hex(a9.AsSpan((int)(0x0209FED8u - load), 12)),
                // CommonEffect_Init 0x0206C244 (Scenes/Ov06/BattleEffects.cs): archive-name strings 0x0209DFE0..0x0209E04F
                // and their pointer table 0x0209E050 (4 × u32); group node ids 0x020923B4 (4 × u32)
                ["0209DFE0"] = Hex(a9.AsSpan((int)(0x0209DFE0u - load), 0x80)),
                ["020923B4"] = Hex(a9.AsSpan((int)(0x020923B4u - load), 16)),
                // FUN_0206D778 (Scenes/Ov06/BattleCharaColour.cs): the colour-flash palettes 0x020923C4 (2 × 16 colours)
                ["020923C4"] = Hex(a9.AsSpan((int)(0x020923C4u - load), 0x40)),
                ["021712B8"] = Hex(OvRaw(6, 0x021712B8u, 18 * 12)),
                // FUN_0207E018 (collision manager +0x10C, FUN_020836B4) and FUN_0207E338 case 5: kind table 0x02171538
                ["02171538"] = Hex(OvRaw(6, 0x02171538u, 16)),
                ["021713E8"] = Hex(OvRaw(6, 0x021713E8u, 32 * 4)),
                ["02171478"] = Hex(OvRaw(6, 0x02171478u, 16)),
                ["02171488"] = Hex(OvRaw(6, 0x02171488u, 32)),
                // ov06 BattleNoteTrack.cpp note type 0 (Scenes/Ov06/BattleNoteBranch.cs): button masks 0x02171098 (4 ×
                // {u16 press, u16 held}), slot by condition kind 0x021710A8 (17 × s8), and FUN_02157A44 code 0x45's status
                // ids 0x021710E0 (4 × s8); the bytes between are other ov06 tables
                ["02171098"] = Hex(OvRaw(6, 0x02171098u, 0x4C)),
                // ov06 support objects (Scenes/Ov06/BattleScene.Support.cs): 0x021710E4 (4 × u8, support note command 0x14 →
                // FUN_02166524) and 0x021710E8 (3 × u32 by CharaData type, the motion offset FUN_021574CC passes to FUN_02168CF4);
                // main 0x020924A4 (3 × u32 by type, FUN_02074CF4's motion set offset)
                ["021710E4"] = Hex(OvRaw(6, 0x021710E4u, 0x10)),
                ["020924A4"] = Hex(a9.AsSpan((int)(0x020924A4u - load), 0xC)),
                // ov06 status slots (Scenes/Ov06/BattleFighterLink.Status.cs): effect ids 0x02171128 (16 × u32) and the row
                // table 0x02171168 (42 × {u32 handler, s8 SE, s8 icon motion, s8 effect index, s8}) of FUN_02158ED0; the note
                // command 10 map 0x0217215C (FUN_02157A44); FUN_0215B348's rows 0x021713DC (3 × {s8 dx, rx, dy, ry}) and their
                // index by reaction 0x02171468 (16 bytes)
                ["02171128"] = Hex(OvRaw(6, 0x02171128u, 0x190)),
                ["0217215C"] = Hex(OvRaw(6, 0x0217215Cu, 0x1C)),
                ["021713DC"] = Hex(OvRaw(6, 0x021713DCu, 0xC)),
                ["021713D8"] = Hex(OvRaw(6, 0x021713D8u, 4)),                 // the damage state's SE by element (0x0215AF34)
                ["02171468"] = Hex(OvRaw(6, 0x02171468u, 0x10)),
                // Battle_CharaInfoPopularSet 0x0216002C (Scenes/Ov06/BattleCharaInfo.cs): the 11 attack-row indices 0x021714C4
                ["021714C4"] = Hex(OvRaw(6, 0x021714C4u, 11)),
                ["02160FD0"] = Hex(OvRaw(0, 0x02160FD0u, 8)),      // ov00 movie stream fade volumes (task 0x021524C4)
                ["021601EC"] = Hex(OvRaw(0, 0x021601ECu, 49 * 4)), // ov00 EndingStaffRoll line y by count (FUN_0215F4E4)
                ["0216191C"] = Hex(OvRaw(0, 0x0216191Cu, 0xB0)),   // ov00 staff_back names + table 0x021619AC (FUN_0215EDBC)
                ["021612E0"] = Hex(OvRaw(0, 0x021612E0u, 5 * 4)),  // ov00 TopMenuChara slot spacing divisors (0x02156378)
                // ov11 BattleAI.cpp data tables (Scenes/Ov11/BattleAiTables.cs): 0x021810A8..0x02181620 (state/target
                // lists, probability thresholds, think weights, field-object tables), 0x0218190C (8 × u32 random
                // thresholds), 0x02181970 (8 × s16 per-level weights)
                ["021810A8"] = Hex(OvRaw(11, 0x021810A8u, 0x578)),
                ["0218190C"] = Hex(OvRaw(11, 0x0218190Cu, 0x20)),
                ["02181970"] = Hex(OvRaw(11, 0x02181970u, 0x10)),
                // ov11 BattleAI_Move.cpp move-file name letters (FUN_02177060): strings 0x02181834.. and the pointer
                // tables 0x0218184C (h/m/l) and 0x02181858 (f/n/s)
                ["02181834"] = Hex(OvRaw(11, 0x02181834u, 0x30)),
                // ov11 0x0218161C: s16 score by status slot-1 id (chara +0xA0), read by state 7 sub-state 3 0x02180D9C
                ["0218161C"] = Hex(OvRaw(11, 0x0218161Cu, 0x80)),
                // ov06 BattleTutorial.cpp (Scenes/Ov06/BattleTutorial.cs): bottom pointer positions 0x02171020 (4 × {s16 x,
                // s16 y}, event 4) and top pointer positions 0x02171030 (4 × {s16 x, s16 y}, event 2) of FUN_02151664; the
                // script file names 0x02171B78..0x02171C07 and their pointer table 0x02171C20 (6 × char*, Battle_TutorialCreate)
                ["02171020"] = Hex(OvRaw(6, 0x02171020u, 0x20)),
                ["02171B78"] = Hex(OvRaw(6, 0x02171B78u, 0xC0)),
                // ov06 BattleMapItem.cpp (Scenes/Ov06/BattleMapItem.cs): player bit → index 0x021715F0, weight row by count·4 +
                // rank 0x021715F4, J Power items 0x02171608 (9 × {index, amount, effect}), item bases 0x02171624 and variant
                // counts 0x02171630 (12 each); the stage item archive pointers 0x02172568 (2 × char*), the rule-0xC box table
                // 0x02172570 (3 × 4 bytes) and the strings up to 0x02172648; the note command 0xB kinds 0x0217214C (16 bytes,
                // FUN_021585D4) and the KO drops 0x02172188 (3 × {one, four}, FUN_0215CE28)
                ["021715F0"] = Hex(OvRaw(6, 0x021715F0u, 0x4C)),
                ["02172568"] = Hex(OvRaw(6, 0x02172568u, 0xE0)),
                ["0217214C"] = Hex(OvRaw(6, 0x0217214Cu, 0x10)),
                ["02172188"] = Hex(OvRaw(6, 0x02172188u, 8)),
                // ov06 BattleMapGimmick.cpp (Scenes/Ov06/BattleMapGimmick.cs): the gimmick shot records 0x02172438 (8 × 0x20,
                // BattlePrmData +0x10 of BattleMapGimmick_Create 0x02163188) and the cannon speeds 0x02171588 (4 × u16,
                // FUN_02164254)
                ["02172438"] = Hex(OvRaw(6, 0x02172438u, 0x100)),
                ["02171588"] = Hex(OvRaw(6, 0x02171588u, 8)),
                // ov06 BattleObjShot.cpp shot type 23 (Scenes/Ov06/BattleObjShotSegments.cs, update 0x0216C328): the segment
                // motion word index 0x021716BC (2 × u8; record +0x10 + 4·value)
                ["021716BC"] = Hex(OvRaw(6, 0x021716BCu, 2)),
                // FUN_02081A58 (Scenes/Ov06/BattleHit.cs, BattleHitStats.cs): the bit-index table 0x0209FF34 (9 × s32) and
                // the 7 words after it that a nibble 9–15 reads (the string "Battle_MoveManCreate" and its terminator)
                ["0209FF34"] = Hex(a9.AsSpan((int)(0x0209FF34u - load), 0x40)),
                // FUN_02076510's choice branch (Scenes/Ov06/BattleDeckUi.cs): the quadrant table 0x0209F534 (2 × 2 s32) and
                // the word after it, which a touch row y / 0x60 = 2 reads (0x0209F544: 0x0207793C)
                ["0209F534"] = Hex(a9.AsSpan((int)(0x0209F534u - load), 0x14)),
                // ov02 DeckCheck.cpp (Scenes/Ov02/DeckCheckScene.cs): DeckCheck_Add's five obj.aar widgets 0x0215B090
                // (5 × {u8 motion − 0x800000, u8 x, u8 y}); FUN_020797E4's help-arrow offsets 0x02092E3C (4 × {s8 dx, s8 dy})
                ["0215B090"] = Hex(OvRaw(2, 0x0215B090u, 15)),
                ["02092E3C"] = Hex(a9.AsSpan((int)(0x02092E3Cu - load), 8)),
                // ov01 JGalaxyClearList_Create 0x0214E6E8 (Scenes/Ov01/JGalaxyClearList.cs): the hidden-objective string
                // 0x0216BCE4 ("？？？" + terminator); ov12 StageView_Create 0x021C2B58 mode 3: the header text 0x021D450C
                ["0216BCE4"] = Hex(OvRaw(1, 0x0216BCE4u, 8)),
                ["021D450C"] = Hex(OvRaw(12, 0x021D450Cu, 0x1C)),
                // ov01 DeckSelect.cpp (Scenes/Ov01/DeckSelectScene.cs): the sprite table 0x0216C4F0 (12 × {x, y, motion, bank},
                // 0x0215754C), the button records 0x0216C5B0 (7 × 0x28, FUN_02158DC8) and the tab widths 0x02169D74 (3 × s32,
                // DeckSelect_InitDeckData)
                ["0216C4F0"] = Hex(OvRaw(1, 0x0216C4F0u, 0xC0)),
                ["0216C5B0"] = Hex(OvRaw(1, 0x0216C5B0u, 0x118)),
                ["02169D74"] = Hex(OvRaw(1, 0x02169D74u, 12)),
                // DeckSelectPersonal.cpp DeckSelect_PersonalCreate 0x0215E900: the digit fields 0x02169DE0 (2 × 6), the text
                // fields 0x02169DEC (4 × {font, x, y, palette}) and the BG colours 0x02169DFC (kind 1) / 0x02169E12 (kind 2)
                ["02169DE0"] = Hex(OvRaw(1, 0x02169DE0u, 0x48)),
                // StageSelect.cpp: four local button records and two records used with the preview on the touch screen.
                ["02169E28"] = Hex(OvRaw(1, 0x02169E28u, 3 * 0x18)),
                ["02169E70"] = Hex(OvRaw(1, 0x02169E70u, 4 * 0x18)),
                // ov12 StageView.cpp preview (Scenes/Ov01/StageViewPreview.cs): the camera speeds 0x021D0218 (3 × s32, FUN_021C4D68),
                // the gimmick type table 0x021D0254 (12 × u8, ALNodeImp::Create 0x021C3BA8; the range covers both) and the item
                // archive names 0x021D43AC (2 × char* + the strings at 0x021D43C0)
                ["021D0218"] = Hex(OvRaw(12, 0x021D0218u, 0x48)),
                ["021D43AC"] = Hex(OvRaw(12, 0x021D43ACu, 0x34)),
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
            // battle deck screen choice-mode BG maps (ov06 0x02171CF4, 4 × char* by local player; Battle_ComicDeckCreate
            // 0x02152110 sets map [local] on the sub BG3 widget)
            ["battleDeckMaps"] = Enumerable.Range(0, 4).Select(i =>
                OvStr(6, BinaryPrimitives.ReadUInt32LittleEndian(OvRaw(6, 0x02171CF4u + (uint)i * 4, 4)))).ToArray(),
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
                // warp palettes ov02 0x0215C3A4 (5 × char*, indexed by the target galaxy +0x51; JGalaxyWarp_Create
                // 0x0215528C → FUN_0201710C)
                ["warpPalettes"] = Enumerable.Range(0, 5).Select(i =>
                    OvStr(2, BinaryPrimitives.ReadUInt32LittleEndian(OvRaw(2, 0x0215C3A4u + (uint)i * 4, 4)))).ToArray(),
                // 0x0215AFE8 (19 × u32): the stage codes whose <code>_battle.bin palette animation JGalaxyBattle's
                // FUN_0214F264 loads (searched for stage +0x2D, `ldr r0,[r1,r2,lsl #2]`, r2 < 0x13)
                ["battlePaletteCodes"] = Enumerable.Range(0, 19).Select(i =>
                    (int)BinaryPrimitives.ReadUInt32LittleEndian(OvRaw(2, 0x0215AFE8u + (uint)i * 4, 4))).ToArray(),
                // 0x0215BD9C: FUN_0214E008's file stems for stage codes ≥ 0x2B (code − 0x2B; 15 × char*, the table ends
                // with a null pointer at 0x0215BDD8); codes below 0x2B use the series codes 0x0209E840
                ["stageCodesHigh"] = Enumerable.Range(0, 15).Select(i =>
                    OvStr(2, BinaryPrimitives.ReadUInt32LittleEndian(OvRaw(2, 0x0215BD9Cu + (uint)i * 4, 4)))).ToArray(),
                // 0x0215C1D8 (2 × 0x28): JGalaxyBattle's B / Y button records (ALWidgetImp::Create 0x0215001C →
                // FUN_0214DA4C): u32 idle motion, u32 pressed motion, u32 disabled motion, u32 sprite bank (the first
                // 0x10 bytes; position and collision box at +0x10 / +0x1C are written by the static initializer 0x0215B688)
                ["missionButtons"] = Enumerable.Range(0, 2).Select(i =>
                    ReadWords(OvRaw(2, 0x0215C1D8u + (uint)i * 0x28, 0x10))).ToArray(),
            },
            // ov05 KomaList (DeckMake / KomaBook): bottom-button kinds per list mode 0x0216D53F (3 × {s8 count, s8
            // kinds[7]}, ALWidgetImp::Create 0x02150AF0), the button records 0x0216F7B8 (7 × 0x24: u32 group, u32
            // idle motion, u32 pressed motion, u32 shortcut key, s16 x, s16 y, s16 box[4], u32 handler, u32), the
            // sort/filter maps 0x0216F40C (8 bytes, FUN_02151888) / 0x0216F414 (6 bytes), and the name pad strings
            // 0x0216F504 (9 × char*, FUN_02151888)
            ["ov05"] = new Dictionary<string, object>
            {
                ["ranges"] = new Dictionary<string, string>
                {
                    // KomaState page counts, shape-motion bases, page order, and affine map origins.
                    ["0216D5D8"] = Hex(OvRaw(5, 0x0216D5D8u, 0x34)),
                    ["0216D53F"] = Hex(OvRaw(5, 0x0216D53Fu, 0x18)),
                    ["0216F7B8"] = Hex(OvRaw(5, 0x0216F7B8u, 7 * 0x24)),
                    ["0216F40C"] = Hex(OvRaw(5, 0x0216F40Cu, 0x0E)),
                    // J Power (JPower.cpp / JPowerInfo.cpp): 0x0216D738 4 × s8 predecessor-row offset by node link
                    // (FUN_0216458C), 0x0216D73C 3 × 3 × s32 row priority (FUN_02163784 / FUN_02163804), 0x0216D760
                    // s8 per series − 1: characters of the series title kept on the first line (FUN_02166934)
                    ["0216D738"] = Hex(OvRaw(5, 0x0216D738u, 0x54)),
                    // .bss vectors / boxes as the overlay's static initializers 0x0216E864 (JPower) and 0x0216E9D8
                    // (JPowerInfo) leave them; they are built from code immediates (see Ov05StaticInit)
                    ["021711F0"] = Hex(Ov05StaticInit(rom, 0x021711F0u, 0x64)),
                    ["02171430"] = Hex(Ov05StaticInit(rom, 0x02171430u, 0x6C)),
                    // FUN_021646F4's strings: 0x021713CC the koma-name suffix, 0x021713D4 the empty name
                    ["021713CC"] = Hex(OvRaw(5, 0x021713CCu, 9)),
                    // Input (Input.cpp, Input_Add 0x0215F41C): 0x0216D6A0 7 × s8 control → key column (FUN_02160CEC),
                    // 0x0216D6A8 10 × s8 key → control (FUN_02160FD8), 0x0216D6B4 3 × {s16 x, s16 y} font BG
                    // position per page (FUN_021607A4), 0x0216D6C0 5 × 0x18 mode records (Input_Add)
                    ["0216D6A0"] = Hex(OvRaw(5, 0x0216D6A0u, 0x98)),
                    // 0x02170A10 the key template and 0x02170BC8 the 13 control records (0x24 each, as 0x0216F7B8);
                    // their collision boxes (+0x14) are written by the Thumb static initializer 0x0216E6CC
                    ["02170A10"] = Hex(Ov05InputStaticInit(rom, 0x02170A10u, 0x24)),
                    ["02170BC8"] = Hex(Ov05InputStaticInit(rom, 0x02170BC8u, 13 * 0x24)),
                    // 0x0217112C: the full-width space a backspace before the end writes (FUN_02160D30)
                    ["0217112C"] = Hex(OvRaw(5, 0x0217112Cu, 4)),
                },
                // Input's char* tables, each entry read as the fixed number of bytes the code uses (empty = null):
                // 0x02170A84 3 pages × 10 key rows (10 glyphs; rows 8/9 are null; FUN_02161028), 0x021709EC /
                // 0x021709F0 the two mark glyphs (FUN_02160A48), 0x02170AFC 51 and 0x02170A34 20 {from, to} glyph
                // pairs (FUN_02160A48)
                ["inputKeyRows"] = OvPointerBytes(5, 0x02170A84u, 30, 20),
                ["inputMarks"] = OvPointerBytes(5, 0x021709ECu, 2, 2),
                ["inputMarkA"] = OvPointerBytes(5, 0x02170AFCu, 51, 4),
                ["inputMarkB"] = OvPointerBytes(5, 0x02170A34u, 20, 4),
                // FUN_02074374's digit strings (ARM9 table 0x0209E740, 10 × char*), used by J Power's koma names
                ["digitStrings"] = Enumerable.Range(0, 10).Select(i =>
                {
                    uint p = U32(0x0209E740u + (uint)i * 4);
                    int o = (int)(p - load);
                    return Hex(a9.AsSpan(o, Array.IndexOf(a9, (byte)0, o) - o));
                }).ToArray(),
                ["padStrings"] = Enumerable.Range(0, 9).Select(i =>
                {
                    uint p = BinaryPrimitives.ReadUInt32LittleEndian(OvRaw(5, 0x0216F504u + (uint)i * 4, 4));
                    var img = rom.ReadOverlay(rom.Arm9Overlays[5]);
                    int o = (int)(p - rom.Arm9Overlays[5].RamAddress);
                    return Hex(img.AsSpan(o, Array.IndexOf(img, (byte)0, o) - o));
                }).ToArray(),
            },
            // ov12 0x021D4324: the deck-password alphabet, 16 × char* to 16 glyphs (row = high nibble, glyph = low
            // nibble; decoder ov05 FUN_02161D6C, encoder ov01 FUN_0215F1FC)
            ["passwordAlphabet"] = OvPointerBytes(12, 0x021D4324u, 16, 32),
            ["strings"] = new Dictionary<string, string>
            {
                ["commonInfoRandom"] = OvStr(12, 0x021D4084u),
                ["optionClose"] = OvStr(0, 0x02161674u),
            },
        };
        return JsonSerializer.SerializeToUtf8Bytes(doc, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>
    /// Bytes [address, address + n) of overlay 5 after its vector-building static initializers 0x0216E864 (JPower)
    /// and 0x0216E9D8 (JPowerInfo; both in the overlay's init table 0x0216F2F4) have run. Those .bss vectors are
    /// built from the initializers' own immediates, so they are read by running the code: only the instruction
    /// forms these two functions use are accepted (stmdb/ldmia, add/sub sp, add rD,sp,#i, mov/mvn/sub with
    /// immediates, mov rD,rM, ldr rD,=literal, str rS,[sp,#i], bl) and the three callees
    /// FUN_02154CB4 (*r0 = r1 &lt;&lt; 12), FUN_021595F4 (r0[0..2] = *r1, *r2, *r3) and FUN_021509F8 (four s16 r1, r2,
    /// r3, [sp]); anything else throws.
    /// </summary>
    private static byte[] Ov05StaticInit(NdsRom rom, uint address, int n)
    {
        var info = rom.Arm9Overlays[5];
        byte[] img = rom.ReadOverlay(info).ToArray();
        Array.Resize(ref img, Math.Max(img.Length, (int)info.RamSize + (int)info.BssSize));
        uint b = info.RamAddress;
        foreach (uint entry in new[] { 0x0216E864u, 0x0216E9D8u })
        {
            var reg = new (bool Sp, int V)[16];
            var stack = new Dictionary<int, int>();
            int Val((bool Sp, int V) r) => r.Sp ? throw new InvalidDataException("stack address used as a value") : r.V;
            for (uint pc = entry; ; pc += 4)
            {
                uint op = BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan((int)(pc - b)));
                if (op >> 28 != 0xE) throw new InvalidDataException($"0x{pc:X8}: conditional instruction");
                int rd = (int)(op >> 12) & 0xF, rn = (int)(op >> 16) & 0xF;
                if ((op & 0xFFFF0000) == 0xE92D0000) continue;                               // stmdb sp!
                if ((op & 0xFFFF0000) == 0xE8BD0000) { if ((op & 0x8000) != 0) break; continue; }   // ldmia sp!
                if ((op & 0x0E000000) == 0x02000000)                                         // data processing, immediate
                {
                    int rot = (int)((op >> 8) & 0xF) * 2;
                    int imm = (int)System.Numerics.BitOperations.RotateRight(op & 0xFF, rot);
                    int code = (int)(op >> 21) & 0xF;
                    if (rd == 13) continue;                                                  // add / sub sp,sp,#imm
                    if (code == 0xD) reg[rd] = (false, imm);                                 // mov
                    else if (code == 0xF) reg[rd] = (false, ~imm);                           // mvn
                    else if (code == 0x4) reg[rd] = rn == 13 ? (true, imm) : (false, Val(reg[rn]) + imm);   // add
                    else if (code == 0x2) reg[rd] = (false, Val(reg[rn]) - imm);             // sub
                    else throw new InvalidDataException($"0x{pc:X8}: data processing op {code}");
                    continue;
                }
                if ((op & 0x0FFF0FF0) == 0x01A00000) { reg[rd] = reg[op & 0xF]; continue; }   // mov rD,rM
                if ((op & 0x0F7F0000) == 0x051F0000)                                         // ldr rD,[pc,#±imm]
                {
                    uint lit = (op & 0x800000) != 0 ? pc + 8 + (op & 0xFFF) : pc + 8 - (op & 0xFFF);
                    reg[rd] = (false, BinaryPrimitives.ReadInt32LittleEndian(img.AsSpan((int)(lit - b))));
                    continue;
                }
                if ((op & 0x0FFF0000) == 0x058D0000) { stack[(int)(op & 0xFFF)] = Val(reg[rd]); continue; }   // str rS,[sp,#imm]
                if ((op & 0x0F000000) == 0x0B000000)                                         // bl
                {
                    uint target = (uint)(pc + 8 + ((int)(op << 8) >> 6));
                    Span<byte> Dst(int a, int size) => img.AsSpan((int)((uint)a - b), size);
                    int Slot((bool Sp, int V) r) => r.Sp ? stack[r.V] : throw new InvalidDataException("expected a stack slot");
                    if (target == 0x02154CB4u)
                    {
                        if (!reg[0].Sp) throw new InvalidDataException($"0x{pc:X8}: FUN_02154CB4 into memory");
                        stack[reg[0].V] = Val(reg[1]) << 12;
                    }
                    else if (target == 0x021595F4u)
                    {
                        var d = Dst(Val(reg[0]), 12);
                        BinaryPrimitives.WriteInt32LittleEndian(d, Slot(reg[1]));
                        BinaryPrimitives.WriteInt32LittleEndian(d[4..], Slot(reg[2]));
                        BinaryPrimitives.WriteInt32LittleEndian(d[8..], Slot(reg[3]));
                    }
                    else if (target == 0x021509F8u)
                    {
                        var d = Dst(Val(reg[0]), 8);
                        BinaryPrimitives.WriteInt16LittleEndian(d, (short)Val(reg[1]));
                        BinaryPrimitives.WriteInt16LittleEndian(d[2..], (short)Val(reg[2]));
                        BinaryPrimitives.WriteInt16LittleEndian(d[4..], (short)Val(reg[3]));
                        BinaryPrimitives.WriteInt16LittleEndian(d[6..], (short)stack[0]);
                    }
                    else throw new InvalidDataException($"0x{pc:X8}: call to 0x{target:X8}");
                    continue;
                }
                throw new InvalidDataException($"0x{pc:X8}: instruction 0x{op:X8} not handled");
            }
        }
        return img.AsSpan((int)(address - b), n).ToArray();
    }

    /// <summary>
    /// Bytes [address, address + n) of overlay 5 after Input's Thumb static initializer 0x0216E6CC (in the init
    /// table 0x0216F2F4) has run: it writes the collision boxes of the control records 0x02170BC8 (+0x14) and the
    /// key template 0x02170A10 (+0x14) with FUN_021509F8 (four s16 r1, r2, r3, [sp] into a stack vector) and
    /// FUN_021546B4 (copy 8 bytes). Only the Thumb forms that function uses are accepted (push/pop, add/sub sp,
    /// mov rD,#i, add rD,rS,#i, sub rD,#i, str rS,[sp,#i], add rD,sp,#i, ldr rD,[pc,#i], blx to those two
    /// callees); anything else throws.
    /// </summary>
    private static byte[] Ov05InputStaticInit(NdsRom rom, uint address, int n)
    {
        var info = rom.Arm9Overlays[5];
        byte[] img = rom.ReadOverlay(info).ToArray();
        uint b = info.RamAddress;
        var reg = new (bool Sp, int V)[16];
        var stack = new byte[0x200];
        int Val((bool Sp, int V) r) => r.Sp ? throw new InvalidDataException("stack address used as a value") : r.V;
        int Slot((bool Sp, int V) r) => r.Sp ? r.V : throw new InvalidDataException("expected a stack address");
        for (uint pc = 0x0216E6CCu; ; pc += 2)
        {
            int op = BinaryPrimitives.ReadUInt16LittleEndian(img.AsSpan((int)(pc - b)));
            int rd = op & 7, rs = (op >> 3) & 7, i8 = op & 0xFF, r8 = (op >> 8) & 7;
            if ((op & 0xFF00) == 0xB500 || (op & 0xFF00) == 0xB000) continue;              // push {…lr} / add|sub sp,#i
            if (op == 0xBD00) break;                                                       // pop {pc}
            if ((op & 0xF800) == 0x2000) { reg[r8] = (false, i8); continue; }              // mov rD,#i8
            if ((op & 0xFE00) == 0x1C00) { reg[rd] = (false, Val(reg[rs]) + ((op >> 6) & 7)); continue; }   // add rD,rS,#i3
            if ((op & 0xF800) == 0x3800) { reg[r8] = (false, Val(reg[r8]) - i8); continue; }   // sub rD,#i8
            if ((op & 0xF800) == 0x9000) { BinaryPrimitives.WriteInt32LittleEndian(stack.AsSpan(i8 * 4), Val(reg[r8])); continue; }   // str rS,[sp,#i]
            if ((op & 0xF800) == 0xA800) { reg[r8] = (true, i8 * 4); continue; }           // add rD,sp,#i
            if ((op & 0xF800) == 0x4800)                                                   // ldr rD,[pc,#i]
            {
                uint lit = ((pc + 4) & ~3u) + (uint)i8 * 4;
                reg[r8] = (false, BinaryPrimitives.ReadInt32LittleEndian(img.AsSpan((int)(lit - b))));
                continue;
            }
            if ((op & 0xF800) == 0xF000)                                                   // blx imm (two halfwords)
            {
                int lo = BinaryPrimitives.ReadUInt16LittleEndian(img.AsSpan((int)(pc + 2 - b)));
                if ((lo & 0xF800) != 0xE800) throw new InvalidDataException($"0x{pc:X8}: not a blx");
                int hi = (op & 0x7FF) << 21 >> 21;
                uint target = (uint)((pc + 4 + (hi << 12) + ((lo & 0x7FF) << 1)) & ~3);
                pc += 2;
                if (target == 0x021509F8u)
                {
                    var d = stack.AsSpan(Slot(reg[0]), 8);
                    BinaryPrimitives.WriteInt16LittleEndian(d, (short)Val(reg[1]));
                    BinaryPrimitives.WriteInt16LittleEndian(d[2..], (short)Val(reg[2]));
                    BinaryPrimitives.WriteInt16LittleEndian(d[4..], (short)Val(reg[3]));
                    BinaryPrimitives.WriteInt16LittleEndian(d[6..], (short)BinaryPrimitives.ReadInt32LittleEndian(stack));
                }
                else if (target == 0x021546B4u)
                    stack.AsSpan(Slot(reg[1]), 8).CopyTo(img.AsSpan((int)((uint)Val(reg[0]) - b), 8));
                else throw new InvalidDataException($"0x{pc:X8}: call to 0x{target:X8}");
                continue;
            }
            throw new InvalidDataException($"0x{pc:X8}: instruction 0x{op:X4} not handled");
        }
        return img.AsSpan((int)(address - b), n).ToArray();
    }

    private static readonly Encoding ShiftJis = CreateShiftJis();

    private static Encoding CreateShiftJis()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(932);
    }
}

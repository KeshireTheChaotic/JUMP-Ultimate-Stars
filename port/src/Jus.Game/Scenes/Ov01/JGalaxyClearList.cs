using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// JGalaxyClearList.cpp (ov01): JGalaxyClearList_Create 0x0214E6E8 (mission, result mode), start FUN_0214F538, destroy
/// FUN_0214F488. The mission's objective list on the sub engine (bottom screen while FUN_02043264(0) is in force).
/// <para>Flags (work +0x68): bit 0 = result mode (param 2), bit 1 = the sixth objective is shown, bit 2 = stage work
/// 0x020AFEE4 bit 0, bits 3–8 = objective i cleared (save +0x3DCC + mission bit i), bits 9–14 = objective i's text is
/// revealed, bits 15–20 = objective i has a second index (+0x12 ≠ −1). +0x60 = the number of objectives with a text
/// (+0x10 ≠ −1); their strings come from bin/clearlst.bin (ClearlstData_Create main 0x020751D4, FUN_02075284: string i
/// at 4i + u32 [4i]).</para>
/// <list type="bullet">
/// <item>Save side effect: when the mission's +0x74 and +0x76 are not −1 and bit (+0x76) of save +0x8F4 (0x020B0BAC) is
/// set, save +0x3DCC + mission |= 0x20 and FUN_02073114(+0x3DCC + mission, 1) marks it dirty (asm 0x0214E9C8…0x0214EA14).</item>
/// <item>More than 5 objectives: bit 1 is set when the mission byte has 0x20 or progress flag 8 (save +0x8D8) is set, or
/// in result mode with stage work +0x4B ≥ 5 and +0x4C bit 5; otherwise it is cleared and a count above 5 drops by 1.</item>
/// <item>Revealed = cleared, plus the first objective (in list order) that is not cleared. With bit 1, bit 5 of
/// revealed is set when it is already set or the galaxy's bit in save +0xA70 (0x020B0D28) is set.</item>
/// </list>
/// <para>Presentation (sub engine): BG1 (64×32, priority 1) the text layer (FUN_0203687C(0x20, 0x20)), BG2 (64×32,
/// priority 2) <c>jgalaxy/victory00.atm/.dig</c>, or <c>victory01.atm</c> with <c>victory00.dig</c> when bit 1 is set
/// (FUN_0214F988 / FUN_0214F9E8), BG3 (32×32, priority 3) <c>info/bg</c> scrolled by a jus_TagIPCT "Position" controller
/// from (0, 0) to (256, −256) over 0x400 frames, flag 2 (wraps). Map rows count·3 + 4 … 0x12, columns 0…31 of the BG2 map
/// get palette 11 (map vfunc 0x88 = jus_Class_0209b4f0::vfunc_34 0x020497DC: entry bits 12–15). Root node +0 (jus_TagNDGR)
/// with a code-built motion: Position x −256 at frame 0, 0 at frame 8 ('LI'), then x = −256 and the motion stopped (vfunc
/// 0x70) until FUN_0214F538 plays it (vfunc 0x6C). BG2, BG1 and the objective widgets are parented to it (vfunc 0xD4);
/// the frame 0x12000 is only linked (vfunc 0xB4), so it stays put.</para>
/// <para>OBJs from <c>jgalaxy/victory_obj.aar</c> (bank 0x12000) on display 0x0203B3F4: the frame 0x12000 at (0x80, 0)
/// DrawPrio 0x61; per objective i an icon 0x12001 (second index set) or 0x12002 at (0xE4, 0x20 + 24i) DrawPrio 100 and a
/// check mark 0x12003 at the same place, DrawPrio 0x62, shown when objective i is cleared (positions from the static
/// initializer 0x0216A2A0: 0x0216BC0C = (0x80, 0), 0x0216BC18 = (0xE4, 0x20), 0x0216BC24 = (0x17, 0x20)). With more than
/// 5 objectives and bit 1 clear, the sixth icon and check mark are hidden.</para>
/// <para>Texts (font/jskfont.aft, vfunc 0xA4(1), palette vfunc 0xA8(6) = +0x173): objectives 0 and 1 as OBJ text
/// (FUN_021C5F88 → ALTextDS_Part 0x021D4B9C) at (0x17, 0x22 + 24i), DrawPrio 0x63; objectives 2… as ALTextDS::Create(0xE0,
/// 0x18) on BG1 at (0x17, 0x20 + 24i) with the print cursor at (0x17 &amp; 7, 2) (slot 32 0x021C762C sets +0x104/+0x106;
/// the BG text is placed on whole tiles). The text is the objective's string when revealed, else "？？？" (0x0216BCE4).</para>
/// <para>Result-mode reveal <see cref="Reveal"/> = FUN_0214F558 (scene 19, ResultMission's +0x3C callback 0x0214E370).</para>
/// Layers: BG1 0x1000, BG2 0x2000, BG3 0x3000 (priorities 1-3); the OBJs and OBJ texts (DrawPrio 0x61-0x64) have priority
/// 1, so they are in front of all three (at equal priority an OBJ is in front of a BG).
/// </summary>
public sealed class JGalaxyClearList
{
    public const int FrameX = 0x80, IconX = 0xE4, IconY0 = 0x20, TextX = 0x17, RowStep = 24;
    public const int SlideFrames = 8;

    private readonly TileBackground _info, _victory;
    private readonly Widget _infoNode = new();
    private readonly List<(TextCanvas Canvas, int X, int Y)> _bgTexts = [];
    private readonly List<TextCanvas> _canvases = [];                                     // +0x24 + 4i (their text)
    private readonly byte[][] _strings;                                                   // +0x48 + 4i
    private readonly List<string> _texts = [];
    private readonly JusGame _game;

    /// <summary>Work +0x68.</summary>
    public int Flags { get; }
    /// <summary>Work +0x60.</summary>
    public int Count { get; }
    /// <summary>The root node (+0): slides in from x = −256.</summary>
    public Widget Root { get; } = new();
    public SpriteWidget Frame { get; }
    public IReadOnlyList<SpriteWidget> Icons { get; }
    public IReadOnlyList<SpriteWidget> Checks { get; }
    /// <summary>The objective texts as printed (string or "？？？").</summary>
    public IReadOnlyList<string> Texts => _texts;

    public JGalaxyClearList(JusGame game, ResourceManager res, JGalaxyData data, int mission, bool resultMode, Stage stage)
    {
        _game = game;
        var save = game.Globals.Save;
        var img = save.Image.Data;
        var m = data.Missions[mission].Raw;
        var tables = game.Tables ?? throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");
        byte[] clearlst = res.Read("bin/clearlst.bin");                                // ClearlstData_Create 0x020751D4

        // save side effect (asm 0x0214E9C8…0x0214EA14)
        short f74 = BinaryPrimitives.ReadInt16LittleEndian(m.AsSpan(0x74)), f76 = BinaryPrimitives.ReadInt16LittleEndian(m.AsSpan(0x76));
        if (f74 != -1 && f76 != -1 && (BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan(0x8F4 + (f76 >> 5) * 4)) & (1u << (f76 & 31))) != 0)
        {
            img[0x3DCC + mission] |= 0x20;
            save.Dirty.Add((0x3DCC + mission, 1));                                      // FUN_02073114
        }

        int flags = (resultMode ? 1 : 0) | (game.Globals.Stage.Raw[8] & 1) << 2;      // 0x020AFEE4
        int count = 0, n = m[0x0B];
        var strings = new byte[Math.Min(n, 6)][];
        for (int i = 0; i < n && i < 6; i++)
        {
            int o = 0x10 + i * 0x14;
            if ((img[0x3DCC + mission] & (1 << i)) != 0) flags |= 1 << (3 + i);
            if (BinaryPrimitives.ReadInt16LittleEndian(m.AsSpan(o + 2)) != -1) flags |= 1 << (15 + i);
            short t = BinaryPrimitives.ReadInt16LittleEndian(m.AsSpan(o));
            if (t == -1) strings[i] = [];                                               // 0x0216BC5C: ""
            else { count++; strings[i] = ClearString(clearlst, t); }
        }
        if (n > 5)
        {
            if ((img[0x3DCC + mission] & 0x20) == 0 && (save.ProgressFlags & 8) == 0)
            {
                if (!resultMode || (sbyte)game.Globals.Stage.Raw[0x4B] < 5 || (game.Globals.Stage.Raw[0x4C] & 0x20) == 0)
                {
                    flags &= ~2;
                    if (count > 5) count--;
                }
                else flags |= 2;
            }
            else flags |= 2;
        }
        int cleared = flags >> 3 & 0x3F, revealed = cleared;
        for (int i = 0; i < count; i++)
            if ((cleared & 1 << i) == 0) { revealed |= 1 << i; break; }
        if ((flags & 2) != 0)
        {
            int galaxy = data.Planets[data.Stages[m[0x0A]].Planet].Galaxy;
            if ((revealed & 0x20) != 0 || (BinaryPrimitives.ReadUInt32LittleEndian(img.AsSpan(0xA70 + (galaxy >> 5) * 4)) & (1u << (galaxy & 31))) != 0)
                revealed |= 0x20;
            else revealed &= ~0x20;
        }
        flags = flags & ~(0x3F << 9) | revealed << 9;
        Flags = flags;
        Count = count;

        // root node and its slide (FUN_02023940 / FUN_02023C60 / FUN_02023C80, vfunc 0x70)
        var dm = new DynamicMotionSet();
        Root.DynamicMotions = dm;
        Root.X = unchecked((int)0xFFF00000);
        dm.AddPositionKey(Root, 0);
        Root.X = 0;
        dm.AddPositionKey(Root, SlideFrames);
        dm.SetCurve(LinearInterpolator.Linear);
        Root.X = unchecked((int)0xFFF00000);
        stage.Add(Root);

        // BG3 info/bg + its scroll controller
        _info = new TileBackground(DsigImage.Load(res, "info/bg.dig"), AltmMap.Load(res, "info/bg.atm"));
        stage.Add(_infoNode);
        // jus_TagIPCT(.., 'LI', (0, 0, 0), (0x100000, 0xFFF00000, 0), 0x400, 2); flag 1 clear → it repeats
        // (jus_TagIPCT::vfunc_42 0x02013A50: vfunc 0xA8 = (+0x40 & 1) == 0)
        _infoNode.Attach(Tween.Position(_infoNode, 0x100000, unchecked((int)0xFFF00000), 0x400, Tween.FlagWrap, repeat: true));

        // BG2 victory
        bool six = (flags & 2) != 0;
        _victory = new TileBackground(DsigImage.Load(res, "jgalaxy/victory00.dig"),
            AltmMap.Load(res, six ? "jgalaxy/victory01.atm" : "jgalaxy/victory00.atm"));
        var map = _victory.Map;
        for (int y = count * 3 + 4; y < 0x13; y++)
            for (int x = 0; x < 0x20; x++)
                if (y < map.Height && x < map.Width)
                    map.Entries[y * map.Width + x] = (ushort)(map.Entries[y * map.Width + x] & 0xFFF | 0xB << 12);

        // OBJs
        res.Mount("jgalaxy/victory_obj.aar");
        var bank = new DstxBank(res.Read(0x12000, (byte)'@'));
        var motions = new AlmtMotionSet(res.Read(0x12000, (byte)'A'));
        Frame = stage.Add(new SpriteWidget(bank, motions, 0x12000) { DrawPrio = 0x61000 });
        Frame.SetPixelPosition(FrameX, 0);
        var icons = new List<SpriteWidget>();
        var checks = new List<SpriteWidget>();
        for (int i = 0; i < count; i++)
        {
            var icon = Root.Add(new SpriteWidget(bank, motions, (flags >> 15 & 1 << i) != 0 ? 0x12001 : 0x12002) { DrawPrio = 100 << 12 });
            icon.SetPixelPosition(IconX, IconY0 + i * RowStep);
            var check = Root.Add(new SpriteWidget(bank, motions, 0x12003) { DrawPrio = 0x62000 });
            check.SetPixelPosition(IconX, IconY0 + i * RowStep);
            check.Visible = (cleared & 1 << i) != 0;
            icons.Add(icon);
            checks.Add(check);
        }
        if (count > 5 && !six) { icons[5].Visible = false; checks[5].Visible = false; }
        Icons = icons;
        Checks = checks;
        _strings = strings;

        // texts
        var font = AlftFont.Load(game.Platform.Assets, "font/jskfont.aft");
        byte[] unknown = tables.ReadRange(0x0216BCE4, 7);                               // "？？？"
        for (int i = 0; i < count; i++)
        {
            var s = (revealed & 1 << i) != 0 ? strings[i] : unknown;
            _texts.Add(ShiftJis.Decode(s));
            int y = IconY0 + i * RowStep;
            if (i < 2)
            {
                var c = new TextCanvas(font, 0x100, 0x20) { PaletteIndex = 6 };
                c.Print(s);
                var w = Root.Add(new TextWidget(c) { DrawPrio = 0x63000 });
                w.SetPixelPosition(TextX, y + 2);
                _canvases.Add(c);
            }
            else
            {
                var c = new TextCanvas(font, 0xE0, 0x18, tiles: true) { PaletteIndex = 6, CursorX = TextX & 7, CursorY = 2 };
                c.Print(s);
                _bgTexts.Add((c, TextX & ~7, y));
                _canvases.Add(c);
            }
        }
    }

    /// <summary>
    /// FUN_0214F558 (asm 0x0214F558…0x0214F704), for each objective i &lt; +0x60:
    /// <list type="bullet">
    /// <item>Flags bit 2 set (stage work 0x020AFEE4 bit 0, the stage was cleared): when stage work +0x4C (0x020AFF28) has
    /// bit i, the text of +0x24 + 4i is cleared (text vfunc 0x70 = ALTextDS_021d4a2c::vfunc_28 0x021C947C: cursor 0, 0),
    /// for i ≥ 2 the cursor is set to (0x17 &amp; 7, 2) (vfunc 0x80), the objective's string is printed (vfunc 0x68), and
    /// the check mark +0xC + 4i gets motion 0x12003, played (vfunc 0x6C) and shown (vfunc 0xD8(1)).</item>
    /// <item>Bit 2 clear: an objective that is revealed (flags bits 9–14) but not cleared (bits 3–8) gets motion 0x12004
    /// on its check mark, played and shown.</item>
    /// </list>
    /// Not translated: the text widget's vfunc 0xC4 between the clear and the print (not traced).
    /// </summary>
    public void Reveal()
    {
        var stage = _game.Globals.Stage.Raw;
        for (int i = 0; i < Count; i++)
        {
            if ((Flags & 4) != 0)
            {
                if ((stage[0x4C] & 1 << i) == 0) continue;
                var c = _canvases[i];
                c.Clear();
                if (i >= 2) { c.CursorX = TextX & 7; c.CursorY = 2; }
                c.Print(_strings[i]);
                _texts[i] = ShiftJis.Decode(_strings[i]);
                Checks[i].SetMotion(0x12003);
                Checks[i].Visible = true;
            }
            else
            {
                if ((Flags >> 9 & 1 << i) == 0 || (Flags >> 3 & 1 << i) != 0) continue;
                Checks[i].SetMotion(0x12004);
                Checks[i].Visible = true;
            }
        }
    }

    /// <summary>FUN_02075284: string <paramref name="i"/> of bin/clearlst.bin.</summary>
    public static byte[] ClearString(byte[] file, int i)
    {
        int o = 4 * i + BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4 * i));
        int e = Array.IndexOf(file, (byte)0, o);
        return file[o..(e < 0 ? file.Length : e)];
    }

    /// <summary>FUN_0214F538: play the root's motion (vfunc 0x6C).</summary>
    public void Start()
    {
        Root.DynamicMotions!.Bind(0);
        Root.DynamicMotions.Restart();
    }

    /// <summary>The info/bg position (pixels) its controller has reached.</summary>
    public (int X, int Y) InfoPosition => (_infoNode.X >> 12, _infoNode.Y >> 12);

    /// <summary>The three BG layers back to front (BG3, BG2, BG1); the OBJs are drawn by the stage afterwards.</summary>
    public void DrawLayers(IScreen screen)
    {
        // a BG node's position scrolls its layer the other way (the map wraps: 64×32 / 32×32 tile maps)
        _info.ScrollX = -(_infoNode.X >> 12);
        _info.ScrollY = -(_infoNode.Y >> 12);
        _info.Draw(screen);
        int rx = Root.X >> 12;
        _victory.ScrollX = -rx;
        _victory.ScrollY = 0;
        _victory.DrawOver(screen);
        foreach (var (c, x, y) in _bgTexts) DrawWrapped(screen, c, x + rx, y);
    }

    private static void DrawWrapped(IScreen screen, TextCanvas c, int x, int y)
    {
        // the BG1 map is 512 px wide: what leaves one side comes back on the other
        c.Draw(screen, x, y);
        if (x < 0) c.Draw(screen, x + 512, y);
    }
}

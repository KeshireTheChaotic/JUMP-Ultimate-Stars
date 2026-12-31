using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov00;

/// <summary>
/// Native CommonInfo (CommonInfo.cpp, overlay 12): the "helper" information window, created by
/// CommonInfo::CommonInfo_Create 0x021BCF1C(icon, recolour, engine, character). This translation covers
/// the sub-engine variant (engine = 1), which Option uses for the top screen while the screens are
/// swapped; the main-engine variant (engine = 0) differs only in its layers and text placement.
///
/// Work (0xA4 bytes): +0x40 icon, +0x44 icon shown, +0x48 message, +0x4C message shown, +0x50 character
/// (-1 = random, the save's +0x8DE when the argument is -1), +0x54 engine, +0x58 line being printed,
/// +0x60 background counter.
/// - Layers (sub engine): BG2 info/bg (32x32, scrolled (n&gt;&gt;2, −(n&gt;&gt;2)) by FUN_021BDA04 each frame),
///   BG1 info/win (starts at y −120), BG3 the character portrait info/chr/&lt;code&gt;.dig/.atm (FUN_021BDBD8,
///   a child of the window), BG0 three text lines (ALTextDS 0xE0×0x10 at (0x10, 0x80 + 16·i), palette 0).
/// - Sprites: info/icon.aar 0x700000 + icon at (−128, 24) sliding right 21 px per frame to x = 10
///   (0x021BDA2C); info/mess.aar 0x701000 at (128, 192), 0x021BCF1C (its cell is 256x96 around x).
/// - Slide-in task 0x021BD800: window y += 15, mess y −= 12 per frame until the window is below 0, then
///   window y = 0, mess y = 96 and the message task 0x021BD8B8 starts.
/// - Message task 0x021BD8B8: a new icon is placed and slid in; a new message (FUN_021BD730) first clears
///   the three lines, then prints one line per frame from bin/info/&lt;name&gt;.bin (in bin/InfoDeck.aar;
///   message m = three s32 offsets at m·0xC, each relative to itself).
/// - Character change FUN_021BD590 hides the window, reloads the portrait and the message file and
///   slides the window in again, then shows the current message again.
///
/// The series-code table arm9 0x0209E840 maps a character index &gt; 0 to its file stem (e.g. "es"); it comes
/// from the exported JUS tables (<see cref="SeriesCode"/>, set by <see cref="JusGame"/>); character 0 uses the
/// literal paths "jump"/"jp" of FUN_021BDA94 / FUN_021BDBD8. Character -1 picks a random owned helper with
/// the engine RNG: FUN_02031070(*(0x020A0DA8)+4) % count (FUN_0200d338) = <see cref="JusGame.BattleRandom"/>.
/// The 8193 substitution (+0x8E/+0xA0, FUN_02074080) uses NativeMessageText with the native 20-unit cap.
/// </summary>
public sealed class CommonInfo
{
    private readonly JusGame _game;
    private readonly ResourceManager _res;
    private readonly AlftFont _font;
    private readonly TileBackground _bg, _win;
    private TileBackground? _portrait;
    private readonly DstxBank _iconBank, _messBank;
    private readonly AlmtMotionSet _iconMotions, _messMotions;
    private SpriteActor? _icon;
    private readonly SpriteActor _mess;
    private readonly TextCanvas[] _lines = new TextCanvas[3];
    private readonly bool[] _lineVisible = new bool[3];
    private byte[] _messages = [];
    private readonly byte[] _names;

    private int _iconId, _iconShown = -1;          // +0x40, +0x44 (piVar1[0x11] = -1)
    private int _message = -1, _messageShown = -1; // +0x48, +0x4C
    private int _line = -1;                        // +0x58
    private readonly int _engine;
    private byte[]? _parameter;
    private int _counter;                          // +0x60
    private int _winY, _messY, _iconX;             // 20.12
    private bool _iconSliding, _sliding;

    /// <summary>+0x50: the character whose portrait and messages are shown.</summary>
    public int Character { get; private set; }

    /// <summary>CommonInfo_Create(icon, title, 1, character): <paramref name="character"/> = -1 takes the
    /// save's +0x8DE. Title -1 keeps the images' own colours. <paramref name="background"/>: the scene's own "info/bg.dig". Images
    /// are shared by name (0x02035C90, upper and lower case differ), so the title's colours go into the scene's background too;
    /// ov03's scenes load "Info/bg.dig" instead, a second copy that keeps its colours.</summary>
    public CommonInfo(JusGame game, int icon, int character = -1, int title = -1, int engine = 1, DsigImage? background = null)
    {
        _game = game;
        _engine=engine;
        _iconId = icon;
        Character = character == -1 ? (sbyte)game.Globals.Save.Image.Data[0x8DE] : character;
        _res = new ResourceManager(game.Platform.Assets);
        _names = _res.Read("bin/infoname.bin");                          // FUN_021BD4D4(infoname), vfunc 0x2C(0)
        _res.Mount("info/info.aar");
        _bg = new TileBackground(background ?? DsigImage.Load(_res, "info/bg.dig"), AltmMap.Load(_res, "info/bg.atm"));
        _win = new TileBackground(DsigImage.Load(_res, "info/win.dig"), AltmMap.Load(_res, "info/win.atm"));
        if (title >= 0)
        {
            if (game.Tables?.CommonInfoTitles is { } titles && title < titles.Background.Length / 0x1E && title < titles.Window.Length / 0x1E)
            {
                SetTheme(_bg.Image, titles.Background, title, 0xD1);
                SetTheme(_win.Image, titles.Window, title, 0xE1);
            }
            else game.Platform.Log($"CommonInfo: title {title} unavailable (ov12 0x021D0140/0x021D019A); re-run jus extract");
        }
        _font = new AlftFont(_res.Read("font/jskfont.aft"));
        // engine 0: texts of the 3D layer (jus_Display_Main3D, FUN_021CAA0C); engine 1: ALTextDS::Create on a BG layer
        for (int i = 0; i < 3; i++) _lines[i] = new TextCanvas(_font, 0xE0, 0x10, tiles: engine != 0) { PaletteIndex = 0 };  // vfunc 0xA8(0)
        _res.Mount("info/icon.aar");
        _res.Mount("info/mess.aar");
        _iconBank = new DstxBank(_res.Read(0x700000, (byte)'@'));
        _iconMotions = new AlmtMotionSet(_res.Read(0x700000, (byte)'A'));
        _messBank = new DstxBank(_res.Read(0x701000, (byte)'@'));
        _messMotions = new AlmtMotionSet(_res.Read(0x701000, (byte)'A'));
        _mess = new SpriteActor(_messBank, _messMotions, 0x701000);
        Load();                                                            // FUN_021BDBD8 + FUN_021BDA94
        StartSlide();
    }

    /// <summary>CommonInfo_Create 0x021BCF1C → FUN_02029C68(palette, colours, first, 15): the colours of an area (0 = communication,
    /// 1 = J Arena) over those of the image (compared with the original in melonDS, 2026-12-29).</summary>
    private static void SetTheme(DsigImage image, byte[] titles, int title, int first)
    {
        for (int i = 0; i < 15; i++)
            image.Palette555[first + i] = BinaryPrimitives.ReadUInt16LittleEndian(titles.AsSpan(title * 0x1E + i * 2, 2));
        image.Refresh();
    }

    /// <summary>The message currently requested (+0x48).</summary>
    public int Message => _message;
    /// <summary>The text of line <paramref name="i"/> as printed so far ("" while hidden).</summary>
    public string LineText(int i) => _lineVisible[i] ? _lineTexts[i] : "";
    private readonly string[] _lineTexts = ["", "", ""];
    public bool SlidingIn => _sliding;

    /// <summary>FUN_021BD730(info, message, 0).</summary>
    public void SetScriptText(byte[] text)
    {
        _message = _messageShown = -1;
        var lines = ShiftJis.Decode(text).Split('\n');
        for(int i=0;i<3;i++){ClearLine(i);if(i<lines.Length){_lines[i].Print(lines[i]);_lineTexts[i]=lines[i];_lineVisible[i]=true;}}
    }

    public void Show(int message,byte[]? parameter=null)
    {
        if (_message == message) return;
        _message = message;
        _parameter=parameter?.ToArray();
        _line = -1;
        _messageShown = -1;
    }

    /// <summary>FUN_021BD7C0(info, line, text): clears line <paramref name="line"/> (FUN_021BD794), prints
    /// <paramref name="text"/> into it and hides it; +0x58 / +0x48 / +0x4C = −1 and +0xA1 = 1, so the message task
    /// 0x021BD8B8 waits one frame (+0x58 = 0), then shows one line per frame (all three lines, +0xA1 = 0 after the
    /// third). A later <see cref="Show"/> with any message prints that message again.</summary>
    public void SetLine(int line, ReadOnlySpan<byte> text)
    {
        ClearLine(line);
        _lines[line].Print(text);
        _lineTexts[line] = ShiftJis.Decode(text.ToArray());
        _line = -1;
        _message = -1;
        _messageShown = -1;
        _revealLines = true;
    }

    private bool _revealLines;                     // +0xA1

    /// <summary>FUN_021BD72C: the icon id.</summary>
    public void SetIcon(int icon) => _iconId = icon;

    /// <summary>FUN_021BD710(info, character): the character's name from bin/infoname.bin (entry
    /// i·4, relative to itself). -1 returns the string at ov12 0x021D4084 (exported JUS tables,
    /// <see cref="RandomName"/>).</summary>
    public byte[] Name(int character)
    {
        if (character < 0) return ShiftJis.Encode(RandomName);       // ov12 0x021D4084 (exported JUS tables)
        int o = character * 4;
        if (o + 4 > _names.Length) return [];
        o += BinaryPrimitives.ReadInt32LittleEndian(_names.AsSpan(o));
        int end = Array.IndexOf(_names, (byte)0, o);
        return _names.AsSpan(o, (end < 0 ? _names.Length : end) - o).ToArray();
    }

    /// <summary>FUN_021BD590(info, character): switch characters (hide, reload, slide in again, show the
    /// message again).</summary>
    public void SetCharacter(int character)
    {
        if (Character == character) return;
        Character = character;
        int message = _message;
        for (int i = 0; i < 3; i++) ClearLine(i);                          // FUN_021BD764
        Load();
        _message = -1;
        Show(message);
        _iconShown = -1;                                                   // piVar1[0x11] = -1
        _icon = null;
        StartSlide();
    }

    private void StartSlide()
    {
        _winY = -0x78000;                                                  // (0, 0xFFF88000)
        _messY = 0xC000;                                                   // mess at (8, 12)
        _sliding = true;
    }

    /// <summary>FUN_021BDBD8 (portrait; character -1 = random among the owned helpers, save +0x8EC
    /// bits 0..0x29) and FUN_021BDA94 (message file).</summary>
    private void Load()
    {
        if (Character == -1)
        {
            var owned = new List<int>();
            for (int i = 0; i < 0x2A; i++)
                if ((BinaryPrimitives.ReadUInt32LittleEndian(_game.Globals.Save.Image.Data.AsSpan(0x8EC + (i >> 5) * 4)) & (1u << (i & 31))) != 0)
                    owned.Add(i);
            // FUN_02031070(*(0x020A0DA8)+4), then FUN_0200d338 (unsigned divide; the remainder indexes the list)
            Character = owned.Count == 0 ? 0 : owned[(int)(_game.BattleRandom.Next() % (uint)owned.Count)];
        }
        string? code = SeriesCode(Character);
        if (code is null)
        {
            _game.Platform.Log($"CommonInfo: series code of character {Character} missing (JUS tables not exported, arm9 0x0209E840); showing character 0");
            code = "";
        }
        string chr = code.Length == 0 ? "jp" : code, bin = code.Length == 0 ? "jump" : code;
        var chrArchive = _res.Mount("info/chr/chr.aar");
        try
        {
            _portrait = new TileBackground(DsigImage.Load(_res, $"info/chr/{chr}.dig"), AltmMap.Load(_res, $"info/chr/{chr}.atm"));
        }
        finally { _res.Unmount(chrArchive); }
        var deck = _res.Mount("bin/InfoDeck.aar");
        try { _messages = _res.Read($"bin/info/{bin}.bin"); }
        finally { _res.Unmount(deck); }
    }

    /// <summary>The file stem of a character's portrait/messages: arm9 table 0x0209E840 (index 0 is
    /// special-cased by the callers), from the exported JUS tables; without them only character 0 resolves.</summary>
    public static Func<int, string?> SeriesCode { get; set; } = c => c == 0 ? "" : null;

    /// <summary>The "random" entry's name (ov12 0x021D4084) and Option's "close" entry (ov00 0x02161674), from the
    /// exported JUS tables; empty when the data predates them.</summary>
    public static string RandomName { get; set; } = "";
    public static string CloseName { get; set; } = "";

    private void ClearLine(int i)
    {
        _lines[i].Clear();
        _lineTexts[i] = "";
        _lineVisible[i] = false;
    }

    private byte[] MessageLine(int message, int line)
    {
        int o = message * 0xC + line * 4;
        if (o<0||o + 4 > _messages.Length) return [];
        o += BinaryPrimitives.ReadInt32LittleEndian(_messages.AsSpan(o));
        if (o < 0 || o >= _messages.Length) return [];
        int end = Array.IndexOf(_messages, (byte)0, o);
        return _messages.AsSpan(o, (end < 0 ? _messages.Length : end) - o).ToArray();
    }

    /// <summary>One frame of the window's task (slide-in 0x021BD800 or messages 0x021BD8B8), then the
    /// background step FUN_021BDA04.</summary>
    public void Update()
    {
        if (_sliding)
        {
            _winY += 0xF000;
            _messY -= 0xC000;
            if (_winY > 0)
            {
                _winY = 0;
                _messY = 0x60000;
                _sliding = false;
            }
        }
        else
        {
            if (_iconShown != _iconId)
            {
                _iconShown = _iconId;
                _icon = new SpriteActor(_iconBank, _iconMotions, 0x700000 + _iconId) { StepsLast = true };
                _iconX = -0x80000;
                _iconSliding = true;
            }
            if (_messageShown != _message)
            {
                if (_line == -1)
                {
                    _line = 0;
                    for (int i = 0; i < 3; i++) ClearLine(i);
                }
                else
                {
                    var t = MessageLine(_message, _line);
                    if(_parameter is not null)t=NativeMessageText.Substitute(t,_parameter,20);
                    _lines[_line].Print(t);
                    _lineTexts[_line] = ShiftJis.Decode(t);
                    _lineVisible[_line] = true;
                    if (++_line > 2){_messageShown = _message;_parameter=null;}
                }
            }
            if (_revealLines)                                              // 0x021BD8B8, +0xA1
            {
                if (_line == -1) _line = 0;
                else
                {
                    _lineVisible[_line] = true;
                    if (++_line > 2) _revealLines = false;
                }
            }
        }
        if (_iconSliding)                                                  // 0x021BDA2C
        {
            _iconX += 0x15000;
            if (_iconX > 0xA000) { _iconX = 0xA000; _iconSliding = false; }
        }
        _icon?.Update();
        _mess.Update();
        _counter++;
    }

    /// <summary>Draw the window on <paramref name="screen"/> in DS layer order. BG priorities (layer vfunc
    /// 0x10 in CommonInfo_Create / FUN_021BDBD8): bg 3, win 2, portrait 1, text 0. The sprites are OBJs
    /// whose priority is DrawPrio / 64 (FUN_021BBDE0 → drawable vfunc 0x10 = FUN_02014DC4 stores
    /// DrawPrio &gt;&gt; 4 at +6; the OBJ writer FUN_0203F5C8 puts (+6 &lt;&lt; 4) &gt;&gt; 18 into attribute 2):
    /// icon DrawPrio 32 → 0, mess 96 → 1. An OBJ is in front of BGs of the same or a lower priority, so
    /// the order back to front is bg, win, portrait, mess, text, icon.</summary>
    public void Draw(IScreen screen)
    {
        _bg.ScrollX = -(_counter >> 2);                                    // position (n>>2, −(n>>2))
        _bg.ScrollY = _counter >> 2;
        _bg.Draw(screen);
        int wy = _winY >> 12;
        _win.DrawAt(screen, 0, wy);
        _portrait?.DrawAt(screen, 0, wy);
        _mess.X = 0x80000 >> 12;
        _mess.Y = _messY >> 12;
        _mess.Draw(screen);
        for (int i = 0; i < 3; i++)
            if (_lineVisible[i]) _lines[i].Draw(screen, _engine==0?0x14:0x10, (_engine==0?0x82:0x80) + i * 16);
        if (_icon is not null)
        {
            _icon.X = _iconX >> 12;
            _icon.Y = 0x18000 >> 12;
            _icon.Draw(screen);
        }
    }
}

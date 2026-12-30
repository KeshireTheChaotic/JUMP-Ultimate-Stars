using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Scenes.Ov03;

/// <summary>
/// Jobs 0x1B..0x1E, the congratulations page: <c>JArenaCongrats::JACongrats_Add</c> 0x02159D5C (compared with the code
/// 2026-12-29).
/// <list type="bullet">
/// <item>Layers, back to front (tables 0x0215D57C, 0x0215E924, 0x0215E8EC): top info/bg, congra_top00 and the leader's picture
/// "c" (Common/chr/&lt;name&gt;; the game's data has none); bottom info/bg, congra00, pictures "b" and "a" (character 12 when "a" is
/// missing). The overall
/// arena (group 3) has congra_top10 + congra_all_a and congra00.dig with congra10.atm + congra_all_b. info/bg scrolls by
/// (n / 4, −n / 4) (0x0215B330).</item>
/// <item>Sprites in front of them (tables 0x0215D5A1 / 0x0215D5F4; [ ] = DrawPrio, higher is further back inside a widget group;
/// the groups are these, 0x881007, the late four and the challenge plate, back to front). Top: 0x891002 [0x19],
/// 0x881003 [0x15], 0x881000 + group [0x11]; bottom: 0x891001 [0x19], 0x881009 + group [0x17]. Group 3: 0x891000 [0x11] and the
/// two of bank 0x89.</item>
/// <item>0x881007 [0x12] comes first; when its motion has ended (0x0215B380) the four of table 0x0215D595 / 0x0215D5D4 follow:
/// top 0x881004 + group [0x14] and 0x881008 [0x13], bottom 0x88100D [0x18] and 0x88100C [0x16]. Group 3 shows 0x891003 [0x18] and
/// 0x891004 [0x11] at once.</item>
/// <item>Not in group 3: congra00's colours 0xC1..0xCC rotate (CommonPaletteAnime kind 0) and every 11 frames congra_top00's
/// colour 0xC2 takes the next of the four of table 0x0215D5B0 (0x0215B3B0; it also reads a second table, 0x0215D5B8, but copies
/// one colour only).</item>
/// <item>Task: 0x0215AC60 fade in, auxiliary sequence 0x3A; 0x0215AE24 after 5,000,000 ticks leaves, or announces the challenge;
/// 0x0215B04C after 3,000,000 more leaves; 0x0215ACA8 ends the job with next 0x1F and cursor = "there is a challenge".</item>
/// <item>Challenge: plate 0x8C1000 [0x3E] at (128, 80) of the bottom screen, in a widget group of its own,
/// the last, so in front of the other sprites (seen in melonDS). FUN_02073F64(8) and
/// FUN_02073FA4(0x11), never stepped, darken both displays by 8/16 (all layers). On the bottom screen window 0 keeps its brightness
/// (+0x8FD = 0, +0x8FF = 1; both sides show all layers): lines 16..155, 116 wide around +0xEC, rounded at the ends by the line
/// callbacks 0x0215B270 (lines 16..25, table 0x0215D5C0), 0x0215B1FC (26) and 0x0215B2C4 (147..156, table 0x0215D61C from its
/// second entry on). The centre jumps along the values of 0x0215B04C.</item>
/// </list>
/// OS ticks count the CPU clock / 64; one DS frame = 560190 CPU cycles.
/// </summary>
public sealed class JArenaCongratsJob : IJArenaJob
{
    public const int CelebrationFrames = 572, ChallengeFrames = 343;
    private const int Darken = 8, WindowTop = 16, WindowBottom = 156, FullWidth = 0x3A * 2;

    private readonly JArenaScene _host;
    private readonly JusGame _game;
    private readonly TileBackground _infoTop, _infoBottom, _top, _bottom;
    private readonly TileBackground? _portraitTop, _portraitBottomA, _portraitBottomB;
    private readonly Stage _topStage = new(), _bottomStage = new();
    private readonly List<Widget> _late = [];                                 // +0x40 / +0x44
    private readonly SpriteWidget? _intro;                                    // +0x6C
    private readonly SpriteWidget _challenge;                                 // +0x48
    private readonly PaletteAnimation? _palette;                              // +0xE4
    private readonly ushort[] _flash;
    private readonly short[] _widths, _widthsEnd;
    private int _phase, _frame, _elapsed, _windowCenter = 0x13A;              // +0xEC
    private int _flashCount, _flashIndex;                                     // +0xF2, +0xF3

    public int Group { get; }
    public int PortraitId { get; } = -1;
    public int ChallengeId { get; }
    public bool HasChallenge => ChallengeId >= 0;
    public int Phase => _phase;
    public int Elapsed => _elapsed;
    public int WindowCenter => _windowCenter;
    /// <summary>The motions of the sprites that follow 0x881007 (group 3: that are there at once).</summary>
    public IReadOnlyList<int> LateMotions => [.. _late.Select(w => ((SpriteWidget)w).MotionId)];
    public bool LateShown => _late.All(w => w.Visible);
    /// <summary>congra_top00's flashing colour.</summary>
    public ushort FlashColor => _top.Image.Palette555[0xC2];

    public JArenaCongratsJob(JArenaScene host, int job)
    {
        _host = host;
        _game = host.Game;
        Group = job - 0x1B;
        host.TournamentGroup = Group;
        _flash = [.. Shorts(0x0215D5B0, 4).Select(v => (ushort)v)];
        _widths = Shorts(0x0215D5C0, 10);
        _widthsEnd = Shorts(0x0215D61C, 11);
        var r = new ResourceManager(_game.Platform.Assets);
        foreach (string path in new[] { "JArena/JArena.aar", "JArena/congra_obj00_2d.aar", "JArena/congra_obj10_2d.aar", "JArena/challenge.aar" })
            r.Mount(path);
        _infoTop = VsSceneArt.Background(r, "info/bg");
        _infoBottom = VsSceneArt.Background(r, "info/bg");
        var a = VsSceneArt.Bank(r, 0x881000);
        var b = VsSceneArt.Bank(r, 0x891000);
        TileBackground Layer(string dig, string atm) => new(DsigImage.Load(r, dig), AltmMap.Load(r, atm));
        SpriteWidget Sprite(Stage stage, (DstxBank, AlmtMotionSet) bank, int id, int x, int y, int drawPrio, bool shown = true, int group = 1)
        {
            var w = stage.Add(new SpriteWidget(bank.Item1, bank.Item2, id) { DrawPrio = drawPrio << 12, Visible = shown, DrawGroup = group });
            w.SetPixelPosition(x, y);
            return w;
        }
        _challenge = Sprite(_bottomStage, VsSceneArt.Bank(r, 0x8C1000), 0x8C1000, 0x80, 0x50, 0x3E, shown: false, group: 4);
        if (Group == 3)
        {
            _top = VsSceneArt.Background(r, "JArena/congra_top10");
            _bottom = Layer("JArena/congra00.dig", "JArena/congra10.atm");
            _portraitTop = VsSceneArt.Background(r, "JArena/congra_all_a");
            _portraitBottomA = VsSceneArt.Background(r, "JArena/congra_all_b");
            Sprite(_topStage, b, 0x891000, 0x80, 0, 0x11);
            Sprite(_topStage, b, 0x891002, 0x80, 0x60, 0x19);
            Sprite(_bottomStage, b, 0x891001, 0x80, 0x60, 0x19);
            _late.Add(Sprite(_bottomStage, b, 0x891003, 0x80, 0x80, 0x18, group: 2));
            _late.Add(Sprite(_bottomStage, b, 0x891004, 0x80, 0x50, 0x11, group: 2));
        }
        else
        {
            _top = VsSceneArt.Background(r, "JArena/congra_top00");
            _bottom = VsSceneArt.Background(r, "JArena/congra00");
            r.Mount("Common/chr/chr.aar");
            var names = _game.Tables?.BattleCharaNames ?? throw new InvalidDataException("Missing original character table");
            int leader = (sbyte)_game.Globals.Stage.Raw[0x12];
            TileBackground? TryPortrait(int index, string suffix)
            {
                if ((uint)index >= names.Length) return null;
                string stem = "Common/chr/" + names[index].Name;
                try { return Layer(stem + suffix + ".dig", stem + "a" + suffix + ".atm"); }
                catch (FileNotFoundException) { return null; }
                catch (KeyNotFoundException) { return null; }
            }
            if (TryPortrait(leader, "a") is null) leader = 12;                 // 0x0215A2D0..0x0215A364: picture "a" decides
            PortraitId = leader;
            _portraitTop = TryPortrait(leader, "c");                           // 0x0215A3E0: may be missing (no character has one)
            _portraitBottomA = TryPortrait(leader, "a") ?? throw new InvalidDataException("Missing congratulations portrait a");
            _portraitBottomB = TryPortrait(leader, "b") ?? throw new InvalidDataException("Missing congratulations portrait b");
            Sprite(_topStage, a, 0x881000 + Group, 0x80, 0, 0x11);
            Sprite(_topStage, a, 0x881003, 0x80, 0x44, 0x15);
            Sprite(_topStage, b, 0x891002, 0x80, 0x60, 0x19);
            Sprite(_bottomStage, b, 0x891001, 0x80, 0x60, 0x19);
            Sprite(_bottomStage, a, 0x881009 + Group, 0x80, 0xAC, 0x17);
            _palette = new(_bottom.Image, 0xC1, 12, 0) { P16 = 8, P17 = 10, Dir19 = 1 };
            _intro = Sprite(_topStage, a, 0x881007, 0x80, 0x70, 0x12, group: 2);
            _late.Add(Sprite(_topStage, a, 0x881008, 0x80, 0x98, 0x13, shown: false, group: 3));
            _late.Add(Sprite(_topStage, a, 0x881004 + Group, 0x80, 0x54, 0x14, shown: false, group: 3));
            _late.Add(Sprite(_bottomStage, a, 0x88100C, 0x80, 0x74, 0x16, shown: false, group: 3));
            _late.Add(Sprite(_bottomStage, a, 0x88100D, 0x80, 0x8C, 0x18, shown: false, group: 3));
        }
        ChallengeId = ArenaChallenge.Prepare(_game, Group);                   // 0x021C5498; +1 = its result
        _game.Platform.Sound.FadeOutMusic(8);
        _game.Fade.Start(FadeKind.FromBlack, 1);
    }

    private short[] Shorts(uint address, int count)
    {
        var values = new short[count];
        if (_game.Tables is not { } t) return values;
        var bytes = t.ReadRange(address, count * 2);
        for (int i = 0; i < count; i++) values[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 2));
        return values;
    }

    public void Update()
    {
        ++_frame;
        switch (_phase)
        {
            case 0:                                                           // 0x0215AC60
                if (_game.Fade.Step()) { _game.Platform.Sound.PlayAuxiliarySequence(0x3A); _phase = 1; _elapsed = 0; }
                break;
            case 1:                                                           // 0x0215AE24
                if (++_elapsed < CelebrationFrames) break;
                if (!HasChallenge) { _game.Fade.Start(FadeKind.ToBlack, 1); _phase = 3; }
                else { Show(_challenge); _phase = 2; _elapsed = 0; }
                break;
            case 2:                                                           // 0x0215B04C
                ++_elapsed;
                _windowCenter = _elapsed switch
                {
                    4 => 0x10C, 6 => 0xEC, 8 => 0xCD, 10 => 0xB4, 12 => 0x9C, 14 or 20 or 28 => 0x80, 16 or 24 => 0x7E,
                    224 => 0x88, 228 => 0x8B, 232 => 100, 236 => 0x1C, 238 => -4, 240 => -0x3C, _ => _windowCenter,
                };
                if (_elapsed == 12) _game.Platform.Sound.PlayEffect(0x78, 0xB);
                if (_elapsed >= ChallengeFrames) { _game.Fade.Start(FadeKind.ToBlack, 1); _phase = 3; }
                break;
            case 3:                                                           // 0x0215ACA8
                if (_game.Fade.Step()) { _host.EndJob(0x1B + Group, 0x1F, HasChallenge ? 1 : 0); return; }
                break;
        }
        if (Group != 3)
        {
            _palette?.Update();
            if (_flashCount++ >= 10)                                          // 0x0215B3B0
            {
                _flashIndex = (_flashIndex + 1) & 3;
                _top.Image.Palette555[0xC2] = _flash[_flashIndex];
                _top.Image.Refresh();
                _flashCount = 0;
            }
        }
        if (_intro is { Actor.Ended: true } && !LateShown)                    // 0x0215B380
            foreach (var w in _late) Show((SpriteWidget)w);
        _topStage.Update();
        _bottomStage.Update();
        Draw();
    }

    /// <summary>SetState(0x10) with the sprite's own motion as show motion (0x021B4034): it starts now.</summary>
    private static void Show(SpriteWidget w)
    {
        w.Visible = true;
        w.SetMotion(w.MotionId);
    }

    private void Draw()
    {
        var t = _game.Platform.TopScreen;
        var s = _game.Platform.BottomScreen;
        _infoTop.ScrollX = _infoBottom.ScrollX = -(_frame >> 2);
        _infoTop.ScrollY = _infoBottom.ScrollY = _frame >> 2;
        _infoTop.Draw(t);
        _infoBottom.Draw(s);
        _top.DrawOver(t);
        _bottom.DrawOver(s);
        _portraitTop?.DrawOver(t);
        _portraitBottomB?.DrawOver(s);
        _portraitBottomA?.DrawOver(s);
        _topStage.Draw(t);
        _bottomStage.Draw(s);
        if (!_challenge.Visible) return;
        LayerFade.Shade(t, -Darken);
        var window = new uint[IScreen.Height * 4];
        for (int y = 0; y < IScreen.Height; y++)
        {
            var (left, right) = WindowAt(y);
            window[y * 4] = (uint)left | (uint)right << 16;
        }
        Gfx.Shade(s, Gfx.BlendLut(-Darken), except: window);
    }

    /// <summary>Window 0 on a screen line: [left, right); empty outside the lines 16..155.</summary>
    public (int Left, int Right) WindowAt(int y)
    {
        if (y is < WindowTop or >= WindowBottom) return (0, 0);
        int width = y < 0x1A ? _widths[y - 0x10] : y < 0x93 ? FullWidth : _widthsEnd[y - 0x92];
        return (Math.Clamp(_windowCenter - (width >> 1), 0, 0xFF), Math.Clamp(_windowCenter + (width >> 1), 0, 0xFF));
    }
}

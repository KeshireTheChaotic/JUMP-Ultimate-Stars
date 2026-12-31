using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The player markers over the characters: BattleMarker.cpp, Battle_MarkerCreate ov06 0x02167F20 (work 0xB4
/// bytes: 0x28 bytes per player, +0xA0 marker archive, +0xA4 rank/symbol archive, +0xAC count, +0xB0 symbol
/// mode) and its task FUN_021686D8. 3D sprites on the main display (top screen).
/// <para>Translated:</para>
/// <list type="bullet">
/// <item>Create: <c>battle/marker_b.aar</c> (marker colour = player index) or <c>battle/marker_t.aar</c> in team
/// battles (colour 0); <c>battle/rank.aar</c>, or <c>battle/symbolNN.aar</c> in symbol mode. Per player: the
/// marker 0x500000 + colour (DrawPrio 0x4C, shown), the rank sprite 0x501000 (0x4C, hidden) and in symbol
/// mode a second digit 0x501000 at (4, 2) under it (0x4B, hidden).</item>
/// <item>Update FUN_021686D8, per present player: screen position of the character (move object +0xC/+0x10
/// through the camera); off-screen flags 1 (x &lt; 8, x = 0), 2 (x ≥ 0xF8, x = 0xFF), 4 (y &lt; top, y = top;
/// top = 0x18, or 10 when 0x40 &lt; x &lt; 0xD8), 8 (y &gt; 0xB8, y = 0xC0). On screen the marker sits at the
/// character + (0, 8) and the rank at + (0, 0x16), or at + (0, 0) with 0x501004 for another player whose rank
/// value is 0 (not symbol mode). Off screen the marker uses <see cref="BattleHudTables.MarkerEdges"/>[flags]
/// (+0x20 when the character is more than 208 px from (128, 120), literal at
/// 0x02168B84, compared at 0x021688A4..0x021688C0) and the rank sits at the edge + (dx, dy). Rank value = battle work +0x4C + 4i
/// (0x501000 when 0x020AFEA0 = 9); symbol mode: +0x1C + 4i (0 hides both, 1 hides the second digit).</item>
/// <item>Show/hide per player FUN_021685F0 / FUN_02168660 (all: FUN_02168590), the scale pulses
/// FUN_021683B8 (1.5 ↔ 2.0, 16 frames each way) and FUN_021683E4 (back to 1.0 over 16 frames).</item>
/// </list>
/// </summary>
public sealed class BattleHudMarker
{
    public sealed class Player
    {
        internal SpriteWidget? CornerTag { get; init; }
        public required SpriteWidget Marker { get; init; }          // +8
        public required SpriteWidget Rank { get; init; }            // +0xC
        public SpriteWidget? Second { get; init; }                  // +0x10
        public int Colour { get; init; }                            // +0x25
        public int MarkerMotion;                                    // +0x14 (wanted), +0x18 (set)
        internal int MarkerSet;
        public int RankMotion;                                      // +0x1C (wanted), +0x20 (set)
        internal int RankSet = -1;
        public bool Hidden;                                         // +0x26
        public bool Present;                                        // +4 ≠ 0 (a chara is linked)
        public int ScreenX, ScreenY;                                // the character's position on screen
        internal int PulseScale = 0x1000, PulseCount;               // +0, +0x24
        internal int Pulse;                                         // 0 none, 1 grow, 2 shrink, 3 settle
        public int EdgeFlags { get; internal set; }
        internal (int X, int Y) WorldPosition;

        internal void FollowCamera(int dx, int dy)
        {
            if (!Present || Hidden || EdgeFlags != 0) return;
            Marker.X += dx << 12;
            Marker.Y += dy << 12;
            Rank.X += dx << 12;
            Rank.Y += dy << 12;
        }
    }

    private readonly Stage _stage = new() { StepsLast = true };
    private readonly Player[] _players;
    private readonly BattleHudTables _tables;

    public bool SymbolMode { get; }
    public bool Team { get; }
    public Stage Stage => _stage;
    public IReadOnlyList<Player> Players => _players;
    /// <summary>Camera +0x30: the player the camera follows (the local player).</summary>
    public int CameraPlayer { get; set; }
    /// <summary>Battle work +0x4C + 4i (rank value) and +0x1C + 4i (symbol value), set by the battle.</summary>
    public int[] RankValue { get; }
    public int[] SymbolValue { get; }
    /// <summary>0x020AFEA0 == 9: every rank sprite shows 0x501000.</summary>
    public bool Mode9 { get; set; }

    public BattleHudMarker(IAssetSource assets, BattleHudTables tables, int count, bool team, bool symbolMode, int symbol, bool cornerTags = false)
    {
        _tables = tables;
        Team = team;
        SymbolMode = symbolMode;
        RankValue = new int[count];
        SymbolValue = new int[count];
        var res = new ResourceManager(assets);
        res.Mount(team ? "battle/marker_t.aar" : "battle/marker_b.aar");
        res.Mount(symbolMode ? $"battle/symbol{symbol / 10 % 10}{symbol % 10}.aar" : "battle/rank.aar");
        SpriteWidget Make(int bank, int motion, int prio, ResourceManager? source = null)
        {
            var archive = source ?? res;
            var b = new DstxBank(archive.Read(bank, (byte)'@'), t => archive.Read(t, (byte)'B'));
            return new SpriteWidget(b, new AlmtMotionSet(archive.Read(bank, (byte)'A')), motion) { DrawPrio = prio << 12 };
        }
        var tags = cornerTags && team ? new ResourceManager(assets) : null;
        tags?.Mount("battle/marker_b.aar");
        _players = new Player[count];
        for (int i = 0; i < count; i++)
        {
            int colour = team ? 0 : i;
            var marker = _stage.Add(Make(0x500000, 0x500000 + colour, 0x4C));
            var rank = _stage.Add(Make(0x501000, 0x501000, 0x4C));
            rank.Visible = false;
            SpriteWidget? second = null;
            if (symbolMode)
            {
                second = rank.Add(Make(0x501000, 0x501000, 0x4B));
                second.SetPixelPosition(4, 2);
                second.Visible = false;
            }
            _players[i] = new Player
            {
                Marker = marker, Rank = rank, Second = second, Colour = colour,
                CornerTag = cornerTags ? Make(0x500000, 0x500000 + i, 0x4C, tags) : null,
                MarkerMotion = 0x500000 + colour, MarkerSet = 0x500000 + colour,
            };
        }
    }

    /// <summary>The widget's group: 1 &lt;&lt; its player (Battle_MarkerCreate, vfunc 0x94), so a blinded player sees only the own one.</summary>
    public uint? Group(Widget w)
    {
        for (int i = 0; i < _players.Length; i++)
            if (ReferenceEquals(_players[i].Marker, w) || ReferenceEquals(_players[i].Rank, w) || ReferenceEquals(_players[i].Second, w)) return 1u << i;
        return null;
    }

    /// <summary>FUN_02168590(marker, show): show every player (except hidden ones) or hide all.</summary>
    public void ShowAll(bool show)
    {
        for (int i = 0; i < _players.Length; i++)
            if (!show || _players[i].Hidden) Hide(i);
            else Show(i);
    }

    /// <summary>FUN_021685F0.</summary>
    public void Show(int i)
    {
        var p = _players[i];
        p.Marker.Visible = true;
        if (!SymbolMode) p.Rank.Visible = true;
        else p.RankSet = -1;
        p.Hidden = false;
    }

    /// <summary>FUN_02168660.</summary>
    public void Hide(int i)
    {
        var p = _players[i];
        p.Marker.Visible = false;
        p.Rank.Visible = false;
        if (p.Second is not null) p.Second.Visible = false;
        p.Hidden = true;
    }

    /// <summary>FUN_021683B8: pulse the marker's scale between 1.5 and 2.0.</summary>
    public void StartPulse(int i) { _players[i].PulseCount = 0; _players[i].Pulse = 1; }

    /// <summary>FUN_021683E4: shrink back to 1.0 over 16 frames.</summary>
    public void StopPulse(int i) { _players[i].PulseCount = 0x10; _players[i].Pulse = 3; }

    /// <summary>The character's screen position (BattleScene.ToScreen of move object +0xC/+0x10 &gt;&gt; 8).</summary>
    public void SetPosition(int i, int screenX, int screenY)
    {
        _players[i].Present = true;
        _players[i].ScreenX = screenX;
        _players[i].ScreenY = screenY;
    }

    /// <summary>FUN_021686D8 hangs the marker and the rank of a player on the screen on the camera's world node (*(0x02172968) +4) and only
    /// those at an edge on the screen itself: the first move on with the camera, which runs after the marker (0x99000 after 0x84000).
    /// <paramref name="dx"/> / <paramref name="dy"/> = what the camera moved since <see cref="Update"/>, in pixels.</summary>
    public void FollowCamera(int dx, int dy)
    {
        if (dx == 0 && dy == 0) return;
        foreach (var p in _players) p.FollowCamera(dx, dy);
    }

    /// <summary>One frame: FUN_021686D8, the marker widgets' pulse callbacks, the widgets.</summary>
    public void Update()
    {
        for (int i = 0; i < _players.Length; i++)
        {
            var p = _players[i];
            if (p.Present && !p.Hidden) Place(i, p);
            PulseStep(p);
        }
        _stage.Update();
    }

    public void Draw(IScreen top) => _stage.Draw(top);

    private void Place(int i, Player p)
    {
        int sx = p.ScreenX, sy = p.ScreenY, flags = 0, x, top = 0x18, y;
        if (sx < 8) { flags = 1; x = 0; }
        else if (sx < 0xF8) { x = sx; if (sx > 0x40 && sx < 0xD8) top = 10; }
        else { flags = 2; x = 0xFF; }
        if (sy < top) { flags |= 4; y = top; }
        else if (sy > 0xB8) { flags |= 8; y = 0xC0; }
        else y = sy;
        p.EdgeFlags = flags;
        int symbol = 0;
        if (!SymbolMode)
        {
            p.RankMotion = Mode9 ? 0x501000 : RankValue[i] + 0x501000;
        }
        else
        {
            symbol = SymbolValue[i];
            p.RankMotion = symbol + 0x501000;
        }
        if (flags == 0)
        {
            p.MarkerMotion = 0x500000 + p.Colour;
            p.Marker.SetPixelPosition(sx, sy + 8);
            if (!SymbolMode && i != CameraPlayer && p.RankMotion == 0x501000)
            {
                p.RankMotion = 0x501004;
                p.Rank.SetPixelPosition(sx, sy);
            }
            else p.Rank.SetPixelPosition(sx, sy + 0x16);
        }
        else
        {
            if (p.RankMotion == 0x501004 && !SymbolMode) p.RankMotion = 0x501000;
            var edge = _tables.MarkerEdges[flags];
            p.MarkerMotion = edge.MotionBase + p.Colour;
            int dx = sx - 0x80, dy = sy - 0x78;
            if (MathF.Sqrt(dx * dx + dy * dy) > 208.0f) p.MarkerMotion += 0x20;
            p.Marker.SetPixelPosition(x, y);
            p.Rank.SetPixelPosition(x + edge.Dx, y + edge.Dy);
        }
        if (p.MarkerSet != p.MarkerMotion)
        {
            p.MarkerSet = p.MarkerMotion;
            p.Marker.SetMotion(p.MarkerMotion);
        }
        if (p.RankSet != p.RankMotion)
        {
            p.RankSet = p.RankMotion;
            if (!SymbolMode) p.Rank.SetMotion(p.RankMotion);
            else if (symbol == 0)
            {
                p.Second!.Visible = false;
                p.Rank.Visible = false;
            }
            else
            {
                if (symbol < 2) p.Second!.Visible = false;
                else
                {
                    p.Second!.SetMotion(p.RankSet - 1);
                    p.Second.Visible = true;
                }
                p.Rank.Visible = true;
            }
        }
    }

    private static void PulseStep(Player p)
    {
        switch (p.Pulse)
        {
            case 1:                                                       // FUN_02168414
                p.PulseScale = (p.PulseCount * 0x800 >> 4) + 0x1800;
                p.Marker.Scale = p.PulseScale;
                if (p.PulseCount++ > 0xF) { p.PulseCount = 0x10; p.Pulse = 2; }
                break;
            case 2:                                                       // FUN_021684A4
                p.PulseScale = (p.PulseCount * 0x800 >> 4) + 0x1800;
                p.Marker.Scale = p.PulseScale;
                if (p.PulseCount-- == 0) { p.PulseCount = 0; p.Pulse = 1; }
                break;
            case 3:                                                       // FUN_02168518
            {
                int v = p.PulseCount * p.PulseScale;
                p.PulseCount--;
                int s = v / 16;
                p.Marker.Scale = s;
                if (s <= 0x1000) { p.Marker.Scale = 0x1000; p.Pulse = 0; }
                break;
            }
        }
    }
}

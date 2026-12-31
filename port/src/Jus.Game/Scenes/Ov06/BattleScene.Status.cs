using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>The scene's side of the status slots (<see cref="BattleFighterLink"/>, BattleFighterLink.Status.cs).</summary>
public sealed partial class BattleScene
{
    private BattleStatusTables? _statusTables;
    private bool _statusTablesLoaded;

    /// <summary>Battle_CharaParamCreate 0x021614B0 loads bin/state.bin once for the battle.</summary>
    private void AttachStatus(BattleFighterLink link, IAssetSource assets, JusTables? tables)
    {
        if (!_statusTablesLoaded)
        {
            _statusTablesLoaded = true;
            _statusTables = BattleStatusTables.Load(assets, tables);
            if (_statusTables is null) _game.Platform.Log("Battle: bin/state.bin or the status tables missing; statuses never start");
        }
        link.Statuses = _statusTables;
        try { if (tables is not null) link.RandomEffectRows = (tables.ReadRange(0x02171468, 0x10), tables.ReadRange(0x021713DC, 0xC)); }
        catch (KeyNotFoundException) { }
        try { if (tables is not null) link.ElementSe = tables.ReadRange(BattleHitReaction.ElementSeAddress, 4); }
        catch (KeyNotFoundException) { }
    }

    /// <summary>Battle work +0x14C / +0x150 (FUN_0214E2BC / FUN_0214E2D8 / FUN_0214E2F4), both 0x1FFF from Battle_Add
    /// (0x0214CD20, each followed by FUN_0214E284). FUN_0214E284 writes display +0x4C = (+0x14C &amp; +0x150) | 0x800 on both
    /// displays; the draw walk (jus_Class_02096658::vfunc_06 0x02031EAC) draws an entry only when its +0x38 is 0 or
    /// +0x4C &amp; (+0x38)→+0x3C ≠ 0. A widget's drawable has +0x38 = the widget (ctor 0x02014604 via FUN_02021FF4, or the
    /// clone's new widget via 0x0201476C), so the test is the widget's update group (+0x3C). A new widget takes the world's
    /// +0x254 = 0x80000000 (ctor 0x02027034; world ctor 0x02031164), a clone its template's (0x0202716C), and vfunc 0x94
    /// sets it (recursively on node trees, FUN_020249D0). Applied since 2026-12-16 to the drawables whose group is traced
    /// (<see cref="BattleTopCompositor.Drawable.Group"/>: fighters and pursuers 1 &lt;&lt; p, status icons and +0xAC 1 &lt;&lt; p,
    /// +0xB0 0x800, supports 0x10 &lt;&lt; p, gimmicks 0x400, effects 0x100, shots the shooter's, the gauge window 0x1000, demos and tutorial texts 0x800, markers 1 &lt;&lt; p); the rest are always drawn.
    /// So status 0x11 hides the player from the others and statuses 0x1C / 0x1D show only the local player's widgets
    /// (and group 0x800).</summary>
    public uint ObjectGroups14C { get; private set; } = 0x1FFF;
    public uint ObjectGroups150 { get; private set; } = 0x1FFF;

    private sealed partial class KoWorld : IBattleStatusWorld
    {
        public bool HitStopPending => s._flow?.Rules.HitStopResetPending ?? false;   // battle +0x16D
        public void StartHitStop(int frames, int player) => s._flow?.StartHitStop(frames, player);   // FUN_0214E22C
        public int Rank(int player) => s._flow?.Rules.Rank[player] ?? 0;             // rules +0x4C + 4·player
        public BattleCharacter? LocalChara => s._fighters.ElementAtOrDefault(s._setup.LocalPlayer)?.Chara;
        public bool Watching => s._setup.Watching;                                   // FUN_02087724() == 2
        public uint Random() => s._game.BattleRandom.Next();                         // FUN_02031070
        public void Effect(uint id, int x, int y) => s._effects.Spawn(id, x, y);    // FUN_0206C7FC(id, x, y, 0)
        public int PlayerCount => s._setup.PlayerCount;                              // battle +0x158
        public uint Chara0B4(int player) => s._fighters.ElementAtOrDefault(player)?.Link?.Value0B4 ?? 0;
        public BattleEffect? StatusPicture(uint id)
        {
            var e = s._effects.Spawn(id, 0x80, 0x60);                                // node (0x80000, 0x60000)
            if (e is null) return null;
            e.ScreenFixed = true;                                                   // under the display root
            e.EndAction = 0;                                                        // kept by chara +0xB0, only hidden
            e.Group = 0x800;                                                        // FUN_021586D0: vfunc 0x94(0x800)
            return e;
        }
        public void ObjectGroups(uint or14C, uint clear14C, uint? set150)
        {
            s.ObjectGroups14C = (s.ObjectGroups14C | or14C) & ~clear14C;
            if (set150 is { } v) s.ObjectGroups150 = v;
        }
        public void DisplayBrightness(int mask, int level) => s._display.SetBrightnessBlend(mask, level);   // FUN_0214E330
        public void DisplayAlpha(int first, int second) => s._display.SetAlphaBlend(first, second);         // FUN_0214DA28
    }
}

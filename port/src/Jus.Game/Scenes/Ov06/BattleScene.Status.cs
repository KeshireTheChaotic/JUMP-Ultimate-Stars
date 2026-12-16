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
    }

    /// <summary>Battle work +0x14C / +0x150 (FUN_0214E2BC / FUN_0214E2D8 / FUN_0214E2F4), both 0x1FFF from Battle_Add
    /// (0x0214CD20, each followed by FUN_0214E284). FUN_0214E284 writes display +0x4C = (+0x14C &amp; +0x150) | 0x800 on both
    /// displays; the draw walk (jus_Class_02096658::vfunc_06 0x02031EAC) draws an entry only when its +0x38 is 0 or
    /// +0x4C &amp; (+0x38)→+0x3C ≠ 0. The drawable's +0x38 comes from the global 0x020A0EE0 in ctor 0x0201456C (no code writes
    /// it by a direct reference: every literal base 0x020A0B10…0x020A0E80 checked) or the copy ctor's argument
    /// (0x0201476C); which value each battle drawable carries is not traced, so the filter (status 0x11 hiding a player from
    /// the others, statuses 0x1C / 0x1D showing the local player only) is not applied.</summary>
    public uint ObjectGroups14C { get; private set; } = 0x1FFF;
    public uint ObjectGroups150 { get; private set; } = 0x1FFF;

    private sealed partial class KoWorld : IBattleStatusWorld
    {
        public bool HitStopPending => s._flow?.Rules.HitStopResetPending ?? false;   // battle +0x16D
        public void StartHitStop(int frames, int player) => s._flow?.StartHitStop(frames, player);   // FUN_0214E22C
        public int Rank(int player) => s._flow?.Rules.Rank[player] ?? 0;             // rules +0x4C + 4·player
        public BattleCharacter? LocalChara => s._fighters.ElementAtOrDefault(s._setup.LocalPlayer)?.Chara;
        public uint Random() => s._game.BattleRandom.Next();                         // FUN_02031070
        public void Effect(uint id, int x, int y) => s._effects.Spawn(id, x, y);    // FUN_0206C7FC(id, x, y, 0)
        public void ObjectGroups(uint or14C, uint clear14C, uint? set150)
        {
            s.ObjectGroups14C = (s.ObjectGroups14C | or14C) & ~clear14C;
            if (set150 is { } v) s.ObjectGroups150 = v;
        }
        public void DisplayBrightness(int mask, int level) => s._display.SetBrightnessBlend(mask, level);   // FUN_0214E330
        public void DisplayAlpha(int first, int second) => s._display.SetAlphaBlend(first, second);         // FUN_0214DA28
    }
}

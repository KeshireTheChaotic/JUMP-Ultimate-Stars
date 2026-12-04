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

    /// <summary>Battle work +0x14C / +0x150 (FUN_0214E2BC / FUN_0214E2D8 / FUN_0214E2F4). The initial values were not
    /// traced; the drawn filter (display +0x4C = (+0x14C &amp; +0x150) | 0x800, FUN_0214E284) is not applied by the port.</summary>
    public uint ObjectGroups14C { get; private set; }
    public uint ObjectGroups150 { get; private set; }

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

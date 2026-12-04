using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The KO pop-ups (<see cref="BattleKoPopups"/>, FUN_0215F744) wired into the battle: the bank 0x500000 from the marker
/// archive Battle_MarkerCreate 0x02167F20 mounts (<c>battle/marker_t.aar</c> when 0x020AFEBD (teams) is set, else
/// <c>battle/marker_b.aar</c>), drawn as effects of the 3D layer (BattleScene.Draw.cs), and the three callers: the KO
/// handler FUN_0215CE28 (<see cref="KoWorld.Ko"/>), the KO wait 0x0215CA44 (<see cref="IBattleKoWorld.KoPopup"/>) and the
/// character note command 0xC of FUN_02157A44 (<see cref="KoPopupNote"/>).
/// </summary>
public sealed partial class BattleScene
{
    private BattleKoPopups? _koPopups;

    /// <summary>The KO pop-ups (null when the marker archive could not be read).</summary>
    public BattleKoPopups? KoPopups => _koPopups;

    private void InitKoPopups(IAssetSource assets, bool team)
    {
        try
        {
            var res = new ResourceManager(assets);
            res.Mount(team ? "battle/marker_t.aar" : "battle/marker_b.aar");
            var bank = new DstxBank(res.Read(BattleKoPopups.Resource, (byte)'@'), t => res.Read(t, (byte)'B'));
            _koPopups = new BattleKoPopups(_effects, bank, new AlmtMotionSet(res.Read(BattleKoPopups.Resource, (byte)'A')));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException)
        {
            _game.Platform.Log($"Battle: KO pop-ups not loaded ({e.Message})");
        }
    }

    /// <summary>FUN_0215F744(chara of <paramref name="player"/>, <paramref name="kind"/>) when battle work +0xC8 and +0xCB are
    /// set (the check every caller makes).</summary>
    private void KoPopup(int player, int kind)
    {
        if (_koPopups is null || _flow is not { Rules.KoPopupsShown: true }) return;
        if (_fighters.ElementAtOrDefault(player) is not { } f) return;
        _koPopups.Show(player, _camera.Player, f.X, f.Y, kind);
    }

    /// <summary>Note command 0xC of the character note callback FUN_02157A44 (type 3 subtype 0, a4 = s16 +4):
    /// FUN_02157FB0 (+0x1C += a4) and FUN_02157FD8 (+0x2C += a4), then FUN_0215F744(chara, 0) when +0xC8 and +0xCB are set.</summary>
    private void KoPopupNote(int player, BattleNote n)
    {
        if (!BattleNoteCommands.TryRead(n, out int cmd, out int a4) || cmd != 0xC || _flow is null) return;
        _flow.Rules.AddScore(player, a4);
        _flow.Rules.AddKoPoints(player, a4);
        KoPopup(player, 0);
    }
}

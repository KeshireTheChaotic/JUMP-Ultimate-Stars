using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov03;

/// <summary>
/// Jobs 5..8: <c>JArenaRankBtlBefore::JARankBtlBef_Add</c> 0x021503E0 (<see cref="JArenaDirectionPage"/> has the common part).
/// - Emblem 0x830000 + group (table 0x0215D4C4), CommonInfo 4 with message 0x32 + group (table 0x0215D4B4) and the round in
///   full-width digits. Round = FUN_020703B8(group) + 1, read before JArena_ParamInit 0x021C4EC8 draws the opponents.
/// - Group +0x28 (+0x140 = 4), once the direction plate has arrived: 0x820000, 0x820003 + group (table 0x0215D4D4) and the number
///   plate 0x820001 (0x820002 from round 10 on), all at (172, 96) [0x80], start 4 frames apart. The digits 0x820007 + d belong to
///   the number plate: ones at x −12 (−6 from round 10 on), tens at −20.
/// - From round 20 on 0x820018 at (160, 136) appears when the number plate has arrived (0x0215170C).
/// - All input is locked from Add on (FUN_021B65BC) until the last plate has arrived (0x021515E0).
/// - Auxiliary sequence 0x3B. The end (0x021514A4): job 5 + group (table 0x0215D4B0) ends with next 0x21.
/// </summary>
public sealed class JArenaRankBeforeJob : JArenaNoticePage
{
    private readonly SpriteWidget[] _plates = new SpriteWidget[3];            // +0x40, +0x44, +0x48
    private readonly SpriteWidget? _final;                                    // +0x54

    public int Group { get; }
    public int Round { get; }
    public int[] Participants { get; }
    public (int X, int Y) PlatePosition(int i) => (_plates[i].X >> 12, _plates[i].Y >> 12);
    /// <summary>The digits' offsets from the number plate: ones, then tens.</summary>
    public IReadOnlyList<int> DigitOffsets => [.. _plates[2].Children.Select(c => c.X >> 12)];
    public bool FinalShown => _final is { Visible: true };

    public JArenaRankBeforeJob(JArenaScene host, int job) : base(host, job - 5, 4)
    {
        Group = job - 5;
        AlWidgetState.InputLockAll = true;                                    // FUN_021B65BC
        Game.Platform.Sound.PlayAuxiliarySequence(0x3B);                      // FUN_020736B4 / FUN_020736E4
        Round = ArenaTournamentWork.Status(Game.Globals, Group) + 1;
        Plates.ChildDelay = 4;
        Plates.State.OnStart(0x10, () => SetInput(Plates, false));            // 0x021515D0
        Plates.State.OnEnd(0x10, () => { AlWidgetState.InputLockAll = false; SetInput(Plates, true); EnableButton(); });   // 0x021515E0
        int[] motions = [0, 3 + Group, Round < 10 ? 1 : 2];
        for (int i = 0; i < 3; i++) _plates[i] = AddSliding(motions[i], 0xAC, 0x60, 0x80);
        AddDigit(Round % 10, Round < 10 ? -0xC : -6);
        if (Round / 10 != 0) AddDigit(Round / 10, -0x14);
        if (Round > 0x13)
        {
            _final = Stage.Add(new SpriteWidget(Art.Bank, Art.Motions, 0x820018) { Layer = SpritePlane, DrawPrio = 0x80 << 12, Visible = false });
            _final.SetPixelPosition(0xA0, 0x88);
            _plates[2].State.OnEnd(0x10, () => _final.Visible = true);        // 0x0215170C
        }
        Info.Show(0x32 + Group, RoundText(Round));
        Open();
        Participants = ArenaTournamentSetup.Prepare(Game, Group);             // FUN_0214D774 → 0x021C4EC8
    }

    private void AddDigit(int digit, int x) =>
        _plates[2].Add(new SpriteWidget(Art.Bank, Art.Motions, 0x820007 + digit) { Layer = SpritePlane, DrawPrio = 0x80 << 12 }).SetPixelPosition(x, 0);

    /// <summary>0x02151330..0x02151434: the round number for the message's "%", in full-width Shift-JIS digits (table 0x0215DE84:
    /// 0x824F + digit); the tens digit only from round 10 on.</summary>
    public static byte[] RoundText(int round) => round >= 10
        ? [0x82, (byte)(0x4F + round / 10), 0x82, (byte)(0x4F + round % 10)]
        : [0x82, (byte)(0x4F + round % 10)];

    protected override void Finish() => Host.EndJob(5 + Group, 0x21, -1);
}

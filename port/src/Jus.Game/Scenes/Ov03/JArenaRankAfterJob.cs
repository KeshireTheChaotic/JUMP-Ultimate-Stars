using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov03;

/// <summary>
/// Jobs 9..0xC: <c>JArenaRankBtlAfter::JARankBtlAft_Add</c> 0x021517CC (<see cref="JArenaDirectionPage"/> has the common part).
/// - Music fades out (8), auxiliary sequence 0x39; JArena +0x1E = group; emblem 0x830004, CommonInfo 5 with message 0x36.
/// - The button works as soon as the direction plate has arrived (0x02152478).
/// - Plate 0x820011 at (164, 96) [0x80]: that motion builds it up, then it idles in 0x820012 and 0x820019 at (176, 136) appears
///   (0x02152568).
/// - The end (0x02152334): the auxiliary sequence fades out (8), job 9 + group (table 0x0215D4E4) ends with next 0xD, where the
///   scoring happens.
/// </summary>
public sealed class JArenaRankAfterJob : JArenaNoticePage
{
    private readonly SpriteWidget _plate, _second;                            // +0x40, +0x44

    public int Group { get; }
    public int PlateMotion => _plate.MotionId;
    public bool SecondShown => _second.Visible;

    public JArenaRankAfterJob(JArenaScene host, int job) : base(host, 4, 5)
    {
        Group = job - 9;
        host.TournamentGroup = Group;                                         // JArena +0x1E
        var sound = Game.Platform.Sound;
        sound.FadeOutMusic(8);                                                // FUN_0207367C
        sound.PlayAuxiliarySequence(0x39);
        SlideGroup.State.OnStart(0x10, () => SetInput(SlideGroup, false));    // 0x02152468
        SlideGroup.State.OnEnd(0x10, () => { SetInput(SlideGroup, true); EnableButton(); });   // 0x02152478
        _plate = Plates.Add(new SpriteWidget(Art.Bank, Art.Motions, 0x820011) { Layer = SpritePlane, DrawPrio = 0x80 << 12, Visible = false });
        _plate.SetPixelPosition(0xA4, 0x60);
        _plate.State.SetShowMotion(0x820011);
        _plate.State.SetIdleMotion(0x820012);
        _second = Stage.Add(new SpriteWidget(Art.Bank, Art.Motions, 0x820019) { Layer = SpritePlane, DrawPrio = 0x80 << 12, Visible = false });
        _second.SetPixelPosition(0xB0, 0x88);
        _plate.State.OnEnd(0x10, () => _second.Visible = true);
        Info.Show(0x36);
        Open();
    }

    protected override void Finish()
    {
        Game.Platform.Sound.FadeOutAuxiliary(8);                              // FUN_0207372C
        Host.EndJob(9 + Group, 0xD, -1);
    }
}

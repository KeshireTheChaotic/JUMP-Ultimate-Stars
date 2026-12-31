using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

/// <summary>Battle rules / match flow / pause (BattleRules.cs, BattleFlow.cs, BattlePause.cs).</summary>
public sealed class BattleRuleTests
{
    /// <summary>The ov06 tables, read from the ROM here (the game gets them from Data/jus/arm9tables.json).</summary>
    internal static BattleRuleTables Tables()
    {
        var rom = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds"));
        var info = rom.Arm9Overlays[6];
        var ov = rom.ReadOverlay(info);
        int[] Bytes(uint a, int n) => ov.AsSpan((int)(a - info.RamAddress), n).ToArray().Select(b => (int)b).ToArray();
        uint U32(uint a) => BitConverter.ToUInt32(ov, (int)(a - info.RamAddress));
        string Str(uint a)
        {
            int o = (int)(a - info.RamAddress), e = Array.IndexOf(ov, (byte)0, o);
            return System.Text.Encoding.ASCII.GetString(ov, o, e - o);
        }
        var demo = Enumerable.Range(0, 3).Select(i =>
        {
            uint r = 0x0217104Cu + (uint)i * 12;
            return new BattleDemoRow(Str(U32(r)), (int)U32(r + 4), BitConverter.ToInt16(ov, (int)(r + 8 - info.RamAddress)),
                BitConverter.ToInt16(ov, (int)(r + 10 - info.RamAddress)));
        }).ToArray();
        return new BattleRuleTables(Bytes(0x02170D9C, 44), Bytes(0x02170D88, 20), Bytes(0x02170DC8, 4), Bytes(0x02170DCC, 7 * 0x20), demo);
    }

    private sealed class World : IBattleRuleWorld
    {
        public bool[] KomaLeft = [true, true, true, true];
        public int[] State = new int[4];
        public bool HasKomaLeft(int player) => KomaLeft[player];
        public int CharaState(int player) => State[player];
        public int CharaStateArg(int player) => 0;
        public int CurrentKomaByte41(int player) => 0;
        public int DeckResult(int player) => 0x40 + player;
        public uint MapFlags { get; set; }
        public bool TutorialFinished => false;
        public int TrainingDamage(int which) => 0;
        public void RefillDeck(int player) { }
        public void SetCharaFlag11D(int player, bool set) { }
        public int Clears;
        public void MissionClearCheck() => Clears++;
        public void TutorialCpuSetup() { }
    }

    private sealed class Host : IBattleFlowHost, IBattlePauseHost
    {
        public int FadeFrames = 3, DemoFrames = 10;
        private int _fade;
        public List<string> Log = [];
        public List<(int, int)> Se = [];
        public bool Comm;
        public bool FadeStep() => ++_fade >= FadeFrames && (_fade = 0) == 0;
        public void FadeOut() => Log.Add("fadeout");
        public void StartStageMusic() => Log.Add("music");
        public void BattleBegin() => Log.Add("begin");
        public void EnterHitStop(int moverMask) => Log.Add($"hitstop {moverMask}");
        public void LeaveHitStop() => Log.Add("hitstop end");
        public void FreezeForEnd() => Log.Add("freeze");
        public void WindowOff() => Log.Add("window off");
        public bool CommError() => Comm;
        public void Cleanup() => Log.Add("cleanup");
        public bool Watching => false;
        public void CameraTarget(int player) { }
        public int DemoMotionFrames(int resource) => DemoFrames;
        public void PlaySe(int arc, int n) => Se.Add((arc, n));
        public void SoundPause(bool on) => Log.Add($"sound {on}");
        public void Freeze(bool on) => Log.Add($"freeze {on}");
        public void ComicDeckVisible(bool visible) { }
        public void DimStart(bool dim) { }
        public bool DimStep() => true;
        public void ApplyCpuLevel(int level) => Log.Add($"cpu {level}");
        public void DeckResume() { }
    }

    private static GameGlobals Globals(int time, int count = 2)
    {
        var g = new GameGlobals();
        BitConverter.TryWriteBytes(g.Battle.Raw.AsSpan(0x0), count);
        BitConverter.TryWriteBytes(g.Battle.Raw.AsSpan(0x1C), time);
        return g;
    }

    private static readonly InputState Idle = default;
    private static InputState Press(PadButtons b) => new(b, b, 0, false, false, 0, 0);

    [Fact]
    public void RuleSelectionFollowsBattleAdd()
    {
        var t = Tables();
        var g = Globals(0);
        Assert.Equal((9, 1, 0, 2, 0), BattleRules.Select(0, g, 2, 0, false, t));          // selector 0 → rule 9, row 0 = {1, 0}
        Assert.Equal(3, BattleRules.Select(2, g, 2, 0, false, t).PauseKind);                // kind 2 forces pause kind 3
        BitConverter.TryWriteBytes(g.Battle.Raw.AsSpan(0x10), 1);
        Assert.Equal((1, 2, 0), (BattleRules.Select(1, g, 2, 0, false, t) is var s ? (s.Rule, s.PauseKind, s.WindowKind) : default)); // row 3 = {2, 0}
        g.Battle.Raw[0x2D] = 1;                                                             // teams
        Assert.Equal(5, BattleRules.Select(3, g, 2, 0, false, t).Rule);
        Assert.Equal(7, BattleRules.Select(8, g, 2, 0, false, t).Rule);                     // sudden death, teams
        var five = BattleRules.Select(5, g, 4, 3, false, t);
        Assert.Equal((8, 2, 0, 6), (five.Rule, five.Count, five.Local, five.PauseKind));    // row 7 = {6, 1}
        Assert.Equal(1, g.Battle.Raw[0x2A]);                                                // 0x020AFEBA
    }

    [Fact]
    public void PauseRowsComeFromTheTable()
    {
        var t = Tables();
        var r1 = t.PauseRow(1);
        Assert.Equal((3, 0x50), (r1.Count, r1.FirstY));
        Assert.Equal([0, 1, 8], r1.Kinds);
        Assert.Equal([0x520003, 0x520014, 0x520016], r1.Labels);
        Assert.Equal([0, 2, 3, 4, 7, 8], t.PauseRow(6).Kinds);
        Assert.Equal(("battle/get.aar", 0x510100, -1), (t.Demo[0].Archive, t.Demo[0].Resource, t.Demo[2].Se));
    }

    [Fact]
    public void TimeRuleRanksByKoAndEndsAtTimeUp()
    {
        var g = Globals(0x200);
        var w = new World();
        var se = new List<(int, int)>();
        var r = new BattleRules(g, w, (a, n) => se.Add((a, n)));
        r.Setup(0, 2);
        Assert.Equal((0x200, 0x200, 1, true), (r.Time, r.TimeLimit, r.Teams, r.KoPopups));
        Assert.False(r.Check());                                                            // not enabled: FUN_02150F64
        r.Enable();
        r.Ko(1, [(0, 1)], false, true);                                                     // P0 KOs P1 with the bonus
        Assert.Equal((2, -1, 2, -1), (r.Score[0], r.Score[1], r.KoPoints[0], r.ScoreB[1]));
        int frames = 0;
        while (!r.Check()) frames++;
        Assert.Equal(0x200 - 0x8F, frames + 1);                                             // ends below 0x90
        Assert.Contains((0x7A, 6), se);
        Assert.Equal(0, r.Rank[0]);
        Assert.Equal(1, r.Rank[1]);
        Assert.True(r.Result());
        Assert.Equal((1, 0, 1), (g.Stage.Raw[0x09], g.Stage.Raw[0x0A], g.Stage.Raw[0x0B]));
        Assert.Equal(2, BitConverter.ToInt16(g.Stage.Raw, 0x16));
        Assert.Equal(0x41, g.Stage.Raw[0x13]);                                              // FUN_020789C0 → +0x12 + i
    }

    [Fact]
    public void ADrawIsUndecided()
    {
        var g = Globals(0x92);
        var r = new BattleRules(g, new World(), (_, _) => { });
        r.Setup(0, 2);
        r.Enable();
        while (!r.Check()) { }
        Assert.False(r.Result());                                                           // two at rank 0
        Assert.Equal(0, g.Stage.Raw[0x09]);
    }

    [Fact]
    public void StockRuleEndsWhenOneIsLeft()
    {
        var g = Globals(0x1000, 3);
        var w = new World();
        var r = new BattleRules(g, w, (_, _) => { });
        r.Setup(1, 3);
        r.Enable();
        Assert.True(r.Eliminate(2));
        Assert.False(r.Check());
        Assert.Equal((2, 2), (r.Rank[2], r.Survivors));
        r.Eliminate(1);
        Assert.True(r.Check());
        Assert.Equal((0, 1, 2), (r.Rank[0], r.Rank[1], r.Rank[2]));
        Assert.True(r.Result());
        Assert.Equal(1, BitConverter.ToInt16(g.Stage.Raw, 0x3C));                           // 0x020AFF18: player 0 won
    }

    [Fact]
    public void SuddenDeathCarriesTheRanks()
    {
        var g = Globals(0);
        g.Stage.Raw[0x0A] = 0; g.Stage.Raw[0x0B] = 0; g.Stage.Raw[0x0C] = 2;
        var r = new BattleRules(g, new World(), (_, _) => { });
        r.Setup(3, 3);
        Assert.Equal((0x116F, 2, 2), (r.Time, r.Survivors, r.Rank[2]));
        Assert.True(r.SuddenDeath);
    }

    [Fact]
    public void TargetRuleDropsPoints()
    {
        var g = Globals(0x1000);
        var r = new BattleRules(g, new World(), (_, _) => { });
        r.Setup(2, 2);
        r.Enable();
        Assert.Equal((3, 1, 1, 1), (r.Target, r.Mode, r.Score[0], r.PointsLeft()));
        Assert.Equal(1, r.DropPoints(1, false));
        Assert.Equal(0, r.Score[1]);
        r.Score[0] = 3;
        Assert.True(r.Check());
    }

    private static (BattleFlow Flow, Host Host, GameGlobals G, World W) NewFlow(int kind, int rule, int pauseKind, int time)
    {
        var g = Globals(time);
        var w = new World();
        var h = new Host();
        var t = Tables();
        var rules = new BattleRules(g, w, h.PlaySe);
        rules.Setup(rule, 2);
        var pause = new BattlePause(pauseKind, rules, g, t, h);
        return (new BattleFlow(kind, 2, rules, pause, t, h), h, g, w);
    }

    [Fact]
    public void AMatchRunsFromFadeInToTheExitCode()
    {
        var (f, h, _, _) = NewFlow(1, 0, 2, 0x100);
        int n = 0;
        while (f.Current != BattleFlow.State.Main && n++ < 500) f.Update(Idle);
        f.PlayerKo(1, [(0, 0)], false, true);
        while (!f.Finished && n++ < 2000) f.Update(Idle);
        Assert.Equal(0, f.ExitCode);                                                        // decided
        Assert.Equal(["music", "begin", "freeze", "window off", "fadeout", "cleanup"], h.Log.Where(s => !s.StartsWith("hitstop")));
        Assert.True(f.FrameCounter > 0x100 - 0x90);
        Assert.Equal(BattleFlow.State.Finished, f.Current);
    }

    [Fact]
    public void ADrawGivesExitCode4()
    {
        var (f, _, _, _) = NewFlow(1, 0, 2, 0x100);
        int n = 0;
        while (!f.Finished && n++ < 2000) f.Update(Idle);
        Assert.Equal(4, f.ExitCode);                                                        // both at rank 0: undecided
    }

    [Fact]
    public void PauseItemsGiveExitCodes()
    {
        var (f, h, _, _) = NewFlow(1, 0, 4, 0x2000);                                        // pause kind 4: resume, retry, deck select, quit
        int n = 0;
        while (f.Current != BattleFlow.State.Main && n++ < 500) f.Update(Idle);
        f.Update(Press(PadButtons.Start));
        Assert.True(f.Pause.Paused);
        Assert.Contains("freeze True", h.Log);
        f.Update(Press(PadButtons.Down));
        f.Update(Press(PadButtons.A));                                                      // item 1 = kind 8 → retry
        Assert.Equal(3, f.ExitCode);
        Assert.Equal(BattleFlow.State.EndWait, f.Current);
        while (!f.Finished && n++ < 2000) f.Update(Idle);
        Assert.Equal(3, f.ExitCode);
        Assert.Equal(BattlePause.State.Quit, f.Pause.Current);                              // the menu stays on the screen (0x0214F0D8)
        Assert.False(f.Pause.Paused);
    }

    [Fact]
    public void PauseResumesWithB()
    {
        var (f, h, _, _) = NewFlow(1, 0, 4, 0x2000);
        int n = 0;
        while (f.Current != BattleFlow.State.Main && n++ < 500) f.Update(Idle);
        int time = f.Rules.Time;
        f.Update(Press(PadButtons.Start));
        f.Update(Idle);
        Assert.Equal(time, f.Rules.Time);                                                   // the main task sleeps
        f.Update(Press(PadButtons.B));
        f.Update(Idle);                                                                     // FUN_0214EA40 runs next frame
        f.Update(Idle);                                                                     // 0x0214EAF8: brightness back
        Assert.False(f.Pause.Paused);
        Assert.Contains((0x78, 1), h.Se);
        Assert.Contains("freeze False", h.Log);
    }

    [Fact]
    public void HitStopEntersOnceAndLeaves()
    {
        var (f, h, _, _) = NewFlow(1, 0, 2, 0x2000);
        int n = 0;
        while (f.Current != BattleFlow.State.Main && n++ < 500) f.Update(Idle);
        f.StartHitStop(3, 1);
        for (int i = 0; i < 5; i++) f.Update(Idle);
        Assert.Equal(["hitstop 2", "hitstop end"], h.Log.Where(s => s.StartsWith("hitstop")));
    }

    [Fact]
    public void KoShowsTheKoDemo()
    {
        var (f, h, _, _) = NewFlow(1, 0, 2, 0x2000);
        int n = 0;
        while (f.Current != BattleFlow.State.Main && n++ < 500) f.Update(Idle);
        f.PlayerKo(1, [(0, 0)], false, true);
        Assert.True(f.KoDemo.KoVisible);
        Assert.Equal(0x80, f.KoDemo.TagX[1]);
        Assert.Contains((0x7A, 1), h.Se);
        for (int i = 0; i < 0x5B; i++) f.Update(Idle);
        Assert.True(f.KoDemo.Done);
        Assert.Equal(1, f.Rules.Score[0]);
    }

    [Fact]
    public void ACommErrorQuits()
    {
        var (f, h, _, _) = NewFlow(6, 0, 2, 0x2000);
        h.Comm = true;
        int n = 0;
        while (!f.Finished && n++ < 2000) f.Update(Idle);
        Assert.Equal(1, f.ExitCode);                                                        // FUN_0214DEEC
    }

    [Fact]
    public void RecordDigitsHideLeadingZeros()
    {
        Assert.Equal([null, null, 0x52001D + 4, 0x52001D + 2], BattlePause.RecordDigits(42));
        Assert.Equal([null, null, null, 0x52001D], BattlePause.RecordDigits(0));
        Assert.Equal([0x52001D + 9, 0x52001D + 9, 0x52001D + 9, 0x52001D + 9], BattlePause.RecordDigits(12345));
    }
}

using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

public class BattleTutorialTests
{
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.TryLoad(RomAssetsForTests.Instance)!);
    private static BattleTutorialTables TutTables => BattleTutorialTables.FromRanges(Tables.Value.ReadRange);

    private sealed class Host : IBattleTutorialHost
    {
        public IAssetSource Assets => RomAssetsForTests.Instance;
        public int PlayerCount => 2;
        public bool CpuControllers => true;
        public readonly List<(int Player, int Level)> Levels = [];
        public readonly List<(int Player, int Mode)> Modes = [];
        public readonly List<(int Player, uint Mask, bool Set)> Disables = [];
        public readonly BattleFighterCombat[] Fighters = [new() { Col = new BattleHitObject() }, new() { Col = new BattleHitObject() }];
        public readonly byte[] Flags = new byte[2];
        public readonly int[] Hp = [0, 0];
        public readonly int[] Gauge = [0, 0];
        public readonly List<(int, int)> Se = [];
        public readonly List<int> Blend = [];
        public bool Pause = true;
        public int Resets;
        public int Character, Level;
        public bool Support;
        public void CpuSetLevel(int p, int l) => Levels.Add((p, l));
        public void CpuSetMode(int p, int m) => Modes.Add((p, m));
        public void CpuSetDisable(int p, uint mask, bool set) => Disables.Add((p, mask, set));
        public BattleFighterCombat? Combat(int p) => Fighters[p];
        public byte GetFlags0DE(int p) => Flags[p];
        public void SetFlags0DE(int p, byte v) => Flags[p] = v;
        public bool HasSupportObject(int p) => Support;
        public int CurrentCharacter(int p) => Character;
        public int DeckLevel(int p) => Level;
        public void ClearDeckQueuedTouch(int p) { }
        public void DeckAddHp(int p, int d) => Hp[p] += d;
        public void DeckGauge(int p, int d) => Gauge[p] += d;
        public void ResetPosition(int p) => Resets++;
        public void PauseEnable(bool on) => Pause = on;
        public void SetDisplayBlend(int mask, int level) { Assert.Equal(0x3F, mask); Blend.Add(level); }
        public void PlaySe(int arc, int n) => Se.Add((arc, n));
    }

    private static void Frame(BattleTutorial t, bool pressA)
    {
        t.LatchDevices();
        var input = pressA ? new InputState(PadButtons.A, PadButtons.A, 0, false, false, 0, 0) : default;
        t.UpdateScript(input);
        t.Update();
    }

    [Fact]
    public void TablesAreExported()
    {
        var t = TutTables;
        Assert.Equal("battle/tutorial0.bin", t.Files[0]);
        Assert.Equal("battle/tutorial5.bin", t.Files[5]);
        Assert.Equal(((short)120, (short)48), t.BottomPointer[0]);      // 0x02171020
        Assert.Equal(((short)242, (short)28), t.TopPointer[0]);         // 0x02171030
    }

    [Fact]
    public void CreateTakesBothPadsAndSetsTheCpu()
    {
        var h = new Host();
        var t = new BattleTutorial(h, TutTables, 0);
        Assert.Equal((0u, 0u), t.PadOverride(0));
        Assert.Equal((0u, 0u), t.PadOverride(1));
        Assert.NotNull(t.PointerOverride(0));
        Assert.Null(t.PadOverride(2));
        Assert.Equal([(1, 3)], h.Levels);
        Assert.Equal([(1, 0)], h.Modes);
        Assert.Equal([(1, 0xFFFFFFFFu, true)], h.Disables);
        Assert.False(t.MessageWindow.Visible);
    }

    [Fact]
    public void FirstMessageAfterTheOpeningWaitAndAWaitsForA()
    {
        var h = new Host();
        var t = new BattleTutorial(h, TutTables, 0);
        // WAIT 0xB4: run frame, 0xB5 wait frames, then MSG on the next run frame
        int frames = 0;
        while (!t.MessageWindow.Visible) { Frame(t, false); frames++; Assert.True(frames < 1000); }
        Assert.Equal(1 + 0xB5 + 1, frames);
        Assert.NotNull(t.LastMessage);
        // WAIT 0xA then EVENT 1: the A prompt stays until A
        for (int i = 0; i < 40; i++) Frame(t, false);
        Assert.True(t.APrompt.Visible);
        Frame(t, true);
        Assert.False(t.APrompt.Visible);
        Assert.Contains((0x78, 7), h.Se);
        Assert.Equal(0x100 * (frames + 41), h.Gauge[0]);                // FUN_020781E4(deck0, 0x100) every frame
    }

    /// <summary>Plays each script to its end: A whenever the prompt is up; the conditions are met by the fake battle.</summary>
    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void ScriptsRunToTheEnd(int index)
    {
        var h = new Host();
        var t = new BattleTutorial(h, TutTables, index);
        int released = 0, frames = 0;
        bool a = false;
        while (!t.Finished)
        {
            Assert.True(++frames < 200000, $"stuck at pc 0x{t.Script.Pc:X}, condition {t.Condition}");
            if (t.PadOverride(0) is null)
            {
                released++;
                // the player's part: satisfy whatever the task waits for
                var c0 = h.Fighters[0];
                switch (t.Condition)
                {
                    case 2: c0.Col.Dealt158 = 1; break;
                    case 3: h.Fighters[1].StateId = 0x18; break;
                    case 4: c0.Col.Flags40 = 0x1000; break;
                    case 5: h.Character++; break;
                    case 6: h.Support = true; break;
                    case 7: h.Level++; break;
                    case 8: c0.Attack = 0xD; break;
                    case 9: h.Fighters[1].Col.Flags40 = 0x2000; break;
                    case 10: c0.Col.Dealt158 = 1; c0.Col.Flags40 = 0x200000; break;
                    case 11: c0.Col.Flags44 = 8; break;
                }
            }
            else
            {
                h.Fighters[0].Col.Dealt158 = 0; h.Fighters[0].Col.Flags40 = 0; h.Fighters[0].Col.Flags44 = 0; h.Fighters[0].Attack = 0;
                h.Fighters[1].StateId = 0; h.Fighters[1].Col.Flags40 = 0; h.Support = false;
            }
            a = t.APrompt.Visible && !a;
            Frame(t, a);
        }
        if (index == 4) Assert.Equal(0, released);                        // tutorial4.bin has no event 9 (messages only)
        else
        {
            Assert.True(released > 0);
            Assert.Contains((0x7A, 1), h.Se);                             // a condition was met (0x02151310)
        }
        Assert.True(h.Pause);                                             // event 7 gave the pause back
        Assert.Equal((0u, 0u), t.PadOverride(0));                         // +0x6E bit 0: the tutorial pads stay
        t.Destroy();
        Assert.Null(t.PadOverride(0));
    }

    [Fact]
    public void ScriptPlayerOpsDriveThePadAndPointer()
    {
        // a synthetic script: text at 0x58; PADSET 0x10 on pad 0, PADHOLD 0x20 on pad 1, STEP 0 , TOUCH (5,6), SLIDE to (25,6)
        var s = new List<int> { 0 };
        void Op(int op, int a, int b) { s.Add(op); s.Add(a); s.Add(b); }
        Op(1, 0x10, 0);
        Op(0, 0x20, 1);
        Op(4, 6 << 16 | 5, 0);
        Op(8, 4, 0);
        Op(6, 6 << 16 | 25, 0);
        Op(13, 0, 0);
        s[0] = s.Count * 4;
        var bytes = s.SelectMany(BitConverter.GetBytes).Append((byte)0).ToArray();
        var ct = new CommonTutorial(bytes);
        ct.AttachSlot0();
        ct.AttachPad(1);
        bool ended = false;
        ct.End = () => ended = true;
        ct.Update(0);                                                     // runs ops 1, 0, 4, 8, 6 (stops at the slide)
        ct.LatchDevices();
        Assert.Equal(0x10u, ct.Pads[0].Current);
        Assert.Equal(0x20u, ct.Pads[1].Current);
        Assert.True(ct.Pointer.Touching);
        Assert.Equal(10, ct.Pointer.X);                                   // 5 + (25 − 5) / 4
        for (int i = 0; i < 4; i++) { ct.Update(0); ct.LatchDevices(); }
        Assert.Equal(25, ct.Pointer.X);
        ct.LatchDevices();                                                // time 5 > 4: the slide ends (bits 1/2 cleared)
        Assert.False(ct.Pointer.Touching);
        ct.Update(0);                                                     // slide task → run
        Assert.False(ended);
        ct.Update(0);                                                     // END
        Assert.True(ended);
        Assert.False(ct.PadInstalled(0));                                  // +0x6E bit 0 clear: the devices go back
    }
}

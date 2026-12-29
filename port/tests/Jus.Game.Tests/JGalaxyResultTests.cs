using System.Buffers.Binary;
using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Tests;

public sealed class JGalaxyResultTests
{
    private static (FakePlatform P, JusGame G, JGalaxyData Data) Setup()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        Assert.Equal(SaveLoadResult.Ok, g.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));
        var res = new ResourceManager(p.Assets);
        res.Mount("jgalaxy/jgalaxy.aar");
        return (p, g, JGalaxyData.Load(res));
    }

    private static void Run(FakePlatform p, JGalaxyResultScene scene, Func<int, PadButtons>? input = null, int frames = 50, int touchAt = 0)
    {
        var state = default(InputState);
        for (int n = 1; n <= frames && !scene.Finished; n++)
        {
            state = InputState.Next(state, input?.Invoke(n) ?? 0, n == touchAt, 230, 185);
            p.Input = state;
            scene.Update();
        }
    }

    /// <summary>Fade in, then past the banner delay (task 0x021682A0) until 0x0214E380 has finished; A closes each
    /// CommonWindow message.</summary>
    private static void RunRewards(FakePlatform p, JGalaxyResultScene scene)
    {
        Run(p, scene, frames: 12);
        Assert.False(scene.RewardsApplied);                                // waits for the banner (0x0214E380)
        p.Clock += ResultMissionPanel.BannerDelay + TimeSpan.FromMilliseconds(1);
        var state = default(InputState);
        for (int n = 1; n <= 2000 && !scene.RewardsApplied; n++)
        {
            state = InputState.Next(state, n % 8 == 0 ? PadButtons.A : 0, false, 0, 0);
            p.Input = state;
            scene.Update();
        }
        Assert.True(scene.RewardsApplied);
        Assert.False(scene.Finished);
    }

    [Fact]
    public void NewlyCompletedObjectiveMarksSaveAndLeavesOnA()
    {
        var (p, g, data) = Setup();
        int mission = Enumerable.Range(0, data.Missions.Count).First(i => data.Missions[i].Raw[0x0B] > 0);
        var record = data.Missions[mission].Raw;
        g.Globals.Save.SetCurrentMission(mission, false);
        g.Globals.Save.Image.Data[0x3DCC + mission] = 0;
        g.Globals.Stage.Reset();
        g.Globals.Stage.Raw[0x4B] = record[0x0B];
        g.Globals.Stage.Raw[0x4C] = 1;
        var scene = new JGalaxyResultScene(g);
        RunRewards(p, scene);
        Assert.True(g.Globals.Save.MissionCleared(mission));
        Assert.True(g.Globals.Save.AutoSaveRequested);
        Assert.Contains((0x3DCC + mission, 1), g.Globals.Save.Dirty);
        Assert.NotEmpty(scene.Rewards);
        Run(p, scene, n => n == 2 ? PadButtons.A : 0);
        Assert.True(scene.Finished);
        Assert.Contains((0x78, 0), p.SoundLog.Effects);
    }

    [Fact]
    public void ExtraDeckAwardUsesNativeUnlockAndJustUnlockedBitmaps()
    {
        var (p, g, data) = Setup();
        int mission = Enumerable.Range(0, data.Missions.Count).First(i => (sbyte)data.Missions[i].Raw[0x0D] is >= 0 and < 4);
        int deck = (sbyte)data.Missions[mission].Raw[0x0D];
        g.Globals.Save.SetCurrentMission(mission, false);
        uint mask = 1u << deck;
        var image = g.Globals.Save.Image.Data;
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(0x9EC),
            BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(0x9EC)) & ~mask);
        g.Globals.Stage.Reset();
        g.Globals.Stage.Raw[8] = 1;
        var scene = new JGalaxyResultScene(g);
        RunRewards(p, scene);
        Assert.NotEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(0x9EC)) & mask);
        Assert.NotEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(0x9F8)) & mask);
        Assert.Contains((0x9EC, 4), g.Globals.Save.Dirty);
        Assert.Contains((0x9F8, 4), g.Globals.Save.Dirty);
    }

    [Fact]
    public void NonzeroStageScoreAdjustmentsApplyOnlyOnExit()
    {
        var (p, g, _) = Setup();
        g.Globals.Stage.Reset();
        var img = g.Globals.Save.Image.Data;
        int off = SaveImage.RecordsOffset + g.Globals.Save.Image.Record * SaveImage.RecordSize + 8;
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(off), 100);
        BinaryPrimitives.WriteInt16LittleEndian(g.Globals.Stage.Raw.AsSpan(0x60), 7);
        var scene = new JGalaxyResultScene(g);
        RunRewards(p, scene);
        Assert.Equal(100, BinaryPrimitives.ReadInt32LittleEndian(img.AsSpan(off)));
        Run(p, scene, touchAt: 2);                                      // a touch presses the button too
        Assert.True(scene.Finished);
        Assert.Equal(107, BinaryPrimitives.ReadInt32LittleEndian(img.AsSpan(off)));
    }

    [Fact]
    public void KomaAwardMarksOwnedAndJustUnlockedBits()
    {
        var (p, g, data) = Setup();
        int mission = Enumerable.Range(0, data.Missions.Count).First(i =>
            data.Missions[i].Raw[0x0B] > 0 &&
            BinaryPrimitives.ReadInt16LittleEndian(data.Missions[i].Raw.AsSpan(0x12)) is >= 0 and < 0x3A0);
        int rewardId = BinaryPrimitives.ReadInt16LittleEndian(data.Missions[mission].Raw.AsSpan(0x12));
        g.Globals.Save.SetCurrentMission(mission, false);
        var image = g.Globals.Save.Image.Data;
        image[0x3DCC + mission] = 0;
        uint mask = 1u << (rewardId & 31);
        int owned = 0x8F4 + (rewardId >> 5) * 4;
        int newly = 0x968 + (rewardId >> 5) * 4;
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(owned),
            BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(owned)) & ~mask);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(newly),
            BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(newly)) & ~mask);
        g.Globals.Stage.Reset();
        g.Globals.Stage.Raw[0x4B] = 1;
        g.Globals.Stage.Raw[0x4C] = 1;
        var scene = new JGalaxyResultScene(g);
        RunRewards(p, scene);
        Assert.True(g.Globals.Save.KomaOwned(rewardId));
        Assert.NotEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(newly)) & mask);
        Assert.Contains((owned, 4), g.Globals.Save.Dirty);
        Assert.Contains((newly, 4), g.Globals.Save.Dirty);
    }

    [Fact]
    public void BannerRevealsClearListChecksFromStageWork()
    {
        // ResultMission task 0x021682A0 → callback 0x0214E370 → FUN_0214F558: cleared objectives get motion 0x12003,
        // revealed-but-failed ones 0x12004, both only after the banner delay
        var (p, g, data) = Setup();
        int mission = Enumerable.Range(0, data.Missions.Count).First(i => data.Missions[i].Raw[0x0B] >= 2);
        g.Globals.Save.SetCurrentMission(mission, false);
        g.Globals.Save.Image.Data[0x3DCC + mission] = 0;
        g.Globals.Stage.Reset();
        g.Globals.Stage.Raw[0x4B] = data.Missions[mission].Raw[0x0B];
        g.Globals.Stage.Raw[0x4C] = 1;
        g.Globals.Stage.Raw[8] = 1;                                         // stage cleared → clear list flag bit 2
        var scene = new JGalaxyResultScene(g);
        Run(p, scene, frames: 12);
        Assert.False(scene.Panel.BannerShown);
        Assert.DoesNotContain(scene.ClearList.Checks, c => c.Visible && c.MotionId is 0x12003);
        p.Clock += ResultMissionPanel.BannerDelay + TimeSpan.FromMilliseconds(1);
        Run(p, scene, frames: 1);
        Assert.True(scene.Panel.BannerShown);
        Assert.True(scene.ClearList.Checks[0].Visible);
        Assert.Equal(0x12003, scene.ClearList.Checks[0].MotionId);
    }

    /// <summary>The character's win pose throws off its effects (GN tracks of motion base + 0x19, FUN_0206CA8C) under the
    /// panel's node, mirrored with the character (FUN_0207506C(chara, 1)); op_b_03 (table word bit 0) shows the second half
    /// of its cells when flipped (FUN_020750D0).</summary>
    [Fact]
    public void TheCharactersPoseThrowsOffItsEffects()
    {
        var (p, g, _) = Setup();
        g.Globals.Stage.Reset();
        g.Globals.Stage.Raw[8] = 1;
        g.Globals.Stage.Raw[0x12] = 14;                                      // op_b_03, 0xA4300
        var scene = new JGalaxyResultScene(g);
        Assert.True(scene.Panel.CharaSprite!.Flipped);
        Assert.Equal(scene.Panel.CharaSprite.Bank.Cells.Count / 2, scene.Panel.CharaSprite.CellOffset);
        Run(p, scene, frames: 12);
        Assert.Empty(scene.Panel.CharaEffects);                              // motion 0 has none
        p.Clock += ResultMissionPanel.BannerDelay + TimeSpan.FromMilliseconds(1);
        Run(p, scene, frames: 1);
        Assert.Equal(0xA4319, scene.Panel.CharaMotionId);
        Assert.Equal(new uint[] { 0xA4341 }, scene.Panel.CharaEffects.Select(e => e.Id));
        Run(p, scene, frames: 38);                                           // 0xA4338 at frame 38 from (36, −43): flags 3 = not mirrored
        var second = scene.Panel.CharaEffects.Single(e => e.Id == 0xA4338);
        Assert.Equal((200 + 36, 0x71 - 43), second.World);
        Assert.False(second.Flipped);
        Run(p, scene, frames: 6);                                            // 0xA433A at frame 44 from (21, −60): mirrored
        var third = scene.Panel.CharaEffects.First(e => e.Id == 0xA433A);
        Assert.Equal((200 - 21, 0x71 - 60), third.World);
        Assert.True(third.Flipped);
        CommuFriendPagesTests.Snapshot(p, "jgr1");
    }

    [Fact]
    public void DigitHelperHidesLeadingZerosAndTimeSplitsFrames()
    {
        // FUN_0216835C and FUN_020707DC
        var p = new FakePlatform();
        var res = new ResourceManager(p.Assets);
        foreach (var arc in new[] { "result/result.aar", "result/result_c00.aar", "result/result_c01.aar", "result/result_c02.aar", "result/result_c10.aar" })
            res.Mount(arc);
        var bank = new DstxBank(res.Read(0x804000, (byte)'@'));
        var motions = new AlmtMotionSet(res.Read(0x804000, (byte)'A'));
        var sprites = Enumerable.Range(0, 5).Select(_ => new SpriteWidget(bank, motions, 0x804012)).ToArray();
        Assert.Equal(3, ResultMissionPanel.Digits(305, sprites, 5, 0x804012, false));
        Assert.False(sprites[0].Visible);
        Assert.False(sprites[1].Visible);
        Assert.Equal(new[] { 0x804015, 0x804012, 0x804017 }, sprites[2..].Select(s => s.MotionId));
        Assert.Equal(0, ResultMissionPanel.Digits(0, sprites, 5, 0x804012, false));   // counts from the first non-zero digit
        Assert.True(sprites[4].Visible);
        Assert.Equal((1, 2, 5), ResultMissionPanel.Time(3723));
    }
}

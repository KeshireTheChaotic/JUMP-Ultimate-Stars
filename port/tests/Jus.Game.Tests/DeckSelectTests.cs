using Jus.Game;
using Jus.Game.Net.Comm;
using Jus.Game.Net.Wfc;
using Jus.Game.Scenes.Ov01;

namespace Jus.Game.Tests;

public sealed class DeckSelectTests
{
    private static (FakePlatform P, JusGame G) GameWithSave()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        var result = g.Globals.Save.Load(new BytesSave(SaveTests.RealSave()));
        Assert.Equal(SaveLoadResult.Ok, result);
        return (p, g);
    }

    private static int Run(FakePlatform p, DeckSelectScene s, Func<int, PadButtons>? keys = null, int frames = 100)
    {
        var input = default(InputState);
        for (int n = 1; n <= frames; n++)
        {
            input = InputState.Next(input, keys?.Invoke(n) ?? 0, false, 0, 0);
            p.Input = input;
            s.Update();
            if (s.Finished) return n;
        }
        return -1;
    }

    /// <summary>The yes / no messages start on "no"; "yes" is the button to its left (FUN_021BACFC: +0xA0 == 0).</summary>
    private static int Yes(FakePlatform p, DeckSelectScene s, int frames) =>
        Run(p, s, n => n == 1 ? PadButtons.Left : n == 3 ? PadButtons.A : 0, frames);

    /// <summary>A on a deck: the list darkens first, then the actions open and take input.</summary>
    private static void Actions(FakePlatform p, DeckSelectScene s, int down = 0)
    {
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);
        Assert.True(s.ManagementOpen);
        Run(p, s, n => n < 2 * down && n % 2 == 1 ? PadButtons.Down : 0, frames: 2 * down + 2);
        Assert.Equal(down, s.ActionIndex);
    }

    [Fact]
    public void ReadsSavedDeckSlotsByNativeCountStrideAndName()
    {
        var (p, game) = GameWithSave();
        var scene = new DeckSelectScene(game, 5);
        var raw = game.Globals.Save.Image.Data;
        Assert.Equal(raw[0xAB4], scene.UserDeckCount);
        Assert.Equal(raw[0xAB5], scene.OtherDeckCount);
        Assert.Equal(0, scene.Tab);
        Assert.Equal(raw.AsSpan(0xB04, 0x5C).ToArray(), scene.CurrentEntries[0].Record);
        Assert.NotEmpty(scene.CurrentEntries[0].Name);
        Assert.True(scene.BuiltinEntries.Count > 0);
        Run(p, scene, frames: 12);
        Assert.Contains(p.BottomScreen.Pixels.ToArray(), c => c != 0xFF000000u);
    }

    [Fact]
    public void VsCpuModeUsesTheSlotOfStageWorkByteOneUnclamped()
    {
        // 0x0215C748 / 0x0215CA44: 0x020AFEB0 / 0x020AFEB4 indexed by DAT_020AFEDD as it is (0 included)
        foreach (int slot in new[] { 0, 2 })
        {
            var (p, game) = GameWithSave();
            game.Globals.Director.Unk14 = 1;                                       // jus_Scene04_Create → mode 6
            game.Globals.Stage.Raw[1] = (byte)slot;
            for (int i = 0; i < 4; i++) { game.Globals.Battle.Raw[0x20 + i] = 0xEE; game.Globals.Battle.Raw[0x24 + i] = 0xEE; }
            game.Globals.Battle.Raw[0x20 + slot] = 0;
            game.Globals.Battle.Raw[0x24 + slot] = 0;
            var scene = new DeckSelectScene(game, 0);
            Assert.Equal(6, scene.Mode);
            Assert.Equal(0, scene.Tab);
            Assert.True(Run(p, scene, n => n == 12 ? PadButtons.A : 0) > 12);
            Assert.Equal(0, game.Globals.Battle.Raw[0x20 + slot]);
            Assert.Equal(0, game.Globals.Battle.Raw[0x24 + slot]);
            for (int i = 0; i < 4; i++)
                if (i != slot) Assert.Equal(0xEE, game.Globals.Battle.Raw[0x20 + i]);
        }
    }

    [Fact]
    public void ConfirmStoresNativeBattleSelectionWithoutChangingSave()
    {
        var (p, game) = GameWithSave();
        var original = game.Globals.Save.Image.Data.ToArray();
        var scene = new DeckSelectScene(game, 5);
        Assert.True(Run(p, scene, n => n == 12 ? PadButtons.A : 0) > 12);
        Assert.Equal(0, game.Globals.Director.ExitCode);
        Assert.Equal(0, game.Globals.Battle.Raw[0x20]);
        Assert.Equal(0, game.Globals.Battle.Raw[0x24]);
        Assert.Equal(original, game.Globals.Save.Image.Data);
        Assert.Contains((0x78, 0), p.SoundLog.Effects);
    }

    [Fact]
    public void BackAndBuiltinCategoryDoNotModifySavedDecks()
    {
        var (p, g) = GameWithSave();
        var scene = new DeckSelectScene(g, 5);
        Run(p, scene, n => n == 12 ? PadButtons.R : 0, frames: 18);
        Assert.Equal(1, scene.Tab);
        var first = scene.CurrentEntries[0];
        Assert.True(Run(p, scene, n => n == 2 ? PadButtons.A : 0) > 0);
        Assert.Equal(0, g.Globals.Director.ExitCode);
        Assert.Equal(first.Kind, g.Globals.Battle.Raw[0x20]);
        Assert.Equal(first.Index, g.Globals.Battle.Raw[0x24]);

        var (p2, g2) = GameWithSave();
        var s2 = new DeckSelectScene(g2, 7);
        Assert.True(Run(p2, s2, n => n == 12 ? PadButtons.B : 0) > 0);
        Assert.Equal(1, g2.Globals.Director.ExitCode);
        Assert.Contains((0x78, 1), p2.SoundLog.Effects);                  // 0x0215A274: r1 = 1
    }

    /// <summary>Unlock builtin decks of type 7 (save +0xA04) so tab 1 has a long list.</summary>
    private static void UnlockBuiltins(JusGame g, int count)
    {
        for (int i = 0; i < count; i++) g.Globals.Save.Image.Data[0xA04 + (i >> 3)] |= (byte)(1 << (i & 7));
    }

    [Fact]
    public void BWaitsForItsPressedMotion()
    {
        var (p, g) = GameWithSave();
        var s = new DeckSelectScene(g, 5);
        Run(p, s, frames: 12);
        Run(p, s, n => n == 1 ? PadButtons.B : 0, frames: 1);
        Assert.Empty(p.SoundLog.Effects);                                  // 0x0215A274 runs at the end of 0x510001
        int n = Run(p, s, frames: 40);
        Assert.InRange(n, 10 + 8, 10 + 11);
        Assert.Equal([(0x78, 1)], p.SoundLog.Effects);
        Assert.Equal(1, g.Globals.Director.ExitCode);
    }

    [Fact]
    public void ListMovesWithRepeatAndPagesWithLeftRight()
    {
        var (p, g) = GameWithSave();
        UnlockBuiltins(g, 12);
        g.Globals.Battle.Raw[0x20] = 1;                                    // 0x0215C4D0: tab from 0x020AFEB0
        var s = new DeckSelectScene(g, 5);
        Assert.Equal(1, s.Tab);
        Assert.True(s.CurrentEntries.Count >= 12);
        Run(p, s, frames: 12);
        // held Down: one move on the press, then the pad repeat (FUN_02028F98) keeps moving
        Run(p, s, n => PadButtons.Down, frames: 0x20);
        Assert.True(s.Cursor > 2);
        Assert.All(p.SoundLog.Effects, e => Assert.Equal((0x78, 3), e));  // the key sound 0x02158A64 per move
        int c = s.Cursor;
        Run(p, s, frames: 2);
        Run(p, s, n => n == 1 ? PadButtons.Right : 0, frames: 2);          // FUN_021ADB60: one page (5 rows)
        Assert.Equal(Math.Min(c + 5, s.CurrentEntries.Count - 1), s.Cursor);
        Assert.InRange(s.Cursor - s.ScrollRow, 0, DeckSelectScene.VisibleRows - 1);
        Assert.False(s.StartEnabled);                                      // 0x021594EC: Start only on tab 0
        Run(p, s, n => n == 1 ? PadButtons.Start : 0, frames: 30);
        Assert.False(s.Finished);
    }

    [Fact]
    public void HiddenTabsPassTheirKeysOnOrIgnoreThem()
    {
        var (p, g) = GameWithSave();
        var s = new DeckSelectScene(g, 4);                                 // 0x0215C528: tabs 1 and 2 hidden
        Run(p, s, frames: 12);
        Run(p, s, n => n == 1 ? PadButtons.R : n == 4 ? PadButtons.L : 0, frames: 8);
        Assert.Equal(0, s.Tab);                                            // both redirect to hidden tabs → 0x0215A4E0
        Assert.True(s.StartEnabled);                                       // tab 0 with user decks, mode 4
        var (p2, g2) = GameWithSave();
        var s2 = new DeckSelectScene(g2, 5);
        Run(p2, s2, frames: 12);
        Run(p2, s2, n => n == 1 ? PadButtons.L : 0, frames: 4);            // tab 2 is the one before tab 0 (key 0x100)
        Assert.Equal(2, s2.Tab);
        Assert.Contains((0x78, 3), p2.SoundLog.Effects);
    }

    [Fact]
    public void AnUnusableDeckShowsTheWarningAndDoesNotLeave()
    {
        var (p, g) = GameWithSave();
        var data = g.Globals.Save.Image.Data;
        data.AsSpan(0xB04, 0x40).Clear();                                  // user deck 0 without koma: FUN_0207879C ≠ 0
        var s = new DeckSelectScene(g, 5);
        Assert.True(s.InvalidPlateShown);                                  // 0x0215A778: plate +0x5C
        Assert.Equal(10, s.RowMap.Entries[5 * s.RowMap.Width] >> 12);      // 0x02159AEC: row palette 10
        Run(p, s, frames: 12);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 2);
        Assert.Contains((0x78, 2), p.SoundLog.Effects);                    // 0x0215A664
        Assert.Equal(0xF, s.Message);                                      // empty deck: 0x17 (bit 0x10 and bits 0–3) → 0xF
        Assert.False(s.Finished);
    }

    [Fact]
    public void TheTopDeckIsBuiltOneKomaPerFrame()
    {
        var (p, g) = GameWithSave();
        var s = new DeckSelectScene(g, 5);
        Assert.Empty(s.Display.Cells);
        Run(p, s, frames: 1);                                              // FUN_0215F430
        Assert.Empty(s.Display.Cells);
        Run(p, s, frames: 1);                                              // FUN_0215F480: the first koma
        int first = s.Display.Cells.Count();
        Assert.True(first > 0);
        Run(p, s, frames: 30);
        Assert.True(s.Display.Built);
        Assert.True(s.Display.Cells.Count() > first);
        Assert.All(s.Display.Cells, c => Assert.Equal(8, c.X % 0x30));    // column·48 + 8
        Assert.Equal(0xB, s.RowMap.Entries[5 * s.RowMap.Width] >> 12);     // a usable deck's row
        Assert.False(s.InvalidPlateShown);
    }

    [Fact]
    public void RowsPrintTheNumberNameAndCountsWithInlineGlyphs()
    {
        var (p, g) = GameWithSave();
        var s = new DeckSelectScene(g, 5);
        Run(p, s, frames: 60);
        var c = s.RowCanvas(0);
        if (c is null) return;                                         // no deck in the list
        var codes = c.Inline.Select(x => x.Code).ToList();
        // FUN_02159DE8: row 1 → 0xF0A0 (no tens), digit 1, 0xF0A1 (n < 10); then the three counts (FUN_02159CAC)
        Assert.Equal(0xF0A0, codes[0]);
        Assert.True(codes[1] is 0xF081 or 0xF091);
        Assert.Equal(0xF0A1, codes[2]);
        Assert.Equal(6, codes.Count);
        Assert.All(codes.Skip(3), k => Assert.True(k is >= 0xF180 and < 0xF195 or >= 0xF280 and < 0xF295));
        // the digit glyph at (cursor − left, cursor − top) = (4, 12); the counts after 14 px and the name padded to 13
        // characters of the font's cell width (FUN_021AD69C advances)
        Assert.Equal((4, 12), (c.Inline[1].X, c.Inline[1].Y));
        int w = c.Font.CellWidth;
        Assert.Equal(14 + 13 * w + 11, c.Inline[3].X);
        Assert.Equal(c.Inline[3].X + 15, c.Inline[4].X);
        Assert.Equal(13, c.Inline[3].Y);
    }

    [Fact]
    public void ModeSevenOpensEditAndNewDeckRoutesInsteadOfBattle()
    {
        var(p,g)=GameWithSave();
        var s=new DeckSelectScene(g,7);
        Run(p,s,frames:25);Actions(p,s);
        Assert.True(Run(p,s,n=>n==1?PadButtons.A:0,frames:60)>0);
        Assert.Equal(4,g.Globals.Director.ExitCode);
        var(p2,g2)=GameWithSave();g2.Globals.Save.Image.Data[0xab4]=0;
        var newDeck=new DeckSelectScene(g2,7);Assert.Equal(1,newDeck.VisibleEntryCount);
        Run(p2,newDeck,frames:25);Actions(p2,newDeck);
        Assert.True(Run(p2,newDeck,n=>n==1?PadButtons.A:0,frames:60)>0);
        Assert.Equal(2,g2.Globals.Director.ExitCode);Assert.Equal(0,g2.Globals.Save.Image.Data[0xab4]);
    }
    [Fact]
    public void ModeSevenRenameRoutesToInput()
    {
        var(p,g)=GameWithSave();var s=new DeckSelectScene(g,7);
        Run(p,s,frames:25);
        Actions(p,s,down:1);
        Assert.True(Run(p,s,n=>n==1?PadButtons.A:0,frames:60)>0);
        Assert.Equal(3,g.Globals.Director.ExitCode);
    }

    [Fact]
    public void ModeSevenCopyPersistsRecordAndRoutesToRename()
    {
        var(p,g)=GameWithSave();var s=new DeckSelectScene(g,7);
        byte[] record=s.CurrentEntries[0].Record.ToArray();
        int count=s.UserDeckCount;
        Run(p,s,frames:25);
        Actions(p,s,down:2);
        Run(p,s,n=>n==1?PadButtons.A:0,frames:40);
        Assert.Equal(0x56,s.Message);
        Yes(p,s,80);
        Assert.True(s.Finished);Assert.Equal(3,g.Globals.Director.ExitCode);
        Assert.Equal(count+1,g.Globals.Save.Image.Data[0xab4]);
        Assert.Equal(record,g.Globals.Save.Image.Data.AsSpan(0xb04+count*0x5c,0x5c).ToArray());
    }
    [Fact]
    public void ModeSevenDeleteShiftsRecordsAndUpdatesCount()
    {
        var(p,g)=GameWithSave();
        var data=g.Globals.Save.Image.Data;
        // Use two records so the six-action native menu is available.
        data.AsSpan(0xb04,0x5c).CopyTo(data.AsSpan(0xb60,0x5c));data[0xb60+0x41]=0x42;data[0xab4]=2;
        var expected=data.AsSpan(0xb60,0x5c).ToArray();
        var s=new DeckSelectScene(g,7);
        Run(p,s,frames:25);
        Actions(p,s,down:4);
        Run(p,s,n=>n==1?PadButtons.A:0,frames:40);
        Assert.Equal(0x57,s.Message);
        Run(p,s,n=>n==1?PadButtons.A:0,frames:30);                    // "no": nothing changes and the actions are still open
        Assert.Null(s.Message);Assert.True(s.ManagementOpen);Assert.Equal(2,data[0xab4]);
        Run(p,s,n=>n==1?PadButtons.A:0,frames:30);
        Assert.Equal(0x57,s.Message);
        Yes(p,s,50);
        Assert.False(s.ManagementOpen);
        Assert.False(s.Finished);Assert.Equal(1,s.UserDeckCount);Assert.Equal(2,s.VisibleEntryCount);
        Assert.Equal(expected,data.AsSpan(0xb04,0x5c).ToArray());Assert.Equal(1,data[0xab4]);
    }
    [Fact]
    public void ModeSevenSwapUsesOriginalTwoSlotExchange()
    {
        var(p,g)=GameWithSave();var data=g.Globals.Save.Image.Data;
        data.AsSpan(0xb04,0x5c).CopyTo(data.AsSpan(0xb60,0x5c));data[0xb60+0x41]=0x42;data[0xab4]=2;
        byte[] a=data.AsSpan(0xb04,0x5c).ToArray(),b=data.AsSpan(0xb60,0x5c).ToArray();
        var s=new DeckSelectScene(g,7);
        Run(p,s,frames:25);
        Actions(p,s,down:3);
        Run(p,s,n=>n==1?PadButtons.A:0,frames:30);
        Assert.True(s.SwapPending);
        Run(p,s,n=>n==1?PadButtons.Down:n==3?PadButtons.A:0,frames:30);
        Assert.Equal(0x55,s.Message);
        Run(p,s,n=>n==1?PadButtons.A:0,frames:30);                    // "no"
        Assert.True(s.SwapPending);Assert.Equal(a,data.AsSpan(0xb04,0x5c).ToArray());
        Run(p,s,n=>n==1?PadButtons.A:0,frames:30);
        Yes(p,s,50);
        Assert.False(s.SwapPending);
        Assert.Equal(a,data.AsSpan(0xb60,0x5c).ToArray());Assert.Equal(b,data.AsSpan(0xb04,0x5c).ToArray());
    }

    [Fact]
    public void PersonalViewUsesBuiltinCompanionRecord()
    {
        var(p,g)=GameWithSave();var s=new DeckSelectScene(g,5);
        Run(p,s,frames:25);Run(p,s,n=>n==1?PadButtons.R:0,frames:10);
        Assert.Equal(1,s.Tab);Assert.NotNull(s.SelectedPersonal);
        Assert.All(s.SelectedPersonal![0x40..],b=>Assert.Equal(0,b));             // FUN_02070B5C copies 0x40 bytes
        int effects=p.SoundLog.Effects.Count;
        Run(p,s,n=>n==1?PadButtons.Y:0,frames:30);
        Assert.True(s.PersonalView);Assert.Empty(s.Display.Cells);
        Assert.Contains((0x78,0),p.SoundLog.Effects.Skip(effects));                // 0x0215A354: SE 0x78/0
        Run(p,s,n=>n==1?PadButtons.Y:0,frames:30);
        Assert.False(s.PersonalView);Assert.NotEmpty(s.Display.Cells);
    }
    [Fact]
    public void PersonalViewOnStoredDecksMarksTheRecordDirty()
    {
        var(p,g)=GameWithSave();
        var raw=g.Globals.Save.Image.Data;raw[0xAB5]=1;                             // one stored deck (+0x2BD4) and record (+0x1CFC)
        System.Text.Encoding.Unicode.GetBytes("Test").CopyTo(raw.AsSpan(0x1CFC));
        var s=new DeckSelectScene(g,5);
        Run(p,s,frames:25);Assert.Equal(1,s.OtherDeckCount);
        Run(p,s,n=>n==1?PadButtons.R:0,frames:10);Run(p,s,n=>n==1?PadButtons.R:0,frames:10);
        Assert.Equal(2,s.Tab);
        g.Globals.Save.Dirty.Clear();
        Run(p,s,n=>n==1?PadButtons.Y:0,frames:30);
        Assert.True(s.PersonalView);Assert.NotNull(s.PanelRecord);
        CommuFriendPagesTests.Snapshot(p, "ds_personal");
        Assert.Contains((0x1CFC,0x4C),g.Globals.Save.Dirty);                       // FUN_02072050(0) → FUN_02073114
    }
    [Fact]
    public void PersonalViewOnBuiltinDecksLeavesTheSaveUnmarked()
    {
        var(p,g)=GameWithSave();var s=new DeckSelectScene(g,5);
        Run(p,s,frames:25);Run(p,s,n=>n==1?PadButtons.R:0,frames:10);
        g.Globals.Save.Dirty.Clear();
        Run(p,s,n=>n==1?PadButtons.Y:0,frames:30);
        Assert.Equal(s.SelectedPersonal,s.PanelRecord);Assert.Empty(g.Globals.Save.Dirty);
    }
    [Fact]
    public void PasswordExportUsesNativePayloadAndReturnsToList()
    {
        var(p,g)=GameWithSave();var s=new DeckSelectScene(g,10);
        Run(p,s,frames:25);Run(p,s,n=>n==1?PadButtons.A:0,frames:30);
        Assert.Equal(0x78,s.Message);
        Run(p,s,n=>n==1?PadButtons.A:0,frames:40);
        Assert.NotNull(s.Password);
        var payload=new byte[128];
        g.Globals.Save.Image.Data.AsSpan(0xAB8,64).CopyTo(payload);
        s.CurrentEntries[0].Record.AsSpan(0,64).CopyTo(payload.AsSpan(64));
        Assert.Equal(Jus.Game.Scenes.Ov05.DeckPassword.Encode(payload),s.Password);
        Run(p,s,n=>n==1?PadButtons.Down:0,frames:3);Assert.True(s.PasswordScroll>0);
        Run(p,s,n=>n==1?PadButtons.B:0,frames:40);Assert.Null(s.Password);Assert.False(s.Finished);
    }

    /// <summary>One touch at (x, y) for <paramref name="frames"/> frames, moving by <paramref name="dy"/> a frame, then up.</summary>
    private static void Tap(FakePlatform p, DeckSelectScene s, int x, int y, int frames = 1, int dy = 0)
    {
        var input = default(InputState);
        for (int i = 0; i < frames; i++)
        {
            p.Input = input = InputState.Next(input, 0, true, x, y + i * dy);
            s.Update();
        }
        p.Input = InputState.Next(input, 0, false, 0, 0);
        s.Update();
    }

    /// <summary>DeckSelectPassword (0x0215DD9C, task 0x0215E545, FUN_0215E30C): fades, keys and stylus.</summary>
    [Fact]
    public void ThePasswordPageScrollsAsTheOriginal()
    {
        var (p, g) = GameWithSave(); var s = new DeckSelectScene(g, 10);
        Run(p, s, frames: 25); Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 1);
        for (int i = 0; s.Password is null; i++) { Run(p, s, frames: 1); Assert.InRange(i, 0, 40); }
        for (int i = 0; !s.PasswordPage.Ready; i++) { CommuFriendPagesTests.Snapshot(p, $"pw{i}"); Run(p, s, frames: 1); Assert.InRange(i, 0, 20); }
        Run(p, s, frames: 1);
        CommuFriendPagesTests.Snapshot(p, "pwa");
        (int Scroll, int Thumb) At() => (s.PasswordScroll, s.PasswordPage.Thumb);
        Assert.Equal((0, 0x38), At());
        void Press(PadButtons k) => Run(p, s, n => n == 1 ? k : 0, frames: 2);
        p.SoundLog.Effects.Clear();
        Press(PadButtons.Down); Assert.Equal((24, 0x38 + 43), At());
        Press(PadButtons.Down); Assert.Equal((48, 0x8E), At());
        CommuFriendPagesTests.Snapshot(p, "pwb");
        Press(PadButtons.Down); Assert.Equal((0, 0x38), At());       // FUN_0215E87C: from the end to the start
        Press(PadButtons.Up); Assert.Equal((48, 0x8E), At());        // FUN_0215E7F4
        Press(PadButtons.Up); Assert.Equal((24, 0x38 + 43), At());
        Assert.Equal(5, p.SoundLog.Effects.Count(e => e == (0x78, 3)));
        Tap(p, s, 0xF3, 0x22); Assert.Equal((0, 0x38), At());        // the upper arrow
        Tap(p, s, 0xF3, 0xA2); Assert.Equal((24, 0x38 + 43), At());  // the lower arrow
        Tap(p, s, 0xF3, 0x90); Assert.Equal((48, 0x8E), At());       // below the thumb: the end
        Tap(p, s, 0xF3, 0x30); Assert.Equal((0, 0x38), At());        // above it: the start
        Tap(p, s, 0xF3, 0x38, 25, 2);                                 // drag by 48
        Assert.Equal((48 * 48 / 86, 0x38 + 48), At());
        Tap(p, s, 0xF3, 0x38 + 48, 30, 3); Assert.Equal((48, 0x8E), At());   // stops at the end
        Tap(p, s, 0xE0, 0xB8);                                        // B, record 0x0216C5B0
        for (int i = 0; s.Password is not null; i++) { Run(p, s, frames: 1); Assert.InRange(i, 0, 40); }
        Run(p, s, frames: 12);
        CommuFriendPagesTests.Snapshot(p, "pwc");
        Assert.False(s.Finished);
        Run(p, s, n => n == 1 ? PadButtons.B : 0, frames: 100);
        Assert.True(s.Finished);                                      // the list takes input again
    }

    /// <summary>The tab-2 rows of 0x0215AB48: owner's name + text, where the deck is from, and whether they are a friend.</summary>
    [Fact]
    public void TheReceivedDecksShowTheirOwners()
    {
        var (p, g) = GameWithSave();
        var d = Receive(g, 7, friends: true);
        for (int i = 0; i < 7; i++) d[0x1CFC + i * 0x4C + 0x36] = (byte)(2 + i % 5);
        d.AsSpan(0x1CFC + 0x4C + 0x40, 12).Clear();                       // the second one left no friend data
        var s = new DeckSelectScene(g, 12);
        Run(p, s, frames: 25);
        Assert.Equal(2, s.Tab);
        CommuFriendPagesTests.Snapshot(p, "rv0");
        uint[] before = p.BottomScreen.Pixels.ToArray();
        g.Globals.Save.Dirty.Clear();
        Run(p, s, frames: 5);
        Assert.Empty(g.Globals.Save.Dirty);                               // marked when the rows change, not every frame
        Run(p, s, n => n == 1 ? PadButtons.Down : 0, frames: 20);
        Assert.Contains((0x1CFC + 4 * 0x4C, 0x4C), g.Globals.Save.Dirty);
        CommuFriendPagesTests.Snapshot(p, "rv1");
    }

    /// <summary>Choosing a deck to swap with (0x0215C16C): the rows' text, cancelled with the B button (0x0215C454).</summary>
    [Fact]
    public void TheDeckToSwapIsGreyUntilBCancels()
    {
        var (p, g) = GameWithSave();
        var data = g.Globals.Save.Image.Data;
        data[0xAB4] = 3;
        for (int i = 1; i < 3; i++) data.AsSpan(0xB04, 0x5C).CopyTo(data.AsSpan(0xB04 + i * 0x5C));
        var s = new DeckSelectScene(g, 7);
        Run(p, s, frames: 25);
        CommuFriendPagesTests.Snapshot(p, "sw0");
        Run(p, s, n => n == 1 ? PadButtons.Down : 0, frames: 5);
        Actions(p, s, down: 3);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);
        Assert.True(s.SwapPending);
        for (int i = 0; i < 8; i++) { CommuFriendPagesTests.Snapshot(p, $"swt{i}"); Run(p, s, n => i == 0 && n == 1 ? PadButtons.Down : 0, frames: 4); }
        CommuFriendPagesTests.Snapshot(p, "sw2");
        Assert.Equal(2, s.Cursor);
        p.SoundLog.Effects.Clear();
        Run(p, s, n => n == 1 ? PadButtons.B : 0, frames: 30);
        CommuFriendPagesTests.Snapshot(p, "sw3");
        Assert.Equal((false, 1, false), (s.SwapPending, s.Cursor, s.Finished));
        Assert.Contains((0x78, 1), p.SoundLog.Effects);
        Run(p, s, n => n == 1 ? PadButtons.B : 0, frames: 100);
        Assert.True(s.Finished);
    }

    /// <summary>The buttons' touch boxes (0x0216C5B0 + 0x20, FUN_0216A460).</summary>
    [Fact]
    public void TheTabsAndButtonsTakeTheStylus()
    {
        var (p, g) = GameWithSave(); var s = new DeckSelectScene(g, 5);
        Run(p, s, frames: 25);
        int tab = s.Tab;
        var (x, y) = s.TabPosition(1 - tab);
        Tap(p, s, x, y - 8); Run(p, s, frames: 12);
        Assert.Equal(1 - tab, s.Tab);
        Tap(p, s, 240, 170); Run(p, s, frames: 30);                  // above the button: nothing
        Assert.False(s.Finished);
        Tap(p, s, 210, 180);                                          // B: x 208 to 256, y 176 to 192
        Run(p, s, frames: 100);
        Assert.True(s.Finished);
    }
    /// <summary>Received decks with a name each; entry i has friend code data when <paramref name="friends"/>.</summary>
    private static byte[] Receive(JusGame g, int count, bool friends = false)
    {
        var d = g.Globals.Save.Image.Data;
        d[0xAB5] = (byte)count;
        for (int i = 0; i < count; i++)
        {
            d.AsSpan(0xB04, 0x5C).CopyTo(d.AsSpan(0x2BD4 + i * 0x5C));
            d[0x2BD4 + i * 0x5C + 0x41] = (byte)(0x41 + i);
            var r = d.AsSpan(0x1CFC + i * 0x4C, 0x4C);
            r.Clear();
            r[0] = (byte)(0x41 + i);
            r[0x3C] = (byte)(i + 1);
            if (friends) new WfcFriendData(d.AsMemory(0x1CFC + i * 0x4C + 0x40, WfcFriendData.Size)).SetProfileId(1000 + i);
        }
        return d;
    }

    [Fact]
    public void ModeTwelveDeletesAReceivedDeckAndLeaves()
    {
        var (p, g) = GameWithSave();
        var d = Receive(g, 2);
        byte[] deck = d.AsSpan(0x2BD4 + 0x5C, 0x5C).ToArray(), owner = d.AsSpan(0x1CFC + 0x4C, 0x4C).ToArray();
        g.Globals.Battle.Raw[0x24] = 1;                                // not read: 0x0215CD90 starts on row 0
        var s = new DeckSelectScene(g, 12);
        Assert.Equal((2, 0), (s.Tab, s.Cursor));
        Run(p, s, frames: 25);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);
        Assert.Equal(0x58, s.Message);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);         // "no"
        Assert.False(s.Finished);
        Assert.Equal(2, d[0xAB5]);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);
        Assert.True(Yes(p, s, 80) > 0);
        Assert.Equal(0, g.Globals.Director.ExitCode);
        Assert.Equal(1, d[0xAB5]);
        Assert.Equal(deck, d.AsSpan(0x2BD4, 0x5C).ToArray());
        Assert.Equal(owner, d.AsSpan(0x1CFC, 0x4C).ToArray());
        Assert.True(g.Globals.Save.AutoSaveRequested);
    }

    [Fact]
    public void ModeElevenPutsTheOwnerOnTheFriendList()
    {
        var (p, g) = GameWithSave();
        var d = Receive(g, 2, friends: true);
        d.AsSpan(0x1CFC + 0x4C + 0x40, WfcFriendData.Size).Clear();    // the second has no friend data
        d.AsSpan(WiFiGame.FriendsAt, 50 * WfcFriendData.Size).Clear();
        var s = new DeckSelectScene(g, 11);
        Assert.Equal((2, 0), (s.Tab, s.Cursor));
        Run(p, s, frames: 25);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);
        Assert.Equal(0x38, s.Message);
        Yes(p, s, 30);
        Assert.Equal(0x3A, s.Message);
        Assert.Equal(d.AsSpan(0x1CFC + 0x40, WfcFriendData.Size).ToArray(), d.AsSpan(WiFiGame.FriendsAt, WfcFriendData.Size).ToArray());
        Assert.Equal(2, d[0xAB5]);                                     // the deck stays
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);
        Assert.Null(s.Message);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);         // on the list already
        Assert.Null(s.Message);
        Run(p, s, n => n == 1 ? PadButtons.Down : n == 3 ? PadButtons.A : 0, frames: 30);
        Assert.Equal(1, s.Cursor);
        Assert.Null(s.Message);
        Assert.True(Run(p, s, n => n == 1 ? PadButtons.B : 0, frames: 60) > 0);
        Assert.Equal(1, g.Globals.Director.ExitCode);
    }

    [Fact]
    public void ModeElevenSaysWhenTheFriendListIsFull()
    {
        var (p, g) = GameWithSave();
        var d = Receive(g, 1, friends: true);
        for (int i = 0; i < 50; i++) new WfcFriendData(d.AsMemory(WiFiGame.FriendsAt + i * WfcFriendData.Size, WfcFriendData.Size)).SetProfileId(5000 + i);
        var s = new DeckSelectScene(g, 11);
        Run(p, s, frames: 25);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);
        Yes(p, s, 30);
        Assert.Equal(0x39, s.Message);
    }

    [Theory]
    [InlineData(8, 0, 0x5B, 0)]
    [InlineData(9, 0, 0x5A, 0)]
    [InlineData(8, 50, 0x74, 2)]
    [InlineData(9, 50, 0x74, 2)]
    public void ChoosingADeckToSendOpensWithAMessage(int mode, int received, int message, int tab)
    {
        var (p, g) = GameWithSave();
        Receive(g, received);
        g.Globals.Battle.Raw[0x20] = 0;
        var s = new DeckSelectScene(g, mode);
        Assert.Equal(tab, s.Tab);
        Run(p, s, frames: 35);
        Assert.Equal(message, s.Message);
    }

    [Fact]
    public void ASentDeckNeedsRoomForTheOneThatComesBack()
    {
        var (p, g) = GameWithSave();
        var d = Receive(g, 49);
        g.Globals.Battle.Raw[0x20] = 0;
        var s = new DeckSelectScene(g, 8);
        d[0xAB5] = 49;
        Run(p, s, frames: 35);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 30);         // the opening message
        Assert.Null(s.Message);
        Run(p, s, n => n == 1 ? PadButtons.R : 0, frames: 10);
        Assert.Equal(2, s.Tab);
        Actions(p, s);
        Run(p, s, n => n == 1 ? PadButtons.A : 0, frames: 40);
        Assert.Equal(0x57, s.Message);
        Yes(p, s, 50);
        Assert.False(s.ManagementOpen);
        Assert.Equal(48, d[0xAB5]);
        Assert.False(s.Finished);
    }

    [Fact]
    public void PasswordImportNewRowReturnsToInput()
    {
        var(p,g)=GameWithSave();g.Globals.Save.Image.Data[0xAB4]=0;g.Globals.Save.Image.Data[0xAB5]=0;
        var s=new DeckSelectScene(g,10);Assert.Equal(2,s.Tab);Assert.Equal(1,s.VisibleEntryCount);
        Run(p,s,frames:25);Run(p,s,n=>n==1?PadButtons.A:0,frames:30);Assert.Equal(0x77,s.Message);
        Yes(p,s,60);
        Assert.True(s.Finished);Assert.Equal(0,g.Globals.Director.ExitCode);
    }
}

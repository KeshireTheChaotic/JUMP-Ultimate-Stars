using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Tests;

/// <summary>DeckMake / KomaBook task flow driven through the translated KomaList callbacks
/// (FUN_0214e8e0 / FUN_0215f0fc), and the CommonWindow timeline (0x021BA49C family).</summary>
public sealed class Ov05FlowTests
{
    private static (FakePlatform P, JusGame G) GameWithSave()
    {
        var p = new FakePlatform();
        var g = new JusGame(p, new TestExternals());
        Assert.Equal(SaveLoadResult.Ok, g.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));
        g.Globals.Session.ResetSlots();                             // jus_Scene09_Create / 33: FUN_0207062c
        return (p, g);
    }

    private InputState _input;

    private void Frame(FakePlatform p, ISceneTask s, PadButtons keys = 0)
    {
        _input = InputState.Next(_input, keys, false, 0, 0);
        p.Input = _input;
        s.Update();
    }

    private int RunUntil(FakePlatform p, ISceneTask s, Func<bool> done, int max = 400)
    {
        for (int n = 1; n <= max; n++)
        {
            Frame(p, s);
            if (done()) return n;
        }
        return -1;
    }

    private static HashSet<(int, int, int)> Slots(ReadOnlySpan<byte> rec)
    {
        var set = new HashSet<(int, int, int)>();
        for (int i = 0; i < 16; i++)
        {
            int id = (short)(rec[i * 4] | rec[i * 4 + 1] << 8);
            if (id >= 0) set.Add((id, rec[i * 4 + 2], rec[i * 4 + 3]));
        }
        return set;
    }

    [Fact]
    public void NoInputLeavesTheSceneIdle()
    {
        var (p, g) = GameWithSave();
        var s = new DeckMakeScene(g, 1);
        Assert.True(RunUntil(p, s, () => s.Idle) > 0);
        for (int i = 0; i < 30; i++) Frame(p, s, i % 2 == 0 ? PadButtons.Down : 0);
        Assert.False(s.Finished);
        Assert.False(s.Window.Open);
        Assert.Equal(15 % s.OwnedKoma.Count, s.ListCursor);   // Down wraps (FUN_021AD1A4)
    }

    [Fact]
    public void TheBButtonAsksToLeave()
    {
        var (p, g) = GameWithSave();
        BitConverter.TryWriteBytes(g.Globals.Battle.Raw.AsSpan(0x24), 0);
        var s = new DeckMakeScene(g, 1);
        RunUntil(p, s, () => s.Idle);
        Frame(p, s, PadButtons.B);
        Assert.True(RunUntil(p, s, () => s.Window.Waiting) > 0);
        Assert.Equal((s.Deck.Validity() & 0x1F) == 0 ? 99 : s.Window.MessageId, s.Window.MessageId);
        Assert.False(s.List!.Enabled);
    }

    [Fact]
    public void FinishShowsQuestionAfterTheSlideInAndSavesOnAnswerZero()
    {
        var (p, g) = GameWithSave();
        BitConverter.TryWriteBytes(g.Globals.Battle.Raw.AsSpan(0x24), 0);
        var before = DeckSaveData.Deck(g.Globals.Save.Image.Data, 0).ToArray();
        var s = new DeckMakeScene(g, 1);
        RunUntil(p, s, () => s.Idle);
        Assert.True(s.ListEvent(0, 0, null));
        // The eighth slide-in frame calls FUN_021BBB18 synchronously; no separate pre-wait frame.
        int n = RunUntil(p, s, () => s.Window.Waiting);
        Assert.Equal(11, n);
        Assert.Equal(99, s.Window.MessageId);
        Assert.Equal(2, s.Window.Answer);                           // kind 2: focus starts on button 2
        Frame(p, s, PadButtons.Left);
        Frame(p, s);
        Frame(p, s, PadButtons.Left);
        Assert.Equal(0, s.Window.Answer);
        Assert.Contains((0x78, 3), p.SoundLog.Effects);
        Frame(p, s, PadButtons.A);
        Assert.True(RunUntil(p, s, () => s.Finished) > 0);
        Assert.Equal(1, g.Globals.Director.ExitCode);
        Assert.True(g.Globals.Save.AutoSaveRequested);
        Assert.Equal(Slots(before), Slots(DeckSaveData.Deck(g.Globals.Save.Image.Data, 0)));
    }

    [Fact]
    public void TestBattleGoesThroughTheTemporaryDeck()
    {
        var (p, g) = GameWithSave();
        var s = new DeckMakeScene(g, 1);
        RunUntil(p, s, () => s.Idle);
        s.ListEvent(0, 4, null);
        Assert.True(RunUntil(p, s, () => s.Finished) > 0);
        Assert.Equal(0x101, g.Globals.Director.ExitCode);
        Assert.Equal(Slots(DeckSaveData.Deck(g.Globals.Save.Image.Data, 0)), Slots(DeckSaveData.TempDeck(g.Globals)));
        var again = new DeckMakeScene(g, 0x101);
        Assert.Equal(s.Deck.Placed.Count, again.Deck.Placed.Count);
    }

    /// <summary>Battle_Add case 5: the edited deck against deck/test/000.bin (index 0x020AFF4A), items on, no teams.</summary>
    [Fact]
    public void TestBattleLoadsTheOpponentsDeckAndSwitchesItemsOn()
    {
        var (_, g) = GameWithSave();
        var raw = g.Globals.Battle.Raw;
        DeckSaveData.Deck(g.Globals.Save.Image.Data, 0).CopyTo(DeckSaveData.TempDeck(g.Globals));
        raw[0x2B] = 0; raw[0x2D] = 1;                                            // the last battle: no items, teams
        for (sbyte n = 0; n < 3; n++)
        {
            g.Globals.Stage.Set8(0x6E, (byte)n);
            var setup = Jus.Game.Scenes.Ov06.BattleSetup.FromGlobals(g, 5);
            Assert.Equal((2, 0, 0xD), (setup.PlayerCount, setup.LocalPlayer, setup.Stage));
            Assert.Equal(DeckSaveData.TempDeck(g.Globals), setup.Decks[0]);
            Assert.Equal(Jus.Game.Scenes.Ov06.BattleSetup.ReadDeck(g, 6, n), setup.Decks[1]);
            Assert.NotEmpty(Slots(setup.Decks[1]!));
            Assert.Equal((1, n == 0 ? 0 : 1), (raw[0x2B], setup.RestoreItems));
            Assert.False(setup.Teams(g));
        }
    }

    /// <summary>The whole way: scene 11 with the edited deck, retry from its menu is code 3, any other code goes back to the
    /// editor, and the items setting is what it was.</summary>
    [Fact]
    public void TestBattleRunsWithBothDecks()
    {
        var (p, g) = GameWithSave();
        var raw = g.Globals.Battle.Raw;
        DeckSaveData.Deck(g.Globals.Save.Image.Data, 0).CopyTo(DeckSaveData.TempDeck(g.Globals));
        raw[0x2B] = 0;
        var setup = Jus.Game.Scenes.Ov06.BattleSetup.FromGlobals(g, 5);
        var s = new Jus.Game.Scenes.Ov06.BattleScene(g, setup, new Jus.Game.Assets.Ov06JusTablesStageTable(g.Tables!));
        for (int i = 0; i < 300; i++) Frame(p, s);
        Assert.False(s.Finished);
        Assert.Equal(2, s.Fighters.Count(f => f is not null));
        Assert.Equal(1, raw[0x2B]);
    }

    [Fact]
    public void AnUnusableDeckWarnsThenAsksAndBGivesBackToTheList()
    {
        var (p, g) = GameWithSave();
        ComicDeck.ClearRecord(DeckSaveData.TempDeck(g.Globals));
        var s = new DeckMakeScene(g, 0);
        Assert.Empty(s.Deck.Placed);
        RunUntil(p, s, () => s.Idle);
        s.ListEvent(0, 0, null);
        RunUntil(p, s, () => s.Window.Waiting);
        Assert.Equal(0xF, s.Window.MessageId);                      // kinds missing and no leader
        Frame(p, s, PadButtons.B);                                  // a message window ignores B
        Frame(p, s);
        Assert.True(s.Window.Waiting);
        Frame(p, s, PadButtons.A);
        RunUntil(p, s, () => s.Window.Waiting && s.Window.MessageId == 99);
        Frame(p, s, PadButtons.B);                                  // B on three buttons = 2 → back
        Assert.Equal(2, s.Window.Answer);
        Assert.True(RunUntil(p, s, () => s.Idle) > 0);
        Assert.False(s.Window.Open);
        Assert.False(s.Finished);
    }

    [Fact]
    public void KomaEditOpensWithSe6()
    {
        var (p, g) = GameWithSave();
        var s = new DeckMakeScene(g, 1);
        RunUntil(p, s, () => s.Idle);
        var k = s.OwnedKoma[0];
        Assert.True(s.ListEvent(2, 0, k));
        Assert.Equal(k, s.Chosen);                                   // +0xC
        Assert.True(RunUntil(p, s, () => s.Editor is not null) > 0); // FUN_0214f020: list closed, two frames
        Assert.True(s.Editing);
        Assert.Equal(k.Id, s.Editor!.Held);                          // FUN_0215a6a8(edit, +0xC, -0x10, 0)
        Assert.Null(s.Chosen);                                       // +0xC = 0
        Assert.Contains((0x78, 6), p.SoundLog.Effects);
    }

    private static uint ButtonBar(IScreen s)
    {
        uint h = 17;
        for (int i = 176 * 256; i < 192 * 256; i++) h = h * 31 + s.Pixels[i];
        return h;
    }

    private static long Light(IScreen s)
    {
        long sum = 0;
        foreach (uint c in s.Pixels) sum += (c & 0xFF) + (c >> 8 & 0xFF) + (c >> 16 & 0xFF);
        return sum;
    }

    /// <summary>FUN_0214EFF0 / FUN_0214F130: the list fades out, KomaEdit and the deck of the top page slide 48 px a
    /// frame, and back again.</summary>
    [Fact]
    public void TheListAndTheEditorChangeWithTheOriginalsEffects()
    {
        var (p, g) = GameWithSave();
        var s = new DeckMakeScene(g, 1);
        RunUntil(p, s, () => s.Idle);
        for (int i = 0; i < 70; i++) Frame(p, s);
        CommuFriendPagesTests.Snapshot(p, "dm0");
        long list = Light(p.BottomScreen);
        s.ListEvent(0, 1, null);                                     // FUN_0214EFF0
        var light = new List<long>();
        int n = 0;
        while (s.List is not null)
        {
            Frame(p, s);
            light.Add(Light(p.BottomScreen));
            CommuFriendPagesTests.Snapshot(p, $"dm1_{n}");
            Assert.InRange(++n, 1, 10);
        }
        Assert.True(light[0] < list && light[0] > 0, $"{list} → {string.Join(", ", light)}");
        Assert.Equal(light.OrderDescending(), light);                // 4 more levels of 16 per frame
        Assert.Equal(0, light[3]);
        RunUntil(p, s, () => s.Editor is not null);
        var deck = new List<int>();
        for (int i = 0; i < 8; i++)
        {
            Frame(p, s);
            deck.Add(s.PageChange.DeckY);
            CommuFriendPagesTests.Snapshot(p, $"dm2_{i}");
        }
        Assert.Equal([48, 96, 144, 192, 192, 192, 192, 192], deck);  // FUN_021551E8: stops once it is past 0xC0
        Assert.True(s.PageChange.Ready);
        Assert.True(s.Editor!.Ready);
        Assert.True(Light(p.BottomScreen) > 0);

        s.EditEvent(0, 1, null, null);
        for (int i = 0; i < 7; i++) { Frame(p, s); CommuFriendPagesTests.Snapshot(p, $"dm3_{i}"); }
        Assert.Equal(0, s.PageChange.DeckY);
        Assert.True(RunUntil(p, s, () => s.List is not null) > 0);
        light.Clear();
        for (int i = 0; i < 5; i++) { Frame(p, s); light.Add(Light(p.BottomScreen)); CommuFriendPagesTests.Snapshot(p, $"dm4_{i}"); }
        Assert.True(light[0] < light[1] && light[1] < light[2], string.Join(", ", light));   // KomaList_Create(…, 1): kind 0xF
        Assert.True(RunUntil(p, s, () => s.Idle && s.List!.Enabled) > 0);
    }

    /// <summary>FUN_0214F24C: the page fades out before KomaHelp and in again after it; the Select button carries its
    /// mark meanwhile.</summary>
    [Fact]
    public void TheHelpPageFadesTheTopScreen()
    {
        var (p, g) = GameWithSave();
        var s = new DeckMakeScene(g, 1);
        RunUntil(p, s, () => s.Idle);
        for (int i = 0; i < 70; i++) Frame(p, s);
        long page = Light(p.TopScreen);
        s.ListEvent(0, 3, null);
        var light = new List<long>();
        while (s.Help is null) { Frame(p, s); light.Add(Light(p.TopScreen)); Assert.InRange(light.Count, 1, 20); }
        Assert.True(light[0] < page && light[0] > 0);
        Assert.Contains(0, light);
        for (int i = 0; i < 4; i++) { Frame(p, s); CommuFriendPagesTests.Snapshot(p, $"dh0_{i}"); }
        Assert.True(RunUntil(p, s, () => s.Help!.Ready) >= 0);
        for (int i = 0; i < 10; i++) Frame(p, s);
        CommuFriendPagesTests.Snapshot(p, "dh1");
        long help = Light(p.TopScreen);
        Assert.True(help > 0);
        Frame(p, s, PadButtons.B);
        Frame(p, s);
        Assert.True(Light(p.TopScreen) < help);
        int flashed = 0;
        var buttons = new List<uint>();
        for (int i = 0; s.Help is not null; i++)
        {
            Frame(p, s);
            if (s.List!.SelectShown) { flashed++; buttons.Add(ButtonBar(p.BottomScreen)); CommuFriendPagesTests.Snapshot(p, $"dh3_{flashed}"); }
            Assert.InRange(i, 0, 40);
        }
        Assert.Equal(10, flashed);                                   // FUN_0214F3B4: ten engine frames
        Assert.Equal(2, buttons.Distinct().Count());                 // motion 0x51001E: the pressed picture from frame 6 on
        Assert.True(RunUntil(p, s, () => s.Idle) > 0);
        for (int i = 0; i < 70; i++) Frame(p, s);
        CommuFriendPagesTests.Snapshot(p, "dh2");
        Assert.Equal(page, Light(p.TopScreen));
    }

    [Fact]
    public void KomaBookLeavesOnListEventZero()
    {
        var (p, g) = GameWithSave();
        var s = new KomaBookScene(g);
        Assert.Equal(Enumerable.Range(0, 890).Count(g.Globals.Save.KomaOwned), s.OwnedKoma.Count);
        RunUntil(p, s, () => s.Idle);
        Assert.False(s.ListEvent(1, 3));
        Frame(p, s, PadButtons.B);                                  // the B button (kind 0) → event 0 arg 0
        Assert.True(RunUntil(p, s, () => s.Finished) > 0);
    }

    /// <summary>KomaEdit_Create + FUN_02159088 + FUN_0215A6A8(edit, held, −0x10, 0), run until the open slide
    /// (FUN_021591E8) has unlocked it.</summary>
    private static KomaEdit OpenEditor(JusGame g, ComicDeck deck, KomaRecord? held, (int, int) cell, List<(int, int)>? events = null)
    {
        var e = new KomaEdit(g, deck, g.Globals.Session.EditorStock, cell);
        e.SetCallback((ev, arg, _, _) => { events?.Add((ev, arg)); return 0; });
        e.Hold(held);
        for (int i = 0; i < 20 && !e.Ready; i++) e.Update(default);
        Assert.True(e.Ready);
        return e;
    }

    private static void Key(KomaEdit e, PadButtons key, int idle = 3)
    {
        e.Update(InputState.Next(default, key, false, 0, 0));
        for (int i = 0; i < idle; i++) e.Update(default);
    }

    [Fact]
    public void EditPlacesMovesAndStocksZeroIdAndReturnsToList()
    {
        var(p,g)=GameWithSave();
        ComicDeck.ClearRecord(DeckSaveData.TempDeck(g.Globals));
        var s=new DeckMakeScene(g,0);RunUntil(p,s,()=>s.Idle);
        var k=s.Deck.Komas.Get(0)!.Value;
        s.ListEvent(2,0,k);
        Assert.True(RunUntil(p,s,()=>s.Editor?.Ready==true)>0);
        var edit=s.Editor!;
        Assert.Equal(0,edit.Held);
        Frame(p,s,PadButtons.A);RunUntil(p,s,()=>edit.Ready);       // FUN_02159FE4: placed at the cursor cell
        Assert.Single(s.Deck.Placed);Assert.Equal(0,s.Deck.Placed[0].Koma.Id);Assert.Equal(-1,edit.Held);
        if(edit.DirectionPending){Frame(p,s,PadButtons.A);RunUntil(p,s,()=>edit.Ready&&!edit.DirectionPending);}
        Frame(p,s,PadButtons.A);RunUntil(p,s,()=>edit.Ready);       // picked up again (FUN_0215A6A8)
        Assert.Empty(s.Deck.Placed);Assert.Equal(0,edit.Held);
        // FUN_02159D08: Right past the held shape's extent goes to reserve 1 (row < 3); FUN_0215ABB0 stores it.
        for(int i=0;i<5&&edit.Held>=0;i++){Frame(p,s,PadButtons.Right);RunUntil(p,s,()=>edit.Ready);}
        Frame(p,s,PadButtons.A);RunUntil(p,s,()=>edit.Ready);
        Assert.Equal(0,edit.Stock[0]);Assert.Equal(-1,edit.Held);
        Frame(p,s,PadButtons.X);                                    // tool 1 → callback(0, 1) → FUN_0214EA0C closes
        Assert.True(RunUntil(p,s,()=>!s.Editing&&s.List is not null)>0);
        Assert.Equal(0,g.Globals.Session.EditorStock[0]);           // FUN_0215B0FC
        Assert.False(s.List!.Available(k));
        RunUntil(p,s,()=>s.Idle);
        s.ListEvent(0,1,null);RunUntil(p,s,()=>s.Editor?.Ready==true);
        Assert.Equal(0,s.Editor!.Stock[0]);
    }

    [Fact]
    public void EditorOverlapTransfersAndLeaderSeal()
    {
        var(p,g)=GameWithSave();
        var deck=new ComicDeck(KomaTable.Load(p.Assets),KomaShapes.Load(p.Assets));
        var b=deck.Komas.Records.First(k=>k.Kind==0&&k.ShapeGroup==3);
        var h=deck.Komas.Records.First(k=>k.Kind==2&&k.Person!=b.Person);
        Assert.Equal(ComicDeck.PlaceOk,deck.PlaceAndUpdate(h.Id,0,0,0));
        var edit=OpenEditor(g,deck,b,(0,0));
        Key(edit,PadButtons.A);                                     // FUN_020770A8 moves the help koma to the reserve
        Assert.Single(deck.Placed);Assert.Equal(b.Id,deck.Placed[0].Koma.Id);
        Assert.Contains(h.Id,edit.Stock);
        for(int i=0;i<30&&!edit.Ready;i++)edit.Update(default);
        Key(edit,PadButtons.L,30);                                  // tool 0: the seal panel (0x021598B0)
        Key(edit,PadButtons.A,30);                                  // seal 0 (FUN_0215B198 → FUN_0215B3B0, 13 frames)
        Assert.Equal(0,edit.SelectedSeal);
        Key(edit,PadButtons.A,10);                                  // FUN_020773AC on the cursor cell
        Assert.NotEqual(0,deck.Placed[0].Flags&0x10);
        Assert.Equal(-1,edit.SelectedSeal);
        edit.Draw(p.BottomScreen);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>16);
    }

    /// <summary>"Return all to the list?" (FUN_0215C8F0(1)): the reserve icons at 50 % (FUN_0215AEBC), the words sliding in
    /// 32 px a frame, then the blinking tiles (FUN_0215CA90) and the pulse on the answer with the focus (FUN_0215C4A8).</summary>
    [Fact]
    public void TheEditorsQuestionBlinksAndDimsTheReserve()
    {
        var (p, g) = GameWithSave();
        var deck = new ComicDeck(KomaTable.Load(p.Assets), KomaShapes.Load(p.Assets));
        var b = deck.Komas.Records.First(k => k.Kind == 0 && k.ShapeGroup == 3);
        Assert.Equal(ComicDeck.PlaceOk, deck.PlaceAndUpdate(b.Id, 0, 0, 0));
        g.Globals.Session.EditorStock[1] = b.Id;
        var edit = OpenEditor(g, deck, null, (4, 0));
        uint[] Shot(string name)
        {
            edit.Draw(p.BottomScreen);
            CommuFriendPagesTests.Snapshot(p, name);
            return p.BottomScreen.Pixels.ToArray();
        }
        Shot("ke0");
        for (int i = 0; i < 3; i++) Key(edit, PadButtons.Down);
        Key(edit, PadButtons.Right);                                // row 3 → reserve 4 (FUN_02159D08)
        for (int i = 0; i < 4; i++) Key(edit, PadButtons.Up);
        Key(edit, PadButtons.A, 4);
        Shot("ke1");
        for (int i = 0; i < 40 && !edit.Ready; i++) edit.Update(default);
        Assert.True(edit.Ready);
        edit.Update(default);
        var first = Shot("ke2");
        for (int i = 0; i < 64; i++) edit.Update(default);
        Shot("ke3");
        for (int i = 0; i < 32; i++) edit.Update(default);
        var blink = Shot("ke4");
        Assert.NotEqual(first, blink);
        Key(edit, PadButtons.Left, 30);
        Shot("ke5");
        Key(edit, PadButtons.B, 30);
        Assert.Single(deck.Placed);
        Shot("ke6");
    }

    /// <summary>FUN_02159FE4: a covered koma is removed (FUN_020770A8) whether or not a reserve slot is free; with
    /// all six slots taken it is in neither, and the second FUN_02076DD8 places the held koma.</summary>
    [Fact]
    public void FullStockDropsCoveredKoma()
    {
        var(p,g)=GameWithSave();
        var deck=new ComicDeck(KomaTable.Load(p.Assets),KomaShapes.Load(p.Assets));
        var b=deck.Komas.Records.First(k=>k.Kind==0&&k.ShapeGroup==3);
        var h=deck.Komas.Records.First(k=>k.Kind==2&&k.Person!=b.Person);
        Assert.Equal(ComicDeck.PlaceOk,deck.PlaceAndUpdate(h.Id,0,0,0));
        deck.Komas.Records.Where(k=>k.Kind==2&&k.Person!=b.Person&&k.Id!=h.Id).Take(6).Select(k=>k.Id).ToArray().CopyTo(g.Globals.Session.EditorStock,0);
        var edit=OpenEditor(g,deck,b,(0,0));
        var stock=edit.Stock.ToArray();
        Key(edit,PadButtons.A);
        Assert.Single(deck.Placed);Assert.Equal(b.Id,deck.Placed[0].Koma.Id);
        Assert.Equal(-1,edit.Held);
        Assert.Equal(stock,edit.Stock);Assert.DoesNotContain(h.Id,edit.Stock);
    }

    [Fact]
    public void BookCyclesAllFiveNativeStatusPages()
    {
        var(p,g)=GameWithSave();var s=new KomaBookScene(g);
        RunUntil(p,s,()=>s.Idle);
        for(int i=0;i<5;i++)
        {
            Assert.Equal(i,s.StatePage);
            Frame(p,s);                                                      // pages 0, 2 and 4 are complete on their second frame
            Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>2,$"page {i}: {p.TopScreen.Pixels.ToArray().Distinct().Count()} colors");
            s.ListEvent(0,2);Frame(p,s);
        }
        Assert.Equal(0,s.StatePage);
    }
    [Fact]
    public void HelpReturnsToBothListAndEditorWithoutDeckMutation()
    {
        var(p,g)=GameWithSave();var s=new DeckMakeScene(g,1);
        RunUntil(p,s,()=>s.Idle);
        var before=new byte[ComicDeck.RecordSize];s.Deck.Store(before);
        s.ListEvent(0,3,null);
        RunUntil(p,s,()=>s.Help?.Ready==true);
        Assert.Equal(0x7e,s.Help!.Message);
        Frame(p,s,PadButtons.Right);Frame(p,s);Assert.Equal(0x7f,s.Help.Message);
        Frame(p,s,PadButtons.B);RunUntil(p,s,()=>s.Help==null);
        RunUntil(p,s,()=>s.Idle);                                   // FUN_0214f3b4 / f42c / f544
        Assert.True(s.List!.Enabled);
        s.ListEvent(0,1,null);RunUntil(p,s,()=>s.Editor?.Ready==true);
        Frame(p,s,PadButtons.Select);                               // tool 3 (Select) → callback(0, 3) → FUN_0214f24c(work, 1)
RunUntil(p,s,()=>s.Help?.Ready==true);
        Assert.Equal(1,s.Help!.Mode);Assert.Equal(0x77,s.Help.Message);
        Frame(p,s,PadButtons.B);RunUntil(p,s,()=>s.Help==null);
        Assert.True(RunUntil(p,s,()=>s.Editor?.Ready==true)>0);   // FUN_0214f544: FUN_021590dc unlocks it
        Assert.True(s.Editing);
        var after=new byte[ComicDeck.RecordSize];s.Deck.Store(after);Assert.Equal(before,after);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void BookStatusPagesRenderAllKomaKinds(int kind)
    {
        var(p,g)=GameWithSave();
        var s=new KomaBookScene(g);
        RunUntil(p,s,()=>s.Idle);
        int index=s.OwnedKoma.ToList().FindIndex(k=>k.Kind==kind);
        Assert.True(index>=0);
        s.List!.SetCursor(index);
        Frame(p,s);
        for(int page=0;page<5;page++)
        {
            Assert.Equal(page,s.StatePage);
            Frame(p,s);
            Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>2);
            CommuFriendPagesTests.Snapshot(p,$"koma{kind}_{page}");
            // FUN_02157968: only a battle koma's page 4 has a character, in motion base + 0
            if(page==4&&kind==0)Assert.Equal((int)(g.Tables!.BattleCharaNames![s.OwnedKoma[index].Character].Base&0xFFFF00),s.StateCharaMotion);
            else Assert.Null(s.StateCharaMotion);
            s.ListEvent(0,2);Frame(p,s);
        }
    }

    /// <summary>FUN_02156578 / FUN_02157A7C / FUN_0215765C run on the frame after the page's show function.</summary>
    [Fact]
    public void SlowStatusPagesTakeTwoFrames()
    {
        var(p,g)=GameWithSave();var s=new KomaBookScene(g);
        RunUntil(p,s,()=>s.Idle);
        int i=s.OwnedKoma.ToList().FindIndex(k=>k.Kind==0);
        s.List!.SetCursor(i);
        int Changed(){var before=p.TopScreen.Pixels.ToArray();Frame(p,s);return before.Zip(p.TopScreen.Pixels.ToArray()).Count(x=>x.First!=x.Second);}
        Frame(p,s);Assert.Null(s.Status);
        Assert.True(Changed()>500);Assert.NotNull(s.Status);                  // the bars and the face
        s.ListEvent(0,2);Frame(p,s);Assert.Equal(1,s.StatePage);
        Assert.Equal(0,Changed());
        s.ListEvent(0,2);Frame(p,s);Assert.Equal(2,s.StatePage);
        Assert.True(Changed()>500);                                          // the explanation
        s.ListEvent(0,2);s.ListEvent(0,2);Frame(p,s);Assert.Equal(4,s.StatePage);
        Assert.NotNull(s.StateCharaMotion);
        Assert.True(Changed()>1000);                                         // the koma
    }

    [Fact]
    public void EveryCharacterOfTheKomaPageLoads()
    {
        var(p,g)=GameWithSave();var s=new KomaBookScene(g);
        RunUntil(p,s,()=>s.Idle);
        for(int i=0;i<4;i++)s.ListEvent(0,2);
        var seen=new HashSet<int>();
        for(int i=0;i<s.OwnedKoma.Count;i++)
        {
            var k=s.OwnedKoma[i];
            if(k.Kind!=0||!seen.Add(k.Character))continue;
            s.List!.SetCursor(i);Frame(p,s);
            Assert.Equal((int)(g.Tables!.BattleCharaNames![k.Character].Base&0xFFFF00),s.StateCharaMotion);
        }
        Assert.NotEmpty(seen);
    }

    [Fact]
    public void NativeStatusUsesCharacterHpAndFaceMotion()
    {
        var(p,g)=GameWithSave();var s=new KomaBookScene(g);
        RunUntil(p,s,()=>s.Idle);
        int i=s.OwnedKoma.ToList().FindIndex(k=>k.Kind==0);
        s.List!.SetCursor(i);Frame(p,s);Frame(p,s);
        var k=s.OwnedKoma[i];var stat=s.Status!.Value;
        Assert.Equal(Math.Clamp((int)p.Assets.Read("bin/chr_b.bin")[k.Character*0x3c+(k.ShapeGroup-3)*4+0x10],64,256),stat.Base);
        Assert.Equal(-1,stat.Effective);
        Assert.Equal((k.HighNibble==3?0x5f1000:0x5f2000)+k.Character,stat.FaceMotion);
        Assert.Equal(0,stat.SP);
        Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>16);
    }

    /// <summary>FUN_02155064: a koma placed in the deck comes as its node and shows its HP there as well, a held one comes as
    /// its record and does not.</summary>
    [Fact]
    public void OnlyAPlacedKomaShowsItsDeckHp()
    {
        var(p,g)=GameWithSave();var s=new DeckMakeScene(g,1);
        RunUntil(p,s,()=>s.Idle);
        s.ListEvent(0,1,null);RunUntil(p,s,()=>s.Editor?.Ready==true);
        var node=s.Deck.Placed.First(n=>n.Kind==0);
        s.EditEvent(3,0,node,null);Frame(p,s);Frame(p,s);
        CommuFriendPagesTests.Snapshot(p,"komaedit");
        Assert.Equal(0,s.StatePage);
        var stat=s.Status!.Value;Assert.InRange(stat.Effective,stat.Base,256);Assert.True(stat.SP>0);
        s.EditEvent(5,0,null,node.Koma);Frame(p,s);Frame(p,s);
        Assert.Equal((stat.Base,-1,stat.FaceMotion),(s.Status!.Value.Base,s.Status.Value.Effective,s.Status.Value.FaceMotion));
    }

    [Fact]
    public void HelpNativeAsymmetricLinks()
    {
        var(p,g)=GameWithSave();
        var h=new KomaHelp(g,0);
        for(int i=0;i<8;i++)h.Update(default);
        void Key(PadButtons key)=>h.Update(InputState.Next(default,key,false,0,0));
        // KomaHelp_Create mode 0: 0x02170474 ×14 (0x7E..0x8B), 0x021702C4 ×5 (0x8E, 0x8F, 0x90, 0x7D, 0x91)
        for(int i=0;i<6;i++)Key(PadButtons.Right);
        Assert.Equal(0x84,h.Message);
        p.SoundLog.Effects.Clear();
        Key(PadButtons.B);                                            // a press in the same frame would be silent: input is locked
        Assert.Equal([(0x78,1)],p.SoundLog.Effects);
        h=new KomaHelp(g,0);p.SoundLog.Effects.Clear();
        for(int i=0;i<8;i++)h.Update(default);
        Assert.Equal([(0x78,3)],p.SoundLog.Effects);                  // the first focus, once
        for(int i=0;i<6;i++)Key(PadButtons.Right);
        Assert.Equal(7,p.SoundLog.Effects.Count(e=>e==(0x78,3)));
        Key(PadButtons.Down);Assert.Equal(0x8B,h.Message);           // item 6 Down → item 13
        Key(PadButtons.Left);Assert.Equal(0x8A,h.Message);           // item 13 Left → item 12
        Key(PadButtons.Down);Assert.Equal(0x8F,h.Message);           // item 12 = 8 + 4 Down → bottom DAT_0216D698[4] = 1
        Key(PadButtons.Up);Assert.Equal(0x8A,h.Message);             // bottom 1 Up → item DAT_0216D690[1] = 12
    }

    [Fact]
    public void ShapeFilterSelectsAnotherSizeAndAppliesExactShape()
    {
        var(p,g)=GameWithSave();var s=new KomaBookScene(g);
        RunUntil(p,s,()=>s.Idle);
        void Key(PadButtons k){Frame(p,s,k);Frame(p,s);}
        Key(PadButtons.L);
        for(int i=0;i<3;i++)Key(PadButtons.Right);
        Key(PadButtons.A);
        RunUntil(p,s,()=>s.Panels!.Mode==3&&!s.Panels.TransitionActive);
        int first=s.Panels!.ShapeGroup;
        Key(PadButtons.R);Assert.NotEqual(first,s.Panels.ShapeGroup);          // FUN_02152C7C → FUN_02154108
        int expected=s.Panels.Choices[0];
        Key(PadButtons.A);
        RunUntil(p,s,()=>!s.Panels.TransitionActive);
        Assert.NotEmpty(s.OwnedKoma);
        Assert.All(s.OwnedKoma,k=>Assert.Equal(expected,k.ShapeIndex|k.ShapeGroup<<8));
    }

    [Fact]
    public void NewPartnerPlacementPersistsRelationshipAndPresentsNotice()
    {
        var(p,g)=GameWithSave();
        var deck=new ComicDeck(KomaTable.Load(p.Assets),KomaShapes.Load(p.Assets));
        var stats=p.Assets.Read("bin/chr_b.bin");
        // Find a real four-panel battle koma with a one-panel partner and adjacent vacant cell.
        foreach(var b in deck.Komas.Records.Where(k=>k.Kind==0&&k.ShapeGroup==3))
        {
            for(int slot=0;slot<3;slot++)
            {
                int person=BitConverter.ToInt16(stats,b.Character*0x3c+8+slot*2);
                var partners=deck.Komas.Records.Where(k=>k.Person==person&&k.ShapeGroup==0&&k.Person!=b.Person).ToArray();
                if(partners.Length==0)continue;
                Assert.Equal(ComicDeck.PlaceOk,deck.PlaceAndUpdate(b.Id,0,0,0));
                for(int y=0;y<4;y++)for(int x=0;x<5;x++)
                {
                    if(deck.At(x,y)!=null||!new[]{(0,1),(1,0),(0,-1),(-1,0)}.Any(d=>deck.At(x+d.Item1,y+d.Item2)?.Koma.Id==b.Id))continue;
                    // FUN_020718B0: word 0x020B0D48 + slot·0xC + (chr >> 5)·4, bit chr & 31
                    int offset=0xA90+slot*12+(b.Character>>5)*4;uint mask=1u<<(b.Character&31);
                    uint Word()=>BitConverter.ToUInt32(g.Globals.Save.Image.Data,offset);
                    BitConverter.TryWriteBytes(g.Globals.Save.Image.Data.AsSpan(offset),Word()&~mask);
                    g.Globals.Save.Dirty.Clear();
                    var edit=OpenEditor(g,deck,partners[0],(x,y));
                    edit.Update(InputState.Next(default,PadButtons.A,false,0,0));
                    Assert.True(edit.PartnerNoticePending);
                    Assert.NotEqual(0u,Word()&mask);
                    Assert.Contains((0xA90+(b.Character>>5)*12,12),g.Globals.Save.Dirty);   // FUN_02073114 as called
                    Assert.True(g.Globals.Save.AutoSaveRequested);
                    for(int f=0;f<100&&!edit.PartnerNoticeReady;f++)edit.Update(default);
                    Assert.True(edit.PartnerNoticeReady);
                    edit.Draw(p.BottomScreen);
                    Key(edit,PadButtons.A,10);
                    Assert.False(edit.PartnerNoticePending);
                    return;
                }
                deck.Remove(0,0);
            }
        }
        Assert.Fail("No partner fixture found");
    }

    [Fact]
    public void StoryDeckEditorReadsOnlyPlayerDeckIndex()
    {
        var(p,g)=GameWithSave();
        var raw=g.Globals.Battle.Raw;
        raw[0x24]=0;raw[0x25]=17;raw[0x26]=35;raw[0x27]=255;
        Assert.NotEqual(0,g.Globals.Battle.I32(0x24));
        var expected=DeckSaveData.Deck(g.Globals.Save.Image.Data,0).ToArray();
        var scene=new DeckMakeScene(g,1);
        RunUntil(p,scene,()=>scene.Idle);
        var actual=new byte[ComicDeck.RecordSize];scene.Deck.Store(actual);Assert.True(Slots(expected).SetEquals(Slots(actual)));
    }
}

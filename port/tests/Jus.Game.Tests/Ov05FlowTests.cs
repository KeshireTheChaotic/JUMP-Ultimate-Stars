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
        Frame(p, s);
        Assert.True(s.Editing);
        Assert.Equal(k, s.Chosen);
        Assert.Contains((0x78, 6), p.SoundLog.Effects);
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

    [Fact]
    public void EditPlacesMovesAndStocksZeroIdAndReturnsToList()
    {
        var(p,g)=GameWithSave();
        ComicDeck.ClearRecord(DeckSaveData.TempDeck(g.Globals));
        var s=new DeckMakeScene(g,0);RunUntil(p,s,()=>s.Idle);
        var k=s.Deck.Komas.Get(0)!.Value;
        s.ListEvent(2,0,k);RunUntil(p,s,()=>s.Editing);
        var edit=Assert.IsType<KomaEdit>(s.Editor);
        Assert.Equal(0,edit.Held);
        Frame(p,s,PadButtons.A);Frame(p,s);
        Assert.Single(s.Deck.Placed);Assert.Equal(0,s.Deck.Placed[0].Koma.Id);
        if(edit.DirectionPending){Frame(p,s,PadButtons.A);Frame(p,s);}
        Frame(p,s,PadButtons.A);Frame(p,s);
        Assert.Empty(s.Deck.Placed);Assert.Equal(0,edit.Held);
        // Move to stock column, select first reserve, and transfer before leaving.
        for(int i=0;i<5;i++){Frame(p,s,PadButtons.Right);Frame(p,s);}
        Frame(p,s,PadButtons.Down);Frame(p,s);
        Frame(p,s,PadButtons.A);Frame(p,s);
        Assert.Contains(0,edit.Stock);Assert.Equal(-1,edit.Held);
        Frame(p,s,PadButtons.X);Frame(p,s);
        Assert.False(s.Editing);Assert.Contains(0,g.Globals.Session.EditorStock);
        Assert.False(s.List!.Available(k));
        s.ListEvent(0,1,null);RunUntil(p,s,()=>s.Editing);
        Assert.Contains(0,s.Editor!.Stock);
    }

    [Fact]
    public void EditorOverlapTransfersAndLeaderSeal()
    {
        var(p,g)=GameWithSave();
        var deck=new ComicDeck(KomaTable.Load(p.Assets),KomaShapes.Load(p.Assets));
        var b=deck.Komas.Records.First(k=>k.Kind==0&&k.ShapeGroup==3);
        var h=deck.Komas.Records.First(k=>k.Kind==2&&k.Person!=b.Person);
        Assert.Equal(ComicDeck.PlaceOk,deck.PlaceAndUpdate(h.Id,0,0,0));
        var edit=new KomaEdit(g,deck,b,(0,0));
        edit.Update(InputState.Next(default,PadButtons.A,false,0,0));
        Assert.Single(deck.Placed);Assert.Equal(b.Id,deck.Placed[0].Koma.Id);
        Assert.Contains(h.Id,edit.Stock);
        edit.Update(InputState.Next(default,PadButtons.L,false,0,0));
        edit.Update(InputState.Next(default,PadButtons.A,false,0,0));
        edit.Update(InputState.Next(default,PadButtons.A,false,0,0));
        Assert.NotEqual(0,deck.Placed[0].Flags&0x10);
        edit.Draw(p.BottomScreen);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>16);
    }

    [Fact]
    public void FullStockRejectsOverlapWithoutMutatingDeck()
    {
        var(p,g)=GameWithSave();
        var deck=new ComicDeck(KomaTable.Load(p.Assets),KomaShapes.Load(p.Assets));
        var b=deck.Komas.Records.First(k=>k.Kind==0&&k.ShapeGroup==3);
        var h=deck.Komas.Records.First(k=>k.Kind==2&&k.Person!=b.Person);
        Assert.Equal(ComicDeck.PlaceOk,deck.PlaceAndUpdate(h.Id,0,0,0));
        deck.Komas.Records.Where(k=>k.Kind==2&&k.Person!=b.Person&&k.Id!=h.Id).Take(6).Select(k=>k.Id).ToArray().CopyTo(g.Globals.Session.EditorStock,0);
        var edit=new KomaEdit(g,deck,b,(0,0));
        var before=new byte[ComicDeck.RecordSize];deck.Store(before);
        edit.Update(InputState.Next(default,PadButtons.A,false,0,0));
        var after=new byte[ComicDeck.RecordSize];deck.Store(after);
        Assert.Equal(before,after);Assert.Equal(b.Id,edit.Held);
    }

    [Fact]
    public void BookCyclesAllFiveNativeStatusPages()
    {
        var(p,g)=GameWithSave();var s=new KomaBookScene(g);
        RunUntil(p,s,()=>s.Idle);
        for(int i=0;i<5;i++)
        {
            Assert.Equal(i,s.StatePage);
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
        Assert.True(s.List!.Enabled);
        s.ListEvent(0,1,null);RunUntil(p,s,()=>s.Editing);
        Frame(p,s,PadButtons.Select);RunUntil(p,s,()=>s.Help?.Ready==true);
        Assert.Equal(1,s.Help!.Mode);Assert.Equal(0x77,s.Help.Message);
        Frame(p,s,PadButtons.B);RunUntil(p,s,()=>s.Help==null);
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
            Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>2);
            s.ListEvent(0,2);Frame(p,s);
        }
    }

    [Fact]
    public void NativeStatusUsesCharacterHpAndFaceMotion()
    {
        var(p,g)=GameWithSave();var s=new KomaBookScene(g);
        RunUntil(p,s,()=>s.Idle);
        int i=s.OwnedKoma.ToList().FindIndex(k=>k.Kind==0);
        s.List!.SetCursor(i);Frame(p,s);
        var k=s.OwnedKoma[i];var stat=s.Status!.Value;
        Assert.Equal(Math.Clamp((int)p.Assets.Read("bin/chr_b.bin")[k.Character*0x3c+(k.ShapeGroup-3)*4+0x10],64,256),stat.Base);
        Assert.Equal(-1,stat.Effective);
        Assert.Equal((k.HighNibble==3?0x5f1000:0x5f2000)+k.Character,stat.FaceMotion);
        Assert.Equal(0,stat.SP);
        Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>16);
    }

    [Fact]
    public void HelpNativeAsymmetricLinks()
    {
        var(p,g)=GameWithSave();
        var h=new KomaHelp(g,0);
        for(int i=0;i<8;i++)h.Update(default);
        void Key(PadButtons key)=>h.Update(InputState.Next(default,key,false,0,0));
        for(int i=0;i<6;i++)Key(PadButtons.Right);
        Assert.Equal(0x84,h.Message);
        Key(PadButtons.Down);Assert.Equal(21,h.FocusIndex);
        Key(PadButtons.Left);Assert.Equal(13,h.FocusIndex);
        Key(PadButtons.Down);Assert.Equal(14,h.FocusIndex);
        Key(PadButtons.Up);Assert.Equal(13,h.FocusIndex);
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
        Key(PadButtons.Right);Assert.NotEqual(first,s.Panels.ShapeGroup);
        Key(PadButtons.Down);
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
                    int offset=0xA90+slot*12+b.Character/8,mask=1<<(b.Character%8);
                    g.Globals.Save.Image.Data[offset]&=(byte)~mask;
                    var edit=new KomaEdit(g,deck,partners[0],(x,y));
                    edit.Update(InputState.Next(default,PadButtons.A,false,0,0));
                    Assert.True(edit.PartnerNoticePending);
                    Assert.NotEqual(0,g.Globals.Save.Image.Data[offset]&mask);
                    Assert.Contains((0xA90,36),g.Globals.Save.Dirty);
                    for(int f=0;f<100&&!edit.PartnerNoticeReady;f++)edit.Update(default);
                    Assert.True(edit.PartnerNoticeReady);
                    edit.Draw(p.BottomScreen);
                    edit.Update(InputState.Next(default,PadButtons.A,false,0,0));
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

using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov02;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Tests;

public sealed class OfflineScriptSceneTests
{
    private static (FakePlatform P,JusGame G) Setup()
    {
        var p=new FakePlatform();var g=new JusGame(p,new TestExternals());
        Assert.Equal(SaveLoadResult.Ok,g.Globals.Save.Load(new BytesSave(SaveTests.RealSave())));
        return(p,g);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void InputLoadsOriginalArt(int mode)
    {
        var(p,g)=Setup();var s=new InputScene(g,mode);
        for(int i=0;i<25;i++)s.Update();
        Assert.True(s.Ready);
        Assert.True(p.TopScreen.Pixels.ToArray().Distinct().Count()>16);
        Assert.True(p.BottomScreen.Pixels.ToArray().Distinct().Count()>16);
    }
    [Fact]
    public void KeyboardFollowsNativeFocusLinks()
    {
        var(p,g)=Setup();var s=new InputScene(g,0);
        for(int i=0;i<25;i++)s.Update();
        var prev=default(InputState);
        void Press(PadButtons key)
        {
            prev=InputState.Next(prev,key,false,0,0);p.Input=prev;s.Update();
            prev=InputState.Next(prev,0,false,0,0);p.Input=prev;s.Update();
        }
        for(int i=0;i<4;i++)Press(PadButtons.Right);
        Assert.Equal(4,s.FocusedKey);
        Press(PadButtons.Up);Assert.Equal(3,s.FocusedControl);
        Press(PadButtons.Right);Assert.Equal(4,s.FocusedControl);
        Press(PadButtons.Down);Assert.Equal(6,s.FocusedKey);
        Press(PadButtons.Up);Assert.Equal(4,s.FocusedControl);
    }
    [Fact]
    public void PasswordViewportTracksNativeGroupTransitions()
    {
        var(p,g)=Setup();var s=new InputScene(g,4);
        for(int i=0;i<25;i++)s.Update();
        for(int i=1;i<=128;i++)
        {
            Assert.True(s.EnterGlyph(0,0));s.Update();
            Assert.Equal(Math.Clamp(i/16-3,0,3),s.ScrollGroup);
        }
        for(int i=0;i<12;i++)s.Update();
        Assert.Equal(72,s.ScrollY);
        Assert.Equal(128,s.Caret);
        Assert.False(s.EnterGlyph(0,0));
        var prev=default(InputState);
        for(int i=127;i>=0;i--)
        {
            prev=InputState.Next(prev,PadButtons.L,false,0,0);p.Input=prev;s.Update();
            prev=InputState.Next(prev,0,false,0,0);p.Input=prev;s.Update();
            Assert.Equal(Math.Clamp(i/16-3,0,3),s.ScrollGroup);
        }
        for(int i=0;i<12;i++)s.Update();
        Assert.Equal(0,s.ScrollY);
    }
    [Fact]
    public void NumericFocusFollowsRestrictedNativeGraph()
    {
        var(p,g)=Setup();var s=new InputScene(g,3);
        for(int i=0;i<25;i++)s.Update();
        var prev=default(InputState);
        void Press(PadButtons key)
        {
            prev=InputState.Next(prev,key,false,0,0);p.Input=prev;s.Update();
            prev=InputState.Next(prev,0,false,0,0);p.Input=prev;s.Update();
        }
        Assert.Equal(7,s.FocusedKey);
        Press(PadButtons.Up);Assert.Equal(5,s.FocusedControl);
        Press(PadButtons.Left);Assert.Equal(4,s.FocusedControl);
        Press(PadButtons.Down);Assert.Equal(4,s.FocusedControl);
        Press(PadButtons.Right);Press(PadButtons.Right);
        Press(PadButtons.Down);Assert.Equal(8,s.FocusedKey);
        Press(PadButtons.Down);Press(PadButtons.Down);
        Assert.Equal(28,s.FocusedKey);
        Press(PadButtons.Down);Assert.Equal(28,s.FocusedKey);
        Press(PadButtons.Left);Press(PadButtons.Down);Assert.Equal(37,s.FocusedKey);
        Press(PadButtons.Right);Assert.Equal(37,s.FocusedKey);
    }
    [Fact]
    public void SymbolPageSkipsDisabledCellsAndTouchDoesNotActivateZeroBounds()
    {
        var(p,g)=Setup();var s=new InputScene(g,0);
        for(int i=0;i<25;i++)s.Update();
        var prev=default(InputState);
        void Press(PadButtons key)
        {
            prev=InputState.Next(prev,key,false,0,0);p.Input=prev;s.Update();
            prev=InputState.Next(prev,0,false,0,0);p.Input=prev;s.Update();
        }
        Press(PadButtons.Select);Press(PadButtons.Select);Assert.Equal(2,s.Page);
        for(int j=0;j<7;j++)Press(PadButtons.Right);
        for(int j=0;j<3;j++)Press(PadButtons.Down);
        Assert.Equal(37,s.FocusedKey);
        Press(PadButtons.Down);Assert.Equal(57,s.FocusedKey);
        Press(PadButtons.Up);Assert.Equal(37,s.FocusedKey);
        p.Input=InputState.Next(prev,0,true,16,48);s.Update();
        Assert.Empty(s.ValueBytes);Assert.Equal(37,s.FocusedKey);
    }
    [Fact]
    public void DemoCleanupHonorsAuthoredMusicFadeAndActiveFlag()
    {
        var(p,g)=Setup();
        var player=new MdfPlayer(g,Array.IndexOf(MdfPlayer.Names,"world_02"));
        for(int i=0;i<100000&&!player.Finished;i++)player.Step();
        Assert.True(player.Finished);Assert.False(player.MusicActive);
        Assert.Equal(new (string,int,int)[]{
            ("music",17,0),("effect",125,2),("fade",0,0),
            ("effect",125,1),("music",14,0),("effect",125,0),("fade",64,0)
        },p.SoundLog.AudioCalls);
        player.Cleanup();Assert.Equal(7,p.SoundLog.AudioCalls.Count);Assert.Equal(0,player.VisibleCount);
        p.SoundLog.AudioCalls.Clear();
        player=new MdfPlayer(g,0);
        for(int i=0;i<100000&&!player.MusicActive;i++)player.Step();
        Assert.True(player.MusicActive);
        player.Cleanup();Assert.Equal(("fade",8,0),p.SoundLog.AudioCalls.Last());
        Assert.False(player.MusicActive);Assert.Equal(0,player.VisibleCount);
    }
    [Fact]
    public void NewDeckNameUsesNativeGlyphsAndCommits()
    {
        var(p,g)=Setup();var s=new InputScene(g,0);
        for(int i=0;i<25;i++)s.Update();
        Assert.True(s.EnterGlyph(0,0));var name=s.ValueBytes;
        var prev=default(InputState);
        for(int i=0;i<100&&!s.Finished;i++)
        {
            prev=InputState.Next(prev,i==0?PadButtons.Start:s.Window.Waiting&&s.Window.Focus!=0?PadButtons.Left:i%10==3?PadButtons.A:0,false,0,0);
            p.Input=prev;s.Update();
        }
        Assert.True(s.Finished);
        Assert.Equal(0,g.Globals.Director.ExitCode);
        Assert.Equal(name,DeckSaveData.TempDeck(g.Globals).AsSpan(0x40,name.Length).ToArray());
    }
    [Fact]
    public void DeckPasswordRoundTripsAndImportsValidDeck()
    {
        var(p,g)=Setup();
        var save=g.Globals.Save;
        var payload=new byte[128];
        var deck=new ComicDeck(KomaTable.Load(p.Assets),KomaShapes.Load(p.Assets));
        bool found=false;
        for(int i=0;i<DeckSaveData.DeckCount(save.Image.Data);i++)
        {
            var record=DeckSaveData.Deck(save.Image.Data,i);
            deck.Load(record);
            if((deck.Validity()&0x1f)!=0 || !deck.CheckRecord(record))continue;
            record[..64].CopyTo(payload.AsSpan(64));found=true;break;
        }
        Assert.True(found,"Real save must contain a valid deck");
        payload[52]=1;payload[53]=0;
        var text=DeckPassword.Encode(payload);
        Assert.Equal(payload,DeckPassword.Decode(text));
        int count=save.Image.Data[0xab5];
        Assert.True(DeckPassword.TryImport(g,text));
        Assert.Equal(count+1,save.Image.Data[0xab5]);
        Assert.Equal(6,save.Image.Data[0x1cfc+count*0x4c+0x36]);
        Assert.False(DeckPassword.TryImport(g,text.AsSpan(0,254)));
    }
    [Fact]
    public void TutorialPlaysAuthoredScriptAndFinishes()
    {
        var(p,g)=Setup();var s=new DeckMakeTutorialScene(g);
        byte[] decks=g.Globals.Save.Image.Data.AsSpan(DeckSaveData.DecksOffset,DeckSaveData.DirtySize).ToArray();
        bool sealsVerified=false;
        var prev=default(InputState);
        for(int i=0;i<40000&&!s.Finished;i++)
        {
            prev=InputState.Next(prev,s.WaitingForAdvance&&i%4==0?PadButtons.A:0,false,0,0);
            p.Input=prev;s.Step(i%30==0);
            if(s.Script.Pc==0x1024){sealsVerified=true;Assert.Equal(0x10,s.Deck.Placed.Single(n=>n.Koma.Id==0x337).Flags);Assert.Equal(0x20,s.Deck.Placed.Single(n=>n.Koma.Id==0x1f4).Flags);Assert.Equal(0x40,s.Deck.Placed.Single(n=>n.Koma.Id==0x1c3).Flags);Assert.Equal(2,s.Deck.Placed.Single(n=>n.Koma.Id==0x5f).Flags);Assert.Equal(5,s.Deck.Weight);}
        }
        Assert.True(s.Finished);
        Assert.Equal(119,s.MessageCount);Assert.True(sealsVerified);
        Assert.Equal(6,s.PlacementCount);
        Assert.Equal(2,s.HelpAssignments);Assert.Equal(1,s.ReturnedKoma);Assert.Equal(1,s.FilteredCount);Assert.Equal(1,s.SortChanges);Assert.Contains(0x5f,s.Stock);Assert.DoesNotContain(s.Deck.Placed,n=>n.Koma.Id==0x1c3);
        Console.WriteLine($"Tutorial final placements={s.PlacementCount}; deck={string.Join(",",s.Deck.Placed.Select(n=>$"{n.Koma.Id:X}@{n.X},{n.Y}:{n.Flags:X}"))}; stocks={string.Join(",",s.Stock)}");
        Assert.Equal(1,g.Globals.Stage.Raw[8]);
        Assert.Equal(0xc,g.Globals.Stage.Raw[0x12]);
        Assert.Equal(decks,g.Globals.Save.Image.Data.AsSpan(DeckSaveData.DecksOffset,DeckSaveData.DirtySize).ToArray());
    }
    [Fact]
    public void AllAvailableMdfScriptsPlayThrough()
    {
        var(p,g)=Setup();var res=new ResourceManager(p.Assets);var arc=res.Mount("demo/demo.aar");
        int played=0;
        for(int id=0;id<MdfPlayer.Names.Length;id++)
        {
            if(arc.Find("demo/"+MdfPlayer.Names[id]+".mdf")==null)continue;
            var player=new MdfPlayer(g,id);
            try
            {
                for(int i=0;i<100000&&!player.Finished;i++)player.Step();
                Assert.True(player.Finished,$"Demo {id} stalled at {string.Join(",",player.Positions)}");
                player.Draw();
            }
            catch(Exception e){throw new InvalidOperationException($"Demo {id} {MdfPlayer.Names[id]} frame {player.Frame}",e);}
            played++;
        }
        Assert.Equal(50,played);
    }
    [Fact]
    public void SeenDemoCanSkipAndSetsNativeBit()
    {
        var(p,g)=Setup();
        g.Globals.Save.Image.Data[0xa1c]|=1;
        var s=new DemoScene(g,0);
        var prev=default(InputState);
        for(int i=0;i<60&&!s.Finished;i++)
        {
            prev=InputState.Next(prev,i%10==2?PadButtons.Start:0,false,0,0);p.Input=prev;s.Update();
        }
        Assert.True(s.Finished);
        Assert.True(s.Seen);
    }
}



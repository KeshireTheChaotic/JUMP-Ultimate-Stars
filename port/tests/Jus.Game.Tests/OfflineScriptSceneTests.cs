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



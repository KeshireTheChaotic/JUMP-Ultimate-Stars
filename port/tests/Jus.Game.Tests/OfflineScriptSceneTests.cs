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
        // DeckMakeTutorial_Add 0x02161184: empty temporary deck, ComicDeck mode 2 with eight koma (FUN_0214E598),
        // script deckmake/tutorial.bin; FUN_021619B0 at the end.
        var(p,g)=Setup();
        var temp=DeckSaveData.TempDeck(g.Globals);temp.AsSpan().Fill(0x11);
        byte[] decks=g.Globals.Save.Image.Data.AsSpan(DeckSaveData.DecksOffset,DeckSaveData.DirtySize).ToArray();
        g.Globals.Session.ResetSlots();                          // scene 17's exit 0x0206F148 (code 1) before scene 10
        var s=new DeckMakeTutorialScene(g);
        var expected=new[]{0x334,0x337,0x1F1,0x1F4,0x1C2,0x1C3,0x5F,0x2E2};
        Assert.Empty(s.Deck.Placed);
        Assert.Equal(expected.Order(),s.List!.Entries.Select(k=>k.Id).Order());
        Assert.All(expected,id=>Assert.True(s.KomaBits.IsNew(id)));
        bool arrowSeen=false,edited=false;
        var prev=default(InputState);
        for(int i=0;i<40000&&!s.Finished;i++)
        {
            prev=InputState.Next(prev,s.WaitingForAdvance&&i%4==0?PadButtons.A:0,false,0,0);
            p.Input=prev;s.Step(i%30==0);
            if(s.ArrowVisible){arrowSeen=true;Assert.Equal(248,s.ArrowPosition.X);}
            edited|=s.Editor!=null;
        }
        Console.WriteLine($"Tutorial deck={string.Join(",",s.Deck.Placed.Select(n=>$"{n.Koma.Id:X}@{n.X},{n.Y}:{n.Flags:X}"))}");
        Assert.True(s.Finished);
        Assert.Equal(119,s.MessageCount);
        Assert.True(arrowSeen);Assert.True(edited);
        Assert.Equal(1,g.Globals.Stage.Raw[8]);
        Assert.Equal(0xc,g.Globals.Stage.Raw[0x12]);
        Assert.Equal(0x14u,g.Globals.Save.ProgressFlags&0x14u);
        var cleared=new byte[ComicDeck.RecordSize];ComicDeck.ClearRecord(cleared);
        Assert.Equal(cleared,temp);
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
    /// <summary>Command 15 (0x02159B44) sets the layers' tile memory and format, not their order: the priorities of the load
    /// commands hold (demo/bb.mdf commands 3-9: the title picture, priority 0 on BG3, over the space picture, 3 on BG2).</summary>
    [Fact]
    public void DemoLayersKeepTheirLoadPriorities()
    {
        var(p,g)=Setup();
        var player=new MdfPlayer(g,Array.IndexOf(MdfPlayer.Names,"bb"));
        while(player.Positions[0]<14)player.Step();
        Assert.Equal([(1,2),(2,3)],player.DrawOrder(0));
        player.Draw();CommuFriendPagesTests.Snapshot(p,"demo_bb_title");
        while(player.Positions[0]<42)player.Step();
        Assert.Equal([(0,1),(2,3),(3,2)],player.DrawOrder(0));             // priorities 2, 1, 0
        for(int i=0;i<40;i++)player.Step();
        player.Draw();CommuFriendPagesTests.Snapshot(p,"demo_bb_panels");
        Assert.Equal(4177,MdfPlayer.NodeScale(102));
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



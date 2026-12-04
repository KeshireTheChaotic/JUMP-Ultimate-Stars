using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov03;

/// <summary>JArena_ParamInit (021C4EC8), candidate shuffle and opponent selection (021C5D24).
/// Persistent participant slots are distinct from the four transient battle copies.</summary>
public static class ArenaTournamentSetup
{
    public const uint PlayerBit=0x01000000,UsedBit=0x08000000;
    public static int Base(int group)=>0x3E60+group*0xCA4;
    public static int MetaOffset(int group)=>Base(group)+0xC94;
    internal static void Shuffle<T>(JusGame game,IList<T> a)
    {
        for(int n=a.Count;n>0;n--)
        {
            int i=(int)(game.BattleRandom.Next()%(uint)n);
            (a[i],a[n-1])=(a[n-1],a[i]);
        }
    }
    // 021C5D24: used-bit gate, encounter mask, reverse Fisher-Yates, and partial refill.
    internal static int[] ChooseOpponents(JusGame game,int group,int player)
    {
        var save=game.Globals.Save.Image.Data;
        int o=Base(group)+0xC30;
        uint Flag(int i)=>BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(o+4*i,4));
        void Set(int i,uint value)=>BinaryPrimitives.WriteUInt32LittleEndian(save.AsSpan(o+4*i,4),value);
        if((Flag(player)&UsedBit)!=0)return [];
        Set(player,Flag(player)|UsedBit);
        bool Eligible(int i)=>i!=player&&(Flag(player)&(1u<<i))==0&&(Flag(i)&UsedBit)==0;
        if(!Enumerable.Range(0,20).Any(Eligible))Set(player,Flag(player)&0xFFF00000u);
        var selected=new List<int>(3);
        void Pick(int requested)
        {
            var eligible=Enumerable.Range(0,20).Where(i=>Eligible(i)&&!selected.Contains(i)).ToList();
            Shuffle(game,eligible);
            if(eligible.Count<requested)Set(player,Flag(player)&0xFFF00000u);
            else eligible=eligible.Take(requested).ToList();
            foreach(int i in eligible)
            {
                Set(player,Flag(player)|(1u<<i));
                uint f=Flag(i)|(1u<<player)|UsedBit;
                foreach(int j in eligible)if(i!=j)f|=1u<<j;
                Set(i,f);
            }
            selected.AddRange(eligible);
        }
        Pick(3);
        if(selected.Count is >0 and <3)Pick(3-selected.Count);
        return selected.ToArray();
    }
    internal static int[] SortedSlots(int[] scores,int player)
    {
        var ordered=Enumerable.Range(0,20).ToArray();
        int Key(int i)=>scores[i]*10+(i==player?1:0);
        int gap=20;bool swapped;
        do
        {
            gap=Math.Max(1,(gap*10+3)/13);if(gap is 9 or 10)gap=11;
            swapped=false;
            for(int i=0;i+gap<20;i++)if(Key(ordered[i])<Key(ordered[i+gap]))
            {(ordered[i],ordered[i+gap])=(ordered[i+gap],ordered[i]);swapped=true;}
        }while(gap>1||swapped);
        return ordered;
    }
    public static int[] Prepare(JusGame game,int group)
    {
        if(group is <0 or >3)throw new ArgumentOutOfRangeException(nameof(group));
        var g=game.Globals;var save=g.Save.Image.Data;
        int o=Base(group),m=MetaOffset(group),status=ArenaTournamentWork.Status(g,group);
        var stages=Enumerable.Range(0,36).Where(i=>(save[0x9DC+i/8]&(1<<(i%8)))!=0).ToArray();
        if(stages.Length==0)throw new InvalidDataException("JArena requires at least one unlocked battle stage");
        uint Flag(int i)=>BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(o+0xC30+4*i,4));
        void SetFlag(int i,uint value)=>BinaryPrimitives.WriteUInt32LittleEndian(save.AsSpan(o+0xC30+4*i,4),value);
        Span<byte> Deck(int i)=>save.AsSpan(o+0x500+i*0x5C,0x5C);
        Span<byte> Personal(int i)=>save.AsSpan(o+i*0x40,0x40);
        save[m]=(byte)status;
        if(status==0)
        {
            g.Save.SetProgressFlags(0x10000u<<group,true);
            var pool=new List<(int Source,int Index)>();
            for(int i=0;i<50;i++)pool.Add((7,i));
            for(int i=0;i<32;i++)if((save[0xA14+i/8]&(1<<(i%8)))!=0)pool.Add((8,i));
            for(int i=0;i<save[0xAB5];i++)pool.Add((2,i));
            Shuffle(game,pool);
            var r=new ResourceManager(game.Platform.Assets);r.Mount("deck/Deck.aar");
            int selection=g.Battle.Raw[0x24],p=0;
            bool pendingPlayer=true;
            for(int i=0;i<20;i++)
            {
                uint flag=Flag(i)&0xF7F00000u;
                SetFlag(i,flag);save[o+0xC80+i]=0;
                save.AsSpan(m+4,12).Clear();
                if((flag&PlayerBit)!=0||(i==19&&pendingPlayer))
                {
                    SetFlag(i,flag|PlayerBit);
                    save.AsSpan(0xB04+selection*0x5C,0x5C).CopyTo(Deck(i));
                    save.AsSpan(0xAB8,0x40).CopyTo(Personal(i));
                    save[m+1]=save[m+2]=(byte)i;pendingPlayer=false;
                }
                else if((flag&0x06000000)==0)
                {
                    var entry=pool[p++];
                    if(entry.Source==2)
                    {
                        save.AsSpan(0x2BD4+entry.Index*0x5C,0x5C).CopyTo(Deck(i));
                        save.AsSpan(0x1CFC+entry.Index*0x4C,0x40).CopyTo(Personal(i));
                        Personal(i)[0x37]=0xFF;
                    }
                    else
                    {
                        string stem="deck/"+game.Tables!.DeckFolders[entry.Source]+"/";
                        r.Read(stem+entry.Index.ToString("D3")+".bin").AsSpan(0,0x5C).CopyTo(Deck(i));
                        r.Read(stem+"p"+entry.Index.ToString("D3")+".bin").AsSpan(0,0x40).CopyTo(Personal(i));
                        Personal(i)[0x37]=(byte)(entry.Source==7?entry.Index:0xFF);
                    }
                }
            }
        }
        int player=save[m+1];
        if(player>=20)throw new InvalidDataException("JArena player slot outside tournament");
        int[] participants=[player,-1,-1,-1];
        int[] scores=Enumerable.Range(0,20).Select(i=>(int)save[o+0xC80+i]).ToArray();
        var ordered=SortedSlots(scores,player);
        g.Stage.Raw[0x49]=(byte)(status==19?1:0);
        if(status==19)
        {
            SetFlag(player,Flag(player)|UsedBit);
            int k=1;
            foreach(int id in ordered.Take(5))
            {
                if(id==player)continue;
                participants[k++]=id;SetFlag(id,Flag(id)|UsedBit);if(k==4)break;
            }
        }
        else
        {
            var ids=ChooseOpponents(game,group,player);
            for(int i=0;i<ids.Length;i++)participants[i+1]=ids[i];
        }
        if(participants.Any(i=>i<0))throw new InvalidDataException("JArena cannot fill the native four participant slots");
        for(int i=0;i<4;i++)
        {
            g.Stage.Raw[0x38+i]=(byte)participants[i];
            g.Stage.Raw[0x34+i]=(byte)(status==0?19:scores.Count(v=>v>scores[participants[i]]));
        }
        g.Battle.Reset();var b=g.Battle.Raw;
        BitConverter.TryWriteBytes(b.AsSpan(0),4);
        BitConverter.TryWriteBytes(b.AsSpan(0xC),stages[(int)(game.BattleRandom.Next()%(uint)stages.Length)]);
        BitConverter.TryWriteBytes(b.AsSpan(0x10),group==3?(int)(game.BattleRandom.Next()%3):group);
        BitConverter.TryWriteBytes(b.AsSpan(0x1C),0x224F);
        var copies=BattleDeckCopies.Of(g);
        for(int i=0;i<4;i++)
        {
            copies[i]=Deck(participants[i]).ToArray();
            Personal(participants[i]).CopyTo(g.PlayerRecords.Of(i));
            if(i>0){b[0x32]|=(byte)(1<<i);b[0x34+i]=3;}
        }
        g.Save.Dirty.Add((o,0xCA4));g.Save.AutoSaveRequested=true;
        return participants;
    }
}

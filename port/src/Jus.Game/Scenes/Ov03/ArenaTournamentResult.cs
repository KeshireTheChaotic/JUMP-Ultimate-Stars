using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov11;

namespace Jus.Game.Scenes.Ov03;

/// <summary>JArena_ParamResult 021C56D0. Called once by job 0xD, not by the preceding direction screen.
/// A match placement is a zero-based competition rank, with reward bytes at 021D4584.</summary>
public static class ArenaTournamentResult
{
    public static readonly int[] Rewards=[4,2,1,0];
    public enum Outcome { Continue=0,Finals=1,Champion=2,Eliminated=3 }
    public sealed record RoundResult(int Group,int Round,Outcome Status,int PlayerRank,int[] Order,int[] Scores,int SimulatedMatches);
    public static RoundResult Apply(JusGame game,int group)
    {
        if(group is <0 or >3)throw new ArgumentOutOfRangeException(nameof(group));
        var g=game.Globals;var save=g.Save.Image.Data;var stage=g.Stage.Raw;
        int o=ArenaTournamentSetup.Base(group),m=ArenaTournamentSetup.MetaOffset(group),round=save[m]+1;
        int player=save[m+1];
        int[] participants=stage.AsSpan(0x38,4).ToArray().Select(x=>(int)x).ToArray();
        int[] placement=stage.AsSpan(0xA,4).ToArray().Select(x=>(int)x).ToArray();
        if(round is <1 or >20||player>=20||participants.Any(i=>i>=20)||participants.Distinct().Count()!=4||participants[0]!=player||placement.Any(x=>x>3))
            throw new InvalidDataException("JArena result requires a prepared four-player match and valid ranks");
        var res=new ResourceManager(game.Platform.Assets);res.Mount("chr/ChrBin.aar");
        var ai=new BattleAiParamFile(res.Read(BattleAiParamFile.Path));
        int Strength(int slot)
        {
            int index=save[o+slot*0x40+0x34];
            if(index>=ai.Count)throw new InvalidDataException("JArena AI profile index outside ai_param.bin");
            return ai.Data[index*0x30+0x2E];
        }
        void Award(int slot,int rank)=>save[o+0xC80+slot]=unchecked((byte)(save[o+0xC80+slot]+Rewards[rank]));
        int simulated=0;
        if(round<20)
        {
            for(int i=0;i<20;i++)
            {
                if(i==player)continue;
                var opponents=ArenaTournamentSetup.ChooseOpponents(game,group,i);
                if(opponents.Length==0)continue;
                if(opponents.Length!=3)throw new InvalidDataException("JArena CPU match could not fill its four slots");
                int[] match=[i,..opponents];int[] performance=new int[4];
                for(int j=0;j<4;j++)
                {
                    int v=Strength(match[j])*10+(int)(game.BattleRandom.Next()%13);
                    if((game.BattleRandom.Next()&0x7F)==0)v+=(int)(game.BattleRandom.Next()%10);
                    performance[j]=v;
                }
                for(int j=0;j<4;j++)Award(match[j],performance.Count(x=>x>performance[j]));
                simulated++;
            }
        }
        for(int i=0;i<20;i++)
        {
            var f=save.AsSpan(o+0xC30+4*i,4);
            BinaryPrimitives.WriteUInt32LittleEndian(f,BinaryPrimitives.ReadUInt32LittleEndian(f)&~ArenaTournamentSetup.UsedBit);
        }
        for(int i=0;i<4;i++)Award(participants[i],placement[i]);
        save[m+4+placement[0]]++;
        int[] scores=save.AsSpan(o+0xC80,20).ToArray().Select(x=>(int)x).ToArray();
        int[] order=ArenaTournamentSetup.SortedSlots(scores,player);
        int rank=scores.Count(x=>x>scores[player]);
        for(int i=0;i<4;i++)stage[0x34+i]=(byte)scores.Count(x=>x>scores[participants[i]]);
        // 02071A34: newly encountered authored jard record unlock/notification bitmaps.
        for(int i=1;i<4;i++)
        {
            int id=save[o+participants[i]*0x40+0x37];
            if(id>=50)continue;
            int byteIndex=id/8,mask=1<<(id%8);
            if((save[0xA04+byteIndex]&mask)!=0)continue;
            save[0xA04+byteIndex]|=(byte)mask;save[0xA0C+byteIndex]|=(byte)mask;
            g.Save.Dirty.Add((0xA04+(id/32)*4,4));g.Save.Dirty.Add((0xA0C+(id/32)*4,4));
        }
        save[m+3]=save[m+2];save[m+2]=(byte)rank;
        save[m+8]=unchecked((byte)(save[m+8]+BinaryPrimitives.ReadInt16LittleEndian(stage.AsSpan(0x16,2))));
        int Stat(int offset)=>BinaryPrimitives.ReadInt16LittleEndian(stage.AsSpan(offset,2));
        for(int i=0;i<3;i++)save[m+9+i]=unchecked((byte)Math.Min(255,save[m+9+i]+Stat(0x3E+i*2)));
        save[m+12]=unchecked((byte)Math.Min(1000,save[m+12]+Stat(0x44)));
        save[m+13]=unchecked((byte)Math.Min(255,save[m+13]+Stat(0x3C)));
        var remaining=save.AsSpan(m+14,2);
        BinaryPrimitives.WriteUInt16LittleEndian(remaining,(ushort)(Math.Min(1000,BinaryPrimitives.ReadUInt16LittleEndian(remaining)+Stat(0x46))&0xFF));
        var outcome=round==19?(rank<4?Outcome.Finals:Outcome.Eliminated):
            round==20?(rank==0?Outcome.Champion:Outcome.Eliminated):Outcome.Continue;
        if(outcome==Outcome.Champion)
        {
            g.Save.SetProgressFlags(0x1000u<<group,true);
            if((g.Save.ProgressFlags&0x7000)==0x7000)g.Save.SetProgressFlags(0x40,true);
        }
        save[m]=(byte)(outcome is Outcome.Champion or Outcome.Eliminated?0:round);
        g.ArenaTournamentStatus[group]=save[m];
        g.Save.Dirty.Add((o,0xCA4));g.Save.AutoSaveRequested=true;
        return new(group,round,outcome,rank,order,scores,simulated);
    }
}

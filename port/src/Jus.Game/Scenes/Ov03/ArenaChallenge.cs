using System.Buffers.Binary;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov03;

/// <summary>JArena_ParamChallenge 021C5498 (Thumb). Twenty authored jarg decks,
/// five prioritized conditions per arena, one pending challenge per championship.</summary>
public static class ArenaChallenge
{
    public const int UnlockOffset=0xA14, NewOffset=0xA18;
    public readonly record struct Criterion(int Kind,int Threshold,int Deck);
    // 021D0260, signed kind, threshold, signed deck.
    private static readonly Criterion[][] Criteria=[
        [new(0,15,0),new(1,40,1),new(2,30,2),new(3,30,3),new(7,70,4)],
        [new(0,15,10),new(1,30,11),new(4,20,12),new(5,0,13),new(6,20,14)],
        [new(0,15,5),new(1,20,6),new(4,20,7),new(5,1,8),new(7,80,9)],
        [new(0,20,15),new(1,50,16),new(2,30,17),new(3,30,18),new(4,10,19)]];
    public static IReadOnlyList<Criterion> ForGroup(int group)=>Criteria[group];
    public static bool Meets(ReadOnlySpan<byte> data,Criterion c)
    {
        // Function pointer table 021D4598 (021C5624..56BC).
        return c.Kind switch
        {
            0=>data[0xC98]>=c.Threshold,
            1=>data[0xC9E]>=c.Threshold,
            2=>data[0xC9D]>=c.Threshold,
            3=>data[0xC9F]>=c.Threshold,
            4=>data[0xCA0]<=c.Threshold,
            5=>BinaryPrimitives.ReadUInt16LittleEndian(data[0xCA2..])<=(c.Threshold==0?600:1000),
            6=>data[0xCA1]>=c.Threshold,
            7=>data[0xC9C]>=c.Threshold,
            _=>throw new InvalidDataException("Unknown J Arena challenge criterion")
        };
    }
    public static int Select(GameGlobals g,int group)
    {
        if(group is <0 or >3)throw new ArgumentOutOfRangeException(nameof(group));
        var save=g.Save.Image.Data;
        uint unlocked=BinaryPrimitives.ReadUInt32LittleEndian(save.AsSpan(UnlockOffset,4));
        var record=save.AsSpan(ArenaTournamentSetup.Base(group),0xCA4);
        foreach(var c in Criteria[group])
            if((unlocked&(1u<<c.Deck))==0&&Meets(record,c))return c.Deck;
        return -1;
    }
    public static int Prepare(JusGame game,int group)
    {
        var g=game.Globals;var s=g.Stage.Raw;var save=g.Save.Image.Data;
        int o=ArenaTournamentSetup.Base(group),id=Select(g,group);
        g.Save.Dirty.Add((o,0xCA4));s[0x4A]=0;
        // 020AFEFc+0x14: player's overall tournament rank, not match placement.
        if(id<0||s[0x34]!=0){s[0x48]=0xFF;return -1;}
        int player=save[o+0xC95];
        if(player>=20)throw new InvalidDataException("Invalid arena player slot");
        g.Battle.Reset();var b=g.Battle.Raw;
        s[0x48]=(byte)id;s[0x4A]=1;s[0x34]=s[0x35]=0;
        BitConverter.TryWriteBytes(b.AsSpan(0),2);
        BitConverter.TryWriteBytes(b.AsSpan(8),0);
        BitConverter.TryWriteBytes(b.AsSpan(0xC),0x11);
        BitConverter.TryWriteBytes(b.AsSpan(0x10),group==3?(int)(game.BattleRandom.Next()%3):group);
        BitConverter.TryWriteBytes(b.AsSpan(0x1C),0x224F);
        b[0x2A]=0;b[0x32]|=2;b[0x35]=7;
        var copies=BattleDeckCopies.Of(g);
        copies[0]=save.AsSpan(o+0x500+player*0x5C,0x5C).ToArray();
        save.AsSpan(o+player*0x40,0x40).CopyTo(g.PlayerRecords.Of(0));
        BattleSetup.FillCopy(game,1,8,id);
        if(copies[1] is null)throw new InvalidDataException("Missing authored challenge deck "+id);
        return id;
    }
    /// <summary>02071994: unlock and NEW notification for a defeated challenge.</summary>
    public static void MarkWon(SaveWork save,int id)
    {
        if((uint)id>=20)return;
        var data=save.Image.Data;uint bit=1u<<id;
        uint old=BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(UnlockOffset,4));
        if((old&bit)!=0)return;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(UnlockOffset,4),old|bit);
        var newFlags=data.AsSpan(NewOffset,4);
        BinaryPrimitives.WriteUInt32LittleEndian(newFlags,BinaryPrimitives.ReadUInt32LittleEndian(newFlags)|bit);
        save.Dirty.Add((UnlockOffset,4));save.Dirty.Add((NewOffset,4));save.AutoSaveRequested=true;
    }
}

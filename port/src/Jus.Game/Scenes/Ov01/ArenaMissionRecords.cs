using System.Buffers.Binary;

namespace Jus.Game.Scenes.Ov01;

/// <summary>Scene 25 create wrapper 0x0206F734 and save functions 0x02071874/71BB8/71BF4.
/// Record words: bit 30 valid, bit 31 new, low 30 bits value. The table is three words per mission.</summary>
public static class ArenaMissionRecords
{
    public const int BaseOffset = 0x70F0;
    public const uint Valid = 0x40000000, New = 0x80000000, ValueMask = 0x3FFFFFFF;

    public static bool HigherIsBetter(int rule) => rule is 0 or 2 or 3 or 10 or 11 or 12 or 13 or 14 or 16 or 18;

    public static void BeforeResult(GameGlobals g)
    {
        int id = g.Stage.S8(0);
        if (id is < 0 or >= 64) return;
        int o = 0xA88 + (id >> 5)*4;
        var image = g.Save.Image.Data;
        uint marker = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(o));
        Write(g.Save,o,marker & ~(1u << (id & 31))); // FUN_02071874: clear the newly unlocked marker.
        if (g.Stage.Raw[8] == 0) ClearNew(g.Save,id);
        else
        {
            int v = g.Stage.I32(0x30);
            if (v == -1) v = BinaryPrimitives.ReadInt16LittleEndian(g.Stage.Raw.AsSpan(0x16));
            Insert(g.Save,id,v,HigherIsBetter(g.Battle.I32(0x10)));
        }
    }

    public static int Offset(int mission,int place) => BaseOffset + 12*mission + 4*place;
    private static uint Read(SaveWork save,int mission,int place) =>
        BinaryPrimitives.ReadUInt32LittleEndian(save.Image.Data.AsSpan(Offset(mission,place)));

    private static void Write(SaveWork save,int offset,uint value)
    {
        var data=save.Image.Data.AsSpan(offset,4);
        if(BinaryPrimitives.ReadUInt32LittleEndian(data)==value)return;
        BinaryPrimitives.WriteUInt32LittleEndian(data,value);
        save.Dirty.Add((offset,4));
        save.AutoSaveRequested=true;
    }

    public static void ClearNew(SaveWork save,int mission)
    {
        for(int place=0;place<3;place++)
        {
            uint raw=Read(save,mission,place);
            if((raw&Valid)!=0)BinaryPrimitives.WriteUInt32LittleEndian(save.Image.Data.AsSpan(Offset(mission,place)),raw&~New);
        }
    }

    public static void Insert(SaveWork save,int mission,int value,bool higher)
    {
        // Original FUN_02071BF4 returns immediately for a negative score.
        if(value<0)return;
        ClearNew(save,mission);
        for(int place=0;place<3;place++)
        {
            uint raw=Read(save,mission,place);
            bool valid=(raw&Valid)!=0;
            int old=(int)(raw&ValueMask);
            if(valid && !(higher?value>old:value<old))continue;
            if(valid)
                for(int slot=2;slot>place;slot--)
                {
                    uint previous=Read(save,mission,slot-1);
                    if((previous&Valid)!=0)Write(save,Offset(mission,slot),previous);
                }
            Write(save,Offset(mission,place),(uint)value|Valid|New);
            return;
        }
    }
}

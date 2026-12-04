using System.Buffers.Binary;
using Jus.Game.Assets;

namespace Jus.Game.Scenes.Ov05;

/// <summary>JPowerData: bin/jpower.bin, 0x130 bytes per tree, 5 columns of 3
/// 0x14-byte nodes. Native 02165398/021653AC, 02164234/0216458C/02164458.</summary>
public sealed class JPowerTreeData
{
    public sealed record Node(int Column,int Row,int Link,int RequiredAbility,int Kind,int Target,int[] Cost);
    public sealed record Tree(int Index,int RootKoma,Node[] Nodes);
    private readonly JusGame _game;
    private readonly KomaTable _koma;
    private readonly byte[] _demo;
    public IReadOnlyList<Tree> Trees {get;}
    public JPowerTreeData(JusGame game)
    {
        _game=game;_koma=KomaTable.Load(game.Platform.Assets);
        _demo=game.Platform.Assets.Read("bin/demo.bin");
        byte[] b=game.Platform.Assets.Read("bin/jpower.bin");
        if(b.Length%0x130!=0)throw new InvalidDataException("JPowerData record size");
        Trees=Enumerable.Range(0,b.Length/0x130).Select(i=>
        {
            int o=i*0x130;
            return new Tree(i,BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(o)),
                Enumerable.Range(0,15).Select(j=>
                {
                    int p=o+4+j*20;
                    return new Node(j/3,j%3,b[p],b[p+1],b[p+2],BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p+4)),
                       Enumerable.Range(0,6).Select(k=>(int)BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p+8+2*k))).ToArray());
                }).ToArray());
        }).ToArray();
    }
    public Tree? Find(int index)=>(uint)index<Trees.Count?Trees[index]:null;
    // Six shipped komatxt records disagree with the corresponding tree root,
    // including one out-of-range index. Prefer the explicit root in JPowerData.
    public int ResolveIndex(int komaId,int authoredIndex)
    {
        if(Find(authoredIndex)?.RootKoma==komaId)return authoredIndex;
        return Trees.FirstOrDefault(t=>t.RootKoma==komaId)?.Index??-1;
    }
    private SaveWork Save=>_game.Globals.Save;
    private bool Bit(int offset,int id)=>id>=0&&(Save.Image.Data[offset+id/8]&(1<<(id%8)))!=0;
    private void SetBit(int offset,int id)
    {
        int p=offset+id/8;
        byte value=(byte)(Save.Image.Data[p]|1<<(id%8));
        if(value==Save.Image.Data[p])return;
        Save.Image.Data[p]=value;Save.Dirty.Add((offset+id/32*4,4));Save.AutoSaveRequested=true;
    }
    public bool Owned(Node n)=>n.Kind switch
    {
        1=>Save.KomaOwned(n.Target),
        2=>Bit(0xA74,n.Target),
        3=>Bit(0xA7C,n.Target),
        4=>Bit(0x9DC,n.Target),
        5=>Bit(0x8EC,n.Target+1),
        6=>Bit(0x9EC,n.Target),
        7=>Bit(0xA68,n.Target+1),
        8=>Bit(0xA24,n.Target),
        9=>Bit(0xA40,n.Target),
        10=>Bit(0xA58,n.Target),
        11=>Bit(0xA70,n.Target),
        _=>false
    };
    public int AbilityOwner(int id)=>Trees.FirstOrDefault(t=>t.Nodes.Any(n=>n.RequiredAbility==id))?.RootKoma??0;
    public bool Accessible(Tree t,Node n)
    {
        if(n.Kind==0)return false;
        if(n.RequiredAbility!=0&&!Bit(0xA74,n.RequiredAbility))return false;
        if(n.Kind==2&&!Save.KomaOwned(AbilityOwner(n.Target)))return false;
        if(n.Kind==7&&(Save.ProgressFlags&0x20)==0)return false;
        if(n.Kind==8)
        {
            int p=4+n.Target*20+16;
            if(p>=_demo.Length||!Bit(0xA1C,(sbyte)_demo[p]))return false;
        }
        if(n.Kind==9&&!Bit(0xA34,n.Target))return false;
        if(n.Column==0)return true;
        int row=n.Row+(n.Link==1?1:n.Link==3?-1:0);
        return row is >=0 and <3&&Owned(t.Nodes[(n.Column-1)*3+row]);
    }
    public bool HasNew(int index)=>Find(index) is {} t&&t.Nodes.Any(n=>!Owned(n)&&Accessible(t,n));
    private int BalanceOffset=>SaveImage.RecordsOffset+Save.Image.Record*SaveImage.RecordSize+8;
    public int[] Balances=>Enumerable.Range(0,6).Select(i=>BinaryPrimitives.ReadInt32LittleEndian(Save.Image.Data.AsSpan(BalanceOffset+i*4))).ToArray();
    public bool Affordable(Node n)=>Balances.Zip(n.Cost).All(p=>p.First>=p.Second);
    public int[] Preview(Node n)
    {
        if(Owned(n))return new int[6];
        var remaining=Balances.Zip(n.Cost,(a,b)=>a-b).ToArray();
        return remaining.Any(x=>x<0)?remaining.Select(x=>Math.Max(0,-x)).ToArray():remaining;
    }
    public static int NotificationId(int kind)=>kind switch{1=>0,2=>2,3=>3,4=>5,5=>10,6=>4,7=>9,8=>8,9=>6,10=>7,11=>11,_=>-1};
    /// <summary>Validate all six channels and predecessor gates before mutating any save bytes.
    /// FUN_021646F4 dispatch and FUN_02072870 debit. No repeat debit on owned nodes.</summary>
    public bool Purchase(Tree t,Node n)
    {
        if(!t.Nodes.Contains(n)||!Save.KomaOwned(t.RootKoma)||Owned(n)||!Accessible(t,n)||!Affordable(n))return false;
        switch(n.Kind)
        {
            case 1:
                SetBit(0x8F4,n.Target);SetBit(0x968,n.Target);
                if(_koma.Get(n.Target) is {} k)SetBit(0x8E4,k.Series);
                break;
            case 2:SetBit(0xA74,n.Target);break;
            case 3:SetBit(0xA7C,n.Target);break;
            case 4:SetBit(0x9DC,n.Target);SetBit(0x9E4,n.Target);break;
            case 5:SetBit(0x8EC,n.Target+1);break;
            case 6:SetBit(0x9EC,n.Target);SetBit(0x9F8,n.Target);break;
            case 7:SetBit(0xA68,n.Target+1);break;
            case 8:SetBit(0xA24,n.Target);SetBit(0xA2C,n.Target);Save.SetProgressFlags(0x800,true);break;
            case 9:SetBit(0xA40,n.Target);SetBit(0xA4C,n.Target);Save.SetProgressFlags(0x100,true);break;
            case 10:SetBit(0xA58,n.Target);SetBit(0xA60,n.Target);Save.SetProgressFlags(0x400,true);break;
            case 11:SetBit(0xA70,n.Target);break;
            default:return false;
        }
        int[] balances=Balances;
        for(int i=0;i<6;i++)
            BinaryPrimitives.WriteInt32LittleEndian(Save.Image.Data.AsSpan(BalanceOffset+i*4),balances[i]-n.Cost[i]);
        Save.Dirty.Add((BalanceOffset,24));Save.AutoSaveRequested=true;
        return true;
    }
}

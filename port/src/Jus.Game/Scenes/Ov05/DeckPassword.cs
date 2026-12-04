using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov05;

/// <summary>Deck password decoder FUN_02161D6C. The 128 glyphs encode 64 player bytes and
/// 64 deck-slot bytes, shuffled by the sum-seeded MT19937 and XORed with a fixed MT stream.</summary>
public static class DeckPassword
{
    private static ushort Normalize(ushort c)=>c switch
    {
        0x8377=>0x82d6,0x8378=>0x82d7,0x8379=>0x82d8,0x8268 or 0x828c=>0x8250,
        0x817e=>0x8277,0x819d=>0x8197,0x838a=>0x82e8,0x8143 or 0x8144=>0x8141,
        0x817c=>0x815b,0x8183 or 0x8169=>0x82ad,0x815e=>0x836d,_=>c
    };
    private static int[] Shuffle(int sum)
    {
        var rng=new Mt19937((uint)sum);
        var a=new int[256];
        for(int i=255;i>=0;i--)a[i]=(int)(rng.Next()%128);
        return a;
    }
    public static byte[]? Decode(ReadOnlySpan<byte> text)
    {
        if(text.Length!=256)return null;
        var plain=new byte[128];int sum=0;
        for(int i=0;i<128;i++)
        {
            ushort glyph=Normalize(BinaryPrimitives.ReadUInt16BigEndian(text[(2*i)..]));
            int index=-1;
            for(int j=0;j<256;j++)
                if(BinaryPrimitives.ReadUInt16BigEndian(InputGlyphs.PasswordAlphabet.AsSpan(j*2))==glyph){index=j;break;}
            if(index<0)return null;
            plain[i]=(byte)index;sum+=index;
        }
        var swap=Shuffle(sum);
        for(int i=0;i<256;i+=2)(plain[swap[i]],plain[swap[i+1]])=(plain[swap[i+1]],plain[swap[i]]);
        var rng=new Mt19937(0x56a9ef13);
        for(int i=0;i<128;i++)plain[i]^=(byte)rng.Next();
        return plain;
    }
    /// <summary>Inverse of the decoder's permutation and mask; useful for offline round-trip validation.
    /// Only unambiguous alphabet glyphs are accepted by the native input normalization.</summary>
    public static byte[] Encode(ReadOnlySpan<byte> data)
    {
        if(data.Length!=128)throw new ArgumentException("Password payload must be 128 bytes");
        byte[] bytes=data.ToArray();var rng=new Mt19937(0x56a9ef13);
        for(int i=0;i<128;i++)bytes[i]^=(byte)rng.Next();
        var swap=Shuffle(bytes.Sum(b=>(int)b));
        for(int i=254;i>=0;i-=2)(bytes[swap[i]],bytes[swap[i+1]])=(bytes[swap[i+1]],bytes[swap[i]]);
        var result=new byte[256];
        for(int i=0;i<128;i++)InputGlyphs.PasswordAlphabet.AsSpan(bytes[i]*2,2).CopyTo(result.AsSpan(i*2));
        return result;
    }
    /// <summary>0x02160D30: decode, verify player metadata and deck, append imported record (max 50).</summary>
    public static bool TryImport(JusGame game,ReadOnlySpan<byte> text)
    {
        var data=Decode(text);
        if(data==null)return false;
        var res=new ResourceManager(game.Platform.Assets);
        var location=res.Read("bin/location.bin");
        int count=BinaryPrimitives.ReadInt32LittleEndian(location);
        int wins=BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(56)),loss=BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(58));
        if(data[53]>=count||data[52]>=0x51||wins>=9999||loss>=9999||wins<loss)return false;
        var deck=new ComicDeck(KomaTable.Load(game.Platform.Assets),KomaShapes.Load(game.Platform.Assets));
        var rec=new byte[ComicDeck.RecordSize];ComicDeck.ClearRecord(rec);
        data.AsSpan(64,64).CopyTo(rec);
        if(!deck.CheckRecord(rec))return false;
        deck.Load(rec);
        if((deck.Validity()&0x1f)!=0)return false;
        deck.Store(rec);
        var save=game.Globals.Save;var image=save.Image.Data;
        int n=image[0xab5];
        if(n>=50)return false;
        // Native scratch player record has zeroed trailing bytes; type 6 denotes password import.
        var player=image.AsSpan(0x1cfc+n*0x4c,0x4c);
        player.Clear();data.AsSpan(0,64).CopyTo(player);player[0x36]=6;
        rec.CopyTo(image.AsSpan(0x2bd4+n*0x5c,0x5c));
        image[0xab5]=(byte)(n+1);
        save.Dirty.Add((0x2bd4,0x11f8));save.Dirty.Add((0xab5,1));save.Dirty.Add((0x1cfc,0xed8));save.AutoSaveRequested=true;
        return true;
    }
}

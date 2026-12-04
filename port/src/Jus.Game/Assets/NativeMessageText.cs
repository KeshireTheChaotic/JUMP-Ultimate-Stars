namespace Jus.Game.Assets;

/// <summary>ARM9 FUN_02074080, FUN_02074294: substitute the 8193 token,
/// cap the replacement in double-byte units, and append 8163 when truncated.
/// Preserve single-byte text in translated ROM assets without splitting a glyph.</summary>
public static class NativeMessageText
{
    public static byte[] Substitute(ReadOnlySpan<byte> template,ReadOnlySpan<byte> parameter,int limit)
    {
        int z=template.IndexOf((byte)0);if(z>=0)template=template[..z];
        z=parameter.IndexOf((byte)0);if(z>=0)parameter=parameter[..z];
        int units=template.Length/2,total=units+parameter.Length/2;
        if(total>limit)units++;
        var output=new List<byte>(template.Length+parameter.Length);
        int consumed=0;
        int budget=total<=limit?parameter.Length:Math.Max(0,(limit-units)*2);
        for(int i=0;i<template.Length;)
        {
            if(i+1<template.Length&&template[i]==0x81&&template[i+1]==0x93)
            {
                i+=2;
                while(consumed<parameter.Length&&consumed<budget)
                {
                    int count=ShiftJis.IsLead(parameter[consumed])&&consumed+1<parameter.Length?2:1;
                    if(consumed+count>budget)break;
                    for(int j=0;j<count;j++)output.Add(parameter[consumed++]);
                }
                if(total>limit){output.Add(0x81);output.Add(0x63);}
                continue;
            }
            int n=ShiftJis.IsLead(template[i])&&i+1<template.Length?2:1;
            for(int j=0;j<n;j++)output.Add(template[i++]);
        }
        return output.ToArray();
    }
}

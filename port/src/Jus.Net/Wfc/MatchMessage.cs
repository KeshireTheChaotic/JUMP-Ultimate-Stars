using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Jus.Net.Wfc;

internal enum MatchCommand : byte { Reservation = 1, Accept = 2, Deny = 3, Wait = 4, Cancel = 5, TellAddress = 6 }

/// <summary>Why a request was denied: DWC's numbers.</summary>
internal enum DenyReason : uint { None = 0, Full = 0x10, Closed = 0x11, Condition = 0x12, Locked = 0x13 }

/// <summary>
/// DWC's match messages (version 3), which the servers understand and check. Strangers get them through the list server,
/// friends through the profile server. The part the original leaves to the game carries the port's own mark: a message
/// without it comes from a real DS, which can not play with the port.
/// </summary>
internal sealed record MatchMessage(MatchCommand Command, uint ProfileId, Endpoint From, byte[] Body)
{
    private const int HeaderSize = 0x14;
    private const uint Version = 3;
    private static ReadOnlySpan<byte> Magic => "SBCM"u8;
    /// <summary>The port's mark and the version of its group protocol.</summary>
    private static uint Mark => 0x4A555000u | GroupNode.Version;

    // ---- bodies ----

    public static byte[] Reservation(uint matchType, Endpoint self)
    {
        var b = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(b, matchType);
        PutAddress(b.AsSpan(4), self);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12), Mark);
        return b;
    }

    public static byte[] Accept(Endpoint self, uint ownProfile, ulong ticket)
    {
        var b = new byte[28];
        BinaryPrimitives.WriteUInt32LittleEndian(b, 1);                               // profile ids in the group
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), ownProfile);
        PutAddress(b.AsSpan(8), self);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(16), Mark);
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(20), ticket);
        return b;
    }

    public static byte[] Deny(DenyReason why)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)why);
        return b;
    }

    public static byte[] TellAddress(Endpoint local)
    {
        var b = new byte[8];
        PutAddress(b, local);
        return b;
    }

    private static void PutAddress(Span<byte> b, Endpoint e)
    {
        BinaryPrimitives.WriteUInt32BigEndian(b, e.Address);
        BinaryPrimitives.WriteUInt32LittleEndian(b[4..], e.Port);
    }

    private uint Word(int at) => at + 4 <= Body.Length ? BinaryPrimitives.ReadUInt32LittleEndian(Body.AsSpan(at)) : 0;

    /// <summary>The address in the body at <paramref name="at"/>.</summary>
    private Endpoint Address(int at) => at + 8 <= Body.Length ? new(BinaryPrimitives.ReadUInt32BigEndian(Body.AsSpan(at)), (ushort)Word(at + 4)) : default;

    /// <summary>Where the server passes messages for the sender to. It writes this itself.</summary>
    public Endpoint ReplyTo => Command switch
    {
        MatchCommand.Reservation => Address(4),
        MatchCommand.Accept => Address(4 + 4 * (int)Math.Min(Word(0), 29)),
        _ => From,
    };

    public Endpoint LocalAddress => Command == MatchCommand.TellAddress ? Address(0) : default;
    public DenyReason Reason => Command == MatchCommand.Deny ? (DenyReason)Word(0) : DenyReason.None;

    /// <summary>The sender is this version of the port.</summary>
    public bool IsOurs => Command switch
    {
        MatchCommand.Reservation => Word(12) == Mark,
        MatchCommand.Accept => Word(0) <= 29 && Word(12 + 4 * (int)Word(0)) == Mark,
        _ => true,
    };

    public ulong Ticket => Command == MatchCommand.Accept && Word(0) <= 29 && 16 + 4 * (int)Word(0) is var at && at + 8 <= Body.Length
        ? BinaryPrimitives.ReadUInt64LittleEndian(Body.AsSpan(at)) : 0;

    // ---- through the list server: a header with the sender's address and profile ----

    public byte[] ToPost()
    {
        var p = new byte[HeaderSize + Body.Length];
        Magic.CopyTo(p);
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(4), Version);
        p[8] = (byte)Command;
        p[9] = (byte)Body.Length;
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(10), From.Port);
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(12), From.Address);
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(16), ProfileId);
        Body.CopyTo(p.AsSpan(HeaderSize));
        return p;
    }

    public static MatchMessage? FromPost(ReadOnlySpan<byte> p)
    {
        if (p.Length < HeaderSize || !p.StartsWith(Magic) || BinaryPrimitives.ReadUInt32LittleEndian(p[4..]) != Version
            || p.Length != HeaderSize + p[9] || (p[9] & 3) != 0) return null;
        return new((MatchCommand)p[8], BinaryPrimitives.ReadUInt32LittleEndian(p[16..]),
            new(BinaryPrimitives.ReadUInt32BigEndian(p[12..]), BinaryPrimitives.ReadUInt16LittleEndian(p[10..])), p[HeaderSize..].ToArray());
    }

    // ---- through the profile server: text, the body as decimal numbers (FUN_0217603C reads it) ----

    public string ToText()
    {
        var s = new StringBuilder($"GPCM{Version}vMAT").Append((char)Command);
        for (int i = 0; i < Body.Length; i += 4) s.Append(i > 0 ? "/" : "").Append(Word(i).ToString(CultureInfo.InvariantCulture));
        return s.ToString();
    }

    public static MatchMessage? FromText(string s, uint sender)
    {
        string head = $"GPCM{Version}vMAT";
        if (!s.StartsWith(head, StringComparison.Ordinal) || s.Length == head.Length) return null;
        string rest = s[(head.Length + 1)..];
        var n = rest.Length == 0 ? [] : rest.Split('/');
        if (n.Length > 64) return null;
        var b = new byte[4 * n.Length];
        for (int i = 0; i < n.Length; i++)
        {
            if (!uint.TryParse(n[i], NumberStyles.None, CultureInfo.InvariantCulture, out uint v)) return null;
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4 * i), v);
        }
        return new((MatchCommand)s[head.Length], sender, default, b);
    }
}

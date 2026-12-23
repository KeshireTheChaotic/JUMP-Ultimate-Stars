using System.Buffers.Binary;
using Jus.Game.Net.Wfc;

namespace Jus.Game.Net.Comm;

/// <summary>What a player on the Wi-Fi connection shows the others (0x50 bytes, "JUpi"): friends see it beside the status
/// (FUN_021A1E04), the machines of a group send it to each other. Functions 0x021A1C5C..0x021A2234.
/// <code>
/// +0x00 "JUpi"   +0x04 u32 0x50   +0x08 name, 10 UTF-16   +0x1C shown name, 10 UTF-16
/// +0x30 u16, +0x32 u16: halfwords +2 and +4 of the save's current record (FUN_020726BC, FUN_02072734)
/// +0x34 what the player does (<see cref="WiFiActivity"/>)   +0x35 flags
/// +0x36 aids in the group   +0x37 slots whose machines are gone   +0x38 profile id
/// +0x3C three profile ids: a host's guests; a guest's host in the first
/// +0x48 aid of each slot, 0xFF = free   +0x4C guests on their way
/// </code></summary>
public sealed class WiFiPersonalData
{
    public const int Size = 0x50, NameSize = 0x14, Guests = 3;
    private static ReadOnlySpan<byte> Magic => "JUpi"u8;

    public byte[] Raw { get; } = new byte[Size];

    public WiFiPersonalData() { }
    public WiFiPersonalData(ReadOnlySpan<byte> raw) => raw[..Math.Min(raw.Length, Size)].CopyTo(Raw);

    /// <summary>FUN_021A1C5C.</summary>
    /// <param name="name">The own player record's name (FUN_02071F08).</param>
    public void Init(ReadOnlySpan<byte> name, ushort record2, ushort record4)
    {
        Magic.CopyTo(Raw);
        BinaryPrimitives.WriteInt32LittleEndian(Raw.AsSpan(4), Size);
        Activity = WiFiActivity.None;
        Raw[0x35] = (byte)(Raw[0x35] & 0xDF | 2);
        name[..NameSize].CopyTo(NameBytes);
        name[..NameSize].CopyTo(ShownNameBytes);
        SetRecord(record2, record4);
        ProfileId = 0;
        LostSlots = 0;
    }

    /// <summary>FUN_021A1CFC.</summary>
    public void SetRecord(ushort record2, ushort record4)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(Raw.AsSpan(0x30), record2);
        BinaryPrimitives.WriteUInt16LittleEndian(Raw.AsSpan(0x32), record4);
    }

    /// <summary>FUN_021A1F04.</summary>
    public bool IsValid => LooksValid(Raw);
    public static bool LooksValid(ReadOnlySpan<byte> d) =>
        d.Length >= Size && d.StartsWith(Magic) && BinaryPrimitives.ReadInt32LittleEndian(d[4..]) == Size;

    public Span<byte> NameBytes => Raw.AsSpan(8, NameSize);
    public Span<byte> ShownNameBytes => Raw.AsSpan(0x1C, NameSize);

    /// <summary>FUN_021A1D18: strangers see this name instead.</summary>
    public void SetSubstituteName(ReadOnlySpan<byte> name)
    {
        ShownNameBytes.Clear();
        for (int i = 0; i + 1 < Math.Min(name.Length, NameSize) && (name[i] | name[i + 1]) != 0; i += 2) name.Slice(i, 2).CopyTo(ShownNameBytes[i..]);
        Raw[0x35] |= 0x20;
    }

    /// <summary>FUN_021A1D78.</summary>
    public bool HasSubstituteName => (Raw[0x35] & 0x20) != 0;

    public ushort Record2 => BinaryPrimitives.ReadUInt16LittleEndian(Raw.AsSpan(0x30));
    public ushort Record4 => BinaryPrimitives.ReadUInt16LittleEndian(Raw.AsSpan(0x32));

    public WiFiActivity Activity { get => (WiFiActivity)Raw[0x34]; set => Raw[0x34] = (byte)value; }
    /// <summary>FUN_021A1F34.</summary>
    public bool Is(WiFiActivity a) => IsValid && Activity == a;

    /// <summary>Bit 0 (FUN_021A207C, set by FUN_021A2060): the player wants voice chat.</summary>
    public bool Voice { get => IsValid && (Raw[0x35] & 1) != 0; set => Bit(1, value); }
    /// <summary>Bit 1 (FUN_021A1F68, set by FUN_021A1E28): the host lets friends in.</summary>
    public bool Matching { get => IsValid && (Raw[0x35] & 2) != 0; set => Bit(2, value); }
    /// <summary>Bit 2 (FUN_021A1F98, set by FUN_021A1E68 and FUN_021A1EA8).</summary>
    public bool Flag2 { get => IsValid && (Raw[0x35] & 4) != 0; set => Bit(4, value); }
    /// <summary>Bit 4 (FUN_021A1FC8, set by FUN_021A1EC4).</summary>
    public bool Flag4 { get => IsValid && (Raw[0x35] & 0x10) != 0; set => Bit(0x10, value); }

    private void Bit(int bit, bool on) => Raw[0x35] = (byte)(on ? Raw[0x35] | bit : Raw[0x35] & ~bit);

    /// <summary>+0x36: FUN_021A1DE8, set by FUN_021A1DE0.</summary>
    public int Members { get => IsValid ? Raw[0x36] : 0; set => Raw[0x36] = (byte)value; }
    /// <summary>+0x37: only set while the host tells the others that machines are gone (FUN_0219CD24).</summary>
    public int LostSlots { get => Raw[0x37]; set => Raw[0x37] = (byte)value; }

    /// <summary>FUN_021A1DC4.</summary>
    public int ProfileId
    {
        get => IsValid ? BinaryPrimitives.ReadInt32LittleEndian(Raw.AsSpan(0x38)) : 0;
        set => BinaryPrimitives.WriteInt32LittleEndian(Raw.AsSpan(0x38), value);
    }

    /// <summary>FUN_021A1D90: the profile id as friends know it.</summary>
    public void SetProfile(WfcUserData user)
    {
        var self = new WfcFriendData(new byte[WfcFriendData.Size]);
        self.SetFrom(user);
        ProfileId = self.ProfileIdFor(user);
    }

    private int Guest(int i) => BinaryPrimitives.ReadInt32LittleEndian(Raw.AsSpan(0x3C + i * 4));
    private void SetGuest(int i, int id) => BinaryPrimitives.WriteInt32LittleEndian(Raw.AsSpan(0x3C + i * 4), id);

    /// <summary>FUN_021A20AC.</summary>
    public bool HasGuest(int profileId)
    {
        for (int i = 0; i < Guests; i++) if (Guest(i) == profileId) return true;
        return false;
    }

    /// <summary>FUN_021A20DC.</summary>
    public int GuestCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Guests; i++) if (Guest(i) != 0) n++;
            return n;
        }
    }

    /// <summary>FUN_021A2108.</summary>
    public void AddGuest(int profileId)
    {
        if (HasGuest(profileId)) return;
        for (int i = 0; i < Guests; i++)
            if (Guest(i) == 0)
            {
                SetGuest(i, profileId);
                return;
            }
    }

    /// <summary>FUN_021A2164: the ones after it move up.</summary>
    public void RemoveGuest(int profileId)
    {
        for (int i = 0; i < Guests; i++)
        {
            if (Guest(i) != profileId) continue;
            for (; i < Guests - 1; i++) SetGuest(i, Guest(i + 1));
            SetGuest(Guests - 1, 0);
            return;
        }
    }

    /// <summary>FUN_021A21C8.</summary>
    public void ClearGuests() => Raw.AsSpan(0x3C, Guests * 4).Clear();

    /// <summary>The first id again: whom a guest wants to join (FUN_021A21F8, FUN_021A2200, FUN_021A220C).</summary>
    public int HostProfile { get => Guest(0); set => SetGuest(0, value); }

    /// <summary>+0x48 (FUN_021A2214, FUN_021A2234).</summary>
    public Span<byte> Slots => Raw.AsSpan(0x48, CommSession.Players);

    /// <summary>FUN_021A21E8, FUN_021A21F0.</summary>
    public int GuestsComing
    {
        get => BinaryPrimitives.ReadInt32LittleEndian(Raw.AsSpan(0x4C));
        set => BinaryPrimitives.WriteInt32LittleEndian(Raw.AsSpan(0x4C), value);
    }
}

/// <summary>Personal data +0x34. 3 and 5 are tested (FUN_0219AE88, FUN_0219AF04, the scan 0x02167B88) but nothing that was
/// read sets them.</summary>
public enum WiFiActivity : byte
{
    None = 0,
    WithAnybody = 1,
    Host = 2,
    Host3 = 3,
    Guest = 4,
    Guest5 = 5,
}

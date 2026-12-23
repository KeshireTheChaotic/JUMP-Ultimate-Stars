using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Jus.Game.Net.Wfc;

/// <summary>
/// The player's Wi-Fi account as the game keeps it in its save: DWC's 0x40-byte user data. The layout is the original's, so
/// a save goes back and forth between the port and a DS.
/// <code>
/// +0x00 u32 size (0x40)     +0x04 login id made on this machine    +0x10 login id the server gave (type 1 = valid)
/// +0x1C s32 profile id      +0x20 flags (1 = changed since saved)  +0x24 game code     +0x3C CRC-32 of +0..+0x3B
/// </code>
/// A login id is a <see cref="WfcFriendData"/> of type 1.
/// </summary>
public readonly struct WfcUserData(Memory<byte> data)
{
    public const int Size = 0x40;
    private const int CrcAt = 0x3C;

    public Memory<byte> Data { get; } = data[..Size];
    private Span<byte> S => Data.Span;

    /// <summary>FUN_020699D4: a new account without a server profile.</summary>
    public void Create(uint gameCode)
    {
        S.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(S, Size);
        BinaryPrimitives.WriteUInt32LittleEndian(S[0x24..], gameCode);
        // FUN_02069958 mixes the console's MAC address into the id; the port has no use for tying it to a machine
        Local.SetLoginId(BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(8)) & WfcFriendData.UserIdMask,
            BinaryPrimitives.ReadUInt32LittleEndian(RandomNumberGenerator.GetBytes(4)));
        WriteCrc();
        Changed = true;
    }

    /// <summary>FUN_02069880: the CRC is right.</summary>
    public bool IsValid => BinaryPrimitives.ReadUInt32LittleEndian(S[CrcAt..]) == Crc32(S[..CrcAt]);

    /// <summary>+0x04, the login id made on this machine.</summary>
    public WfcFriendData Local => new(Data.Slice(4, WfcFriendData.Size));
    /// <summary>+0x10, the login id the server knows.</summary>
    public WfcFriendData Account => new(Data.Slice(0x10, WfcFriendData.Size));

    /// <summary>FUN_020698E4: a server has given this account an id.</summary>
    public bool HasAccount => Account.Type == WfcFriendType.LoginId;
    /// <summary>FUN_02069864: the account has a profile, so it has a friend code.</summary>
    public bool HasProfile => HasAccount && ProfileId > 0;
    public int ProfileId => BinaryPrimitives.ReadInt32LittleEndian(S[0x1C..]);
    public uint GameCode => BinaryPrimitives.ReadUInt32LittleEndian(S[0x24..]);

    /// <summary>+0x20 bit 0: to be written to the save (read by FUN_020697C0).</summary>
    public bool Changed
    {
        get => (S[0x20] & 1) != 0;
        private set => S[0x20] = (byte)(S[0x20] & ~1 | (value ? 1 : 0));
    }

    /// <summary>FUN_02069784: about to be saved.</summary>
    public void ClearChanged()
    {
        Changed = false;
        WriteCrc();
    }

    /// <summary>FUN_020697D8: the first login gave the account its id and profile.</summary>
    public void SetAccount(ulong userId, uint playerId, int profileId)
    {
        Account.SetLoginId(userId, playerId);
        BinaryPrimitives.WriteInt32LittleEndian(S[0x1C..], profileId);
        WriteCrc();
        Changed = true;
    }

    /// <summary>FUN_020696F8: the 12-digit friend code, 0 without a profile.</summary>
    public ulong FriendCode => ProfileId == 0 ? 0 : MakeFriendCode((uint)ProfileId, GameCode);

    /// <summary>FUN_02069B70: the profile id with a 7-bit check value above it.</summary>
    public static ulong MakeFriendCode(uint profileId, uint gameCode) => (ulong)(Check(profileId, gameCode) & 0x7F) << 32 | profileId;

    /// <summary>FUN_02069B0C.</summary>
    public static bool IsFriendCode(ulong code, uint gameCode) =>
        (code & 0x80000000) == 0 && (Check((uint)code, gameCode) & 0x7F) == code >> 32;

    /// <summary>CRC-8 with polynomial 7 over the profile id and the game code (FUN_02051054 / FUN_02050EC8).</summary>
    private static uint Check(uint profileId, uint gameCode)
    {
        Span<byte> b = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(b, profileId);
        BinaryPrimitives.WriteUInt32LittleEndian(b[4..], gameCode);
        uint c = 0;
        foreach (byte x in b)
        {
            c ^= x;
            for (int i = 0; i < 8; i++) c = (c & 0x80) != 0 ? c << 1 & 0xFF ^ 7 : c << 1;
        }
        return c;
    }

    private void WriteCrc() => BinaryPrimitives.WriteUInt32LittleEndian(S[CrcAt..], Crc32(S[..CrcAt]));

    /// <summary>FUN_02050F40 / FUN_02050E5C: the common CRC-32.</summary>
    private static uint Crc32(ReadOnlySpan<byte> d)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte x in d)
        {
            c ^= x;
            for (int i = 0; i < 8; i++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1;
        }
        return ~c;
    }
}

public enum WfcFriendType
{
    None = 0,
    /// <summary>User id (43 bits) and player id: exchanged between consoles that have no profile yet.</summary>
    LoginId = 1,
    /// <summary>A 12-digit friend code that was typed in.</summary>
    FriendCode = 2,
    ProfileId = 3,
}

/// <summary>One friend as the game stores it: DWC's 12-byte friend data. Bits 0–10 of the first word are the upper bits of a
/// user id, bits 11–12 the type, bit 13 says that the other side has added us too.</summary>
public readonly struct WfcFriendData(Memory<byte> data)
{
    public const int Size = 12;
    public const ulong UserIdMask = 0x7FFFFFFFFFF;

    public Memory<byte> Data { get; } = data[..Size];

    private uint this[int i] => BinaryPrimitives.ReadUInt32LittleEndian(Data.Span[(i * 4)..]);

    /// <summary>FUN_02069C44.</summary>
    public WfcFriendType Type => (WfcFriendType)(this[0] >> 11 & 3);

    /// <summary>FUN_02069C1C: both sides are on each other's list.</summary>
    public bool IsMutual => Type == WfcFriendType.ProfileId && (this[0] >> 11 & 4) != 0;

    /// <summary>FUN_02069CAC.</summary>
    public ulong UserId => ((ulong)this[0] << 32 | this[1]) & UserIdMask;
    /// <summary>FUN_02069CA8.</summary>
    public uint PlayerId => this[2];

    public void Clear() => Data.Span.Clear();

    public void SetLoginId(ulong userId, uint playerId)
    {
        Clear();
        Set(0, (uint)(userId >> 32 & 0x7FF) | (uint)WfcFriendType.LoginId << 11);
        Set(1, (uint)userId);
        Set(2, playerId);
    }

    /// <summary>FUN_020696D4.</summary>
    public void SetFriendCode(ulong code)
    {
        Clear();
        Set(0, (uint)WfcFriendType.FriendCode << 11);
        Set(1, (uint)code);
        Set(2, (uint)(code >> 32));
    }

    /// <summary>FUN_02069670, and FUN_02069BC0 for <paramref name="mutual"/>.</summary>
    public void SetProfileId(int profileId, bool mutual = false)
    {
        Clear();
        Set(0, ((uint)WfcFriendType.ProfileId | (mutual ? 4u : 0)) << 11);
        Set(1, (uint)profileId);
    }

    /// <summary>FUN_02069694: how <paramref name="user"/> appears on somebody else's list.</summary>
    public void SetFrom(WfcUserData user)
    {
        if (user.HasAccount) SetProfileId(user.ProfileId);
        else user.Local.Data.CopyTo(Data);
    }

    /// <summary>FUN_02069718: the profile id; 0 = none or a wrong friend code, -1 = not known yet (a login id).</summary>
    public int ProfileIdFor(WfcUserData user) => Type switch
    {
        WfcFriendType.LoginId => -1,
        WfcFriendType.FriendCode => FriendCode is var c && WfcUserData.IsFriendCode(c, user.GameCode) ? (int)c : 0,
        WfcFriendType.ProfileId => (int)this[1],
        _ => 0,
    };

    /// <summary>FUN_02069C98.</summary>
    public ulong FriendCode => (ulong)this[2] << 32 | this[1];

    /// <summary>FUN_020695B8: the same friend.</summary>
    public bool SameAs(WfcFriendData o) => Type == o.Type && Type switch
    {
        WfcFriendType.ProfileId => this[1] == o[1],
        WfcFriendType.LoginId => UserId == o.UserId && PlayerId == o.PlayerId,
        WfcFriendType.FriendCode => FriendCode == o.FriendCode,
        _ => false,
    };

    private void Set(int i, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(Data.Span[(i * 4)..], v);
}

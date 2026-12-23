using System.Buffers.Binary;

namespace Jus.Game.Net.Comm;

/// <summary>The system messages CommGame::MessageFunc 0x0208A834 handles and passes on to the window.</summary>
public enum CommMessageId : uint
{
    /// <summary>A host's announcement was received (<see cref="CommMessage.Partner"/>); repeated while it is heard.</summary>
    PartnerFound = 0x70000000,
    /// <summary>A host was not heard for 0xF0 frames (<see cref="CommMessage.Partner"/>).</summary>
    PartnerLost = 0x70000001,
    /// <summary>Host only: a machine joined (<see cref="CommMessage.Guest"/>).</summary>
    GuestJoined = 0x70000002,
    /// <summary>Host only: a machine left (<see cref="CommMessage.Guest"/>).</summary>
    GuestLeft = 0x70000003,
    /// <summary>A game message was handled: <see cref="CommMessage.Code"/> and <see cref="CommMessage.Value"/>.</summary>
    Data = 0x70000004,
    /// <summary>A message of <see cref="CommSession.SendCustom"/>: <see cref="CommMessage.Code"/> = its id,
    /// <see cref="CommMessage.Data"/> = its bytes (empty when it had none).</summary>
    Custom = 0x70000005,
    /// <summary>Guest only: the host is gone.</summary>
    Disconnected = 0x70000006,
    /// <summary>The session is broken (FUN_0208B5EC, once per session).</summary>
    Error = 0x70000007,
}

/// <summary>The low byte of a game message's id (the high byte is a player slot). MessageFunc 0x0208A834 handles them; the
/// address in each comment is the function that sends it.</summary>
public enum CommCode : byte
{
    /// <summary>0x0208BF9C: the host closed the entry and the group goes on together.</summary>
    Start = 0x00,
    /// <summary>0x0208BFBC: the slot is ready. The host sends it on.</summary>
    Ready = 0x01,
    /// <summary>0x0208BFCC: everybody go on.</summary>
    Proceed = 0x02,
    /// <summary>0x0208BFF0: a guest asks the host to end the communication (the yes of question 0x49, FUN_02086B04).</summary>
    EndRequest = 0x03,
    /// <summary>MessageFunc: the machine of the slot left.</summary>
    SlotLeft = 0x04,
    /// <summary>0x0208B4EC: the slot belongs to the aid in the data (u16).</summary>
    SlotAssigned = 0x05,
    /// <summary>0x0208BE84: stage 0x020AFE9C (u16).</summary>
    Stage = 0x06,
    /// <summary>0x0208BE9C: rule 0x020AFEA0 (u16).</summary>
    Rule = 0x07,
    /// <summary>0x0208BEB4: 0x020AFEAC (u16).</summary>
    Setting1C = 0x08,
    /// <summary>0x0208BECC: 0x020AFEBB.</summary>
    Setting2B = 0x09,
    /// <summary>0x0208BEE4: 0x020AFEBC.</summary>
    Setting2C = 0x0A,
    /// <summary>0x0208BEFC: team flag 0x020AFEBD.</summary>
    TeamFlag = 0x0B,
    /// <summary>0x0208BF14: {player, team} → 0x020AFEBE + player.</summary>
    Team = 0x0C,
    /// <summary>0x0208BF30: CPU count 0x020AFEC3; 0x020AFE90 = 0x020AFE94 + it.</summary>
    CpuCount = 0x0D,
    /// <summary>0x0208BF48: {player, level} → 0x020AFEC4 + player.</summary>
    CpuLevel = 0x0E,
    /// <summary>0x0208B568: record bytes 0..0xB of the slot (the name).</summary>
    Name0 = 0x0F,
    /// <summary>0x0208B568: record bytes 0xC..0x13 of the slot. The window is told <see cref="NameDone"/>.</summary>
    Name1 = 0x10,
    /// <summary>Only told to the window: the slot's name is complete.</summary>
    NameDone = 0x11,
    /// <summary>0x0208BF64: the seed of the random generator (u32).</summary>
    Seed = 0x12,
    /// <summary>0x0208BDF4: deck bytes in seven pieces of 0xC, codes 0x13..0x19.</summary>
    Deck0 = 0x13,
    /// <summary>0x0208BDF4: the deck's last 8 bytes; the host sends the whole deck on.</summary>
    DeckLast = 0x1A,
    /// <summary>Only told to the window: the slot's deck is complete.</summary>
    DeckDone = 0x1B,
    /// <summary>0x0208BD34: record bytes in six pieces of 0xC, codes 0x1C..0x21.</summary>
    Record0 = 0x1C,
    /// <summary>0x0208BD34: the record's last 4 bytes; the host sends the whole record on.</summary>
    RecordLast = 0x22,
    /// <summary>Only told to the window: the slot's record is complete.</summary>
    RecordDone = 0x23,
    /// <summary>0x0208C018: start the synchronised input.</summary>
    SyncStart = 0x24,
    /// <summary>0x0208C080: stop it.</summary>
    SyncStop = 0x25,
    /// <summary>0x0208A5C4: watchers | players &lt;&lt; 8 (u16, <see cref="CommMessage.Value"/>).</summary>
    Counts = 0x26,
    /// <summary>0x0208BFDC: the host is about to end the communication as asked (<see cref="EndRequest"/>).</summary>
    Ending = 0x27,
}

/// <summary>A message for the window (the object at session work +0x24).</summary>
public sealed record CommMessage(CommMessageId Id)
{
    /// <summary>First argument of <see cref="CommMessageId.Data"/> (a <see cref="CommCode"/>) and
    /// <see cref="CommMessageId.Custom"/> (the 15-bit id).</summary>
    public int Code { get; init; }
    /// <summary>Second argument of <see cref="CommMessageId.Data"/>: the slot, or the counts of <see cref="CommCode.Counts"/>.</summary>
    public int Value { get; init; }
    public byte[] Data { get; init; } = [];
    public CommPartner? Partner { get; init; }
    public CommGuest? Guest { get; init; }
}

/// <summary>Receives the session's messages (the original's window object, session work +0x24).</summary>
public interface ICommWindow
{
    void OnCommMessage(CommMessage message);
}

/// <summary>The 0x18 bytes a host announces and a guest introduces itself with: +0 the owner's name (10 UTF-16
/// characters), +0x14 its length, +0x15 machines, +0x16 players (a guest: 1 = wants to watch).</summary>
public sealed class CommInfo
{
    public const int Size = 0x18, NameSize = 0x14;
    public readonly byte[] Raw = new byte[Size];

    public CommInfo() { }
    public CommInfo(ReadOnlySpan<byte> raw) => raw[..Math.Min(raw.Length, Size)].CopyTo(Raw);

    public Span<byte> NameBytes => Raw.AsSpan(0, NameSize);
    public string Name
    {
        get
        {
            var s = new char[NameSize / 2];
            int n = 0;
            while (n < s.Length && BinaryPrimitives.ReadUInt16LittleEndian(Raw.AsSpan(n * 2)) is var c and not 0) s[n++] = (char)c;
            return new string(s, 0, n);
        }
    }
    public byte NameLength { get => Raw[0x14]; set => Raw[0x14] = value; }
    public byte Machines { get => Raw[0x15]; set => Raw[0x15] = value; }
    public byte Players { get => Raw[0x16]; set => Raw[0x16] = value; }
    public bool Watcher { get => Raw[0x16] != 0; set => Raw[0x16] = value ? (byte)1 : (byte)0; }
}

/// <summary>A host in the partner list (session work +0x18, entries of 0xC4 bytes: the received announcement and
/// +0xC0 the timer).</summary>
public sealed class CommPartner(CommHost host, CommInfo info)
{
    /// <summary>Frames until the host counts as lost.</summary>
    public const int Lifetime = 0xF0;
    public CommHost Host { get; internal set; } = host;
    public CommInfo Info { get; internal set; } = info;
    public int Timer { get; internal set; } = Lifetime;
}

/// <summary>A machine that joined: 6 bytes that tell it apart (the radio address in the original) and its info.</summary>
public sealed record CommGuest(byte[] Address, CommInfo Info);

/// <summary>Session work +0x48.</summary>
public enum CommSyncState { Off = 0, Waiting = 1, Running = 2 }

public enum CommJoinState { None, Joining, Joined, Failed }

/// <summary>FUN_02087724.</summary>
public enum CommRole
{
    /// <summary>No communication, or slot 0.</summary>
    None = 0,
    /// <summary>Slot 1..3.</summary>
    Player = 1,
    /// <summary>Slot 4 and up (or none any more).</summary>
    Watcher = 2,
}

namespace Jus.Game.Net;

/// <summary>What a machine is doing on the network.</summary>
public enum CommNetState
{
    /// <summary>Nothing (the original's wireless is off).</summary>
    Closed,
    /// <summary>Open for others to join; this machine is aid 0 (the wireless parent).</summary>
    Hosting,
    /// <summary>Looking for hosts (a child scanning for parents).</summary>
    Searching,
    Joining,
    /// <summary>Member of another machine's group.</summary>
    Joined,
    /// <summary>The group is gone or could not be joined; <see cref="ICommNetwork.Failure"/> says why.</summary>
    Failed,
}

public enum CommNetFailure { None, Full, Refused, HostLost, NoAnswer, NoNetwork }

/// <summary>A group that can be joined. <paramref name="Info"/> is what its host announces (the beacon's game info).</summary>
public sealed record CommHost(ulong Id, byte[] Info, int Members, int MaxMembers);

public enum CommEventKind { Joined, Left, Data }

/// <summary>Something that happened in the group: machine <paramref name="Aid"/> joined or left, or sent a message. A machine
/// gets no event about itself; one that has just joined gets a Joined event for every machine that was there before it, the
/// host first.</summary>
public readonly record struct CommEvent(CommEventKind Kind, int Aid, byte[] Data);

/// <summary>
/// The native replacement of the console's radio (the NitroSDK WM/WBT layer under CommLib.cpp) and of DWC's transport
/// under WiFiGame.cpp: a group of up to eight machines, numbered by aid (0 = the host), that send each other messages.
/// One implementation works on the local network, the other through WiiLink WFC. The game's own session code (CommLib,
/// CommGame, WiFiGame) sits on top of it.
///
/// <para>Everything happens in <see cref="Poll"/>, on the game's thread, once per frame.</para>
/// </summary>
public interface ICommNetwork : IRollbackLink
{
    CommNetState State { get; }
    CommNetFailure Failure { get; }

    /// <summary>This machine's aid, or -1 outside a group.</summary>
    int Self { get; }
    /// <summary>One bit per aid in the group, this machine included.</summary>
    int Members { get; }
    /// <summary>A number all members share, new for every group.</summary>
    uint GroupId { get; }

    /// <summary>How well the others are heard, 0–3, for the signal icon (<see cref="Comm.CommWrapAntenna"/>); 0 without another
    /// machine, as WM_GetLinkLevel FUN_020587F4. The DS grades its radio. The port's links have none, so what they grade is their
    /// own choice: how long the others have been silent.</summary>
    int LinkLevel { get; }

    /// <summary>Announce a group. <paramref name="info"/> is what searching machines see.</summary>
    void Host(ReadOnlySpan<byte> info, int maxMembers);
    /// <summary>Change the announced info.</summary>
    void SetInfo(ReadOnlySpan<byte> info);
    /// <summary>Let machines in, or keep them out (the group then disappears from searches).</summary>
    bool EntryOpen { get; set; }

    /// <summary>Look for groups; <see cref="Hosts"/> fills up over the next frames.</summary>
    void Search();
    IReadOnlyList<CommHost> Hosts { get; }
    void Join(CommHost host);

    /// <summary>Leave the group or stop searching.</summary>
    void Close();

    void Poll();

    /// <summary>Send a message that arrives, once and in order. Bit n of <paramref name="aids"/> = machine n; the bit of this
    /// machine is ignored.</summary>
    void SendReliable(int aids, ReadOnlySpan<byte> message);

    /// <summary>The next event, in the order things happened.</summary>
    bool TryTake(out CommEvent e);
}

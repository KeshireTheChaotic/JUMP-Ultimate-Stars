namespace Jus.Game.Net;

/// <summary>What <see cref="RollbackSession"/> drives: a deterministic simulation that can be saved and put back.</summary>
public interface IRollbackSimulation
{
    /// <summary>True once the simulation has ended; it is not stepped any more unless a rollback undoes the end.</summary>
    bool Finished { get; }

    /// <summary>Run frame <paramref name="frame"/>. <paramref name="replay"/> is true when the frame ran before with other
    /// inputs: nothing is drawn then, and a sound that already played is not repeated.</summary>
    void Step(int frame, ReadOnlySpan<NetInput> inputs, bool replay);

    /// <summary>Save the state as it is before frame <paramref name="frame"/> runs.</summary>
    void SaveState(int frame);

    /// <summary>Put back the state saved for <paramref name="frame"/>.</summary>
    void LoadState(int frame);

    /// <summary>The state saved for <paramref name="frame"/> is no longer needed.</summary>
    void DropState(int frame);

    /// <summary>A hash of the state that must agree between all machines (nothing that depends on who is watching).</summary>
    ulong Checksum();
}

/// <summary>Unreliable datagrams between the machines of one session. Packets may be lost, repeated or reordered.</summary>
public interface IRollbackLink
{
    /// <summary>Send to machine <paramref name="peer"/>.</summary>
    void Send(int peer, ReadOnlySpan<byte> packet);

    /// <summary>The next received packet, if any. <paramref name="packet"/> is valid until the next call.</summary>
    bool TryReceive(out int peer, out ReadOnlySpan<byte> packet);
}

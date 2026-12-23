using System.Buffers.Binary;

namespace Jus.Game.Net.Comm;

/// <summary>
/// The "passing by" exchange of overlay 7 (start FUN_02161DAC, busy FUN_02161E50, stop FUN_02161E68): two machines that both
/// wait swap one block of data, without a host or a list to choose from. In the original this is the SDK's own library for it
/// (init FUN_02160194, register FUN_0215FF3C, start FUN_02160114, stop FUN_02160074), which takes turns at being the wireless
/// parent and a child until it meets a machine that offers the same data id. The port does the same on an
/// <see cref="ICommNetwork"/>: it hosts and searches in turns of random length. Its messages and times are the port's own.
/// </summary>
public sealed class PassingExchange
{
    /// <summary>The data id the game registers (0x02161DAC → FUN_0215FF3C).</summary>
    public const uint Id = 0x80000472;

    private const byte Data = 1, Got = 2;

    private readonly ICommNetwork _net;
    private readonly byte[] _own;
    private byte[]? _incoming;
    private bool _acknowledged, _hosting;
    private int _partner = -1, _left;

    /// <summary>What the other machine sent; the exchange is over then.</summary>
    public byte[]? Received { get; private set; }
    /// <summary>FUN_02161E50 is false.</summary>
    public bool Running { get; private set; } = true;

    public PassingExchange(ICommNetwork net, byte[] own)
    {
        _net = net;
        _own = own;
        _hosting = Random.Shared.Next(2) == 0;
        NextTurn();
    }

    /// <summary>Once per frame.</summary>
    public void Update()
    {
        if (!Running) return;
        _net.Poll();
        while (_net.TryTake(out var e))
        {
            if (e.Kind == CommEventKind.Joined)
            {
                _partner = e.Aid;
                _net.SendReliable(1 << e.Aid, [Data, .. _own]);
            }
            else if (e.Kind == CommEventKind.Data && e.Aid == _partner && e.Data.Length > 0)
            {
                if (e.Data[0] == Got) _acknowledged = true;
                else if (e.Data[0] == Data && e.Data.Length == 1 + _own.Length)
                {
                    _incoming = e.Data[1..];
                    _net.SendReliable(1 << e.Aid, [Got]);
                }
            }
        }
        // a machine leaves once it has the data and knows that its own arrived, so after a loss received data is still good
        bool gone = _partner >= 0 && (_net.State is not (CommNetState.Hosting or CommNetState.Joined) || (_net.Members >> _partner & 1) == 0);
        if (_incoming is not null && (_acknowledged || gone))
        {
            Received = _incoming;
            Stop();
        }
        else if (gone) NextTurn();
        else if (_partner < 0 && _net.State != CommNetState.Joining)
        {
            if (_net.State == CommNetState.Searching && _net.Hosts.FirstOrDefault(IsWaiting) is { } host) _net.Join(host);
            else if (--_left <= 0) NextTurn();
        }
    }

    /// <summary>FUN_02161E68.</summary>
    public void Stop()
    {
        if (!Running) return;
        Running = false;
        _net.Close();
    }

    private static bool IsWaiting(CommHost h) =>
        h.Info.Length == 4 && BinaryPrimitives.ReadUInt32LittleEndian(h.Info) == Id && h.Members < h.MaxMembers;

    private void NextTurn()
    {
        _net.Close();
        _partner = -1;
        _incoming = null;
        _acknowledged = false;
        _hosting = !_hosting;
        _left = _hosting ? Random.Shared.Next(40, 100) : Random.Shared.Next(30, 60);
        if (!_hosting) { _net.Search(); return; }
        Span<byte> info = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(info, Id);
        _net.Host(info, 2);
    }
}

using System.Net.Sockets;

namespace Jus.Net.Wfc;

/// <summary>A TCP connection that never makes the game wait.</summary>
internal sealed class TcpLink : IDisposable
{
    private const long ConnectLimit = 10000;

    private readonly Socket _socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
    private readonly Func<long> _clock;
    private readonly long _started;
    private readonly Task _connecting;
    private readonly Queue<byte[]> _out = new();
    private readonly byte[] _buffer = new byte[4096];
    private int _sent;
    private bool _open;

    public TcpLink(Endpoint to, Func<long> clock)
    {
        _clock = clock;
        _started = clock();
        _connecting = _socket.ConnectAsync(to.ToIPEndPoint());
    }

    /// <summary>The connection is over; <see cref="Failed"/> tells whether it ever stood.</summary>
    public bool Closed { get; private set; }
    public bool Failed { get; private set; }
    /// <summary>Everything has been handed to the system.</summary>
    public bool AllSent => _open && _out.Count == 0;

    public void Send(byte[] data) => _out.Enqueue(data);

    /// <summary>Move bytes in both directions. Received ones go to <paramref name="received"/>.</summary>
    public void Poll(Action<ReadOnlySpan<byte>> received)
    {
        if (Closed) return;
        try
        {
            if (!_open)
            {
                if (_connecting.IsFaulted || _connecting.IsCanceled || _clock() - _started > ConnectLimit)
                {
                    Failed = true;
                    Dispose();
                    return;
                }
                if (!_connecting.IsCompletedSuccessfully) return;
                _socket.Blocking = false;
                _open = true;
            }
            while (_out.TryPeek(out var d))
            {
                int n = _socket.Send(d.AsSpan(_sent), SocketFlags.None, out var e);
                if (e == SocketError.WouldBlock) break;
                if (e != SocketError.Success) { Dispose(); return; }
                if ((_sent += n) < d.Length) continue;
                _out.Dequeue();
                _sent = 0;
            }
            while (true)
            {
                int n = _socket.Receive(_buffer, SocketFlags.None, out var e);
                if (e == SocketError.WouldBlock) return;
                if (e != SocketError.Success || n == 0) { Dispose(); return; }
                received(_buffer.AsSpan(0, n));
                if (Closed) return;
            }
        }
        catch (SocketException) { Dispose(); }
        catch (ObjectDisposedException) { Closed = true; }
    }

    public void Dispose()
    {
        Closed = true;
        _socket.Dispose();
        _ = _connecting.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted); // closed while connecting
    }
}

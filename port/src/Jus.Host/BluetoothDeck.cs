using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;

namespace Jus.Host;

/// <summary>Opt-in classic Bluetooth client. Only the named, paired device and the deck service
/// are eligible. No network listener. Connection setup, frame compression and all I/O run off-thread.</summary>
internal sealed class BluetoothDeck : IDisposable
{
    private static readonly Guid Service = new("c990b383-0922-4f10-9c63-9a95df18b13f");
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private volatile DeckTouch? _touch;
    private uint[]? _next;
    private volatile bool _wanted;
    public bool WantsFrame => _wanted;
    public void Publish(uint[] pixels) { _wanted = false; Interlocked.Exchange(ref _next, pixels); }
    public (bool Down, int X, int Y) Touch(bool active) => _touch?.Take(active) ?? default;
    public volatile string Status = "Finding device";

    public BluetoothDeck(string name) => _worker = Task.Run(() => Run(name, _stop.Token));

    private async Task Run(string name, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var list = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true)).AsTask(stop);
                var matches = list.Where(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count != 1) throw new IOException("Check paired device name");
                using var device = await BluetoothDevice.FromIdAsync(matches[0].Id).AsTask(stop)
                    ?? throw new IOException("Device unavailable");
                var found = await device.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(Service), BluetoothCacheMode.Uncached).AsTask(stop);
                using var service = found.Services.FirstOrDefault() ?? throw new IOException("Open JUS Deck on device");
                using var socket = new StreamSocket();
                await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName,
                    SocketProtectionLevel.BluetoothEncryptionWithAuthentication).AsTask(stop);
                using var input = socket.InputStream.AsStreamForRead();
                using var output = socket.OutputStream.AsStreamForWrite();
                Status = "Connected";
                await Session(input, output, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex) { Status = ex.Message; }
            finally { _touch = null; _wanted = false; Interlocked.Exchange(ref _next, null); }
            await Task.Delay(3000, stop);
        }
    }

    private async Task Session(Stream input, Stream output, CancellationToken stop)
    {
        var encoder = new DeckEncoder();
        var touch = _touch = new DeckTouch();
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(stop);
        using var ack = new SemaphoreSlim(0, 1);
        async Task Read()
        {
            byte[] packet = new byte[3];
            try
            {
                while (true)
                {
                    await input.ReadExactlyAsync(packet, connection.Token);
                    if (packet[0] == 2) ack.Release();
                    else touch.Receive(packet[0], packet[1], packet[2]);
                }
            }
            finally { connection.Cancel(); }
        }

        var reader = Read();
        try
        {
            while (true)
            {
                _wanted = true;
                uint[]? screen;
                while ((screen = Interlocked.Exchange(ref _next, null)) == null)
                    await Task.Delay(5, connection.Token);
                connection.CancelAfter(5000);
                await output.WriteAsync(encoder.Encode(screen), connection.Token);
                await output.FlushAsync(connection.Token);
                await ack.WaitAsync(connection.Token);
                connection.CancelAfter(Timeout.Infinite);
            }
        }
        finally { connection.Cancel(); await reader; }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _ = _worker.ContinueWith(_ => _stop.Dispose(), TaskScheduler.Default);
    }
}

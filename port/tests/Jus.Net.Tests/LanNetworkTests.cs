using System.Diagnostics;
using Jus.Game.Net;
using Jus.Net;

namespace Jus.Net.Tests;

/// <summary>Real sockets, on this computer only.</summary>
public class LanNetworkTests
{
    private static void Until(LanNetwork[] all, Func<bool> done, int ms = 8000)
    {
        var t = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(t.ElapsedMilliseconds < ms, "timed out");
            foreach (var n in all) n.Poll();
            Thread.Sleep(2);
        }
    }

    [Fact]
    public void MachinesFindEachOtherJoinAndTalk()
    {
        using var host = new LanNetwork(loopbackOnly: true);
        using var a = new LanNetwork(loopbackOnly: true);
        using var b = new LanNetwork(loopbackOnly: true);
        LanNetwork[] all = [host, a, b];
        byte[] name = [.. Guid.NewGuid().ToByteArray()];
        host.Host(name, 4);
        Assert.Equal(CommNetState.Hosting, host.State);
        CommHost? Find(LanNetwork n) => n.Hosts.FirstOrDefault(h => h.Info.AsSpan().SequenceEqual(name));

        a.Search();
        Assert.Equal(CommNetState.Searching, a.State);
        Until(all, () => Find(a) is not null);
        Assert.Equal((1, 4), (Find(a)!.Members, Find(a)!.MaxMembers));
        a.Join(Find(a)!);
        Until(all, () => a.State == CommNetState.Joined);

        b.Search();
        Until(all, () => Find(b) is { Members: 2 });
        b.Join(Find(b)!);
        Until(all, () => all.All(n => n.Members == 7));
        Assert.Equal((0, 1, 2), (host.Self, a.Self, b.Self));

        a.SendReliable(0b100, [1, 2, 3]);
        b.Send(0, [4]);
        CommEvent got = default;
        Until(all, () => { while (b.TryTake(out var e)) if (e.Kind == CommEventKind.Data) got = e; return got.Data is { Length: 3 }; });
        Assert.Equal(1, got.Aid);
        int from = -1;
        Until(all, () => host.TryReceive(out from, out _));
        Assert.Equal(2, from);

        host.EntryOpen = false;
        using var c = new LanNetwork(loopbackOnly: true);
        c.Search();
        var t = Stopwatch.StartNew();
        Until([host, a, b, c], () => t.ElapsedMilliseconds > 700);
        Assert.Null(Find(c));                                                         // a closed group is not found

        host.Close();
        Until([a, b], () => a.State == CommNetState.Failed && b.State == CommNetState.Failed);
        Assert.Equal(CommNetFailure.HostLost, a.Failure);
    }

    /// <summary>The "passing by" exchange between two machines that both only wait, and one that offers other data.</summary>
    [Fact]
    public void TwoWaitingMachinesSwapTheirData()
    {
        using LanNetwork x = new(loopbackOnly: true), y = new(loopbackOnly: true);
        var a = new Jus.Game.Net.Comm.PassingExchange(x, [1, 2, 3]);
        var b = new Jus.Game.Net.Comm.PassingExchange(y, [4, 5, 6]);
        var t = Stopwatch.StartNew();
        while ((a.Running || b.Running) && t.ElapsedMilliseconds < 40000)
        {
            a.Update();
            b.Update();
            Thread.Sleep(5);
        }
        Assert.Equal(new byte[] { 4, 5, 6 }, a.Received);
        Assert.Equal(new byte[] { 1, 2, 3 }, b.Received);
        Assert.Equal((CommNetState.Closed, CommNetState.Closed), (x.State, y.State));
    }
}

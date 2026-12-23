using System.Buffers.Binary;
using System.Text;
using Jus.Game.Net.Comm;
using Jus.Game.Net.Wfc;
using Jus.Game.Scenes.Ov07;

namespace Jus.Game.Tests;

/// <summary>The friend pages of the communication menu that need no connection: 19 (0x02153644), 20 (0x0215197C) and
/// 22 (0x02152F5C).</summary>
public sealed class CommuFriendPagesTests
{
    private readonly FakePlatform _p = new();
    private readonly JusGame _game;
    private readonly CommuMenuScene _menu;

    public CommuFriendPagesTests()
    {
        _game = new JusGame(_p, new TestExternals());
        WiFiGame.MakeAccountData(_game);
        _menu = new CommuMenuScene(_game, 19, 0, 0, 0);
    }

    private WfcUserData User => new(_game.Globals.Save.Image.Data.AsMemory(0, WfcUserData.Size));

    private void Frame(PadButtons keys = 0)
    {
        _p.Input = InputState.Next(_p.Input, keys, false, 0, 0);
        _menu.Update();
    }

    private void Press(PadButtons key)
    {
        Frame(key);
        Frame();
    }

    private T Open<T>() where T : CommuPage
    {
        for (int i = 0; i < 400; i++)
        {
            if (_menu.CurrentPage is T { AcceptsInput: true } p) return p;
            Frame();
        }
        throw new Xunit.Sdk.XunitException($"{typeof(T).Name} did not open; the page is {_menu.CurrentPage?.GetType().Name}");
    }

    private void AnswerYes()
    {
        for (int i = 0; i < 24; i++) Frame();
        Press(PadButtons.Left);
        for (int i = 0; i < 6; i++) Frame();
        Press(PadButtons.A);
        for (int i = 0; i < 60; i++) Frame();
    }

    private void Snapshot(string name) => Snapshot(_p, name);

    /// <summary>With JUS_COMMU_SNAPSHOT set to a folder: both screens as raw BGRA files, to look at.</summary>
    internal static void Snapshot(IPlatform p, string name)
    {
        if (Environment.GetEnvironmentVariable("JUS_COMMU_SNAPSHOT") is not { Length: > 0 } dir) return;
        foreach (var (s, n) in new[] { (p.TopScreen, "top"), (p.BottomScreen, "bottom") })
            File.WriteAllBytes(Path.Combine(dir, $"{name}_{n}.bgra"), System.Runtime.InteropServices.MemoryMarshal.AsBytes(((FakeScreen)s).Pixels).ToArray());
    }

    [Fact]
    public void WithoutAProfileTheOwnCodeIsRefused()
    {
        var top = Open<CommuFriendMenuPage>();
        Assert.Equal((5, 0x6E), (top.Focus, top.InfoMessage));
        Press(PadButtons.Right);
        Press(PadButtons.Right);
        Assert.Equal((7, 0x70), (top.Focus, top.InfoMessage));
        Press(PadButtons.A);
        Assert.Equal(0x31, top.Message);
        Snapshot("p19_refused");
    }

    [Fact]
    public void TheOwnCodeIsShown()
    {
        User.SetAccount(1234, 5678, 300_000_001);
        ulong code = WiFiGame.OwnCode(_game);
        Assert.NotEqual(0ul, code);
        var top = Open<CommuFriendMenuPage>();
        Press(PadButtons.Left);
        Press(PadButtons.Left);
        Assert.Equal(7, top.Focus);
        Snapshot("p19");
        Press(PadButtons.A);
        var page = Open<CommuFriendCodePage>();
        Assert.Equal(code.ToString("D12"), page.Code);
        Snapshot("p22");
        Press(PadButtons.B);
        Assert.Equal(7, Open<CommuFriendMenuPage>().Focus);                            // menu +0x18 = 3
    }

    [Theory]
    [InlineData(1, 0xA)]
    [InlineData(3, 0xB)]
    public void TwoItemsEndTheMenu(int right, int code)
    {
        Open<CommuFriendMenuPage>();
        for (int i = 0; i < right; i++) Press(PadButtons.Right);
        Press(PadButtons.A);
        for (int i = 0; i < 100 && !_menu.Finished; i++) Frame();
        Assert.True(_menu.Finished);
        Assert.Equal(code, _game.Globals.Director.ExitCode);
    }

    [Fact]
    public void AFullListRefusesMoreFriends()
    {
        for (int i = 0; i < WiFiGame.FriendCount; i++) WiFiGame.FriendEntry(_game, i).SetProfileId(1000 + i);
        var top = Open<CommuFriendMenuPage>();
        Press(PadButtons.Left);
        Press(PadButtons.A);
        Assert.Equal(0x33, top.Message);
    }

    /// <summary>A typed code, a friend met by date with a score, and a friend without a date.</summary>
    private void ThreeFriends()
    {
        uint game = User.GameCode;
        Assert.Equal(WiFiFriendResult.Added, WiFiGame.AddFriendCode(_game, WfcUserData.MakeFriendCode(777, game)));
        for (int i = 1; i < 3; i++)
        {
            WiFiGame.FriendEntry(_game, i).SetProfileId(1000 + i, mutual: i == 1);
            var r = _game.Globals.Save.Image.Data.AsSpan(0x298 + i * 0x20, 0x20);
            r.Clear();
            Encoding.Unicode.GetBytes(i == 1 ? "Bert" : "Cleo").CopyTo(r);
        }
        var record = _game.Globals.Save.Image.Data.AsSpan(0x298 + 0x20, 0x20);
        ReadOnlySpan<byte> date = [26, 12, 22, 18, 5, 9];
        date.CopyTo(record[0x14..]);
        BinaryPrimitives.WriteUInt16LittleEndian(record[0x1C..], 1204);
        BinaryPrimitives.WriteUInt16LittleEndian(record[0x1E..], 87);
    }

    [Fact]
    public void TheListShowsAndDeletesFriends()
    {
        ThreeFriends();
        _game.Comm.TakeWiFiFlag();
        Open<CommuFriendMenuPage>();
        Press(PadButtons.A);
        var list = Open<CommuFriendListPage>();
        Assert.Equal(3, list.Count);
        Assert.Equal([1, 3, 2, 0, 0], Enumerable.Range(0, 5).Select(list.RowCell));
        Assert.Equal(["", "Bert", "Cleo"], Enumerable.Range(0, 3).Select(list.RowName));
        Snapshot("p20");

        Press(PadButtons.Up);                                                          // it wraps; the last place is empty
        Assert.Equal(4, list.Selected);
        Press(PadButtons.A);
        Assert.Null(list.Message);
        Press(PadButtons.Down);
        Press(PadButtons.Down);
        Assert.Equal(1, list.Selected);
        Press(PadButtons.A);
        Assert.Equal(0x37, list.Message);
        AnswerYes();
        Assert.Equal(2, list.Count);
        Assert.Equal("Cleo", list.RowName(1));
        Assert.Equal(WfcFriendType.None, WiFiGame.FriendEntry(_game, 1).Type);

        Press(PadButtons.B);
        var top = Open<CommuFriendMenuPage>();
        Assert.Equal(5, top.Focus);
        Press(PadButtons.B);
        for (int i = 0; i < 40 && top.Message is null; i++) Frame();
        Assert.Equal(0x10, top.Message);                                               // the list changed: it is saved
        for (int i = 0; i < 200 && _menu.CurrentPage is not CommuMenuTopPage; i++) Frame();
        Assert.IsType<CommuMenuTopPage>(_menu.CurrentPage);
    }

    [Fact]
    public void TheListTurnsPagesLessOneRow()
    {
        for (int i = 0; i < 12; i++) WiFiGame.FriendEntry(_game, i).SetProfileId(1000 + i);
        Open<CommuFriendMenuPage>();
        Press(PadButtons.A);
        var list = Open<CommuFriendListPage>();
        Press(PadButtons.Right);
        Assert.Equal((4, 3), (list.Selected, list.Top));                               // one row stays above
        Press(PadButtons.Right);
        Assert.Equal((8, 7), (list.Selected, list.Top));
        Press(PadButtons.Right);
        Assert.Equal((11, 7), (list.Selected, list.Top));
        Press(PadButtons.Right);
        Assert.Equal((0, 0), (list.Selected, list.Top));
    }
}

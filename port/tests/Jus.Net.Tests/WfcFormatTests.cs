using System.Text;
using Jus.Game.Net.Wfc;
using Jus.Net.Wfc;

namespace Jus.Net.Tests;

public class WfcFormatTests
{
    private const uint GameCode = 0x4A554A41;                                         // "AJUJ"

    [Fact]
    public void AccountDataKeepsTheOriginalLayout()
    {
        var user = new WfcUserData(new byte[WfcUserData.Size]);
        user.Create(GameCode);
        Assert.True(user.Changed);
        Assert.False(user.IsValid);                                                   // FUN_020699D4 sets the flag after the CRC
        user.ClearChanged();
        Assert.True(user.IsValid);
        Assert.False(user.HasAccount);
        Assert.Equal(WfcFriendType.LoginId, user.Local.Type);
        Assert.Equal(0UL, user.FriendCode);

        user.SetAccount(0x7ABCDEF0123, 0xCAFEBABE, 123456789);
        Assert.True(user.HasProfile);
        Assert.Equal((0x7ABCDEF0123UL, 0xCAFEBABEu, 123456789), (user.Account.UserId, user.Account.PlayerId, user.ProfileId));
        user.ClearChanged();
        Assert.True(user.IsValid);
        Assert.False(user.Changed);
        user.Data.Span[0x1C] ^= 1;
        Assert.False(user.IsValid);
    }

    [Fact]
    public void FriendCodesCheckTheirDigits()
    {
        ulong code = WfcUserData.MakeFriendCode(123456789, GameCode);
        Assert.True(code < 1_000_000_000_000);
        Assert.True(WfcUserData.IsFriendCode(code, GameCode));
        Assert.False(WfcUserData.IsFriendCode(code + 1, GameCode));
        Assert.False(WfcUserData.IsFriendCode(code, GameCode + 1));

        var user = new WfcUserData(new byte[WfcUserData.Size]);
        user.Create(GameCode);
        var f = new WfcFriendData(new byte[WfcFriendData.Size]);
        Assert.Equal((WfcFriendType.None, 0), (f.Type, f.ProfileIdFor(user)));
        f.SetFriendCode(code);
        Assert.Equal((WfcFriendType.FriendCode, code, 123456789), (f.Type, f.FriendCode, f.ProfileIdFor(user)));
        f.SetFriendCode(code + 1);
        Assert.Equal(0, f.ProfileIdFor(user));
        f.SetFrom(user);
        Assert.Equal((WfcFriendType.LoginId, -1), (f.Type, f.ProfileIdFor(user)));
        Assert.True(f.SameAs(user.Local));
        f.SetProfileId(7);
        Assert.False(f.IsMutual);
        f.SetProfileId(7, true);
        Assert.Equal((WfcFriendType.ProfileId, true, 7), (f.Type, f.IsMutual, f.ProfileIdFor(user)));
    }

    [Fact]
    public void TextEncodings()
    {
        byte[] all = [.. Enumerable.Range(0, 256).Select(i => (byte)i)];
        for (int n = 0; n < 5; n++)
        {
            string s = WfcText.Encode(all.AsSpan(n));
            Assert.DoesNotContain(s, c => c is '+' or '/' or '=');
            Assert.Equal(all[n..], WfcText.Decode(s));
        }
        Assert.Null(WfcText.Decode("a"));
        Assert.Equal("0000001", WfcText.Base32(1, 32));
        Assert.Equal("3vvvvvv", WfcText.Base32(uint.MaxValue, 32));
        Assert.Equal("4", WfcText.Field("/SCM/4/SCN/2/JUP/1", "SCM"));
        Assert.Null(WfcText.Field("/SCM/4", "JUP"));
        Assert.Null(WfcText.Field("", "SCM"));
    }

    [Fact]
    public void TextMessagesArriveInPieces()
    {
        var m = new SpyMessage("login", "").Add("challenge", "abc").Add("empty", "").Add("id", "1");
        Assert.Equal(@"\login\\challenge\abc\empty\\id\1\final\", Encoding.Latin1.GetString(m.ToBytes()));
        var text = new StringBuilder();
        string both = @"\lc\2\sesskey\5\uniquenick\\lt\x\final\" + @"\ka\\final\";
        var got = new List<SpyMessage>();
        foreach (char c in both)
        {
            text.Append(c);
            while (SpyMessage.Take(text) is { } t) got.Add(t);
        }
        Assert.Equal(["lc", "ka"], got.Select(g => g.Command));
        Assert.Equal(("2", 5, "", "x", null), (got[0].Value, got[0].Number("sesskey"), got[0]["uniquenick"], got[0]["lt"], got[0]["nothing"]));
    }

    [Fact]
    public void TheListCipherUndoesItself()
    {
        byte[] key = "VXabcd"u8.ToArray(), challenge = [1, 2, 3, 4, 5, 6, 7, 8], random = [9, 8, 7, 6, 5];
        byte[] clear = [.. Enumerable.Range(0, 1000).Select(i => (byte)(i * 7))], data = [.. clear];
        new ListCipher(key, challenge, random).Encrypt(data);
        Assert.NotEqual(clear, data);
        var d = new ListCipher(key, challenge, random);
        d.Decrypt(data.AsSpan(0, 333));                                               // it keeps its state between pieces
        d.Decrypt(data.AsSpan(333));
        Assert.Equal(clear, data);
    }

    [Fact]
    public void MatchMessagesBothWays()
    {
        var self = new Endpoint(0x01020304, 0xABCD);
        foreach (var (command, body) in new[]
        {
            (MatchCommand.Reservation, MatchMessage.Reservation(0, self)), (MatchCommand.Accept, MatchMessage.Accept(self, 77, 0x1122334455667788)),
            (MatchCommand.Deny, MatchMessage.Deny(DenyReason.Full)), (MatchCommand.TellAddress, MatchMessage.TellAddress(self)), (MatchCommand.Cancel, []),
        })
        {
            var m = new MatchMessage(command, 77, self, body);
            foreach (var r in new[] { MatchMessage.FromPost(m.ToPost())!, MatchMessage.FromText(m.ToText(), 77)! })
            {
                Assert.Equal((command, 77u), (r.Command, r.ProfileId));
                Assert.Equal(body, r.Body);
                Assert.True(r.IsOurs);
                if (command is MatchCommand.Reservation or MatchCommand.Accept) Assert.Equal(self, r.ReplyTo);
            }
        }
        Assert.Equal(0x1122334455667788UL, new MatchMessage(MatchCommand.Accept, 1, self, MatchMessage.Accept(self, 77, 0x1122334455667788)).Ticket);

        // a DS leaves the last word to its game, which sends something else or nothing
        Assert.False(new MatchMessage(MatchCommand.Reservation, 1, self, MatchMessage.Reservation(0, self)[..12]).IsOurs);
        Assert.False(new MatchMessage(MatchCommand.Accept, 1, self, [1, 0, 0, 0, 1, 0, 0, 0, 1, 2, 3, 4, 5, 0, 0, 0, 0, 0, 0, 0]).IsOurs);
    }

    [Fact]
    public void NoiseIsNoMessage()
    {
        var random = new Random(5);
        for (int i = 0; i < 20000; i++)
        {
            var b = new byte[random.Next(64)];
            random.NextBytes(b);
            if (i % 2 == 0 && b.Length > 20) { "SBCM\x03\0\0\0"u8.CopyTo(b); b[9] = (byte)(b.Length - 20); }
            if (MatchMessage.FromPost(b) is { } m) _ = (m.ReplyTo, m.Ticket, m.IsOurs, m.Reason, m.LocalAddress);
            if (MatchMessage.FromText("GPCM3vMAT" + Encoding.Latin1.GetString(b), 1) is { } t) _ = (t.ReplyTo, t.Ticket, t.IsOurs);
            WfcServer.ReadAnswer(b, b.Length > 1 ? (ushort)(b[0] << 8 | b[1]) : (ushort)0, out _);
            PlayerListQuery.Read(b, "key"u8.ToArray(), new byte[8]);
        }
    }

    [Fact]
    public void DnsAnswers()
    {
        byte[] p = [0x12, 0x34, 0x81, 0x80, 0, 1, 0, 2, 0, 0, 0, 0, 3, (byte)'n', (byte)'a', (byte)'s', 1, (byte)'x', 0, 0, 1, 0, 1,
            0xC0, 12, 0, 5, 0, 1, 0, 0, 0, 60, 0, 2, 0xC0, 12,                        // an alias first
            0xC0, 12, 0, 1, 0, 1, 0, 0, 0, 60, 0, 4, 5, 6, 7, 8];
        Assert.True(WfcServer.ReadAnswer(p, 0x1234, out uint a));
        Assert.Equal(0x05060708u, a);
        Assert.False(WfcServer.ReadAnswer(p, 0x1235, out _));
        Assert.True(WfcServer.ReadAnswer(p[..23], 0x1234, out a));
        Assert.Equal(0u, a);
    }

    [Fact]
    public void ServerSettings()
    {
        Assert.Equal((WfcServer.WiiLinkDns, null), (WfcServer.Parse("").Dns, WfcServer.Parse(null).Address));
        Assert.Equal(("1.2.3.4", null), (WfcServer.Parse("dns:1.2.3.4").Dns, WfcServer.Parse("dns:1.2.3.4").Address));
        Assert.Equal((null, "my.server"), (WfcServer.Parse(" my.server ").Dns, WfcServer.Parse(" my.server ").Address));
    }
}

using System.Security.Cryptography;
using System.Text;

namespace Jus.Net.Wfc;

/// <summary>The text encodings of the service.</summary>
internal static class WfcText
{
    /// <summary>DWC's Base64: '.', '-' and '*' for '+', '/' and '=' (FUN_0217563C).</summary>
    public static string Encode(ReadOnlySpan<byte> data) => Convert.ToBase64String(data).Replace('+', '.').Replace('/', '-').Replace('=', '*');

    /// <summary>FUN_02175528; null when it is not Base64.</summary>
    public static byte[]? Decode(string text)
    {
        var data = new byte[text.Length / 4 * 3 + 3];
        return Convert.TryFromBase64String(text.Replace('.', '+').Replace('-', '/').Replace('*', '='), data, out int n) ? data[..n] : null;
    }

    /// <summary>FUN_02069A8C: base 32 with a fixed number of digits.</summary>
    public static string Base32(ulong value, int bits)
    {
        Span<char> d = stackalloc char[(bits + 4) / 5];
        for (int i = d.Length - 1; i >= 0; i--, value >>= 5) d[i] = "0123456789abcdefghijklmnopqrstuv"[(int)(value & 31)];
        return new(d);
    }

    public static string Md5(string text) => Convert.ToHexStringLower(MD5.HashData(Encoding.Latin1.GetBytes(text)));

    public static string Random(int length) => RandomNumberGenerator.GetString("0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ", length);

    /// <summary>The value after "/key/" in a friend's status text (FUN_02175C68).</summary>
    public static string? Field(string text, string key)
    {
        var p = text.Split('/');
        for (int i = 1; i + 1 < p.Length; i += 2) if (p[i] == key) return p[i + 1];
        return null;
    }
}

/// <summary>GameSpy's text messages: <c>\command\value\key\value…\final\</c>.</summary>
internal sealed class SpyMessage(string command, string value)
{
    public const string End = @"\final\";

    private readonly List<(string Key, string Value)> _fields = [];

    public string Command { get; } = command;
    public string Value { get; } = value;

    public string? this[string key]
    {
        get
        {
            foreach (var f in _fields) if (f.Key == key) return f.Value;
            return null;
        }
    }

    public int Number(string key) => int.TryParse(this[key], out int n) ? n : 0;

    public SpyMessage Add(string key, string value)
    {
        _fields.Add((key, value));
        return this;
    }

    public byte[] ToBytes()
    {
        var s = new StringBuilder();
        void Put(string k, string v) => s.Append('\\').Append(k).Append('\\').Append(v.Replace("\\", ""));
        Put(Command, Value);
        foreach (var (k, v) in _fields) Put(k, v);
        return Encoding.Latin1.GetBytes(s.Append(End).ToString());
    }

    /// <summary>Take the next complete message off the front of <paramref name="text"/>.</summary>
    public static SpyMessage? Take(StringBuilder text)
    {
        string s = text.ToString();
        int end = s.IndexOf(End, StringComparison.Ordinal);
        if (end < 0) return null;
        text.Remove(0, end + End.Length);
        var p = s[..end].Split('\\');                                                 // "", command, value, key, value, …
        if (p.Length < 2) return new("", "");
        var m = new SpyMessage(p[1], p.Length > 2 ? p[2] : "");
        for (int i = 3; i < p.Length; i += 2) m.Add(p[i], i + 1 < p.Length ? p[i + 1] : "");
        return m;
    }
}

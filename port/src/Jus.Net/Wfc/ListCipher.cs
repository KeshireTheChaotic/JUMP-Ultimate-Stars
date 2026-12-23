namespace Jus.Net.Wfc;

/// <summary>
/// The stream cipher of the player list. It is Michael Paul Johnson's Sapphire II (public domain) with GameSpy's own way
/// of mixing the output; read from the game's decoder: step FUN_0217EF34, key setup FUN_0217EFD4 / FUN_0217F0A8, start of a
/// reply FUN_02180F50.
/// </summary>
internal sealed class ListCipher
{
    private readonly byte[] _cards = new byte[256];
    private byte _rotor, _ratchet, _avalanche, _lastPlain, _lastCipher;

    /// <param name="key">The game's key.</param>
    /// <param name="challenge">The 8 bytes this side sent.</param>
    /// <param name="answer">The bytes the server put before its reply.</param>
    public ListCipher(ReadOnlySpan<byte> key, ReadOnlySpan<byte> challenge, ReadOnlySpan<byte> answer)
    {
        Span<byte> k = stackalloc byte[8];
        challenge[..8].CopyTo(k);
        for (int i = 0; i < answer.Length; i++) k[key[i % key.Length] * i % 8] ^= (byte)(k[i % 8] ^ answer[i]);
        for (int i = 0; i < 256; i++) _cards[i] = (byte)i;
        byte sum = 0;
        int at = 0;
        for (int i = 255; i >= 0; i--)
        {
            int j = Pick(i, k, ref sum, ref at);
            (_cards[i], _cards[j]) = (_cards[j], _cards[i]);
        }
        _rotor = _cards[1];
        _ratchet = _cards[3];
        _avalanche = _cards[5];
        _lastPlain = _cards[7];
        _lastCipher = _cards[sum];
    }

    /// <summary>A number from 0 to <paramref name="limit"/>.</summary>
    private int Pick(int limit, ReadOnlySpan<byte> key, ref byte sum, ref int at)
    {
        if (limit == 0) return 0;
        int mask = 1;
        while (mask < limit) mask = mask << 1 | 1;
        for (int tries = 1; ; tries++)
        {
            sum = (byte)(_cards[sum] + key[at++]);
            if (at >= key.Length)
            {
                at = 0;
                sum += (byte)key.Length;
            }
            int n = mask & sum;
            if (tries > 11) n %= limit;
            if (n <= limit) return n;
        }
    }

    public void Decrypt(Span<byte> data)
    {
        foreach (ref byte b in data)
        {
            byte plain = (byte)(b ^ Next());
            _lastPlain = plain;
            _lastCipher = b;
            b = plain;
        }
    }

    public void Encrypt(Span<byte> data)
    {
        foreach (ref byte b in data)
        {
            byte cipher = (byte)(b ^ Next());
            _lastPlain = b;
            _lastCipher = cipher;
            b = cipher;
        }
    }

    private byte Next()
    {
        var c = _cards;
        _ratchet += c[_rotor++];
        byte t = c[_lastCipher];
        c[_lastCipher] = c[_ratchet];
        c[_ratchet] = c[_lastPlain];
        c[_lastPlain] = c[_rotor];
        c[_rotor] = t;
        _avalanche += c[t];
        return (byte)(c[(byte)(c[_avalanche] + c[_rotor])] ^ c[c[(byte)(c[_ratchet] + c[_lastPlain] + c[_lastCipher])]]);
    }
}

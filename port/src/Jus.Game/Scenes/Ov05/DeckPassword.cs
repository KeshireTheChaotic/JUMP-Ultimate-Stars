using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// Deck passwords: a player record's first 0x40 bytes and a deck record's first 0x40 bytes as 0x80 glyphs of the
/// alphabet ov12 0x021D4324 (16 × char* to 16 glyphs; a byte b is glyph b &amp; 0xF of row b &gt;&gt; 4; exported as
/// <see cref="JusTables.PasswordAlphabet"/> and installed in <see cref="Alphabet"/> by <see cref="JusGame"/>).
/// - <see cref="Encode"/> = ov01 FUN_0215F1FC (DeckSelect): copy the 0x80 bytes, XOR byte i with the low byte of
///   draw i of an MT19937 seeded with 0x56A9EF13 (FUN_02030E88 / FUN_02031070), seed a second generator with the sum
///   of the XORed bytes, fill a[i] = draw % 0x80 (FUN_0200D338) for i = 0..0xFF, swap bytes a[2k] and a[2k+1] for
///   k ascending, then write each byte's glyph and a 0 byte.
/// - <see cref="Check"/> = ov05 FUN_02161D6C (Input mode 4, called from 0x02160D30).
/// </summary>
public static class DeckPassword
{
    /// <summary>ov12 FUN_021BDD90: the password length in glyphs.</summary>
    public const int Length = 0x80;
    private const uint XorSeed = 0x56A9EF13;

    /// <summary>ov12 0x021D4324 (16 rows of 32 bytes), from <see cref="JusTables.PasswordAlphabet"/>.</summary>
    public static byte[][]? Alphabet { get; set; }

    private static byte[][] Rows => Alphabet ?? throw new InvalidOperationException(
        "password alphabet (ov12 0x021D4324) not loaded: re-run `jus extract`");

    /// <summary>ov01 FUN_0215F1FC: 0x80 payload bytes (player record +0..+0x40, deck record +0..+0x40) → 0x80
    /// glyphs (0x100 bytes; the original also writes a terminating 0 byte after them).</summary>
    public static byte[] Encode(ReadOnlySpan<byte> data)
    {
        if (data.Length != Length) throw new ArgumentException("password payload must be 0x80 bytes");
        var b = data.ToArray();
        var mt = new Mt19937(XorSeed);
        for (int i = 0; i < Length; i++) b[i] ^= (byte)mt.Next();
        int sum = 0;
        for (int i = 0; i < Length; i++) sum += b[i];
        var rng = new Mt19937((uint)sum);
        var a = new int[0x100];
        for (int i = 0; i < 0x100; i++) a[i] = (int)(rng.Next() % Length);
        for (int i = 0; i < 0x100; i += 2) (b[a[i]], b[a[i + 1]]) = (b[a[i + 1]], b[a[i]]);
        var text = new byte[2 * Length];
        for (int i = 0; i < Length; i++) Rows[b[i] >> 4].AsSpan((b[i] & 0xF) * 2, 2).CopyTo(text.AsSpan(2 * i));
        return text;
    }

    /// <summary>The glyph replacements of FUN_02161D6C's first loop (each glyph is read and written big-endian).</summary>
    private static ushort Normalize(ushort c) => c switch
    {
        0x8377 => 0x82D6,
        0x8378 => 0x82D7,
        0x8379 => 0x82D8,
        0x8268 or 0x828C => 0x8250,
        0x817E => 0x8277,
        0x819D => 0x8197,
        0x838A => 0x82E8,
        0x8143 or 0x8144 => 0x8141,
        0x817C => 0x815B,
        0x8183 or 0x8169 => 0x82AD,
        0x815E => 0x836D,
        _ => c,
    };

    /// <summary>The steps of FUN_02161D6C up to the payload: <paramref name="text"/> is a 0-terminated glyph string
    /// (strlen FUN_02074294 = bytes / 2) that must hold exactly 0x80 glyphs. They are replaced in place
    /// (<see cref="Normalize"/>; the original writes them back into the caller's buffer), looked up row by row in the
    /// alphabet (byte = row · 0x10 + column), unshuffled (a[0xFF − i] = draw i % 0x80 of an MT19937 seeded with the
    /// byte sum, then bytes a[2k] / a[2k+1] swapped for k ascending) and XORed with the 0x56A9EF13 stream.
    /// Returns null for a wrong length or when the first glyph is not in the alphabet. A later glyph that is not in
    /// the alphabet is skipped by the original without failing (the found flag is never cleared), which leaves the
    /// last payload bytes as uninitialised stack: <paramref name="undefined"/> is set then.</summary>
    public static byte[]? Unpack(Span<byte> text, out bool undefined)
    {
        undefined = false;
        int len = 0;
        while (len < text.Length && text[len] != 0) len++;
        if (len >> 1 != Length) return null;                                  // FUN_02074294 != FUN_021BDD90
        for (int i = 0; i < Length; i++)
            BinaryPrimitives.WriteUInt16BigEndian(text[(2 * i)..], Normalize(BinaryPrimitives.ReadUInt16BigEndian(text[(2 * i)..])));
        var b = new byte[Length];
        int n = 0;
        bool found = false;
        for (int i = 0; i < Length; i++)
        {
            bool hit = false;
            for (int r = 0; r < 0x10 && !hit; r++)
                for (int c = 0; c < 0x10; c++)
                    if (Rows[r][2 * c] == text[2 * i] && Rows[r][2 * c + 1] == text[2 * i + 1])
                    {
                        b[n++] = (byte)(c + r * 0x10);
                        hit = found = true;
                        break;
                    }
            if (!found) return null;
        }
        if (n != Length) { undefined = true; return null; }
        int sum = 0;
        for (int i = 0; i < Length; i++) sum += b[i];
        var rng = new Mt19937((uint)sum);
        var a = new int[0x100];
        for (int i = 0; i < 0x100; i++) a[0xFF - i] = (int)(rng.Next() % Length);
        for (int i = 0; i < 0x100; i += 2) (b[a[i]], b[a[i + 1]]) = (b[a[i + 1]], b[a[i]]);
        var mt = new Mt19937(XorSeed);
        for (int i = 0; i < Length; i++) b[i] ^= (byte)mt.Next();
        return b;
    }

    /// <summary>
    /// FUN_02161D6C(player 0x02172374, deck 0x021723C0, text): <see cref="Unpack"/>, then the player record gets
    /// payload +0..+0x34, +0x34, +0x35, +0x37..+0x40 and +0x36 = 6; the deck record gets payload +0x40..+0x80 at +0.
    /// The rest of both buffers (player +0x40..+0x4C, deck +0x40..+0x5C) is ov05 .bss that nothing writes, so it
    /// stays 0 (the deck store below writes its name field back unchanged).
    /// Checks: LocationData_Create (bin/location.bin; FUN_02075670 = its first u32) &gt; player +0x35; u16 +0x38 and
    /// +0x3A below 9999 and +0x38 ≥ +0x3A; player +0x34 &lt; 0x51. Then ComicDeckCreate(1, 1), FUN_020769CC (load
    /// the deck), FUN_0207879C &amp; 0x1F == 0 and FUN_02078814 → FUN_02076BBC stores the page back into the deck
    /// buffer. True when both checks pass. On a skipped glyph the original continues with uninitialised stack: the
    /// game is halted (<see cref="JusGame.Halt"/>).
    /// </summary>
    public static bool Check(JusGame game, Span<byte> text, out byte[] player, out byte[] deck)
    {
        player = new byte[PlayerRecordWork.Size];
        deck = new byte[ComicDeck.RecordSize];
        var b = Unpack(text, out bool undefined);
        if (undefined) { game.Halt("Input: password glyph outside the alphabet after the first (FUN_02161D6C reads uninitialised stack)"); return false; }
        if (b is null) return false;
        b.AsSpan(0, 0x36).CopyTo(player);
        player[0x36] = 6;
        b.AsSpan(0x37, 9).CopyTo(player.AsSpan(0x37));
        b.AsSpan(0x40, 0x40).CopyTo(deck);
        var location = new ResourceManager(game.Platform.Assets).Read("bin/location.bin");
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(location);
        int wins = BinaryPrimitives.ReadUInt16LittleEndian(player.AsSpan(0x38));
        int losses = BinaryPrimitives.ReadUInt16LittleEndian(player.AsSpan(0x3A));
        bool playerOk = player[0x35] < count && wins < 9999 && losses < 9999 && wins >= losses && player[0x34] < 0x51;
        var page = new ComicDeck(KomaTable.Load(game.Platform.Assets), KomaShapes.Load(game.Platform.Assets));
        page.Load(deck);                                                       // FUN_020769CC
        bool deckOk = (page.Validity() & 0x1F) == 0 && page.CheckRecord(deck); // FUN_0207879C, FUN_02078814
        if (deckOk) page.Store(deck);                                         // FUN_02076BBC
        return playerOk && deckOk;
    }

    /// <summary>
    /// 0x02160D30 after a passing <see cref="Check"/>: FUN_02072090 marks save +0x2BD4 (0x11F8), +0xAB5 (1) and +0x1CFC
    /// (0xED8) dirty and appends with FUN_020723CC(save +0x2BD4, 0x32, &amp;save +0xAB5, save +0x1CFC): −1 when 0x32
    /// imported decks exist, else count + 1, the deck cleared (FUN_02078AA0) and named with the default name
    /// 0x02092454 (FUN_02078B08), the player record cleared, 0x020B02AC = 1. Then FUN_02072050 / FUN_02072070 mark the
    /// slot's records dirty and the scene copies the two buffers over them (0x4C and 0x5C bytes).
    /// Returns the slot, or −1.
    /// </summary>
    public static int Store(JusGame game, ReadOnlySpan<byte> player, ReadOnlySpan<byte> deck)
    {
        var save = game.Globals.Save;
        var image = save.Image.Data;
        save.Dirty.Add((0x2BD4, 0x11F8));
        save.Dirty.Add((0xAB5, 1));
        save.Dirty.Add((0x1CFC, 0xED8));
        int n = image[0xAB5];
        if (n >= 0x32) return -1;
        image[0xAB5] = (byte)(n + 1);
        var rec = image.AsSpan(0x2BD4 + n * 0x5C, 0x5C);
        ComicDeck.ClearRecord(rec);
        var name = rec.Slice(0x40, ComicDeck.NameSize);
        name.Clear();
        if (game.Tables is { } t)
        {
            var d = ShiftJis.Encode(t.DefaultDeckName);
            d.AsSpan(0, Math.Min(d.Length, name.Length)).CopyTo(name);
        }
        image.AsSpan(0x1CFC + n * 0x4C, 0x4C).Clear();
        save.AutoSaveRequested = true;
        save.Dirty.Add((0x1CFC + n * 0x4C, 0x4C));                            // FUN_02072050
        player[..0x4C].CopyTo(image.AsSpan(0x1CFC + n * 0x4C, 0x4C));
        save.Dirty.Add((0x2BD4 + n * 0x5C, 0x5C));                            // FUN_02072070
        deck[..0x5C].CopyTo(rec);
        return n;
    }
}

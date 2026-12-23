using Jus.Game.Assets;
using Jus.Game.Net.Wfc;

namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// The decks of other players in the save: the count at +0xAB5, their owners' records at +0x1CFC (0x4C bytes each) and the
/// decks at +0x2BD4 (0x5C bytes each), at most 50. A record is a name (0x14 bytes), a comment (+0x14, 0x20 bytes), +0x36 where
/// it came from, +0x3C the player's id and +0x40 the friend data.
/// </summary>
public static class ReceivedDecks
{
    public const int Limit = 0x32;
    private const int CountAt = 0xAB5, RecordsAt = 0x1CFC, DecksAt = 0x2BD4, RecordSize = 0x4C, DeckSize = 0x5C;

    /// <summary>FUN_020720D8.</summary>
    public static int Count(JusGame game) => game.Globals.Save.Image.Data[CountAt];

    /// <summary>FUN_02072050; it marks the record as changed.</summary>
    public static Span<byte> Record(JusGame game, int i) => Changed(game, RecordsAt + i * RecordSize, RecordSize);

    /// <summary>FUN_02072070; it marks the deck as changed.</summary>
    public static Span<byte> Deck(JusGame game, int i) => Changed(game, DecksAt + i * DeckSize, DeckSize);

    private static Span<byte> Changed(JusGame game, int at, int size)
    {
        game.Globals.Save.Dirty.Add((at, size));
        return game.Globals.Save.Image.Data.AsSpan(at, size);
    }

    /// <summary>FUN_020725BC: the same player, by name and id.</summary>
    public static bool IsSamePlayer(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) =>
        a[..0x14].SequenceEqual(b[..0x14]) && a.Slice(0x3C, 4).SequenceEqual(b.Slice(0x3C, 4));

    /// <summary>FUN_02072134: the entry of the player with this record, or -1.</summary>
    public static int Find(JusGame game, ReadOnlySpan<byte> record)
    {
        var save = game.Globals.Save.Image.Data;
        for (int i = 0; i < save[CountAt]; i++)
            if (IsSamePlayer(record, save.AsSpan(RecordsAt + i * RecordSize, RecordSize))) return i;
        return -1;
    }

    /// <summary>FUN_02072090 with FUN_020723CC: a new entry with an empty deck of the default name (0x02092454), or -1 when the
    /// list is full.</summary>
    public static int Add(JusGame game)
    {
        var save = game.Globals.Save;
        var image = save.Image.Data;
        save.Dirty.Add((DecksAt, Limit * DeckSize));
        save.Dirty.Add((CountAt, 1));
        save.Dirty.Add((RecordsAt, Limit * RecordSize));
        int n = image[CountAt];
        if (n >= Limit) return -1;
        image[CountAt] = (byte)(n + 1);
        Empty(game, n);
        save.AutoSaveRequested = true;                                                 // 0x020B02AC
        return n;
    }

    /// <summary>FUN_020720E4 with FUN_020724C4: take entry <paramref name="i"/> out; the ones after it move up.</summary>
    public static void Remove(JusGame game, int i)
    {
        var save = game.Globals.Save;
        var image = save.Image.Data;
        int n = image[CountAt];
        if (n is > 0 and <= Limit)
        {
            image[CountAt] = (byte)--n;
            for (int k = i; k < n; k++)
            {
                image.AsSpan(DecksAt + (k + 1) * DeckSize, DeckSize).CopyTo(image.AsSpan(DecksAt + k * DeckSize));
                image.AsSpan(RecordsAt + (k + 1) * RecordSize, RecordSize).CopyTo(image.AsSpan(RecordsAt + k * RecordSize));
            }
            Empty(game, n);
            save.AutoSaveRequested = true;                                             // 0x020B02AC
        }
        save.Dirty.Add((DecksAt, Limit * DeckSize));
        save.Dirty.Add((CountAt, 1));
        save.Dirty.Add((RecordsAt, Limit * RecordSize));
    }

    /// <summary>An empty deck of the default name (0x02092454) without an owner.</summary>
    private static void Empty(JusGame game, int i)
    {
        var image = game.Globals.Save.Image.Data;
        var deck = image.AsSpan(DecksAt + i * DeckSize, DeckSize);
        ComicDeck.ClearRecord(deck);                                                   // FUN_02078AA0
        var name = deck.Slice(0x40, ComicDeck.NameSize);                               // FUN_02078B08
        name.Clear();
        if (game.Tables is { } t)
        {
            var d = ShiftJis.Encode(t.DefaultDeckName);
            d.AsSpan(0, Math.Min(d.Length, name.Length)).CopyTo(name);
        }
        image.AsSpan(RecordsAt + i * RecordSize, RecordSize).Clear();
    }

    /// <summary>0x02151888: put a received record and deck into entry <paramref name="i"/>. When it held the same player and
    /// the new record has no friend data, the old friend data and comment stay.</summary>
    public static void Store(JusGame game, int i, ReadOnlySpan<byte> record, ReadOnlySpan<byte> deck, byte source)
    {
        var to = Deck(game, i);
        var entry = Record(game, i);
        byte[]? friend = null, comment = null;
        bool known = BitConverter.ToInt32(entry[0x3C..]) != 0 && IsSamePlayer(entry, record);   // FUN_020725AC, FUN_020725BC
        if (known && new WfcFriendData(record.Slice(0x40, WfcFriendData.Size).ToArray()).Type == WfcFriendType.None)   // 0x021A2254
            (friend, comment) = (entry.Slice(0x40, WfcFriendData.Size).ToArray(), entry.Slice(0x14, 0x20).ToArray());
        deck[..DeckSize].CopyTo(to);
        record[..RecordSize].CopyTo(entry);
        friend?.CopyTo(entry[0x40..]);
        comment?.CopyTo(entry[0x14..]);                                                // FUN_0207260C
        if (entry[0x36] == source) return;                                             // FUN_0207267C
        entry[0x36] = source;
        game.Globals.Save.AutoSaveRequested = true;
    }

    /// <summary>What every receiver does: the player's old entry, or a new one. -1 = the list is full.</summary>
    public static int Receive(JusGame game, ReadOnlySpan<byte> record, ReadOnlySpan<byte> deck, byte source)
    {
        int i = Find(game, record);
        if (i < 0) i = Add(game);
        if (i >= 0) Store(game, i, record, deck, source);
        return i;
    }
}

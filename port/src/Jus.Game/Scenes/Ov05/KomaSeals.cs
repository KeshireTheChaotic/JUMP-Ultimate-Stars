namespace Jus.Game.Scenes.Ov05;

/// <summary>Port-only L and R combinations. FUN_02076E38 makes a koma id unique within a page, so a
/// seal follows its koma through a move. The three cartridge seals in +0xF are independent.</summary>
public sealed class KomaSeals
{
    public static ReadOnlySpan<PadButtons> Faces => [PadButtons.A, PadButtons.B, PadButtons.X, PadButtons.Y];
    public const int Columns = 4, Count = 2 * Columns;
    public static PadButtons Shoulder(int slot) => slot < Columns ? PadButtons.L : PadButtons.R;
    public static PadButtons Face(int slot) => Faces[slot % Columns];
    public static int Slot(PadButtons chord)
    {
        int face = Faces.IndexOf(chord & ~(PadButtons.L | PadButtons.R));
        return face < 0 ? -1 : face + ((chord & PadButtons.R) != 0 ? Columns : 0);
    }

    private readonly int[] _ids = new int[Count];
    public KomaSeals() => Clear();
    public int Revision { get; private set; }
    public bool HasRow(PadButtons key) => _ids.AsSpan(key == PadButtons.L ? 0 : Columns, Columns).IndexOfAnyExcept(-1) >= 0;
    public int this[int face] => _ids[face];
    public bool Any => _ids.AsSpan().IndexOfAnyExcept(-1) >= 0;
    public int FaceOf(DeckNode node) => Array.IndexOf(_ids, (int)node.Koma.Id);
    internal void Clear()
    {
        if (Any) Revision++;
        Array.Fill(_ids, -1);
    }

    // Repeating an assignment removes it. Moving a seal or changing its button takes one placement.
    public bool Place(int face, DeckNode? node)
    {
        if (node is not { Kind: 0 or 1 } || (uint)face >= _ids.Length) return false;
        int previous = FaceOf(node);
        if (previous >= 0) _ids[previous] = -1;
        _ids[face] = previous == face ? -1 : node.Koma.Id;
        Revision++;
        return true;
    }
}

/// <summary>Companion to DeckSaveData. The first 16 records identify the layout (including the
/// original seals), so replacing a .sav cannot direct a shortcut at a different deck. Names can change.
/// Test battles use a private in-memory copy until the player chooses Save in DeckMake.</summary>
public sealed class KomaSealBook
{
    public sealed record Entry(string Layout, int[] Ids);
    public const int Temporary = -1;
    private Entry? _test;
    private readonly Entry?[] _saved = new Entry?[DeckSaveData.MaxDecks];
    public IReadOnlyList<Entry?> Saved => _saved;
    public bool Dirty { get; private set; }
    public void MarkSaved() => Dirty = false;

    internal void Erase()
    {
        _test = null;
        Dirty |= _saved.Any(e => e is not null);
        Array.Clear(_saved);
    }

    public void Load(Entry?[] entries)
    {
        Array.Clear(_saved);
        for (int i = 0; i < Math.Min(entries.Length, _saved.Length); i++)
            if (entries[i] is { Layout.Length: 128, Ids.Length: KomaSeals.Count } entry) _saved[i] = entry;
        Dirty = false;
    }

    private static string Layout(ReadOnlySpan<byte> record) => Convert.ToHexString(record[..(ComicDeck.MaxNodes * 4)]);

    public void Restore(int slot, ReadOnlySpan<byte> record, KomaSeals seals, IEnumerable<DeckNode> nodes)
    {
        seals.Clear();
        var entry = slot == Temporary ? _test : _saved.ElementAtOrDefault(slot);
        if (entry is null || record.Length < ComicDeck.RecordSize || entry.Layout != Layout(record)) return;
        foreach (var node in nodes)
        {
            int face = Array.IndexOf(entry.Ids, (int)node.Koma.Id);
            if (face >= 0) seals.Place(face, node);
        }
    }

    public void Store(int slot, ReadOnlySpan<byte> record, ComicDeck deck)
    {
        var ids = new int[KomaSeals.Count];
        Array.Fill(ids, -1);
        foreach (var node in deck.Placed)
        {
            int face = deck.Seals.FaceOf(node);
            if (face >= 0) ids[face] = node.Koma.Id;
        }
        Entry? entry = ids.Any(id => id >= 0) ? new(Layout(record), ids) : null;
        if (slot == Temporary) _test = entry;
        else if (entry is not null || _saved[slot] is not null)
        {
            _saved[slot] = entry;
            Dirty = true;
        }
    }

    // Mirror DeckSelect's copy, swap and compact operations, including identical decks with different bindings.
    public void Copy(int from, int to)
    {
        Dirty |= _saved[from] != _saved[to];
        _saved[to] = _saved[from];
    }

    public void Swap(int a, int b)
    {
        Dirty |= _saved[a] != _saved[b];
        (_saved[a], _saved[b]) = (_saved[b], _saved[a]);
    }

    public void Delete(int slot, int count)
    {
        for (int i = slot; i < count - 1; i++) Copy(i + 1, i);
        Dirty |= _saved[count - 1] is not null;
        _saved[count - 1] = null;
    }
}

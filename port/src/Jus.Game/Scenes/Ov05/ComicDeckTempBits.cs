namespace Jus.Game.Scenes.Ov05;

/// <summary>
/// ComicDeck mode 2 (ComicDeck::ComicDeckCreate 0x02075FBC with mode 2, used by DeckMakeTutorial_Add 0x02161184):
/// the 0xE8-byte block allocated and zeroed at ComicDeck +0x60 in place of the save's koma bits. +0 is the set of
/// koma the list shows (filter 0x0214D594: bit id of word id &gt;&gt; 5), +0x74 the "new" bits (row glyph 0x8752 in
/// FUN_02151888, cleared by the press handler FUN_021516B4).
/// </summary>
public sealed class ComicDeckTempBits
{
    private readonly uint[] _owned = new uint[0x74 / 4], _new = new uint[0x74 / 4];

    /// <summary>FUN_0214E598(id) (only when the ComicDeck mode +0x18E4 is 2): sets bit id at +0x60 and at +0x60 +0x74.</summary>
    public void Add(int id)
    {
        _owned[id >> 5] |= 1u << (id & 31);
        _new[id >> 5] |= 1u << (id & 31);
    }

    /// <summary>0x0214D594: bit id of the block's first 0x74 bytes.</summary>
    public bool Owned(int id) => (_owned[id >> 5] & (1u << (id & 31))) != 0;

    /// <summary>FUN_02151888 (mode 2): bit id at +0x74.</summary>
    public bool IsNew(int id) => (_new[id >> 5] & (1u << (id & 31))) != 0;

    /// <summary>FUN_021516B4 (mode 2): clears bit id at +0x74.</summary>
    public void ClearNew(int id) => _new[id >> 5] &= ~(1u << (id & 31));
}

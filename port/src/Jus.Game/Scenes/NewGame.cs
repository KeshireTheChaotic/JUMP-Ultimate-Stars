using Jus.Game.Assets;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes;

/// <summary>The save data of a new game and what Option's "erase data" clears (main module, 0x02070518…0x02071DAC).</summary>
public static class NewGame
{
    /// <summary>The own player record: save +0xAB8 (FUN_02071F08 = 0x020B0D70).</summary>
    private const int OwnRecord = 0xAB8;
    /// <summary>What FUN_02071DAC copies from the console into it: the owner's name (FUN_0205542C, 0x14 bytes) and, at
    /// +0x3C, four bytes of the MAC address (FUN_020554A8, 0x020B0DAC).</summary>
    private const int NameSize = 0x14, ConsoleIdAt = OwnRecord + 0x3C, ConsoleIdSize = 4;
    private const int SetUp = 2;                                                       // progress flag: FUN_02070518 has run

    /// <summary>FUN_02070D64: every value of the save as a new game has it. FUN_0206DF9C runs it at boot before RecordLoad,
    /// so this is also what stays when the backup memory holds no save. Left out: the backup chip's identification at
    /// its end (FUN_02051FA0, FUN_02062260(0x1001)), which is hardware.</summary>
    public static void ResetSave(JusGame game)
    {
        var save = game.Globals.Save;
        var image = save.Image.Data;
        Array.Clear(image);                                                            // FUN_020517FC(0x020B02B8, 0, 0x7558)
        save.ProgressFlags = 0;
        save.PlayFrames = 0;
        save.Dirty.Add((0, SaveImage.Size));                                           // FUN_02073114(0, 0x7558)
        byte[] name = game.Tables is { } t ? ShiftJis.Encode(t.DefaultDeckName) : [];  // 0x02092454
        for (int i = 0; i < DeckSaveData.MaxDecks; i++) EmptyDeck(DeckSaveData.Deck(image, i), name);
        for (int i = 0; i < ReceivedDecks.Limit; i++) EmptyDeck(ReceivedDecks.Deck(game, i), name);   // FUN_02072070
        image[OwnRecord + 0x35] = 0x2F;                                                // FUN_0207265C(0x020B0D70, 0x2F, 0)
        image[0x8DC] = 0x7F;                                                           // FUN_02071EA8: music volume
        image[0x8DD] = 0x7F;                                                           // FUN_02071ED8: effect volume
        save.SetBits(0, 0x8E4);                                                        // FUN_02071240(0)
        save.SetBits(0xD, 0x9DC, 0x9E4);                                               // FUN_020712C8(0xD)
        save.SetBits(0, 0x9EC, 0x9F8);                                                 // FUN_020718FC(0)
        save.AutoSaveRequested = false;                                                // 0x020B02AC
    }

    /// <summary>The name part of FUN_02071DAC: all 0x14 bytes of the own record's name become the owner's name (UTF-16, up to
    /// 10 characters, no terminator when it is full). Like the original it does not ask for an autosave; the next one takes
    /// it along. Characters the console's settings cannot hold (control characters, surrogates) are left out. Nothing
    /// changes when no name is set.</summary>
    public static void SetOwnerName(Span<byte> image, string? name)
    {
        var chars = (name ?? "").Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).Take(NameSize / 2).ToArray();
        if (chars.All(char.IsWhiteSpace)) return;
        var target = image.Slice(OwnRecord, NameSize);
        target.Clear();
        System.Text.Encoding.Unicode.GetBytes(chars, target);
    }

    /// <summary>FUN_02078AA0, then FUN_02078B08 with the default name.</summary>
    private static void EmptyDeck(Span<byte> deck, ReadOnlySpan<byte> name)
    {
        ComicDeck.ClearRecord(deck);
        name[..Math.Min(name.Length, ComicDeck.NameSize)].CopyTo(deck.Slice(0x40, ComicDeck.NameSize));
    }

    /// <summary>FUN_02070518, on leaving the title with "start": the first koma, their series and the starter deck. The
    /// numbers are immediates of that function. False when it has run before (progress flag 2).</summary>
    public static bool Start(JusGame game)
    {
        var save = game.Globals.Save;
        if ((save.ProgressFlags & SetUp) != 0) return false;
        save.SetProgressFlags(SetUp, true);                                            // FUN_0207120C(2, 1)
        foreach (int koma in (ReadOnlySpan<int>)[0x1C2, 0x1C3, 0x1F1, 0x1F4, 0x334, 0x337, 0x5F, 0x2E2])
            save.SetBits(koma, 0x8F4, 0x968);                                          // FUN_02071360: owned, new
        foreach (int series in (ReadOnlySpan<int>)[0x17, 0x18, 0x29, 6, 0x24])
            save.SetBits(series, 0x8E4);                                               // FUN_02071240
        var image = save.Image.Data;
        if (DeckSaveData.DeckCount(image) == 0)                                        // FUN_02071F54
        {
            byte[] name = game.Tables is { } t ? ShiftJis.Encode(t.DefaultDeckName) : [];
            int index = DeckSaveData.AppendDeck(image, name, save.Dirty);              // FUN_02071F20
            save.AutoSaveRequested = true;
            if (BattleSetup.ReadDeck(game, 1, 0) is { } starter)                       // FUN_02070A28(buffer, 1, 0)
                starter.CopyTo(DeckSaveData.Deck(image, index));                       // FUN_02071F60
            save.Dirty.Add((DeckSaveData.DecksOffset, DeckSaveData.DirtySize));
        }
        return true;
    }

    /// <summary>Option's exit codes 1–5 (jus_Scene34_Exit 0x0206FCB8). An autosave follows each.</summary>
    public static void Erase(JusGame game, int code)
    {
        var save = game.Globals.Save;
        switch (code)
        {
            case 1:                                                                    // FUN_02070E98
                Clear(save, 0x70F0, 0x2AC);
                break;
            case 2:                                                                    // FUN_02070E4C
                Clear(save, 0x3E60, 0x3290);
                save.ProgressFlags &= 0xFFF00FFF;
                save.Dirty.Add((SaveImage.ProgressFlagsOffset, 4));
                break;
            case 3:                                                                    // FUN_02070EC4
                Clear(save, 0x8E0, 2);
                Clear(save, 0x8E2, 2);
                break;
            case 4:                                                                    // FUN_02070EF4
                Clear(save, 0x739C, 3);
                Clear(save, 0x73A0, 6);
                break;
            case 5:                                                                    // FUN_02070E34
                // FUN_02071DAC then takes the name and the console id from the console again. Without a name in the port's
                // settings, and always for the id, the save is the only place that has them, so they are kept.
                var name = save.Image.Data.AsSpan(OwnRecord, NameSize).ToArray();
                var id = save.Image.Data.AsSpan(ConsoleIdAt, ConsoleIdSize).ToArray();
                ResetSave(game);
                game.LocalPlay.SealBook.Erase();
                name.CopyTo(save.Image.Data, OwnRecord);
                id.CopyTo(save.Image.Data, ConsoleIdAt);
                game.ApplyConsoleSettings();
                break;
            default: return;
        }
        save.AutoSaveRequested = true;
    }

    private static void Clear(SaveWork save, int offset, int size)
    {
        save.Image.Data.AsSpan(offset, size).Clear();
        save.Dirty.Add((offset, size));
    }
}

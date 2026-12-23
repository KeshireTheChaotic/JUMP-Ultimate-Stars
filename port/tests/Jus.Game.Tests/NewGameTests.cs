using Jus.Game;
using Jus.Game.Assets;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>The save of a new game (FUN_02070D64, FUN_02070518) and Option's "erase data" (0x0206FCB8).</summary>
public sealed class NewGameTests
{
    private static readonly byte[] Name = ShiftJis.Encode("デッキ");

    private static byte[] Erased()
    {
        var b = new byte[0x10000];
        Array.Fill(b, (byte)0xFF);
        return b;
    }

    private static JusGame Boot(byte[] backup, string? name = null)
    {
        var game = new JusGame(new FakePlatformWithSave(new BytesSave(backup)) { OwnerName = name }, new TestExternals());
        game.Start();
        return game;
    }

    private static void AssertEmpty(ReadOnlySpan<byte> deck)
    {
        for (int i = 0; i < 16; i++) Assert.Equal(-1, BitConverter.ToInt16(deck[(i * 4)..]));
        Assert.True(deck.Slice(0x40, Name.Length).SequenceEqual(Name));
        Assert.Equal(-1, deck[(0x40 + Name.Length)..].IndexOfAnyExcept((byte)0));
    }

    [Fact]
    public void WithoutASaveTheGameStartsWithTheDefaults()
    {
        var game = Boot(Erased());
        var save = game.Globals.Save;
        var image = save.Image.Data;
        Assert.Equal(SaveLoadResult.NoData, save.LoadResult);
        Assert.Equal(0x7F, image[0x8DC]);                                  // music and effects at full volume
        Assert.Equal(0x7F, image[0x8DD]);
        Assert.Equal(0x2F, image[0xAB8 + 0x35]);
        Assert.Equal(1u, BitConverter.ToUInt32(image, 0x8E4));
        Assert.Equal(1u << 0xD, BitConverter.ToUInt32(image, 0x9DC));
        Assert.Equal(1u << 0xD, BitConverter.ToUInt32(image, 0x9E4));
        Assert.Equal(1u, BitConverter.ToUInt32(image, 0x9EC));
        Assert.Equal(1u, BitConverter.ToUInt32(image, 0x9F8));
        Assert.Equal(0u, save.ProgressFlags);
        Assert.False(save.AutoSaveRequested);
        Assert.Equal(0, DeckSaveData.DeckCount(image));
        for (int i = 0; i < 0x32; i++)
        {
            AssertEmpty(image.AsSpan(0xB04 + i * 0x5C, 0x5C));
            AssertEmpty(image.AsSpan(0x2BD4 + i * 0x5C, 0x5C));
        }
        Assert.Equal(1, game.Globals.Battle.Raw[0x20]);                    // no own deck: the built-in ones
    }

    [Fact]
    public void ASaveReplacesEveryDefault()
    {
        var expected = new SaveImage();
        expected.Load(new BytesSave(SaveTests.RealSave()));
        var game = Boot(SaveTests.RealSave());
        Assert.Equal(expected.Data, game.Globals.Save.Image.Data);
        Assert.Equal(DeckSaveData.DeckCount(expected.Data) == 0 ? 1 : 0, game.Globals.Battle.Raw[0x20]);
    }

    /// <summary>FUN_02071DAC: the owner's name from the settings, 10 UTF-16 characters at record +0.</summary>
    [Theory]
    [InlineData("Luffy", "Luffy")]
    [InlineData("ルフィ", "ルフィ")]
    [InlineData("ABCDEFGHIJKL", "ABCDEFGHIJ")]
    [InlineData("A\nB\tC", "ABC")]
    [InlineData("\U0001F600Zoro", "Zoro")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void ANewGameTakesTheNameFromTheSettings(string? setting, string expected)
    {
        var game = Boot(Erased(), setting);
        var image = game.Globals.Save.Image.Data;
        Assert.Equal(expected.PadRight(10, '\0'), System.Text.Encoding.Unicode.GetString(image, 0xAB8, 0x14));
        Assert.Equal(-1, image.AsSpan(0xAB8 + 0x14, 0x20).IndexOfAnyExcept((byte)0));      // the introduction behind it
        Assert.Equal(0x2F, image[0xAB8 + 0x35]);
        Assert.False(game.Globals.Save.AutoSaveRequested);
    }

    [Fact]
    public void TheNameFromTheSettingsReplacesTheOneInTheSave()
    {
        var backup = SaveTests.RealSave();
        var before = new SaveImage();
        before.Load(new BytesSave(backup));
        var game = Boot(backup, "Nami");
        var image = game.Globals.Save.Image.Data;
        Assert.Equal("Nami\0\0\0\0\0\0", System.Text.Encoding.Unicode.GetString(image, 0xAB8, 0x14));
        Assert.True(image.AsSpan(0, 0xAB8).SequenceEqual(before.Data.AsSpan(0, 0xAB8)));
        Assert.True(image.AsSpan(0xACC).SequenceEqual(before.Data.AsSpan(0xACC)));
        Assert.False(game.Globals.Save.AutoSaveRequested);                 // like the original: the next save takes it along

        Assert.True(game.Globals.Save.Save(game.Platform.Save).Ok);
        var again = new SaveImage();
        Assert.Equal(SaveLoadResult.Ok, again.Load(game.Platform.Save));
        Assert.True(again.Data.AsSpan(0xAB8, 0x14).SequenceEqual(image.AsSpan(0xAB8, 0x14)));
    }

    [Theory]
    [InlineData("Robin")]
    [InlineData(null)]
    public void ErasingEverythingTakesTheNameFromTheSettingsAgain(string? setting)
    {
        var game = Boot(SaveTests.RealSave(), setting);
        var name = game.Globals.Save.Image.Data.AsSpan(0xAB8, 0x14).ToArray();
        Assert.NotEqual(0, name[0]);
        NewGame.Erase(game, 5);
        Assert.Equal(name, game.Globals.Save.Image.Data.AsSpan(0xAB8, 0x14).ToArray());
        if (setting is not null) Assert.StartsWith(setting, System.Text.Encoding.Unicode.GetString(name));
        Assert.True(game.Globals.Save.AutoSaveRequested);
    }

    /// <summary>The numbers in FUN_02070518 against the game's own files: the first koma are the ones the starter deck
    /// needs, and their series are the ones koma.bin gives them.</summary>
    [Fact]
    public void StartingGivesTheKomaOfTheStarterDeck()
    {
        var game = Boot(Erased());
        var save = game.Globals.Save;
        Assert.True(NewGame.Start(game));
        Assert.Equal(2u, save.ProgressFlags);
        Assert.True(save.AutoSaveRequested);
        Assert.Equal(8, save.KomaOwnedCount());

        Assert.Equal(1, DeckSaveData.DeckCount(save.Image.Data));
        var deck = DeckSaveData.Deck(save.Image.Data, 0).ToArray();
        Assert.Equal(BattleSetup.ReadDeck(game, 1, 0), deck);
        var used = Enumerable.Range(0, 16).Select(i => (int)BitConverter.ToInt16(deck, i * 4)).Where(k => k >= 0).ToList();
        Assert.NotEmpty(used);
        Assert.All(used, k => Assert.True(save.KomaOwned(k), $"koma {k}"));

        byte[] koma = Dscp.Unpack(game.Platform.Assets.Read("bin/koma.bin"));
        var series = Enumerable.Range(0, 0x3A0).Where(save.KomaOwned).Select(k => (int)koma[k * 12 + 4]).Append(0).Distinct().Order();
        var given = Enumerable.Range(0, 64).Where(s => (BitConverter.ToUInt32(save.Image.Data, 0x8E4 + s / 32 * 4) >> s % 32 & 1) != 0);
        Assert.Equal(series, given);

        var before = (byte[])save.Image.Data.Clone();
        Assert.False(NewGame.Start(game));                                 // only once
        Assert.Equal(before, save.Image.Data);
    }

    [Fact]
    public void StartingKeepsTheDecksThatAreThere()
    {
        var game = Boot(Erased());
        var image = game.Globals.Save.Image.Data;
        DeckSaveData.AppendDeck(image, Name);
        Assert.True(NewGame.Start(game));
        Assert.Equal(1, DeckSaveData.DeckCount(image));
        AssertEmpty(DeckSaveData.Deck(image, 0));
    }

    [Theory]
    [InlineData(1, 0x70F0, 0x2AC, 0, 0, 0xFFFFFFFFu)]
    [InlineData(2, 0x3E60, 0x3290, 0, 0, 0xFFF00FFFu)]
    [InlineData(3, 0x8E0, 2, 0x8E2, 2, 0xFFFFFFFFu)]
    [InlineData(4, 0x739C, 3, 0x73A0, 6, 0xFFFFFFFFu)]
    public void EachEraseClearsOnlyItsOwnPart(int code, int at, int size, int at2, int size2, uint flags)
    {
        var game = Boot(Erased());
        var save = game.Globals.Save;
        Array.Fill(save.Image.Data, (byte)0xA5);
        save.ProgressFlags = 0xFFFFFFFF;
        NewGame.Erase(game, code);
        for (int i = 0; i < SaveImage.Size; i++)
        {
            bool cleared = i >= at && i < at + size || i >= at2 && i < at2 + size2;
            Assert.True(save.Image.Data[i] == (cleared ? 0 : 0xA5), $"+0x{i:X}");
        }
        Assert.Equal(flags, save.ProgressFlags);
        Assert.True(save.AutoSaveRequested);
    }

    /// <summary>Option → "erase everything", the autosave, a restart and the title: the game is new again, only the
    /// player's name (a setting of the console) is still there.</summary>
    [Fact]
    public void ErasingEverythingMakesANewGame()
    {
        byte[] backup = SaveTests.RealSave();
        var p = new FakePlatformWithSave(new BytesSave(backup));
        var game = new JusGame(p, new TestExternals());
        game.Start();
        byte[] name = game.Globals.Save.Image.Data[0xAB8..(0xAB8 + 0x14)];
        Assert.Contains(name, b => b != 0);

        var d = game.Globals.Director;
        d.SceneId = (int)SceneId.Option;
        d.ExitCode = 5;
        game.Director.Exits.Run(d.SceneId, 5);
        Assert.Equal((int)SceneId.Copyright, d.SceneId);
        int? message = null;
        for (int i = 0; i < 900 && game.Director.Current is not Scenes.Ov00.CopyrightScene; i++)
        {
            p.Input = InputState.Next(p.Input, i % 40 < 4 ? PadButtons.A : 0, false, 0, 0);
            game.Frame();
            if (game.Director.Current is AutoSaveTask t) message = t.Message ?? message;
        }
        Assert.IsType<Scenes.Ov00.CopyrightScene>(game.Director.Current);
        Assert.Equal(0x7B, message);                                       // it waits for A

        var again = Boot(backup);                                          // what the autosave left in the backup memory
        var save = again.Globals.Save;
        Assert.Equal(SaveLoadResult.Ok, save.LoadResult);
        Assert.Equal(0u, save.ProgressFlags);
        Assert.Equal(0, save.KomaOwnedCount());
        Assert.Equal(0, DeckSaveData.DeckCount(save.Image.Data));
        Assert.Equal(name, save.Image.Data[0xAB8..(0xAB8 + 0x14)]);
        Assert.True(NewGame.Start(again));
        Assert.Equal(1, DeckSaveData.DeckCount(save.Image.Data));
    }

    [Fact]
    public void LeavingOptionsWithoutErasingChangesNothing()
    {
        var game = Boot(SaveTests.RealSave());
        var before = (byte[])game.Globals.Save.Image.Data.Clone();
        game.Director.Exits.Run((int)SceneId.Option, 0);
        Assert.Equal(before, game.Globals.Save.Image.Data);
        Assert.Equal((int)SceneId.TopMenu, game.Globals.Director.SceneId);
        Assert.False(game.Globals.Save.AutoSaveRequested);
    }
}

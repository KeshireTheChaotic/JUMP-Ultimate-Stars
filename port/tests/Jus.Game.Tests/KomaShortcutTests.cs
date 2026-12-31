using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov02;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;
using Jus.Host;
using static Jus.Game.PadButtons;

namespace Jus.Game.Tests;

public sealed class KomaShortcutTests
{
    private static (FakePlatform Platform, JusGame Game, DeckMakeScene Scene) Editor()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        game.Globals.Session.ResetSlots();
        game.LocalPlay.DeckShortcuts = true;
        // Built-in deck with two fighters, three supports, passive help and both shoulder seals.
        BattleSetup.FillCopy(game, 0, 1, 1);
        var data = game.Globals.Save.Image.Data;
        data[DeckSaveData.CountOffset] = 1;
        BattleDeckCopies.Of(game.Globals)[0]!.CopyTo(DeckSaveData.Deck(data, 0));
        return (p, game, new DeckMakeScene(game, 1));
    }

    [Fact]
    public void PanelSupportsNavigationTouchAndChordsWithoutChangingCartridgeSeals()
    {
        var (p, _, scene) = Editor();
        void Tick(PadButtons key = 0, int x = -1, int y = 0)
        {
            p.Input = InputState.Next(p.Input, key, x >= 0, x, y);
            scene.Update();
        }
        void Wait(int frames) { while (frames-- > 0) Tick(); }
        void Tap(PadButtons key, int delay = 5) { Tick(key); Wait(delay); }
        void Touch(int x, int y, int delay = 5) { Tick(0, x, y); Wait(delay); }
        var page = scene.Deck;
        var before = new byte[ComicDeck.RecordSize];
        page.Store(before);
        Wait(30);
        scene.ListEvent(0, 1, null);
        Wait(70);
        Assert.True(scene.Editing);
        Tap(L, 25);
        Assert.True(scene.SealPanelOpen);
        Tap(Right); Tap(Right); Tap(A, 20);
        Assert.True(scene.PlacingSeal);
        Tap(A);
        Assert.Equal(page.At(0, 0)!.Koma.Id, page.Seals[0]);

        var support = page.Placed.First(n => n.Kind == 1 && (n.Flags & 0x60) == 0);
        int sx = (support.X + support.FirstPart.X) * 48 + 24, sy = (support.Y + support.FirstPart.Y) * 48 + 24;
        Tap(R, 25);
        Touch(172, 130, 20);
        Assert.True(scene.PlacingSeal);
        Touch(sx, sy);
        Assert.Equal(support.Koma.Id, page.Seals[1]);
        Tap(R, 25);
        Tap(L | X, 20);
        Assert.True(scene.PlacingSeal);
        Touch(sx, sy);
        Assert.Equal(-1, page.Seals[1]);
        Assert.Equal(support.Koma.Id, page.Seals[2]);

        Tap(R, 25);
        Tap(L | X, 20);
        Tap(B);
        Assert.False(scene.PlacingSeal);
        Assert.Equal(support.Koma.Id, page.Seals[2]);
        Tap(R, 25);
        Assert.True(scene.SealPanelOpen);
        Tap(L | Y, 20);
        Assert.True(scene.PlacingSeal);
        var help = page.Placed.First(n => n.Kind == 2);
        Touch(help.X * 48 + 24, help.Y * 48 + 24);
        Assert.Equal(-1, page.Seals[3]);
        Tap(R, 25);
        Tap(L | X, 20);
        Assert.True(scene.PlacingSeal);
        Touch(sx, sy);
        Assert.Equal(-1, page.Seals[2]);
        Tap(R, 25);
        Tap(R | B, 20);
        Assert.True(scene.PlacingSeal);
        Touch(sx, sy);
        Assert.Equal(support.Koma.Id, page.Seals[5]);
        Tap(R, 25);
        Tap(Right); Tap(Down); Tap(Right); Tap(Right); Tap(Right); Tap(Right); Tap(A, 20);
        Touch(sx, sy);
        Assert.Equal(support.Koma.Id, page.Seals[7]);
        Assert.Equal(-1, page.Seals[5]);
        var after = new byte[ComicDeck.RecordSize];
        page.Store(after);
        Assert.Equal(before, after);
    }

    [Fact]
    public void AllEightBadgeMotionsUseTheShoulderOriginAndStackBelowExistingSeals()
    {
        var (p, game, scene) = Editor();
        var page = scene.Deck;
        var deck = new BattleDeck(page);
        var abilities = BattleAbilityTable.Load(p.Assets);
        var table = game.Tables!;
        var target = deck.Nodes.First(n => n.Kind == 1 && (n.Node.Flags & 0x60) == 0);
        var shoulder = deck.Nodes.First(n => (n.Node.Flags & 0x60) != 0);
        for (int i = 0; i < 8; i++)
        {
            var k = i % 2 == 0 ? target : shoulder;
            Assert.True(page.Seals.Place(i, k.Node));
            var stage = new Stage();
            var display = new ComicDeckDispObjs(p.Assets, stage, page, deck, abilities,
                table.ReadRange(0x02092E34, 8), table.ReadRange(0x02092E3C, 8), 0x60);
            var stamp = Assert.Single(display.Shown, obj => obj.Motion == 0x110 + i);
            int x = k.FirstColumn * 48 + 16, y = k.FirstRow * 48 + 8;
            Assert.Equal((x, y + (k == shoulder ? 14 : 0), 0x60000), (stamp.X, stamp.Y, stamp.DrawPrio));
            if (k == shoulder) Assert.Contains(display.Shown, o => o.Motion is 5 or 6 && o.X == x && o.Y == y);
            var screen = new DsSurface();
            stage.Draw(screen);
            Assert.Contains(i < 4 ? 0xFF0063D6u : 0xFFFFAD00u, screen.Pixels.ToArray());
        }
    }

    [Fact]
    public void TestBattleIsTemporaryAndSavingPersistsBySlotWithoutChangingTheSaveFormat()
    {
        var (p, game, scene) = Editor();
        void Frame(PadButtons key = 0)
        {
            p.Input = InputState.Next(p.Input, key, false, 0, 0);
            scene.Update();
        }
        void Until(Func<bool> done)
        {
            for (int i = 0; i < 120 && !done(); i++) Frame();
            Assert.True(done());
        }
        Until(() => scene.Idle);
        var support = scene.Deck.Placed.First(n => n.Kind == 1);
        Assert.True(scene.Deck.Seals.Place(3, support));
        scene.ListEvent(0, 4, null);
        Until(() => scene.Finished);
        var book = game.LocalPlay.SealBook;
        Assert.False(book.Dirty);
        Assert.Null(book.Saved[0]);
        var setup = BattleSetup.FromGlobals(game, 5);
        var battle = new BattleScene(game, setup, new Ov06JusTablesStageTable(game.Tables!));
        Assert.Equal(support.Koma.Id, battle.LocalDeck(0)!.SealTarget(3)!.Node.Koma.Id);
        scene = new DeckMakeScene(game, 0x101);
        Assert.Equal(support.Koma.Id, scene.Deck.Seals[3]);
        Until(() => scene.Idle);
        scene.ListEvent(0, 0, null);
        Until(() => scene.Window.Waiting);
        Assert.Equal(99, scene.Window.MessageId);
        Frame(Left); Frame(); Frame(Left); Frame(A);
        Until(() => scene.Finished);
        Assert.True(book.Dirty);
        string path = Path.Combine(Path.GetTempPath(), $"seals-{Guid.NewGuid():N}.sav");
        try
        {
            var save = new FileSave(path, null);
            save.AttachSeals(book);
            Assert.True(game.Globals.Save.Image.Save(save).Ok);
            Assert.Equal(65536, new FileInfo(path).Length);
            Assert.True(File.Exists(path + ".shortcuts.json"));
            var restored = new KomaSealBook();
            new FileSave(path, null).AttachSeals(restored);
            byte[] record = DeckSaveData.Deck(game.Globals.Save.Image.Data, 0).ToArray();
            var page = scene.Deck;
            int Read(int slot)
            {
                restored.Restore(slot, record, page.Seals, page.Placed);
                return page.Seals[3];
            }
            Assert.Equal(support.Koma.Id, Read(0));
            Assert.Equal(-1, Read(1));
            restored.Copy(0, 1);
            Assert.Equal(support.Koma.Id, Read(1));
            page.Seals.Place(3, support);
            restored.Store(1, record, page);
            Assert.Equal(-1, Read(1));
            restored.Swap(0, 1);
            Assert.Equal(support.Koma.Id, Read(1));
            restored.Delete(0, 2);
            Assert.Equal(support.Koma.Id, Read(0));
            record[0] ^= 1;
            Assert.Equal(-1, Read(0));
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".shortcuts.json");
        }
    }

    [Fact]
    public void EachChordUsesTheTouchPathOnceAndNeverAlsoFiresAButton()
    {
        var (_, _, scene) = Editor();
        var deck = new BattleDeck(scene.Deck) { BattleRunning = true, GaugeFree = true };
        var buttons = new HostPlatform.BattleButtons();
        var target = deck.Nodes.First(n => n.Kind == 1 && (n.Node.Flags & 0x60) == 0);
        PadButtons Read(PadButtons pad, bool tap = false)
        {
            var hit = buttons.Map(ref pad, deck, true, false);
            Assert.Same(tap ? target : null, hit);
            if (hit is not null)
            {
                deck.ApplyInput(true, hit.FirstColumn * 48 + 32, hit.FirstRow * 48 + 24, 0);
                deck.Step();
            }
            return pad;
        }
        Assert.Equal(L, Read(L));
        Read(0);
        for (int i = 0; i < 4; i++)
        {
            Assert.True(deck.Seals.Place(i, target.Node));
            var key = KomaSeals.Faces[i];
            Assert.Equal(None, Read(L));
            Assert.Equal(None, Read(L | key, true));
            Assert.Same(target, deck.Support);
            Assert.Equal(None, Read(L | key));
            Assert.Equal(None, Read(key));
            Read(0);
            Assert.Equal(key, Read(key));
            Read(0);
        }
        Assert.Equal(None, Read(L));
        Assert.Equal(L, Read(0));
        Assert.Equal(R, Read(R));
        Read(0);
        Assert.Equal(None, Read(L | Y, true));
        Assert.Equal(None, Read(L));
        Assert.Equal(None, Read(0));
        for (int slot = 4; slot < 8; slot++)
        {
            Assert.True(deck.Seals.Place(slot, target.Node));
            var key = KomaSeals.Face(slot);
            Assert.Equal(None, Read(R | key, true));
            Assert.Equal(None, Read(R));
            Assert.Equal(None, Read(0));
            Assert.Equal(None, Read(R));
            Assert.Equal(R, Read(0));
        }
        deck.ChoiceMode = true;
        Assert.Equal(L | Y, Read(L | Y));
    }

    [Fact]
    public void UpAlonePulsesJumpOnceWithoutReplacingDirectionalCommands()
    {
        var buttons = new HostPlatform.BattleButtons();
        PadButtons Read(PadButtons pad, bool enabled = true)
        {
            Assert.Null(buttons.Map(ref pad, null, enabled, false));
            return pad;
        }
        Assert.Equal(Up | A, Read(Up));
        Assert.Equal(Up, Read(Up));
        Assert.Equal(Up | X, Read(Up | X));
        Read(0);
        Assert.Equal(Up | B, Read(Up | B));
        Assert.Equal(Up, Read(Up));
        Read(0);
        Assert.Equal(Up | Right, Read(Up | Right));
        Read(0);
        Assert.Equal(Up, Read(Up, false));
        Assert.Equal(Up, Read(Up));
        Read(0);
        Assert.Equal(Up | A, Read(Up));
    }
}

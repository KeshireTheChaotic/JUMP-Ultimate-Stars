using System.Buffers.Binary;
using System.IO.Compression;
using Jus.Game.Engine;
using Jus.Game.Scenes;
using Jus.Game.Scenes.Ov01;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;
using Jus.Host;

namespace Jus.Game.Tests;

public sealed class ModernPlayTests
{
    [Fact]
    public void CameraFramesFourCornersAndReturnsGradually()
    {
        var camera = new SharedCamera();
        camera.Frame([(30, 40)]);
        Assert.Equal(256, camera.Width);
        (int X, int Y)[] fighters = [(-190, 0), (220, 40), (25, 190), (90, -120)];
        camera.Frame(fighters);
        foreach (var (x, y) in fighters)
        {
            var point = camera.Project(x, y);
            Assert.InRange(point.X, 1, 254);
            Assert.InRange(point.Y, 1, 190);
        }
        int wide = camera.Width;
        camera.Frame([(30, 40)]);
        Assert.InRange(camera.Width, 257, wide - 1);
        for (int i = 0; i < 200; i++) camera.Frame([(30, 40)]);
        Assert.Equal(256, camera.Width);
    }

    [Fact]
    public void SpawnCornersAreUniqueAndKeepTheTopAndBottomPlayersClearOfTheHud()
    {
        (int X, int Y)[] points = [(448, 703), (576, 703), (432, 543), (592, 543)];
        Assert.Equal(new[] { 2, 3, 0, 1 }, SharedCamera.SpawnCorners(points));
        Assert.Equal(new[] { 1, 0 }, SharedCamera.SpawnCorners([(100, 30), (20, 30)]));
        Assert.Equal(4, SharedCamera.SpawnCorners([(1, 1), (1, 1), (1, 1), (1, 1)]).Distinct().Count());
        var camera = new SharedCamera();
        camera.Frame(points, cornerHud: true);
        foreach (var p in points) Assert.InRange(camera.Project(p.X, p.Y).Y, 46, 148);
    }

    [Fact]
    public void CameraPinsAtBothSidesButAllowsLaunchesOutsideTheStage()
    {
        foreach (int x in new[] { 300, 710, 852 })
        {
            var camera = new SharedCamera();
            (int X, int Y)[] positions = [(x, 500), (x + 10, 620)];
            camera.Frame(positions);
            camera.FitStage(256, 256, 512, 512, positions);
            if (x == 300) Assert.Equal(256, camera.Left);
            if (x == 710) Assert.Equal(768, camera.Left + camera.Width);
            foreach (var p in positions) Assert.InRange(camera.Project(p.X, p.Y).X, 1, 254);
        }
    }

    [Fact]
    public void FilterFollowsDiagonalInkAndPreservesFineDetailInTheReducedView()
    {
        var src = new DsSurface();
        var dst = new DsSurface();
        src.Clear(0xFF000000);
        src.Pixels[1] = src.Pixels[256] = 0xFFFFFFFF;
        Gfx.Merge(dst, src, 0, [80, 112], 0, [80, 112], MergeMode.Scale2X);
        Assert.Equal(0xFFFFFFFF, dst.Pixels[0]);
        Assert.Equal(0xFF000000, dst.Pixels[1]);
        Assert.Equal(0xFF000000, dst.Pixels[256]);
        Assert.Equal(0xFF000000, dst.Pixels[257]);
        src.Pixels[256] = 0xFF000000;
        Gfx.Merge(dst, src, 0, [32], 0, [32], MergeMode.Linear);
        Assert.Equal(0xFF404040, dst.Pixels[0]);
    }

    [Fact]
    public void LocalSettingsLeaveMissionCpuAndNetworkDevicesAlone()
    {
        var fake = new FakePlatform();
        var game = new JusGame(fake, new TestExternals());
        game.LocalPlay.Players = 4;
        game.LocalPlay.SharedCamera = true;
        game.Globals.Battle.Raw[0x32] = 2;
        BattleSetup.FillCopy(game, 0, 1, 0);
        var deck = BattleDeckCopies.Of(game.Globals)[0];
        var setup = new BattleSetup(0, 2, 0, 0, 0, [deck, deck]);
        var mission = new BattleScene(game, setup, new Assets.Ov06JusTablesStageTable(game.Tables!));
        Assert.Equal(1, mission.LocalPlayers);
        Assert.Equal(2, mission.Ai!.Flags34);
        var network = new BattleScene(game, setup with { Kind = 6, Net = true }, new Assets.Ov06JusTablesStageTable(game.Tables!));
        Assert.Equal(1, network.LocalPlayers);
        Assert.Null(network.PartyCamera);
    }

    [Fact]
    public void OutlineOnlyColoursNeighboursOfTheVisibleSprite()
    {
        var game = new JusGame(new FakePlatform(), new TestExternals());
        BattleSetup.FillCopy(game, 0, 1, 0);
        var deck = BattleDeckCopies.Of(game.Globals)[0];
        var scene = new BattleScene(game, new BattleSetup(0, 2, 0, 0, 0, [deck, deck]),
            new Assets.Ov06JusTablesStageTable(game.Tables!));
        var sprite = scene.Fighters[0]!.Sprite;
        const uint outline = 0xFF60B8FF;
        var ink = Enumerable.Repeat(outline, 256).ToArray();
        foreach (bool flipped in new[] { false, true })
        {
            sprite.Flipped = flipped;
            sprite.Visible = true;
            var plain = new FakeScreen();
            var marked = new FakeScreen();
            sprite.Draw(plain, 128, 120);
            sprite.DrawOutlined(marked, 128, 120, ink);
            var p = plain.Pixels;
            int edges = 0;
            for (int i = 257; i < p.Length - 257; i++)
            {
                var expected = p[i];
                if (expected == 0 && (p[i-1] | p[i+1] | p[i-256] | p[i+256]) != 0)
                {
                    expected = outline;
                    edges++;
                }
                if (marked.Pixels[i] != expected) Assert.Fail($"Unexpected outline at {i % 256},{i / 256}");
            }
            Assert.True(edges > 0);
        }
        sprite.Visible = false;
        var hidden = new FakeScreen();
        sprite.DrawOutlined(hidden, 128, 120, ink);
        Assert.DoesNotContain(outline, hidden.Pixels.ToArray());
    }

    [Fact]
    public void FamilyArtAndFaceNamesFollowPhysicalPositions()
    {
        var b = InputBindings.Defaults();
        Assert.Equal(LayoutFamily.Nintendo, Gamepads.Family(7, 0));
        Assert.Equal(LayoutFamily.PlayStation, Gamepads.Family(1, 0x54c));
        Assert.Equal(LayoutFamily.Xbox, Gamepads.Family(3, 0));
        Assert.Equal("A", ControllerLayouts.Label(LayoutFamily.Nintendo, b.Controller[PadButtons.A]));
        Assert.Equal("B", ControllerLayouts.Label(LayoutFamily.Xbox, b.Controller[PadButtons.A]));
        Assert.Equal("Circle", ControllerLayouts.Label(LayoutFamily.PlayStation, b.Controller[PadButtons.A]));
        var images = new[] { LayoutFamily.Nintendo, LayoutFamily.Xbox, LayoutFamily.PlayStation }.Select(ControllerLayouts.Image).ToArray();
        Assert.All(images, pixels => Assert.Equal(112 * 78, pixels.Length));
        Assert.False(images[0].SequenceEqual(images[1]));
        Assert.False(images[1].SequenceEqual(images[2]));
    }

    [Fact]
    public void ModifierDoesNotFireAChordTwiceOrLeakIntoAnotherView()
    {
        var mapper = new DeckChords();
        InputState input = default;
        (InputState Input, PadButtons Shortcut) Read(PadButtons pad) =>
            mapper.Read(input = InputState.Next(input, pad, false, 0, 0), true);
        Assert.Equal(0u, (uint)Read(PadButtons.L).Input.Held);
        Assert.Equal(PadButtons.Right, Read(PadButtons.L | PadButtons.Right).Shortcut);
        Assert.Equal(PadButtons.None, Read(PadButtons.L | PadButtons.Right).Shortcut);
        Assert.Equal(PadButtons.None, Read(PadButtons.Right).Input.Held);
        Assert.Equal(PadButtons.None, Read(0).Shortcut);
        Read(PadButtons.L);
        Assert.Equal(PadButtons.L, Read(0).Shortcut);
    }

    [Fact]
    public void ListAndGridChordsRunRealDeckMakeWidgets()
    {
        var p = new FakePlatform();
        var game = new JusGame(p, new TestExternals());
        game.LocalPlay.DeckShortcuts = true;
        game.Globals.Session.ResetSlots();
        game.Globals.Save.Image.Data.AsSpan(0x8F4, 0x74).Fill(255);
        var scene = new DeckMakeScene(game, 0);
        void Frames(int n, PadButtons keys = 0)
        {
            while (n-- > 0) { p.Input = InputState.Next(p.Input, keys, false, 0, 0); scene.Update(); }
        }
        Frames(30);
        Assert.True(scene.Idle);
        Frames(2, PadButtons.L);
        Frames(1, PadButtons.L | PadButtons.A);
        Frames(2);
        Assert.True(scene.ListCursor > 0);
        Assert.Equal(scene.OwnedKoma.Count - 1, scene.ListCursor);
        Frames(1, PadButtons.L | PadButtons.Y);
        Frames(2);
        Assert.Equal(0, scene.ListCursor);
        Frames(1, PadButtons.L | PadButtons.X);
        Frames(75);
        Assert.True(scene.Editing);
        Frames(1, PadButtons.L | PadButtons.Right);
        Frames(4);
        Assert.Equal(4, scene.EditCell.X);
        Frames(1, PadButtons.L | PadButtons.Down);
        Frames(4);
        Assert.Equal(3, scene.EditCell.Y);
    }

    [Fact]
    public void BluetoothDeltaAndQuickTouchRoundTrip()
    {
        var encoder = new DeckEncoder();
        var pixels = new uint[256 * 192];
        pixels[123] = 0xFFFF0000;
        static ushort Delta(byte[] frame)
        {
            Assert.Equal(frame.Length - 4, BinaryPrimitives.ReadInt32BigEndian(frame));
            using var z = new ZLibStream(new MemoryStream(frame[4..]), CompressionMode.Decompress);
            var data = new byte[256 * 192 * 2];
            z.ReadExactly(data);
            Assert.Equal(-1, z.ReadByte());
            return BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(246));
        }
        Assert.Equal(0xF800, Delta(encoder.Encode(pixels)));
        Assert.Equal(0, Delta(encoder.Encode(pixels)));
        pixels[123] = 0xFF00FF00;
        Assert.Equal(0xFFE0, Delta(encoder.Encode(pixels)));
        var touch = new DeckTouch();
        touch.Receive(1, 255, 191);
        touch.Receive(0, 255, 191);
        Assert.Equal((true, 255, 191), touch.Take(true));
        Assert.False(touch.Take(true).Down);
        touch.Receive(1, 1, 1);
        Assert.False(touch.Take(false).Down);
        Assert.False(touch.Take(true).Down);
        Assert.Throws<InvalidDataException>(() => touch.Receive(1, 0, 192));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LocalVsUsesIndependentControllersAndDecks(bool mixed)
    {
        var fake = new FakePlatform();
        var host = new HostPlatform(fake.TopScreen, fake.BottomScreen, fake.Save, fake.Assets, fake.Sound, fake.Log);
        var game = new JusGame(host, new TestExternals());
        game.LocalPlay.Players = 4;
        game.LocalPlay.Hud = BattleHudSettings.Modern;
        var pads = Enumerable.Range(0, 4).Select(_ => new PadSample { Connected = true }).ToArray();
        var bindings = InputBindings.Defaults();
        var g = game.Globals;
        BattleSetup.FillCopy(game, 0, 1, 0);
        var record = BattleDeckCopies.Of(g)[0]!;
        record.CopyTo(g.Save.Image.Data, 0xB04);
        var page = new ComicDeck(Assets.KomaTable.Load(fake.Assets), Assets.KomaShapes.Load(fake.Assets));
        page.Load(record);
        var support = page.Placed.First(n => n.Kind == 1);
        Assert.True(page.Seals.Place(4, support));
        game.LocalPlay.SealBook.Store(0, record, page);
        g.Save.Image.Data[0xAB4] = 1;
        g.Save.Image.Data[0x9DC + 13 / 8] |= 1 << (13 % 8);
        game.BattleRandom.Seed(42);
        game.Director.RequestScene(true, 21, -1, -1, 2 << 8);
        void Frame(PadButtons keys = 0)
        {
            host.BeginFrame(game, keys, false, bindings, pads, true);
            game.Frame();
        }
        void Wait(Func<bool> ready)
        {
            for (int i = 0; i < 480; i++) { Frame(); if (ready()) return; }
            Assert.Fail($"Timed out in {game.Director.Current?.GetType().Name}");
        }
        for (int i = 0; i < 100; i++) Frame();
        Frame(PadButtons.A);
        for (int i = 0; i < 100; i++) Frame();
        Frame(PadButtons.A);
        Wait(() => game.Director.Current is VsStageSelectScene { InputEnabled: true });
        Frame(PadButtons.A);
        Wait(() => game.Director.Current is VsRuleSelectScene { InputEnabled: true });
        Assert.Equal(4, g.Battle.I32(0));
        if (mixed)
        {
            void Tap(int y) { host.Touch(true, 16, y); Frame(); host.Touch(false, 0, 0); Frame(); }
            var rules = Assert.IsType<VsRuleSelectScene>(game.Director.Current);
            Tap(112);
            Assert.Equal(17, rules.Focus);
            Assert.False(game.LocalPlay.IsPlayer(1));
            // A second tap restores the slot. Reach the switch from the deck by pad too.
            Tap(112);
            Assert.True(game.LocalPlay.IsPlayer(1));
            Frame(PadButtons.Right); Frame();
            Assert.Equal(14, rules.Focus);
            Frame(PadButtons.Left); Frame();
            Frame(PadButtons.A); Frame();
            Assert.False(game.LocalPlay.IsPlayer(1));
            Frame(PadButtons.Down); Frame();
            Assert.Equal(18, rules.Focus);
            Frame(PadButtons.A); Frame();
            Assert.False(game.LocalPlay.IsPlayer(2));
            Frame(PadButtons.A); Frame();
            Tap(160);
            Assert.Equal(19, rules.Focus);
            Assert.False(game.LocalPlay.IsPlayer(3));
            Assert.Equal(4, g.Battle.I32(0));
        }
        Frame(PadButtons.Start);
        Wait(() => game.Director.Current is BattleScene { Flow.Rules.Active: true });
        var battle = Assert.IsType<BattleScene>(game.Director.Current);
        if (mixed)
        {
            Assert.Equal(new[] { 0, 2 }, battle.LocalSlots);
            Assert.Equal(0b1010, battle.Ai!.Flags34 & 15);
            pads[1].Held.Add(ControllerButton.Left);
            Frame();
            Assert.Equal(PadButtons.Left, game.LocalPlay.Inputs[2].Held);
            Assert.Equal(PadButtons.None, game.LocalPlay.Inputs[1].Held);
            host.BeginFrame(game, 0, false, bindings, pads, true, (true, 40, 112));
            Assert.True(game.LocalPlay.Inputs[2].TouchTrigger);
            Assert.Equal(80, game.LocalPlay.Inputs[2].TouchX);
            Assert.Equal(32, game.LocalPlay.Inputs[2].TouchY);
            return;
        }
        Assert.Equal(4, battle.LocalPlayers);
        Assert.Equal(0, battle.Ai!.Flags34);
        Assert.NotNull(battle.PartyCamera);
        Assert.Equal(new[] { 2, 3, 0, 1 }, battle.HudCorners);
        Assert.Equal(4, battle.ZoomTiles?.Length);
        Assert.True(battle.CanHideDeck);
        Assert.Null(battle.SideTiles);
        game.LocalPlay.SideColumns = (46, 64);
        Frame();
        Assert.Equal(8, battle.SideTiles?.Length);
        // The left and right inner tiles contain actual stage pixels at 4K.
        Assert.Contains(battle.SideTiles![1].Pixels.ToArray(), p => (p & 0xFFFFFF) != 0);
        Assert.Contains(battle.SideTiles[4].Pixels.ToArray(), p => (p & 0xFFFFFF) != 0);
        game.LocalPlay.SideColumns = default;
        Frame();
        Assert.Null(battle.SideTiles);
        Assert.All(battle.Decks, d => Assert.NotNull(d));
        ControllerButton[] directions = [ControllerButton.Up, ControllerButton.Left, ControllerButton.Down, ControllerButton.Right];
        uint[] bits = [BattleInputController.Up, BattleInputController.Left, BattleInputController.Down, BattleInputController.Right];
        for (int i = 0; i < 4; i++) pads[i].Held.Add(directions[i]);
        pads[3].DX = 1;
        pads[3].Held.Add(ControllerButton.RightStick);
        Frame();
        for (int i = 0; i < 4; i++)
        {
            var input = battle.Fighters[i]!.Chara!.Input;
            Assert.True(input.Connected);
            Assert.Equal(bits[i], input.Bits & 15);
            Assert.Equal(i == 3, input.TouchHeld);
            var f = battle.Fighters[i]!;
            var pos = battle.ToScreen(f.X >> 8, f.Y >> 8);
            Assert.InRange(pos.X, 0, 255);
            Assert.InRange(pos.Y, 0, 191);
        }
        Assert.Equal(80, battle.Fighters[3]!.Chara!.Input.TouchX);
        pads[1].Connected = false; pads[1].Held.Clear();
        pads[3].Held.Remove(ControllerButton.RightStick);
        Frame();
        Assert.Equal(PadButtons.None, game.LocalPlay.Inputs[1].Held);
        Assert.Equal(PadButtons.Right, game.LocalPlay.Inputs[3].Held);
        Assert.True(game.LocalPlay.Inputs[3].TouchRelease);
        host.BeginFrame(game, 0, false, bindings, pads, true, (true, 200, 50));
        Assert.True(game.LocalPlay.Inputs[1].TouchTrigger);
        Assert.Equal(144, game.LocalPlay.Inputs[1].TouchX);
        Assert.Equal(new[] { -1, 0, 2, 3 }, HostPlatform.Seats(pads, 4));
        host.BeginFrame(game, 0, false, bindings, pads, false);
        Assert.All(game.LocalPlay.Inputs, state => { Assert.False(state.Touching); Assert.Equal(PadButtons.None, state.Held); });
        foreach (var pad in pads) { pad.Held.Clear(); pad.DX = 0; }
        // 0x0214DB60 enables Start after the intro demo, later than the first active frame.
        Wait(() => battle.Flow!.Current == BattleFlow.State.Main);
        // The real host and game loop receive P1's saved R+A and P3's Up on the same frame.
        var deck = battle.LocalDeck(0)!;
        var target = deck.SealTarget(4);
        Assert.NotNull(target);
        Assert.Equal(support.Koma.Id, target.Node.Koma.Id);
        var jumper = battle.Fighters[2]!.Chara!;
        deck.GaugeFree = true;
        Wait(() => jumper.Slot.Id == BattleCharacter.StateStand && !deck.SupportRefused(target) && deck.Cooldown == 0);
        pads[0].Held.Add(bindings.Controller[PadButtons.R]);
        pads[0].Held.Add(bindings.Controller[PadButtons.A]);
        pads[2].Held.Add(ControllerButton.Up);
        Frame();
        Assert.Equal(PadButtons.None, host.Input.Held);
        Assert.True(host.Input.TouchTrigger);
        Assert.True(deck.TouchDown);
        Assert.Equal(target.FirstColumn * 48 + 32, host.Input.TouchX);
        Assert.Equal(target.FirstRow * 48 + 24, host.Input.TouchY);
        Assert.Equal(PadButtons.Up | PadButtons.A, game.LocalPlay.Inputs[2].Trigger);
        Frame();
        Assert.False(host.Input.Touching);
        Assert.Same(target, deck.Support);
        Assert.Equal(BattleCharacter.StateJump, jumper.Slot.Id);
        Assert.Equal(PadButtons.Up, game.LocalPlay.Inputs[2].Held);
        pads[0].Held.Clear();
        pads[2].Held.Clear();
        Frame();
        Assert.Equal(PadButtons.None, host.Input.Trigger);
        Assert.Equal(BattlePause.State.WaitStart, battle.Flow!.Pause.Current);
        Frame(PadButtons.Start);
        Assert.True(battle.Flow.Pause.Paused);
        Assert.False(battle.CanHideDeck);
    }
}

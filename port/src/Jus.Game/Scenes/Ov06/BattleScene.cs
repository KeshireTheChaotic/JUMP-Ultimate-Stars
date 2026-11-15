using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>Scenes 11, 12 and 44: Battle.cpp (overlay 6), Battle_Add 0x0214CD20. See BATTLE_MAP.md next to this
/// file for the function map.
///
/// Wired (2026-11-11), each part translated in its own file:
/// <list type="bullet">
/// <item>Setup and stage background (Battle_Add, BattleMapInit 0x02161CB4 / BattleMapBG_Create 0x02083FCC).</item>
/// <item>Characters: <see cref="BattleCharacter"/> (input FUN_02161148, movement states 0/1/2/4/5/6/7/0xD, params from
/// bin/chr_b.bin) on a <see cref="BattleMoveObject"/> (FUN_02082E10, gravity 0x29), the stage contact
/// (<see cref="BattleStageCollision"/>, 0x0207E864) with the body box from the motion's CollisionRect0, and the motion
/// notes (<see cref="BattleNoteTrack"/>, movement type 1).</item>
/// <item>Camera <see cref="BattleCamera"/> (FUN_02151E2C), moving floors <see cref="BattleMapMoveFloors"/>.</item>
/// <item>Match flow, rules and pause: <see cref="BattleFlow"/> / <see cref="BattleRules"/> / <see cref="BattlePause"/>
/// (fade-in, start demo, main, KO, end demo, fade-out, exit code; all 31 rules; pause items → exit codes).</item>
/// <item>HUD: <see cref="BattleHudWindow"/>, <see cref="BattleHudMarker"/>, the touch-screen deck
/// <see cref="BattleDeckUiDisplay"/>.</item>
/// </list>
/// <item>Attacks, hits and damage (2026-11-11): <see cref="BattleFighterLink"/> joins each character to
/// <see cref="BattleAttack"/> / <see cref="BattleHitReaction"/>; <see cref="BattleColWorks"/> turns the motion's
/// CollisionType/Enable/Rect tracks into hit boxes, and <c>ResolveHits</c> pairs, classifies, applies and sums
/// them (<see cref="BattleHitResolver"/>). Damage comes off the current koma's HP (FUN_02078488).</item>
/// <item>KO, koma switch (character swap) and pit respawn: BattleFighterLink.Ko.cs, <see cref="KoWorld"/>.</item>
/// Not wired yet: hit-stop, guard / clash effects, CPU control, note types
/// 0/2/3/4, shots, items, gimmicks, layer animations drawing. Inferred: the per-frame order chara → notes → move step → stage
/// contact → floors → camera (the original runs them as tasks by priority; the character task's priority was
/// not read).</summary>
public sealed class BattleScene : ISceneTask
{
    /// <summary>One player's character on the field.</summary>
    public sealed class Fighter : IBattleCharaBody
    {
        // the character parts change on a koma switch (FUN_02157328)
        public required Ov06Koma Koma { get; set; }
        public required int Base { get; set; }
        public required string Archive { get; set; }
        public required Ov06CharaSprite Sprite { get; set; }
        public required AlmtMotionSet Motions { get; set; }
        public required BattleNoteTrack Notes { get; set; }
        /// <summary>Chara +0x1C4 / +0x1C8 / +0x1EA: the respawn point (the stage start position) and facing.</summary>
        public int RespawnX, RespawnY;
        public bool RespawnLeft;
        /// <summary>Collision object +0x3C (FUN_02156A60: 0x23C000 | 0x400000 | (1 &lt;&lt; player) &lt;&lt; 4), with the KO
        /// bits <see cref="BattleFighterLink.NoHurt"/> / <see cref="BattleFighterLink.NoBody"/>.</summary>
        public uint Col3C
        {
            get => _col3C;
            set
            {
                uint add = value & ~_col3C, clear = _col3C & ~value;
                _col3C = value;
                foreach (var r in Records)
                {
                    if (add != 0 && (r.Flags14 & BattleHitBox.HurtBox) != 0)                  // FUN_0207CE7C
                    {
                        r.Flags1C |= add;
                        if (r.Node is { } n) n.Mask14 |= add;
                    }
                    if (clear != 0 && (r.Flags14 & 0x60000000) != 0)                          // FUN_0207CEC8
                    {
                        r.Flags1C &= ~clear;
                        if (r.Node is { } n) n.Mask14 &= ~clear;
                    }
                }
            }
        }
        private uint _col3C;
        /// <summary>Collision object +0x38: 0 at creation (FUN_02083624 passes 0), bit 0x20 from FUN_02157114, | each
        /// added record's +0x18 &amp; 0x18 (FUN_0207D440 at 0x0207D760).</summary>
        public uint Col38;
        /// <summary>The collision object's records (+8), its engine object (+0x60) and collision props (+0x10).</summary>
        public List<BattleHitBox> Records { get; } = [];
        public BattleColObj? ColObj { get; set; }
        public BattleColProps? ColProps { get; set; }
        /// <summary>Counts motion starts (the binder re-applies the constant tracks on every start).</summary>
        public int MotionStarts { get; private set; }
        public BattleCharacter? Chara { get; set; }
        /// <summary>The fighter's collision object (Battle_ColObjCreate) and its attack / damage parts.</summary>
        public BattleHitObject? Col { get; set; }
        public BattleFighterLink? Link { get; set; }
        public BattleColWorks? ColWorks { get; set; }
        /// <summary>Collision object +0x5C, allocated as FUN_02082C34 does (friction x 0x20 / y 8, max speed 0x20,
        /// flags 1 | 8).</summary>
        public BattleMoveObject Move { get; } = new() { FrictionX = 0x20, FrictionY = 8, MaxSpeed = 0x20, Flags = 1 | 8 };
        public uint Contact { get; set; }
        public int X => Move.X;
        public int Y => Move.Y;
        public BattleBox? Box, PrevBox;

        public bool FacingLeft => Sprite.Flipped;
        public void SetFacing(bool left) => Sprite.Flipped = left;
        public int Motion { get; private set; }

        /// <summary>FUN_0215F278: motion base + n on the sprite node; the note track follows the motion.</summary>
        public void PlayMotion(int n)
        {
            Motion = n;
            int id = Base + n;
            if (Motions.Motions.All(m => m.Id != id)) return;                  // no such motion in this set
            Sprite.SetMotion(id);
            Notes.SetMotion(id);
            MotionStarts++;
        }

        private bool AtEnd => Sprite.Frame >= Motions.Get(Sprite.MotionId).Length;
        public bool NoteTrackMotionEnded => AtEnd;                              // +0x90 bit 0x10000000 (set at the motion end)
        public bool NodeMotionFinished => AtEnd;
        public void SetHsv(int code) => HsvActive = code != 0;                  // colour effect not drawn
        public bool HsvActive { get; private set; }
        public void ClearHsv() => HsvActive = false;
    }

    private readonly JusGame _game;
    private readonly BattleSetup _setup;
    private readonly List<(TileBackground Bg, int X, int Y, int Priority, int Index)> _layers = [];
    private readonly Fighter?[] _fighters;
    private readonly BattleMoveManager _moves = new();
    private readonly BattleStageCollision? _stage;
    private readonly BattleBox _defaultBox = new(0, -8, 4, 8);
    private readonly BattleCamera _camera;
    private readonly BattleMapMoveFloors? _floors;
    private readonly BattleFlow? _flow;
    private readonly BattleHudWindow? _window;
    private readonly BattleHudMarker? _marker;
    private readonly BattleDeck?[] _decks;
    private readonly ResourceManager _res;
    private readonly Ov06KomaTable _komas;
    private readonly Func<int, int, BattleCharaParams>? _params;
    private readonly JusTables? _tables;
    private readonly BattleChrBTable? _chrB;
    private readonly BattleDeckUiDisplay? _deckUi;
    private readonly int _music = -1;
    private readonly BattleHitResolver? _hits;
    private readonly BattleHitStop _hitStop = new();
    private readonly BattleColManager _colMan = new();

    public string? StageName { get; }
    public IReadOnlyList<Fighter?> Fighters => _fighters;
    public IReadOnlyList<BattleDeck?> Decks => _decks;
    public BattleFlow? Flow => _flow;
    public int CameraX => _camera.X >> 8;
    public int CameraY => _camera.Y >> 8;
    public bool Finished { get; private set; }

    public BattleScene(JusGame game, BattleSetup setup, IOv06StageTable? stages)
    {
        _game = game;
        _setup = setup;
        var p = game.Platform;
        var tables = game.Tables;
        var res = new ResourceManager(p.Assets);
        StageName = stages?.Name(setup.Stage);
        Ov06StageInfo? info = null;
        byte[]? bin = null;
        if (StageName is null)
            p.Log($"Battle: stage {setup.Stage} has no name (JUS tables missing); no background");
        else
        {
            res.Mount("stage/stage.aar");
            res.Mount($"stage/{StageName}.aar");
            bin = res.Read($"stage/{StageName}.bin");
            info = new Ov06StageInfo(bin);
            for (int i = 0; i < 3; i++)
            {
                var l = info.Layers[i];
                if (l.Vram == 0) continue;
                int map = 0x400000 + i;
                if (i == 0 && setup.Kind == 7) map = 0x400003;
                var image = Image(res, 0x400100 + i);
                if (image is null) continue;
                _layers.Add((new TileBackground(image, Ov06PackedMap.Load(res.Read(map, (byte)'F'))), l.X, l.Y, l.Priority, i + 1));
            }
            _layers.Sort((a, b) => a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority) : b.Index.CompareTo(a.Index));
            if (tables?.BattleCollision is { } bc)
            {
                _stage = new BattleStageCollision(bin, bc);
                _defaultBox = new BattleBox((short)bc.DefaultBox[0], (short)bc.DefaultBox[1], (short)bc.DefaultBox[2], (short)bc.DefaultBox[3]);
            }
            bool gimmicks = game.Globals.Battle.Raw[0x2C] != 0;                     // 0x020AFEBC
            if (tables?.BattleMoveFloorSpeeds is { } speeds)
                try { _floors = new BattleMapMoveFloors(new BattleMobFile(res.Read($"stage/{StageName}.mob")), new BattleStageObjects(bin, gimmicks), speeds, gimmicks); }
                catch (FileNotFoundException) { }
        }

        _camera = new BattleCamera(game.BattleRandom);
        var komas = _komas = Ov06KomaTable.Load(p.Assets);
        _res = res;
        _tables = tables;
        BattleChrBTable? chrB = null;
        BattleAbilityTable? abilities = null;
        try { chrB = BattleChrBTable.Load(p.Assets); abilities = BattleAbilityTable.Load(p.Assets); } catch (FileNotFoundException) { }
        _chrB = chrB;
        if (chrB is not null && abilities is not null && tables?.BattleWalkSpeeds is { } ws0 && tables.BattleJumpSpeeds is { } js0)
            _params = (chara, type) => new BattleCharaParams(chrB, abilities, chara, type, ws0, js0);
        _fighters = new Fighter?[setup.PlayerCount];
        _decks = new BattleDeck?[setup.PlayerCount];
        bool chrMounted = false;
        var hitTables = tables is null ? null : BattleHitTables.FromArm9(tables.ReadRange);
        if (hitTables is not null)
            _hits = new BattleHitResolver(hitTables, new BattleMtRandom(game.BattleRandom), new BattleHitEventCallbacks((a, n) => p.Sound.PlayEffect(a, n)));
        var attackTable = tables is null ? null : BattleAttackTable.Parse(tables.ReadRange(0x021712B8, 18 * 12));
        for (int i = 0; i < setup.PlayerCount; i++)
        {
            var deck = i < setup.Decks.Count ? setup.Decks[i] : null;
            if (deck is null || new Ov06Deck(deck).StartingKoma(komas) is not { } koma)
            {
                p.Log($"Battle: player {i} has no deck with a battle koma");
                continue;
            }
            int baseId = komas.BattleCharacterBase(koma.Character);
            string? name = baseId < 0 ? null : Ov06CharaArchives.FindByBase(p.Assets, baseId);
            if (name is null)
            {
                p.Log($"Battle: no character archive for koma {koma.Id} (character {koma.Character})");
                continue;
            }
            if (!chrMounted)
            {
                res.Mount("chr/ChrArc.aar");
                try { res.Mount("chr/ChrBin.aar"); } catch (IOException) { }               // Battle_Add step 11
                chrMounted = true;
            }
            var (bank, motions) = LoadChara(name, baseId);
            var start = info?.Starts[i] ?? (0, 0);
            bool left = info?.StartFlipped[i] ?? false;
            var f = new Fighter
            {
                Koma = koma, Base = baseId, Archive = name, Motions = motions, Notes = new BattleNoteTrack(motions),
                Sprite = new Ov06CharaSprite(bank, motions, baseId) { Flipped = left },
                RespawnX = start.X, RespawnY = start.Y, RespawnLeft = left,
                Col3C = TeamMask(game, i, setup.PlayerCount) | 0x23C000 | 0x400000 | ((1u << i) << 4),
                Col38 = (koma.SizeNibbles & 0xF) == 1 ? 0x20u : 0,                  // FUN_02157114 (koma +0xB low nibble 1)
            };
            f.Move.X = f.Move.PrevX = start.X;
            f.Move.Y = f.Move.PrevY = start.Y;
            _moves.Add(f.Move);
            if (_params is not null)
            {
                var prm = _params(koma.Character, koma.CharaType);
                BattleFighterLink? link = null;
                if (tables is not null && attackTable is not null)
                {
                    var col = new BattleHitObject { Move = f.Move, Flags34 = 1u << i };        // FUN_02156A60: +0x34 = 1 << player
                    BattleDeck? fd = i < setup.Decks.Count && setup.Decks[i] is { } rec ? TryDeck(p.Assets, rec) : null;
                    _decks[i] = fd;
                    if (fd is not null) PrepareDeck(fd, koma);
                    link = new BattleFighterLink(i, f, col, attackTable,
                        Signed(tables.ReadRange(BattleHitReaction.StunByStateAddress, 32)),
                        U32(tables.ReadRange(BattleHitReaction.ReactionMotionsAddress, 32 * 4)),
                        Signed(tables.ReadRange(BattleHitReaction.HeavierReactionAddress, 16)),
                        fd, (a, n) => p.Sound.PlayEffect(a, n));
                    f.Col = col;
                    f.Link = link;
                    SubscribeNotes(f);
                    byte[]? charaCol = null;
                    try { charaCol = res.Read("chr/col/" + Path.GetFileNameWithoutExtension(name) + ".bin"); } catch (FileNotFoundException) { }
                    f.ColWorks = new BattleColWorks(tables, charaCol);
                    AttachCollision(f, i);
                }
                f.Chara = new BattleCharacter(f, prm, new BattleInputController(connected: i == setup.LocalPlayer), link);
                if (link is not null) link.Chara = f.Chara;
            }
            _fighters[i] = f;
            var fighter = f;
            _camera.SetTarget(i, () => (fighter.Move.X, fighter.Move.Y));       // FUN_02151FF4(i, &move +0xC)
        }
        _camera.Follow(setup.LocalPlayer);                                           // FUN_02152078(local)
        _camera.Update();                                                            // the camera task runs before the first display (inferred)

        // HUD (Battle_Add order: ComicDeckCreate → MarkerCreate → Battle_ComicDeckCreate → WindowCreate)
        for (int i = 0; i < setup.PlayerCount; i++)
            if (_decks[i] is null && i < setup.Decks.Count && setup.Decks[i] is { } d) _decks[i] = TryDeck(p.Assets, d);
        var sel = tables?.BattleRules is { } rt
            ? BattleRules.Select(setup.Kind, game.Globals, setup.PlayerCount, setup.LocalPlayer, watching: false, rt)
            : ((int Rule, int PauseKind, int WindowKind, int Count, int Local)?)null;
        if (tables?.BattleHud is { } hud)
        {
            _marker = new BattleHudMarker(p.Assets, hud, setup.PlayerCount, team: game.Globals.Battle.Raw[0x2D] != 0, symbolMode: false, symbol: 0);
            if (_decks.ElementAtOrDefault(setup.LocalPlayer) is { } me)
                _deckUi = new BattleDeckUiDisplay(p.Assets, me, setup.PlayerCount, setup.LocalPlayer, (a, b) => p.Sound.PlayEffect(a, b));
            _window = new BattleHudWindow(p.Assets, hud, sel?.WindowKind ?? 0, setup.LocalPlayer, setup.PlayerCount, _decks.ElementAtOrDefault(setup.LocalPlayer));
        }

        // music: 0x020AFEB9 → 0x26, 0x020AFF25 → 0x25, else the stage table (+6 played by FUN_0214D9C8)
        if (game.Globals.Battle.Raw[0x29] != 0) _music = 0x26;
        else if (game.Globals.Stage.Raw[0x49] != 0) _music = 0x25;
        else if (stages?.Music(setup.Stage) is { } m) _music = m.Play;

        // rules, pause and the main-task flow (Battle_Add step 5 + 13)
        if (tables?.BattleRules is { } rtab && sel is { } s)
        {
            var host = new Host(this);
            var rules = new BattleRules(game.Globals, host, (a, n) => p.Sound.PlayEffect(a, n));
            rules.Setup(s.Rule, s.Count);                                            // FUN_0214F804
            var pause = new BattlePause(s.PauseKind, rules, game.Globals, rtab, host);
            _flow = new BattleFlow(setup.Kind, s.Count, rules, pause, rtab, host);
        }
        var koWorld = new KoWorld(this);
        foreach (var f in _fighters)
            if (f?.Link is { } l) l.World = koWorld;
        else p.Log("Battle: JUS rule tables missing; the battle cannot end except by soft reset");
        game.Fade.Start(FadeKind.FromBlack, 1);                                      // FUN_02073ebc(2, 1)
        Draw();
    }

    private static BattleDeck? TryDeck(IAssetSource assets, byte[] record)
    {
        try { return BattleDeck.Load(assets, record); } catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { return null; }
    }

    private (DstxBank Bank, AlmtMotionSet Motions) LoadChara(string name, int baseId)
    {
        _res.Mount(name);
        try { _res.Mount(name[..^4] + "c.aar"); } catch (IOException) { }
        var bank = new DstxBank(_res.Read(baseId, (byte)'@'), id => _res.Read(id, (byte)'B'));
        return (bank, new AlmtMotionSet(_res.Read(baseId, (byte)'A')));
    }

    private Ov06Koma? KomaOf(BattleDeckKoma k)
    {
        foreach (var r in _komas.Records)
            if (r.Id == k.Node.Koma.Id) return r;
        return null;
    }

    /// <summary>The HP passes of the deck creation FUN_020769CC (<see cref="BattleDeck.InitBattleHp"/>: FUN_020772E4
    /// partner links, then the FUN_02077768 HP abilities). The deck's current koma comes from FUN_02077E70 (the first
    /// battle koma placed; FUN_020769CC places the leader-sealed slots first). The fighter's starting koma
    /// (Ov06Deck.StartingKoma) is checked against it and a mismatch is logged.</summary>
    private void PrepareDeck(BattleDeck deck, Ov06Koma start)
    {
        if (deck.Current is { } cur && cur.Node.Koma.Id != start.Id)
            _game.Platform.Log($"Battle: starting koma {start.Id} differs from the deck's current koma {cur.Node.Koma.Id}");
        if (_chrB is null || _tables is null) return;
        deck.InitBattleHp(_chrB, k => KomaOf(k) is { } ko && _params is not null ? _params(ko.Character, ko.CharaType) : null,
            _tables.ReadRange(0x02092E34, 8));
    }

    /// <summary>FUN_02157328 for the scene's parts: the CharaData switches to the koma's character (FUN_0215F138), the
    /// collision records and params follow (FUN_021585B8 / FUN_02157114), the note track is rebuilt (FUN_021554D0)
    /// and the motion number is kept (CharaData +0x1BC, 0 above 0x17) with the facing (FUN_02157434 / FUN_02083950).
    /// Not translated: FUN_0215C050 / FUN_021590FC (hold and status slots cleared), the +0x1E6 == 3 landing call.</summary>
    private void SwapCharacter(int player, BattleDeckKoma k)
    {
        if (_fighters[player] is not { } f || KomaOf(k) is not { } koma) return;
        int baseId = _komas.BattleCharacterBase(koma.Character);
        string? name = baseId < 0 ? null : Ov06CharaArchives.FindByBase(_game.Platform.Assets, baseId);
        if (name is null) { _game.Platform.Log($"Battle: no character archive for koma {koma.Id}"); return; }
        bool left = f.FacingLeft;
        int motion = f.Motion is >= 0 and <= 0x17 ? f.Motion : 0;
        var (bank, motions) = LoadChara(name, baseId);
        f.Koma = koma; f.Base = baseId; f.Archive = name; f.Motions = motions;
        f.Notes = new BattleNoteTrack(motions);
        SubscribeNotes(f);
        f.Sprite = new Ov06CharaSprite(bank, motions, baseId) { Flipped = left, Visible = f.Sprite.Visible };
        if (_tables is not null)
        {
            byte[]? charaCol = null;
            try { charaCol = _res.Read("chr/col/" + Path.GetFileNameWithoutExtension(name) + ".bin"); } catch (FileNotFoundException) { }
            f.ColWorks = new BattleColWorks(_tables, charaCol);
        }
        if (_params is not null) f.Chara?.ApplyParams(_params(koma.Character, koma.CharaType));
        f.Col38 = (f.Col38 & ~0x20u) | ((koma.SizeNibbles & 0xF) == 1 ? 0x20u : 0);   // FUN_02157114
        f.PlayMotion(motion);
    }

    /// <summary>Battle_ColObjCreate (via FUN_0207C988) for a fighter: its engine object follows the display node
    /// (= the move position, 24.8 → 20.12) and the collision props build works through FUN_0207D440.</summary>
    private void AttachCollision(Fighter f, int player)
    {
        var col = f.Col!;
        var obj = new BattleColObj { Owner = col, Position = () => (f.Move.X << 4, f.Move.Y << 4) };
        _colMan.Objects.Add(obj);
        f.ColObj = obj;
        f.ColProps = new BattleColProps(_colMan, obj,
            node =>
            {
                var rec = f.ColWorks!.MakeRecord(node, col, f.Records, col.Flags34, f.Col38, f.Col3C);
                f.Col38 |= rec.Flags18 & 0x18;                                      // 0x0207D760
                return rec;
            },
            () => (f.FacingLeft, false));
    }

    /// <summary>The character note callback FUN_02157A44 for the command notes (type 3 subtype 0 → 0x021568E8).</summary>
    private void SubscribeNotes(Fighter f)
    {
        if (f.Link is not { } link) return;
        f.Notes.Note += n => BattleNoteCommands.Run(n, link.Combat, link.Player, _flow);
    }

    /// <summary>Battle_CharaCreate argument +0x18 → collision +0x3C (0x0214D570–0x0214D5C2): 1 &lt;&lt; player, plus every
    /// player with the same 0x020AFEBE byte when 0x020AFEBD (teams) is set.</summary>
    private static uint TeamMask(JusGame game, int player, int count)
    {
        var raw = game.Globals.Battle.Raw;
        uint mask = 1u << player;
        if (raw[0x2D] != 0)
            for (int j = 0; j < count; j++)
                if (raw[0x2E + j] == raw[0x2E + player]) mask |= 1u << j;
        return mask;
    }

    private static sbyte[] Signed(byte[] b) => [.. b.Select(x => (sbyte)x)];
    private static uint[] U32(byte[] b) => [.. Enumerable.Range(0, b.Length / 4).Select(i => BitConverter.ToUInt32(b, i * 4))];

    private static DsigImage? Image(ResourceManager res, int id)
    {
        try { return new DstxBank(res.Read(id, (byte)'@')).Texture; } catch (FileNotFoundException) { }
        try { return new DsigImage(res.Read(id, (byte)'B')); } catch (FileNotFoundException) { }
        return null;
    }

    private bool _running;                       // FUN_0214DA44 has run (characters take input)

    public void Update()
    {
        if (Finished) return;
        var input = _game.Platform.Input;
        _flow?.UpdatePause(input);                                                  // pause task 0x82000
        bool frozen = _flow is { Pause.Paused: true };
        if (!frozen) StepWorld(input);                                              // the world tasks, main task at 0x9A000
        else _flow?.UpdateMain();
        if (_flow is { Finished: true })
        {
            _game.Globals.Director.ExitCode = _flow.ExitCode;                        // FUN_0214E11C
            Finished = true;
            return;
        }
        // HUD
        for (int i = 0; i < _decks.Length; i++)
        {
            if (_decks[i] is not { } d) continue;
            if (i == _setup.LocalPlayer) d.ApplyInput(input.Touching, input.TouchX, input.TouchY);
            d.Step();
        }
        if (_window is not null)
        {
            if (_flow is not null) _window.Time = _flow.Rules.Time;                         // battle work +0x10 (the window divides by 0x90)
            _window.Update();
        }
        _deckUi?.Update();
        if (_marker is not null)
        {
            for (int i = 0; i < _fighters.Length; i++)
                if (_fighters[i] is { } f) _marker.SetPosition(i, ToScreen(f.X >> 8, f.Y >> 8).X, ToScreen(f.X >> 8, f.Y >> 8).Y);
            _marker.CameraPlayer = _setup.LocalPlayer;
            _marker.Update();
        }
        Draw();
    }

    /// <summary>
    /// One world frame in the engine's task order. The run list (DAT_020A1094) is kept sorted ascending by priority
    /// (FUN_0201CCA0; a new task goes in front of tasks of equal priority) and the runner 0x02012A14 calls each task's
    /// vfunc 0x58 in list order, so lower priorities run first and, among equal ones, the last created runs first:
    /// characters FUN_02156DDC (0x85000, Battle_CharaCreate 0x02156A38), note tracks FUN_02155688 (0x86000, 0x021553E0),
    /// camera (0x99000, Battle_CameraCreate 0x02151BE8), battle main task (0x9A000) and KO demo (0x9B000), collision
    /// engine FUN_0207B3EC (0x9D000), hit pass FUN_0207F480 (0x9E000), move step FUN_02082E10 with the stage contact
    /// (0xA1000), moving floors (0xA4000, BattleMapMoveFloorCreate 0x02085704), the display-position copy
    /// FUN_0208317C (0xA6000; the port draws from the move position) and last the motions (FUN_0201C118, priority
    /// 0xC0000 from the motion base ctor 0x0201B988: evaluate at the current time, then advance).
    /// Not in the port: tutorial (0x83000), the deck HUD task (0x98000; the HUD runs after the world), the object
    /// manager (0x9C000 / 0x9F000 / 0xA3000), joints (0xA2000), collision cleanup (0xA5000).
    /// </summary>
    private void StepWorld(in InputState input)
    {
        int n = _fighters.Length;
        for (int i = n - 1; i >= 0; i--)                                             // 0x85000
        {
            if (_fighters[i] is not { } f) continue;
            if (_hitStop.Frozen(i)) f.Link?.HitStopFrame();                       // FUN_02156F48
            else if (f.Chara is { } c)
            {
                c.Active = _running;
                c.Update(i == _setup.LocalPlayer && _running ? input : default);
            }
        }
        for (int i = n - 1; i >= 0; i--)                                             // 0x86000
            if (_fighters[i] is { } f) f.Notes.Update(f.Sprite.Frame, f.Move, f.FacingLeft);
        _camera.Update();                                                           // 0x99000
        _flow?.UpdateMain();                                                        // 0x9A000 / 0x9B000
        if (_flow is { Finished: true }) return;
        _colMan.Step();                                                             // FUN_0207B3EC (0x9D000)
        ResolveHits();                                                              // FUN_0207F480 (0x9E000)
        foreach (var f in _fighters)
        {
            if (f is null) continue;
            // the body box: object +0x70 / +0x74 = the body node's +0x2C / +0x34 (FUN_0207D440, kept by FUN_0207B414)
            if (f.ColObj?.BodyNode is { } body) { f.Box = body.Cur; f.PrevBox = body.Prev; }
            else { f.PrevBox = f.Box; f.Box = BattleNoteTrack.BodyBox(f.Motions, f.Sprite.MotionId, f.Sprite.Frame, f.FacingLeft) ?? _defaultBox; }
        }
        _moves.Step();                                                              // 0xA1000
        foreach (var f in _fighters)
            if (f is not null && _stage is not null)
            {
                f.Contact = _stage.Contact(f.Move, f.Box, f.PrevBox ?? f.Box, f.Contact & 0x30F0, out _);
                if (f.Col is { } col) col.Flags78 = f.Contact | (col.Flags78 & 0x04200000);   // keep the guard / attack bits
            }
        _floors?.Update();                                                          // 0xA4000
        for (int i = n - 1; i >= 0; i--)                                             // motions 0xC0000
        {
            if (_fighters[i] is not { } f) continue;
            f.ColProps?.Apply(f.Motions, f.Sprite.MotionId, f.MotionStarts, f.Sprite.Frame);   // evaluate at the current time
            f.Sprite.Update();                                                      // then advance (FUN_0201BDEC)
        }
    }

    /// <summary>
    /// The hit part of FUN_0207F480 (task 0x9E000), after the engine's FUN_0207B3EC (0x9D000) built the contact lists:
    /// per object the hit-field reset (<see cref="BattleHitObject.BeginFrame"/>) and per record +0x20 / +0x22 = 0 and
    /// +0x2A bit 0 cleared when its node has no rect; FUN_0207FBD0 on each object's contact list in object order
    /// (<see cref="BattleHitResolver.Dispatch"/>), the resolve passes (FUN_02080F14 and the guard / clash passes), the
    /// sums FUN_020821C4 and the end of FUN_0207F480 (+0x2A bit 0 again, <see cref="BattleHitObject.EndFrame"/>).
    /// The characters read the result next frame (FUN_0215A978 in <see cref="BattleFighterLink.BeforeStates"/>).
    /// Not translated: the category lists other than the contacts (+0x28 …), FUN_020801FC / 02080510 / 020805E8 /
    /// 020802D0 / 02080C28, object +0x38 (0 here: its source, FUN_02156A60's argument, is not read yet).
    /// </summary>
    private void ResolveHits()
    {
        if (_hits is null) return;
        foreach (var f in _fighters)
        {
            if (f?.Col is not { } col) continue;
            col.BeginFrame();
            col.PixelX = f.X >> 8;
            col.PixelY = f.Y >> 8;
            col.FacingLeft = f.FacingLeft;
            foreach (var r in f.Records)
            {
                if (r.Node is { Count: 0 }) r.Flags2A &= 0xFE;
                r.Mask22 = 0;
                r.Mask20 = 0;
            }
        }
        var pairs = new List<BattleHitPair>();
        foreach (var f in _fighters)
            if (f?.ColObj is { } obj && (f.Col!.Flags34 & 0x10800) == 0)
                foreach (var c in obj.Contacts)
                    if (c.A.Record is { } ra && c.B.Record is { } rb)
                        pairs.Add(new BattleHitPair(ra, rb, c.Flags, c.RectA, c.RectB));
        var lists = BattleHitResolver.Dispatch(pairs);                              // FUN_0207FBD0
        _hits.ResolveAll(lists);
        foreach (var f in _fighters)
            if (f?.Col is { } c) _hits.Sum(c);
        foreach (var f in _fighters)
        {
            if (f?.Col is not { } col) continue;
            col.EndFrame();
            foreach (var r in f.Records)
                if (r.Node is { Count: 0 }) r.Flags2A &= 0xFE;
        }
    }

    public (int X, int Y) ToScreen(int wx, int wy) => _camera.ToScreen(wx, wy);

    private void Draw()
    {
        var top = _game.Platform.TopScreen;
        uint backdrop = _layers.Count > 0 && _layers[0].Bg.Image.Palette.Length > 0 ? _layers[0].Bg.Image.Palette[0] : 0xFF000000;
        top.Clear(backdrop);
        foreach (var (bg, x, y, _, _) in _layers)
        {
            var (sx, sy) = ToScreen(x, y);
            bg.DrawAt(top, sx, sy);
        }
        foreach (var f in _fighters)
        {
            if (f is null) continue;
            var (sx, sy) = ToScreen(f.X >> 8, f.Y >> 8);
            f.Sprite.Draw(top, sx, sy);
        }
        _window?.Draw(top);
        _marker?.Draw(top);
        if (StageName is null) top.DrawText(8, 8, "stage table not supplied", 0xFFFFD166);
        var bottom = _game.Platform.BottomScreen;
        bottom.Clear(0xFF0B1220);
        if (_deckUi is not null) _deckUi.Draw(bottom);
        else bottom.DrawText(8, 8, "Battle (no deck display)");
    }

    /// <summary>The scene's side of the KO states (<see cref="IBattleKoWorld"/>).</summary>
    private sealed class KoWorld(BattleScene s) : IBattleKoWorld
    {
        public bool BattleActive => s._flow?.Rules.Active ?? false;
        public bool NoRecover => ((s._flow?.Rules.Flags ?? 0) & 0x10) != 0;
        public bool SuddenDeath => s._flow?.Rules.SuddenDeath ?? false;

        /// <summary>FUN_0215CE28(chara, fell): every player i with chara +0x106 bit (1 &lt;&lt; i) (hit by its character),
        /// bit (0x10 &lt;&lt; i) (hit by its support koma: CharaData entries of kind 1 carry 0x10 &lt;&lt; player, FUN_0215F3E0) or
        /// +0x108 bit (1 &lt;&lt; i) (status damage, FUN_02159594; status slots are not ported, so 0) is an attacker. Bonus 1
        /// when attacker i's current CharaData entry +0x19 (its battle-koma index, FUN_0215F3E0) is 0 and the hit was
        /// by the character or not by status/support; when not <paramref name="fell"/>, SE 0x7A/0x55 per attacker
        /// (+ effect 0x230017, not drawn). Then <see cref="BattleFlow.PlayerKo"/> with "koma left" =
        /// FUN_02078660(deck, 0, 1), and +0x106/+0x108 = 0. The popups and statistics are not translated.</summary>
        public void Ko(int player, bool fell)
        {
            if (s._flow is null || s._fighters[player] is not { Chara: { } victim }) return;
            bool more = s._decks[player]?.NextBattleKoma(false, true) ?? false;
            int b106 = (ushort)victim.Value106, b108 = 0;
            var attackers = new List<(int, int)>();
            for (int i = 0; i < 4; i++)
            {
                bool direct = (b106 & (1 << i)) != 0, support = (b106 & (0x10 << i)) != 0, status = (b108 & (1 << i)) != 0;
                if (!direct && !support && !status) continue;
                if (!fell) s._game.Platform.Sound.PlayEffect(0x7A, 0x55);
                bool firstKoma = s._decks.ElementAtOrDefault(i)?.Current?.Index == 0;
                attackers.Add((i, firstKoma && (direct || !(status || support)) ? 1 : 0));
            }
            s._flow.PlayerKo(player, attackers.ToArray(), fell, more);
            victim.Value106 = 0;
        }
        public bool Eliminate(int player) => s._flow?.Rules.Eliminate(player) ?? false;
        public void SelfKo(int player, bool hasKomaLeft) => s._flow?.Rules.SelfKo(player, hasKomaLeft);

        public void Respawn(int player)
        {
            if (s._fighters[player] is not { } f) return;
            var m = f.Move;
            m.Vx = m.Vy = 0;
            m.X = m.PrevX = f.RespawnX;
            m.Y = m.PrevY = f.RespawnY;
            f.SetFacing(f.RespawnLeft);
        }
        public void CameraNext() => s._camera.FollowNext();
        public bool Local(int player) => player == s._setup.LocalPlayer;
        public void SwapCharacter(int player, BattleDeckKoma koma) => s.SwapCharacter(player, koma);
    }

    /// <summary>The scene's side of the flow, pause and rule interfaces.</summary>
    private sealed class Host(BattleScene s) : IBattleFlowHost, IBattlePauseHost, IBattleRuleWorld
    {
        private JusGame G => s._game;
        // IBattleFlowHost
        public bool FadeStep() => G.Fade.Step();
        public void FadeOut() => G.Fade.Start(FadeKind.ToBlack, 1);
        public void StartStageMusic() { if (s._music >= 0) G.PlayMusic(s._music, 0); }
        public void BattleBegin()
        {
            s._running = true;
            s._marker?.ShowAll(true);
            s._window?.Show(true);
            foreach (var d in s._decks) if (d is not null) d.BattleRunning = true;
        }
        public void EnterHitStop(int moverMask) => s._hitStop.Enter(moverMask, s._moves.Objects, [.. s._fighters.Select(f => f?.Move)]);
        public void LeaveHitStop() => s._hitStop.Leave(s._moves.Objects);
        public void FreezeForEnd()
        {
            s._running = false;
            foreach (var d in s._decks) if (d is not null) d.BattleRunning = false;
        }
        public void WindowOff() => s._window?.Show(false);
        public bool CommError() => false;
        public void Cleanup() => G.Platform.Sound.FadeOutMusic(0);
        public bool Watching => false;
        public void CameraTarget(int player) => s._camera.Follow(player);
        /// <summary>The demo's motion length: FUN_02153354 → FUN_02023894 plays motion resource + cell of the row's
        /// archive, and its motion-end event fires the callbacks.</summary>
        public int DemoMotionFrames(int resource)
        {
            var row = G.Tables?.BattleRules?.Demo.FirstOrDefault(d => d.Resource == (resource & ~0xFF) && d.Archive.Length > 0);
            if (row is null) return 0;
            return BattleDemo.MotionFrames(new ResourceManager(G.Platform.Assets).Mount(row.Archive), resource);
        }
        public void PlaySe(int arc, int n) => G.Platform.Sound.PlayEffect(arc, n);
        // IBattlePauseHost
        public void SoundPause(bool on) { }
        public void Freeze(bool on) { }
        public void ComicDeckVisible(bool visible) { }
        public void DimStart(bool dim) { }
        public bool DimStep() => true;
        public void ApplyCpuLevel(int level) { }
        public void DeckResume() { }
        // IBattleRuleWorld
        public bool HasKomaLeft(int player) => true;
        public int CharaState(int player) => s._fighters.ElementAtOrDefault(player)?.Chara?.Slot.Id ?? 0;
        public int CharaStateArg(int player) => 0;
        public int CurrentKomaByte41(int player) => s._fighters.ElementAtOrDefault(player)?.Koma.Character ?? 0;
        public int DeckResult(int player) => 0;
        public uint MapFlags { get; set; }
        public bool TutorialFinished => false;
        public int TrainingDamage(int which) => 0;
        public void RefillDeck(int player) { }
        public void SetCharaFlag11D(int player, bool set) { }
        public void MissionClearCheck() { }
        public void TutorialCpuSetup() { }
    }
}

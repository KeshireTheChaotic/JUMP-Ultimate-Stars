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
/// <item>Hit-stop and guard: <see cref="BattleHitStop"/>, <see cref="BattleGuard"/>.</item>
/// The frame follows the engine's task order (see <c>StepWorld</c>); the camera's first position update is the
/// camera task's own (0x99000) in the first world frame, which runs before the first draw.
/// Not wired yet: gimmicks, layer animations drawing (items: BattleScene.Items.cs).</summary>
public sealed partial class BattleScene : ISceneTask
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
        /// <summary>FUN_02083950: the node's flip (vfunc 0x5C), the boxes that are on mirrored with it (FUN_0207AA20), and FUN_0207506C:
        /// the facing swap for a character whose table word has bit 0.</summary>
        public void SetFacing(bool left)
        {
            Sprite.SetFacing(left, FacingSwap);
            Move.Node.Flipped = Sprite.Flipped;
            ColProps?.Reflip();
        }
        private readonly Dictionary<BattleDeckKoma, BattleShownNode> _nodes = [];
        /// <summary>The node part of the switch FUN_0215F138: FUN_0215F578 made a CharaData, so a node, for every battle koma. The new one takes
        /// the old one's position in whole pixels (0x0215F1E4); the old one is hidden, put to sleep and stays where it was, with the CPU's
        /// probes that were made for its koma (FUN_021751CC keeps the node of that moment).</summary>
        public void UseNode(BattleDeckKoma? koma, bool take)
        {
            if (koma is null) return;
            if (!take) { _nodes[koma] = Move.Node; return; }
            var (x, y) = (Move.ShownX / 256 * 256, Move.ShownY / 256 * 256);
            if (!_nodes.TryGetValue(koma, out var node)) _nodes[koma] = node = new BattleShownNode();
            (node.X, node.Y) = (x, y);
            Move.Node = node;
        }
        /// <summary>CharaData +0x8E: bit 0 of the battle character table word (0x020924B4 + c·8, FUN_02074728).</summary>
        public bool FacingSwap { get; set; }
        public int Motion { get; private set; }

        /// <summary>FUN_0215F278: motion base + n on the sprite node; the note track follows the motion.</summary>
        public void PlayMotion(int n)
        {
            // FUN_02157450: the props are reset first (FUN_0207A878 on chara +0x1A8 → +0x14): every slot off and every work
            // entry marked evictable (0x8000), so FUN_0207A098 can reuse entries; without it the 8-entry table fills up
            ColProps?.Reset();
            Motion = n;
            int id = Base + n;
            if (Motions.Motions.All(m => m.Id != id)) return;                  // no such motion in this set
            Sprite.SetMotion(id);
            Paused = false;                                                     // FUN_02155688: FUN_02028330 on a motion change
            Notes.SetMotion(id);
            MotionStarts++;
            // FUN_0215F278 → FUN_02023894 → FUN_0201C170 → controller vfunc 0xD4 = the binder 0x0201F11C, which applies every
            // constant track at once (property vfunc 0x24) and ends with vfunc 0xCC = 0x0201F734, which evaluates the keyed
            // tracks at time 0 (+0x38 = 0). So the props the reset above cleared are set again before the collision engine
            // (FUN_0207B414, 0x9D000) runs this frame; the motion task (0xA0000) only re-evaluates them.
            Move.MotionPosition(Motions, id, 0, true);
            Evaluate();
        }

        /// <summary>Controller vfunc 0xCC (0x0201F734): the motion's tracks at the current time, the collision props and the GN
        /// generators. At a motion start, after a jump (0x0201F9B8 / 0x0201BFF0 end with it) and in the motion task.</summary>
        public void Evaluate()
        {
            Move.MotionPosition(Motions, Sprite.MotionId, Sprite.Frame, false);
            ColProps?.Apply(Motions, Sprite.MotionId, MotionStarts, Sprite.Frame);
            Generators?.Invoke(this);
        }
        /// <summary>The GN tracks (BattleScene.Generators.cs).</summary>
        public Action<Fighter>? Generators { get; set; }

        public bool NoteTrackMotionEnded => (Notes.Flags & BattleNoteTrack.MotionStopped) != 0;   // +0x90 bit 0x10000000
        /// <summary>The sprite's motion is paused (node +0x28 bit 1: FUN_020282F4 by note type 3 sub 1; FUN_02028330
        /// resumes it on the next motion change).</summary>
        public bool Paused { get; set; }
        /// <summary>Whether <see cref="Paused"/> stops the motion. CharaData has two handles: +0xC, the node tree of the 'C' resource,
        /// whose controller plays the motions, and +8, its node SP01 (FUN_0206C6F0). FUN_0215F364 and the (3, 1) note put SP01 to
        /// sleep. A tree of one node is SP01 itself, so its motion stands still (character 73 alone: half speed while it blinks);
        /// a tree with GN nodes has a node of its own above them and the motion goes on (traced in melonDS: 0x0215F364, 0x0215693C).</summary>
        public bool ClockSleeps { get; set; }
        public bool NodeMotionFinished => Sprite.Ended;
        /// <summary>The CharaData entry's colour work (BattleCharaColour.cs); remade with the sprite on a koma switch.</summary>
        public BattleCharaColour? Colour { get; set; }
        public void SetHsv(int code) { _hsv = (code & 0xF0) != 0; Colour?.Set(code); }    // FUN_0215D6A0
        public bool HsvActive => Colour?.Mode is { } m ? m != 0 : _hsv;           // FUN_0215D6C0
        public void ClearHsv() { _hsv = false; Colour?.Clear(); }                   // +0x5C = 0, +0x54 = −1
        private bool _hsv;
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
    private readonly BattleHudWindow[] _windows = [];
    public IReadOnlyList<int> HudCorners { get; } = [];
    private readonly BattleHudMarker? _marker;
    private readonly BattleDeck?[] _decks;
    private readonly ResourceManager _res;
    private readonly Ov06KomaTable _komas;
    private readonly Func<int, int, BattleCharaParams>? _params;
    private readonly JusTables? _tables;

    /// <summary>CharaData +0x8E for battle character <paramref name="character"/>: bit 0 of 0x020924B4 + c·8 (FUN_02074728).</summary>
    private static bool FacingSwapOf(JusTables? tables, int character) =>
        tables?.BattleCharaNames is { } n && (uint)character < (uint)n.Length && (n[character].Base & 1) != 0;
    private readonly BattleChrBTable? _chrB;
    private readonly BattleDeckUiDisplay?[] _localDecks = new BattleDeckUiDisplay?[4];
    public IReadOnlyList<int> LocalSlots { get; }
    public int LocalPlayers => LocalSlots.Count;
    private bool IsExtraLocal(int i) => i > 0 && LocalSlots.Contains(i);
    public bool CanHideDeck => _tutorial is null && _flow is { Pause.Paused: false } && !_setup.Watching;
    private readonly int _music = -1;
    private readonly BattleHitResolver? _hits;
    private readonly BattleHitStop _hitStop = new();
    private readonly BattleColManager _colMan = new();
    private readonly bool _aiOn;                  // battle work +0x16E
    private readonly bool[] _cpu;                 // acStack_98: the CPU players
    private readonly Ov11.BattleAi? _ai;          // battle +0x128
    private readonly MissionClearCheck? _clearCheck;   // bin/clear.bin (FUN_02160A48)
    private readonly BattleTutorial? _tutorial;        // battle +0x13C (rule 0xC)
    private readonly BattleEffects _effects;           // CommonEffect (BattleEffects.cs)
    private readonly BattleDisplay _display = new();   // top display colour effects (BattleDisplay.cs)
    /// <summary>The CommonEffect system (CommonEffect_Init 0x0206C244 / FUN_0206C7FC), for the battle's other objects.</summary>
    public BattleEffects Effects => _effects;

    public string? StageName { get; }
    public IReadOnlyList<Fighter?> Fighters => _fighters;
    public IReadOnlyList<BattleDeck?> Decks => _decks;
    public BattleDeck? LocalDeck(int seat) => _decks.ElementAtOrDefault(seat == 0 ? _setup.LocalPlayer : seat);
    public BattleFlow? Flow => _flow;
    /// <summary>The CPU (battle +0x128), null when +0x16E is clear or the JUS tables are missing.</summary>
    public Ov11.BattleAi? Ai => _ai;
    public int CameraX => _camera.X >> 8;
    public int CameraY => _camera.Y >> 8;
    public bool Finished { get; private set; }

    public BattleScene(JusGame game, BattleSetup setup, IOv06StageTable? stages)
    {
        _game = game;
        _setup = setup;
        // 0x0214CD20 gives each character a pad and pointer. Replace only offline VS opponent
        // devices, including its sudden-death retry (0x0206ECE0). Deck copies are already filled.
        bool versus = !setup.Net && !setup.WiFi && !setup.Watching && setup.LocalPlayer == 0 &&
            (setup.Kind == 3 || setup.Kind == 8 && game.Globals.Director.BattleKind == 3);
        LocalSlots = versus ? Enumerable.Range(0, Math.Max(1, setup.PlayerCount)).Where(game.LocalPlay.IsPlayer).ToArray() : [0];
        if (versus) game.LocalPlay.LastVsMask = game.LocalPlay.PlayerMask & ((1 << setup.PlayerCount) - 1);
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
            var layerImages = new DsigImage?[3];
            for (int i = 0; i < 3; i++)
            {
                var l = info.Layers[i];
                if (l.Vram == 0) continue;
                int map = 0x400000 + i;
                if (i == 0 && setup.Kind == 7) map = 0x400003;
                var bank = BattleStageLayerView.Bank(res, 0x400100 + i);
                _layerView.Banks[i] = bank;
                var image = layerImages[i] = bank?.Texture ?? Image(res, 0x400100 + i);
                if (image is null) continue;
                _layers.Add((new TileBackground(image, Ov06PackedMap.Load(res.Read(map, (byte)'F'))), l.X, l.Y, l.Priority, i + 1));
            }
            _layerAnims = new BattleMapLayerAnims(bin, layerImages, game.Comm.Wrappers.IsActive);   // FUN_02086BD4
            _layers.Sort((a, b) => a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority) : b.Index.CompareTo(a.Index));
            bool gimmicks = game.Globals.Battle.Raw[0x2C] != 0;                     // 0x020AFEBC
            // one map work (BattleMapInit 0x02161CB4): the moving floors, walls and the grid share the bin's records
            var stageObjects = new BattleStageObjects(bin, gimmicks);                // clears record +0x15 bit 3 when off
            FindArena(stageObjects);
            _stageObjects = stageObjects;                                            // map work (conveyors, BattleScene.Gimmicks.cs)
            if (tables?.BattleCollision is { } bc)
            {
                _stage = new BattleStageCollision(stageObjects.Bin, bc, gimmicksOn: true);   // bit 3 already cleared above
                _defaultBox = new BattleBox((short)bc.DefaultBox[0], (short)bc.DefaultBox[1], (short)bc.DefaultBox[2], (short)bc.DefaultBox[3]);
                _stage.Conveyors = stageObjects.Conveyors;                            // map +0x20 (the stage contact's conveyor push)
                _stage.ConveyorSpeeds = ConveyorSpeedTable(tables);                   // 0x0209FED8 (BattleScene.StageEdge.cs)
            }
            BattleMobFile? mob = null;
            try { mob = new BattleMobFile(res.Read($"stage/{StageName}.mob")); } catch (FileNotFoundException) { }
            _mobFile = mob;                                                          // BattleMapLoadItem (BattleScene.Items.cs)
            if (tables?.BattleMoveFloorSpeeds is { } speeds && mob is not null)
                _floors = new BattleMapMoveFloors(mob, stageObjects, speeds, gimmicks);
            if (_stage is not null)
                SetUpStageObjects(game, res, tables!, mob);                          // BattleScene.StageObjects.cs
        }

        _camera = new BattleCamera(game.BattleRandom);
        _effects = new BattleEffects(res, tables, p.Log);                            // CommonEffect_Init(camera node A), Battle_Add 0x0214D3F8
        var komas = _komas = Ov06KomaTable.Load(p.Assets);
        _res = res;
        _tables = tables;
        BattleChrBTable? chrB = null;
        BattleAbilityTable? abilities = null;
        try { chrB = BattleChrBTable.Load(p.Assets); abilities = BattleAbilityTable.Load(p.Assets); } catch (FileNotFoundException) { }
        _chrB = chrB;
        _abilityTable = abilities;                                                    // help koma abilities (BattleScene.Support.cs)
        if (chrB is not null && abilities is not null && tables?.BattleWalkSpeeds is { } ws0 && tables.BattleJumpSpeeds is { } js0)
            _params = (chara, type) => new BattleCharaParams(chrB, abilities, chara, type, ws0, js0);
        _fighters = new Fighter?[setup.PlayerCount];
        _decks = new BattleDeck?[setup.PlayerCount];
        var sel = tables?.BattleRules is { } rt
            ? BattleRules.Select(setup.Kind, game.Globals, setup.PlayerCount, setup.LocalPlayer, setup.Watching, rt)
            : ((int Rule, int PauseKind, int WindowKind, int Count, int Local)?)null;
        // BattleMapLoadItem runs during BattleMapInit, before Battle_CharaCreate:
        // initial box placement must not reject future fighter spawn positions,
        // and the initial item RNG draws precede the CPU creation.
        _objMan = new BattleObjManager(_colMan, _moves)
        {
            Generators = o =>
            {
                if (o.Node is BattleItemNode item) item.StepGenerators(_effects, o);
                else if (o.Node is BattleSupportNode support) support.StepGenerators(_effects, o);
                else if (o.Node is BattleShotNode shot) shot.StepGenerators(_effects, o);
            },
        };
        try { res.Mount("chr/ChrBin.aar"); } catch (IOException) { }
        InitItems(setup.Kind, sel?.Rule ?? -1);
        bool chrMounted = false;
        var hitTables = tables is null ? null : BattleHitTables.FromArm9(tables.ReadRange);
        if (hitTables is not null)
            _hits = new BattleHitResolver(hitTables, new BattleMtRandom(game.BattleRandom), new BattleHitEventCallbacks((a, n) => p.Sound.PlayEffect(a, n), effects: _effects, report: NewHitReport(tables!)))
            { Joints = NewJoints() };                                               // Battle_ColJointManCreate 0x0207BD40 (BattleScene.Joints.cs)
        var attackTable = tables is null ? null : BattleAttackTable.Parse(tables.ReadRange(0x021712B8, 18 * 12));
        // Battle_Add: +0x16E is 0 over Wi-Fi (thunk_FUN_0208C51C); kinds 6/7 need 0x020AFEC3 > 0. The CPU flag per player: kind 5 {0, 1}, else bit i of 0x020AFEC2.
        var raw = game.Globals.Battle.Raw;
        _aiOn = !setup.WiFi && (setup.Kind is not (6 or 7) || (sbyte)raw[0x33] > 0);
        _cpu = new bool[setup.PlayerCount];
        for (int i = 0; i < setup.PlayerCount; i++)
            _cpu[i] = setup.Kind == 5 ? i == 1 : !IsExtraLocal(i) && (raw[0x32] & (1 << i)) != 0;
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
                Colour = Colour(bank),
                RespawnX = start.X, RespawnY = start.Y, RespawnLeft = left,
                Col3C = TeamMask(game, setup.Teams(game), i, setup.PlayerCount) | 0x23C000 | 0x400000 | ((1u << i) << 4),
                Col38 = (koma.SizeNibbles & 0xF) == 1 ? 0x20u : 0,                  // FUN_02157114 (koma +0xB low nibble 1)
                FacingSwap = FacingSwapOf(tables, koma.Character),
                Contact = 0x22,                                                      // Battle_CharaCreate 0x02156A38: collision +0x78 |= 0x22
            };
            f.SetFacing(left);                                                      // FUN_021570EC → FUN_02157024 → FUN_02083950(obj, +0x1EA)
            f.Move.X = f.Move.PrevX = start.X;
            f.Move.Y = f.Move.PrevY = start.Y;
            f.Move.CopyPosition();
            _moves.Add(f.Move);
            if (_params is not null)
            {
                var prm = _params(koma.Character, koma.CharaType);
                BattleFighterLink? link = null;
                if (tables is not null && attackTable is not null)
                {
                    var col = new BattleHitObject { Move = f.Move, Flags34 = 1u << i, Flags78 = f.Contact };   // FUN_02156A60: +0x34 = 1 << player
                    BattleDeck? fd = i < setup.Decks.Count && setup.Decks[i] is { } rec ? TryDeck(p.Assets, rec) : null;
                    _decks[i] = fd;
                    if (fd is not null) PrepareDeck(fd, koma);
                    if (fd?.Current is { } cur0 && HelpParams(fd, cur0) is { } hp0) prm = hp0;   // + help koma abilities (FUN_02077768)
                    link = new BattleFighterLink(i, f, col, attackTable,
                        Signed(tables.ReadRange(BattleHitReaction.StunByStateAddress, 32)),
                        U32(tables.ReadRange(BattleHitReaction.ReactionMotionsAddress, 32 * 4)),
                        Signed(tables.ReadRange(BattleHitReaction.HeavierReactionAddress, 16)),
                        fd, (a, n) => p.Sound.PlayEffect(a, n));
                    f.Col = col;
                    f.Link = link;
                    int shotPlayer = i;
                    link.ShotSlotsClear = () => ClearTrackShots(shotPlayer);            // FUN_021585B8 (BattleScene.Objects.cs)
                    link.Effects = _effects;
                    link.GaugeToOthers = v =>                                            // FUN_02158668
                    {
                        for (int k = 0; k < _decks.Length; k++) if (k != shotPlayer) _decks[k]?.AddGauge(v);
                    };
                    link.CameraQuake = (fr, ax, ay) => _camera.Quake(fr, ax, ay);
                    link.OwnEffect = n => OwnEffect(shotPlayer, n);
                    link.Joints = _hits?.Joints;                                         // FUN_0207D418 / FUN_0207D180 (BattleColJoint.cs)
                    AttachStatus(link, p.Assets, tables);                               // status slots (BattleScene.Status.cs)
                    SubscribeNotes(f);
                    byte[]? charaCol = null;
                    try { charaCol = res.Read("chr/col/" + Path.GetFileNameWithoutExtension(name) + ".bin"); } catch (FileNotFoundException) { }
                    f.ColWorks = new BattleColWorks(tables, charaCol) { EffectRecords = EffectRecords(Path.GetFileNameWithoutExtension(name)) };
                    AttachCollision(f, i);
                }
                // the pad pair FUN_02028920 / FUN_020208EC, or the CPU's 0x02173004 / 0x02173014 (acStack_98[i] && +0x16E);
                // in a communication battle every other player has FUN_020875B0 / FUN_020875D8
                bool cpuPad = _cpu[i] && _aiOn;
                f.Chara = new BattleCharacter(f, prm, new BattleInputController(connected: i == setup.LocalPlayer || IsExtraLocal(i) || cpuPad || setup.Net), link);
                // Battle_CharaCreate 0x02156A38: argument +0x1E (player == battle +0x15C, Battle_Add 0x0214CD20) →
                // Battle_CharaInfoCreate 0x0215FFE0 into chara +0x1A4
                if (i == setup.LocalPlayer) f.Chara.Info = new BattleCharaInfo();
                SetNoteSounds(f, prm);
                if (link is not null)
                {
                    link.Chara = f.Chara;
                    link.Combat.Info = f.Chara.Info;
                    SetKomaCollision(f, i, prm);
                    link.Player0Info = () => _fighters.ElementAtOrDefault(0)?.Chara?.Info;   // battle +0xDC → +0x1A4 (FUN_0215CE28)
                }
            }
            _fighters[i] = f;
            var fighter = f;
            _camera.SetTarget(i, () => (fighter.Move.X, fighter.Move.Y));       // FUN_02151FF4(i, &move +0xC)
        }
        _camera.Follow(setup.LocalPlayer);                                           // FUN_02152078(local)

        // HUD (Battle_Add order: ComicDeckCreate → MarkerCreate → Battle_ComicDeckCreate → WindowCreate)
        for (int i = 0; i < setup.PlayerCount; i++)
        {
            if (_decks[i] is null && i < setup.Decks.Count && setup.Decks[i] is { } d) _decks[i] = TryDeck(p.Assets, d);
            if (_decks[i] is not { } dk) continue;
            _fighters[i]?.UseNode(dk.Current, false);
            dk.Player = i;                                                           // +0x5F0 (Battle_CharaCreate 0x02156A38)
            dk.PlayerCount = setup.PlayerCount;                                      // manager +0x1911 (ComicDeckCreate(0, +0x158))
            if (!setup.Watching && (i == setup.LocalPlayer || IsExtraLocal(i)) && setup.Decks[i] is { } record)
            {
                // Scene 11 loads the editor's temporary record. FUN_0207069C uses +0x24 for
                // our own deck even if the communication session assigned a nonzero player id.
                int seat = i == setup.LocalPlayer ? 0 : i;
                if (setup.Kind == 5 || raw[0x20 + seat] == 0)
                    game.LocalPlay.SealBook.Restore(setup.Kind == 5 ? Ov05.KomaSealBook.Temporary : raw[0x24 + seat],
                        record, dk.Seals, dk.Nodes.Select(k => k.Node));
            }
            dk.Random = game.BattleRandom.Next;                                      // FUN_02031070(*(0x020A0DA8) + 4)
            try { dk.ChoiceTable = tables is null ? null : [.. Enumerable.Range(0, 5).Select(j => BitConverter.ToInt32(tables.ReadRange(0x0209F534u + (uint)j * 4, 4)))]; }
            catch (KeyNotFoundException) { p.Log("Battle: JUS table 0x0209F534 missing (re-run jus extract); choice-mode touches pick nothing"); }
        }
        if (tables?.BattleHud is { } hud)
        {
            // symbol counts instead of ranks: FUN_02150F68(rule), not for kinds 5 and 7 (0x0214CF10's cases leave it 0); NN = 0x020AFEA4
            bool symbols = setup.Kind is not (5 or 7) && sel is { } sr && BattleMapItems.SymbolRule(sr.Rule);
            _marker = new BattleHudMarker(p.Assets, hud, setup.PlayerCount, team: setup.Teams(game), symbols, game.Globals.Battle.I32(0x14), cornerTags: LocalPlayers > 1);
            foreach (int slot in LocalSlots)
            {
                if (setup.Watching) break;
                int player = slot == 0 ? setup.LocalPlayer : slot;
                if (_decks.ElementAtOrDefault(player) is not { } me) continue;
                var deckUi = _localDecks[slot] = new BattleDeckUiDisplay(p.Assets, me, setup.PlayerCount, player,
                    slot == 0 ? (a, b) => p.Sound.PlayEffect(a, b) : null);
                // the koma panels: ComicDeck_DispCreate main 0x02078CD4 (bottom BG0), tinted by BattleComicDeck's
                // CommonHSV values and palette entry 1 (FUN_02152974)
                if (tables is not null)
                    deckUi.Panels = new ComicDeckDisp(p.Assets, me,
                        c => (uint)c < (uint)tables.SeriesCodes.Length ? tables.SeriesCodes[c] : null,
                        k => deckUi.Tint(k),
                        k => deckUi.HighlightColour(k));
            }
            _windows = new BattleHudWindow[LocalPlayers > 1 ? setup.PlayerCount : 1];
            for (int i = 0; i < _windows.Length; i++)
            {
                int player = i == 0 ? setup.LocalPlayer : i;
                _windows[i] = new BattleHudWindow(p.Assets, hud, sel?.WindowKind ?? 0, player,
                    setup.PlayerCount, _decks.ElementAtOrDefault(player)) { CornerLayout = LocalPlayers > 1 };
            }
            _window = _windows[0];
            if (LocalPlayers > 1)
                HudCorners = SharedCamera.SpawnCorners(_fighters.Select(f => (f?.RespawnX >> 8 ?? 0, f?.RespawnY >> 8 ?? 0)).ToArray());
        }

        InitKoPopups(p.Assets, setup.Teams(game));                  // FUN_0215F744's bank (BattleScene.KoPopups.cs)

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
            _battleOverlays = new BattleOverlays(p.Assets, rtab, pause, p.Log);
        }
        // the CPU (ov11): BattleAI_Create 0x02172A60, then per player 0x02173024 and for CPUs the level (0x020AFEC4[i]),
        // mode 1 (0x021731F0) and disable bits (kinds 0/2: 0x020AFECC[i] set; others 0x0217329C(obj, 0, 0)); kind 5
        // uses level / bits 0
        if (_aiOn)
        {
            byte[]? aiParam = null;
            try { aiParam = res.Read(Ov11.BattleAiParamFile.Path); } catch (FileNotFoundException) { }
            var world = new BattleAiWorld(setup, game.Globals, i => _fighters.ElementAtOrDefault(i), i => _decks.ElementAtOrDefault(i),
                () => _flow, _stage, tables?.BattleCollision, _params, _chrB, tables, res, _colMan, () => _floorCol)
            { FieldObjectSource = AiFieldObjects, ShotSource = AiShot, ChrS = ChrS(), AbortSink = game.Halt };                // object manager / shots (Objects.cs)
            if (tables is not null)
            {
                _ai = new Ov11.BattleAi(world, Ov11.BattleAiTables.From(tables), aiParam, setup.PlayerCount, game.BattleRandom, p.Log);
                for (int i = 0; i < setup.PlayerCount; i++)
                {
                    if (_fighters[i] is null) continue;
                    var o = _ai.Bind(i, _cpu[i]);
                    if (!_cpu[i]) continue;
                    int level = setup.Kind == 5 ? 0 : (sbyte)raw[0x34 + i];
                    uint bits = setup.Kind == 5 ? 0 : (uint)game.Globals.Battle.I32(0x3C + 4 * i);
                    Ov11.BattleAi.SetLevel(o, level);                                // 0x0217319C
                    Ov11.BattleAi.SetMode(o, 1);                                     // 0x021731F0
                    if (setup.Kind is 0 or 2) _ai.SetDisabled(o, bits, true);        // 0x0217329C(obj, bits, 1)
                    else _ai.SetDisabled(o, 0, false);                               // 0x0217329C(obj, 0, 0)
                }
            }
        }
        try { _clearCheck = MissionClearCheck.Load(res); } catch (FileNotFoundException) { p.Log("Battle: bin/clear.bin missing"); }
        // rule 0xC (rule select 0x02170D9C[3]): Battle_TutorialCreate(0x020AFEA8 = setup +0x18) → battle +0x13C
        if (sel is { Rule: 0xC } && tables is not null)
            _tutorial = new BattleTutorial(new TutorialHost(this), BattleTutorialTables.FromRanges(tables.ReadRange), game.Globals.Battle.I32(0x18));
        InitObjects();                                                               // object manager + shots (BattleScene.Objects.cs)
        InitSupports();                                                              // Battle_ObjCtrlManCreate 0x02168B88 (BattleScene.Support.cs)
        InitGimmicks();                                                              // grips 0x02166B48 + gimmicks 0x02163188 (BattleScene.Gimmicks.cs)
        var koWorld = new KoWorld(this);
        foreach (var f in _fighters)
            if (f?.Link is { } l) l.World = koWorld;
        else p.Log("Battle: JUS rule tables missing; the battle cannot end except by soft reset");
        InitStatusIcons();
        StartSuddenDeath();                                                          // 0x0214D858: rules 3 / 7 (BattleScene.SuddenDeath.cs)
        if (sel is { Rule: 8 }) _flow?.Pause.ApplyCpuLevel();                         // 0x0214D904 → FUN_0214F07C: the training CPU does nothing at first
        game.Fade.Start(FadeKind.FromBlack, 1);                                      // FUN_02073ebc(2, 1)
        FrameParty();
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
        ApplyHelp(deck);                                                             // FUN_02077768's help loop (BattleScene.Support.cs)
        deck.InitAbilityEntries(k => KomaOf(k) is { } ko && _params is not null ? _params(ko.Character, ko.CharaType) : null,
            _help.GetValueOrDefault(deck));                                         // +0x49 / +0x4A..+0x4C, +0x5CC, +0x5CD
    }

    /// <summary>FUN_02157328 for the scene's parts: the CharaData switches to the koma's character (FUN_0215F138), the
    /// collision records and params follow (FUN_021585B8 / FUN_02157114), the note track is rebuilt (FUN_021554D0)
    /// and the motion number is kept (CharaData +0x1BC, 0 above 0x17) with the facing (FUN_02157434 / FUN_02083950).
    /// With +0x1E6 == 3 (guard release) the motion goes on at its next marker FF8n. The hold and the status slots are cleared
    /// by the caller (<see cref="BattleFighterLink.Request"/>).</summary>
    private void SwapCharacter(int player, BattleDeckKoma k)
    {
        if (_fighters[player] is not { } f || KomaOf(k) is not { } koma) return;
        int baseId = _komas.BattleCharacterBase(koma.Character);
        string? name = baseId < 0 ? null : Ov06CharaArchives.FindByBase(_game.Platform.Assets, baseId);
        if (name is null) { _game.Platform.Log($"Battle: no character archive for koma {koma.Id}"); return; }
        bool left = f.FacingLeft;
        int motion = f.Motion is >= 0 and <= 0x17 ? f.Motion : 0;
        var (bank, motions) = LoadChara(name, baseId);
        ResetGenerators(player);                                                    // FUN_02157328: FUN_0215F324 → FUN_0206C650 before the switch FUN_0215F138
        f.Koma = koma; f.Base = baseId; f.Archive = name; f.Motions = motions;
        f.UseNode(k, true);                                                         // FUN_0215F138, which also shows (vfunc 0xD8) and wakes the new node
        ClearTrackShots(player);                                                    // FUN_021585B8 (0x02157358)
        f.Notes = new BattleNoteTrack(motions);
        f.Sprite = new Ov06CharaSprite(bank, motions, baseId) { Visible = true };
        SubscribeNotes(f);
        f.Paused = false;
        f.FacingSwap = FacingSwapOf(_tables, koma.Character);
        f.SetFacing(left);                                                          // FUN_02157434 / FUN_02083950
        f.Colour = Colour(bank);                                                    // the new koma's CharaData colour work
        if (_tables is not null)
        {
            byte[]? charaCol = null;
            try { charaCol = _res.Read("chr/col/" + Path.GetFileNameWithoutExtension(name) + ".bin"); } catch (FileNotFoundException) { }
            f.ColWorks = new BattleColWorks(_tables, charaCol) { EffectRecords = EffectRecords(Path.GetFileNameWithoutExtension(name)) };
        }
        if (_params is not null)
        {
            var np = (_decks[player] is { } dk ? HelpParams(dk, k) : null) ?? _params(koma.Character, koma.CharaType);
            f.Chara?.ApplyParams(np);
            SetNoteSounds(f, np);
            SetKomaCollision(f, player, np);
        }
        f.Col38 = (f.Col38 & ~0x20u) | ((koma.SizeNibbles & 0xF) == 1 ? 0x20u : 0);   // FUN_02157114
        f.PlayMotion(motion);
        if (f.Chara?.LandStep == 3) { if (f.Sprite.NextMarker()) f.Evaluate(); }
    }

    /// <summary>Battle_ColObjCreate (via FUN_0207C988) for a fighter: its engine object follows the display node
    /// (FUN_0207AFDC: the position of the last copy at 0xA6000, 24.8 → 20.12) and the collision props build works through FUN_0207D440.</summary>
    private void AttachCollision(Fighter f, int player)
    {
        var col = f.Col!;
        var obj = new BattleColObj { Owner = col, Position = () => (f.Move.ShownX << 4, f.Move.ShownY << 4) };
        _colMan.Objects.Add(obj);
        f.ColObj = obj;
        f.ColProps = new BattleColProps(_colMan, obj,
            node =>
            {
                var rec = f.ColWorks!.MakeRecord(node, col, f.Records, col.Flags34, f.Col38, f.Col3C);
                f.Col38 |= rec.Flags18 & 0x18;                                      // 0x0207D760
                return rec;
            },
            () => (f.FacingLeft, f.Sprite.FlippedV));
    }

    /// <summary>The character note callback FUN_02157A44 for the command notes (type 3 subtype 0 → 0x021568E8).</summary>
    private static void SetNoteSounds(Fighter f, BattleCharaParams prm)
    {
        // FUN_02157114: track +0xA4 / +0xA6 = the koma data's +0x1E / +0x20 (CharaData entry +8 = deck entry + 0x10,
        // FUN_0215F3E0), i.e. deck entry +0x2E / +0x30 (chr_b +0x30 / +0x32 + 2·type)
        f.Notes.SeArcA4 = (short)prm.Entry2E;
        f.Notes.SeArcA6 = (short)prm.Entry30;
        if (f.ColWorks is not { } w) return;                                         // … and the PrmData's sound slots 2 / 3 (FUN_02157314)
        w.SoundArchives[2] = f.Notes.SeArcA4;
        w.SoundArchives[3] = f.Notes.SeArcA6;
    }

    /// <summary>0x02153CE8's tables (<see cref="BattleHitReport"/>); null with a tables file from before 2026-12-30.</summary>
    private BattleHitReport? NewHitReport(JusTables tables)
    {
        try { return new BattleHitReport(tables, _effects, (a, n) => _game.Platform.Sound.PlayEffect(a, n)); }
        catch (KeyNotFoundException) { _game.Platform.Log("Battle: hit effect tables 0x02171E2C not exported (re-run jus extract); hits show no effect"); return null; }
    }

    /// <summary>What FUN_02157114 (at creation and on a koma switch) puts on the collision object, the deck and the guard: the
    /// affinity classes +0x175 (koma data +3 / +4 / +5 = deck entry +0x13..+0x15), deck +0x5CF (ability bit 0x25), the resistance
    /// and weakness bits +0x44 (FUN_02083BE0: the six kinds cleared, then ov06 0x021710BC, 12 × {s8 ability bit, s8 kind, s8 row},
    /// sets main 0x02092E78[(row − 1)·6 + kind]) and the guard's set-up flag +0xF9.</summary>
    private void SetKomaCollision(Fighter f, int player, BattleCharaParams prm)
    {
        if (f.Col is not { } col) return;
        col.Class175 = (byte)((col.Class175 & 0xC0) | (f.Koma.Class(prm.Entry13) & 3) | (prm.Entry14 & 3) << 2 | (prm.Entry15 & 3) << 4);
        if (_decks[player] is { } deck) deck.GaugeFree = prm.HasAbility(0x25);
        try
        {
            byte[]? bits = _tables?.ReadRange(0x02092E78, 0x30), rows = _tables?.ReadRange(0x021710BC, 0x24);
            if (bits is not null && rows is not null)
            {
                for (int i = 0; i < 12; i++) col.Flags44 &= ~BitConverter.ToUInt32(bits, i * 4);
                for (int i = 0; i < 36; i += 3)
                    if (prm.HasAbility((sbyte)rows[i])) col.Flags44 |= BitConverter.ToUInt32(bits, (((sbyte)rows[i + 2] - 1) * 6 + (sbyte)rows[i + 1]) * 4);
            }
        }
        catch (KeyNotFoundException) { _game.Platform.Log("Battle: JUS table 0x02092E78 missing (re-run jus extract); resistances and weaknesses do nothing"); }
        if (f.Link is { } link) link.GuardState.Setup = true;
    }

    private void SubscribeNotes(Fighter f)
    {
        var notes = f.Notes;
        SubscribeShotNotes(f);                                                       // FUN_02157A44 commands 2 / 3 (BattleScene.Objects.cs)
        SubscribeItemNotes(f);                                                       // FUN_02157A44 command 0xB (BattleScene.Items.cs)
        notes.Note += n => BattleNoteActions.Run(n, notes, f, (a, b) => _game.Platform.Sound.PlayEffect(a, b), (fr, ax, ay) => _camera.Quake(fr, ax, ay));
        notes.Reset += old => BattleNoteActions.Reset(old, f);
        notes.Watch = new BattleNoteWatchHost(() => f.Col?.Flags78 ?? f.Contact,   // track +0x7C = the character (sub 5 / 7 watches)
            d => f.Col is { } c && BattleStageEdge.EdgeWithin(c, d), f.SetFacing, () => f.Col);
        AttachBranch(f);                                                             // note type 0 (BattleScene.NoteBranch.cs)
        AttachGenerators(f);                                                         // GN nodes, commands 4 / 5 (BattleScene.Generators.cs)
        if (f.Link is not { } link) return;
        notes.Note += n => BattleNoteCommands.Run(n, link.Combat, link.Player, _flow, link);
        notes.Note += n => CharacterNote(f, link, n);                                // the remaining commands (BattleScene.CharacterNotes.cs)
        notes.Note += link.StatusNote;                                               // FUN_02157A44 command 10 → FUN_02158ED0
        notes.Note += n => KoPopupNote(link.Player, n);                              // FUN_02157A44 command 0xC (BattleScene.KoPopups.cs)
    }

    /// <summary>Battle_CharaCreate argument +0x18 → collision +0x3C (0x0214D570–0x0214D5C2): 1 &lt;&lt; player, plus every
    /// player with the same 0x020AFEBE byte when the battle has teams.</summary>
    private static uint TeamMask(JusGame game, bool teams, int player, int count)
    {
        var raw = game.Globals.Battle.Raw;
        uint mask = 1u << player;
        if (teams)
            for (int j = 0; j < count; j++)
                if (raw[0x2E + j] == raw[0x2E + player]) mask |= 1u << j;
        return mask;
    }

    private static sbyte[] Signed(byte[] b) => [.. b.Select(x => (sbyte)x)];
    private static uint[] U32(byte[] b) => [.. Enumerable.Range(0, b.Length / 4).Select(i => BitConverter.ToUInt32(b, i * 4))];

    /// <summary>The CharaData colour work for a character's sprite bank (FUN_0215F578), with the flash palettes 0x020923C4.</summary>
    private BattleCharaColour? Colour(DstxBank bank)
    {
        if (_tables is null) return null;
        try
        {
            var b = _tables.ReadRange(BattleCharaColour.FlashPaletteAddress, BattleCharaColour.FlashPaletteCount * 0x20);
            var flash = new ushort[b.Length / 2];
            for (int i = 0; i < flash.Length; i++) flash[i] = BitConverter.ToUInt16(b, 2 * i);
            return new BattleCharaColour(bank.Texture, flash);
        }
        catch (KeyNotFoundException) { return null; }
    }

    internal static DsigImage? Image(ResourceManager res, int id)
    {
        try { return new DstxBank(res.Read(id, (byte)'@')).Texture; } catch (FileNotFoundException) { }
        try { return new DsigImage(res.Read(id, (byte)'B')); } catch (FileNotFoundException) { }
        return null;
    }

    private bool _running;                       // chara +0xF5: FUN_0214DA44 has run (attacks may start, FUN_02159D7C)

    public void Update()
    {
        if (!Finished) RunFrame(_game.Platform.Input, draw: true);
    }

    private void RunFrame(in InputState input, bool draw)
    {
        _ai?.LatchDevices();                                                        // pads latch before the task list (FUN_02034690)
        _tutorial?.LatchDevices();
        bool frozen = _flow is { Pause.Paused: true } or { WorldAsleep: true };            // FUN_020314C0(world +0x140)
        _tutorial?.UpdateScript(input, frozen);                                     // script + sprite node tasks (0x80000); the sprites stop with the world as before
        if (!frozen) EarlyTasks();                                                  // 0x80000 / 0x81000: the pause task has not run yet
        _flow?.UpdatePause(input);                                                  // pause task 0x82000
        frozen = _flow is { Pause.Paused: true } or { WorldAsleep: true };
        if (!frozen)
        {
            StepWorld(input);                                                       // the world tasks, main task at 0x9A000
            FrameParty();
            // A zoom changes each marker's projected offset differently. Keep the positions
            // latched by FUN_021686D8, just as FollowCamera does for the original camera.
            if (_party is not null && _marker is not null)
                foreach (var p in _marker.Players)
                {
                    var (x, y) = _party.Project(p.WorldPosition.X, p.WorldPosition.Y);
                    p.FollowCamera(x - p.ScreenX, y - p.ScreenY);
                }
        }
        else _flow?.UpdateMain();
        if (_flow is { Finished: true })
        {
            _game.Globals.Director.ExitCode = _flow.ExitCode;                        // FUN_0214E11C
            if (_setup.RestoreItems is >= 0 and var items) _game.Globals.Battle.Raw[0x2B] = (byte)items;     // kind 5, 0x0214E12A
            Finished = true;
            return;
        }
        if (_flow is { } flow) _battleOverlays?.Update(flow, _game.Globals.Save.Image);
        if (draw) Draw();
    }

    /// <summary>
    /// The tasks before the pause task: the sprite nodes' own tasks (0x80000, the default of 0x0202F378 that every sprite node
    /// keeps), each only while its group 1 &lt;&lt; player runs, and the comic deck manager FUN_02076510 (0x81000, ComicDeckCreate
    /// 0x02075FBC). They see what the frame before left: the characters where they were shown, the touches that the characters'
    /// tasks gave their decks (BattleFighterLink.BeforeStates).
    /// </summary>
    private void EarlyTasks()
    {
        for (int i = _fighters.Length - 1; i >= 0; i--)
        {
            if (_fighters[i] is not { } f || !_hitStop.Runs(1u << i)) continue;
            f.Link?.CharaWidgetTask();                                              // FUN_02159A60 / FUN_02159BEC
            StatusIconTasks(i, f);                                                  // FUN_02159A60 / FUN_02159AF4
            PursuerTask(f);                                                         // FUN_021618E4
        }
        foreach (var d in _decks) d?.Step();                                        // 0x81000
    }

    /// <summary>The marker task FUN_021686D8 (0x84000: before the characters, so it uses their last positions and the last
    /// camera). Ranks battle +0x4C, symbol counts +0x1C, 0x020AFEA0 = 9.</summary>
    private void MarkerTask()
    {
        if (_marker is null) return;
        for (int i = 0; i < _fighters.Length; i++)
        {
            if (_flow is { } flow) { _marker.RankValue[i] = flow.Rules.Rank[i]; _marker.SymbolValue[i] = flow.Rules.Score[i]; }
            if (_fighters[i] is not { } f) continue;
            var world = (X: f.X >> 8, Y: f.Y >> 8);
            _marker.Players[i].WorldPosition = world;
            var (x, y) = _party?.Project(world.X, world.Y) ?? _camera.MarkerPosition(world.X, world.Y);
            _marker.SetPosition(i, x, y);
        }
        _marker.Mode9 = _game.Globals.Battle.I32(0x10) == 9;
        _marker.CameraPlayer = _setup.LocalPlayer;
        _marker.Update();
    }

    /// <summary>
    /// One world frame in the engine's task order. The world's list (0x020A0F64 + 4) is kept sorted ascending by priority
    /// (FUN_0201CCA0; a new task goes in front of tasks of equal priority) and 0x020345D4 runs it in list order, so lower
    /// priorities run first and, among equal ones, the last created runs first:
    /// characters FUN_02156DDC (0x85000, Battle_CharaCreate 0x02156A38), note tracks FUN_02155688 (0x86000, 0x021553E0),
    /// HUD window (0x97000, Battle_WindowCreate 0x02153F68), deck display (0x98000, Battle_ComicDeckCreate 0x02152110),
    /// camera (0x99000, Battle_CameraCreate 0x02151BE8), battle main task (0x9A000) and KO demo (0x9B000), collision
    /// engine FUN_0207B3EC (0x9D000), hit pass FUN_0207F480 (0x9E000), the motions (0xA0000, <see cref="StepMotions"/>), move
    /// step FUN_02082E10 (0xA1000), joints (0xA2000), moving floors (0xA4000, BattleMapMoveFloorCreate 0x02085704), stage
    /// contact (0xA5000), the display-position copy FUN_0208317C (0xA6000) and the segment shots (0xA7000: what they move is
    /// shown a frame later). The tasks before these are <see cref="EarlyTasks"/>.
    /// </summary>
    private void StepWorld(in InputState input)
    {
        int n = _fighters.Length;
        _tutorial?.Update();                                                        // tutorial task 0x83000 (with the world tasks)
        MarkerTask();                                                               // 0x84000
        for (int i = n - 1; i >= 0; i--)                                             // 0x85000
        {
            if (_fighters[i] is not { } f) continue;
            if (_hitStop.Frozen(i)) f.Link?.HitStopFrame();                       // FUN_02156F48
            else if (f.Chara is { } c)
            {
                c.Active = _running;
                if (_tutorial?.PadOverride(i) is { } tp)                            // the tutorial's own devices (0x0206C100 / 0x0206C12C)
                {
                    var pt = _tutorial.PointerOverride(i);
                    c.Update((PadButtons)tp.Held, (PadButtons)tp.Previous, pt?.Press ?? false, pt?.Held ?? false, pt?.X ?? 0, pt?.Y ?? 0);
                    SetPadWord(i, (uint)tp.Held);
                }
                else if (_ai is not null && _cpu[i])
                {
                    var (held, prev) = _ai.Pad(i).Words;                             // the controller reads the AI's devices
                    var ptr = _ai.Pointer(i);
                    c.Update(held, prev, ptr.TouchPress, ptr.TouchHeld, ptr.X, ptr.Y);
                    SetPadWord(i, (uint)held);
                }
                else
                {
                    // Also before the start: +0xF5 only stops attacks (0x02159D7C).
                    var pin = _net is { } net ? net[i] : i == _setup.LocalPlayer ? input
                        : IsExtraLocal(i) ? _game.LocalPlay.Inputs[i] : default;
                    c.Update(pin);
                    SetPadWord(i, (uint)pin.Held);                                  // the shots' pad (shot +0x14, BattleScene.Objects.cs)
                }
                if (_decks.ElementAtOrDefault(i)?.Current is { } ck) f.Colour?.Update(ck.MaxHp, ck.Hp);   // FUN_0215F0FC (end of FUN_02156DDC)
                CharaInfoFrame(i, f);                                               // FUN_021607FC (end of FUN_02156DDC)
            }
        }
        SyncStatusIcons();                                                          // (in the characters' tasks: the status slots)
        _shots?.UpdateNoteTracks();                                                 // type-13 shot note tracks (0x86000, BattleObjShotTypes.cs)
        SupportNotes();                                                             // the support note tracks (0x86000, newer: first)
        for (int i = n - 1; i >= 0; i--)                                             // 0x86000
            if (_fighters[i] is { } f && !f.Notes.Asleep) f.Notes.Update(f.Sprite, f.Sprite.Ended, f.Move, () => f.FacingLeft);   // asleep: FUN_02155674
        ObjectsAfterNotes();                                                        // chara col +0x178/+0x17C, shots 0x88000
        GimmicksTask();                                                             // gimmick task FUN_021634FC (0x89000, BattleScene.Gimmicks.cs)
        ItemsTask();                                                                // item task FUN_021650D0 (0x8A000, BattleScene.Items.cs)
        _effects.RunTasks();                                                        // FUN_0206CEAC (0x8C000)
        _ai?.RunTasks();                                                           // ov11 tasks 0x8D000…0x96000
        foreach (var window in _windows)                                            // 0x97000
        {
            if (_flow is { Rules: var r })                                         // FUN_0215465C / FUN_02154788
            {
                window.Time = r.Time;
                (window.Work01C, window.Work020) = (r.Score[0], r.Score[1]);
                (window.Work0B8, window.Work0BC) = (r.TrainingDamage, r.TrainingDamageMax);
                (window.Work0C4, window.Work0C5) = (r.TrainingCombo, r.TrainingComboMax);
            }
            window.StatusFlag = ((_fighters.ElementAtOrDefault(window.LocalPlayer)?.Link?.Combat.Flags11D ?? 0) & 2) != 0;
            window.Update();
        }
        foreach (var ui in _localDecks) ui?.Update();                               // 0x98000
        var (nodeX, nodeY) = _camera.MarkerPosition(0, 0);
        _camera.Update();
        // FUN_021686D8 uses node B for edge arrows. Only on-screen markers are
        // reparented to node A (0x0216892C), including the current frame's quake.
        if (_party is null && _marker is not null)
        {
            var (movedX, movedY) = _camera.ToScreen(0, 0);
            _marker.FollowCamera(movedX - nodeX, movedY - nodeY);
        }
        UpdateLayerAnimations();                                                           // 0x99000
        _flow?.UpdateMain();                                                        // 0x9A000 / 0x9B000
        if (_flow is { Finished: true } or { WorldAsleep: true }) return;           // the KO frame: the later tasks no longer run
        _objMan?.RunUpdate1();                                                      // object update list 1 (0x9C000)
        _colMan.Step();                                                             // FUN_0207B3EC (0x9D000)
        ResolveHits();                                                              // FUN_0207F480 (0x9E000)
        _objMan?.RunUpdate0();                                                      // object update list 0 (0x9F000)
        foreach (var f in _fighters)
        {
            if (f is null) continue;
            // the body box: object +0x70 / +0x74 = the body node's +0x2C / +0x34 (FUN_0207D440, kept by FUN_0207B414)
            if (f.ColObj?.Body is { } body) { f.Box = body.Cur; f.PrevBox = body.Prev; }
            else { f.PrevBox = f.Box; f.Box = BattleNoteTrack.BodyBox(f.Motions, f.Sprite.MotionId, f.Sprite.Frame, f.FacingLeft) ?? _defaultBox; }
        }
        _floors?.Callbacks();                                                       // floor callbacks FUN_0208608C (object manager 0x9F000)
        _floorSprites?.Sync();
        StepMotions();                                                              // 0xA0000
        _moves.Step();                                                              // 0xA1000
        _floors?.StepMoves();                                                       // (the floors' move objects, 0xA1000)
        _jointPool.Recycle();                                                       // FUN_0207C190 → FUN_0207C3A8 (0xA2000)
        GripJoints();                                                               // kind-2 joints (grips), FUN_0207C190's first loop
        _floorCol?.Carry();                                                         // kind-0 joints FUN_0207C190 (0xA2000)
        _hits?.Joints?.Step();                                                      // kind-1 joints, FUN_0207C190's third loop
        _objMan?.RunCleanup();                                                      // object cleanup FUN_02083D70 (0xA3000)
        _floors?.SyncRecords();                                                     // FUN_020860C0 (0xA4000)
        // collision manager task FUN_0207FB60 (0xA5000): +0xFC walls FUN_0207E664, +0x100 the floor edges 0x0207F050, +0x104
        // stage contact 0x0207E864
        _stage?.Walls?.DamagePass(_reactionScale, (fr, ax, ay) => _camera.Quake(fr, ax, ay));
        EdgePass();                                                                 // BattleScene.StageEdge.cs
        foreach (var f in _fighters)
            if (f is not null && _stage is not null)
            {
                uint landed = f.Col is { } fc && _floorCol is not null ? _floorCol.LandedBits(fc) : 0;   // FUN_020802D0's 0x202
                // with the hit pass the contact works on +0x78 in place (rebuilt by FUN_0207F480, BuildEdgeListAndRebuild78)
                bool inPlace = f.Col is not null && _hits is not null;
                uint in78 = inPlace ? f.Col!.Flags78 | landed : (f.Contact & 0x30F0) | landed;
                f.Contact = _stage.Contact(f.Move, f.Box, f.PrevBox ?? f.Box, in78, out _, f.Col, f.Records);
                if (f.Col is { } col) col.Flags78 = inPlace ? f.Contact : f.Contact | (col.Flags78 & 0x04200000);
            }
        ObjectsStageContact();                                                      // the manager's other objects (list +0x28)
        QuakeAfterContact();                                                        // 0x0207EFDC: map +0x3C bit 2 (BattleScene.Gimmicks.cs)
        _hits?.Joints?.ReleaseRemoved();                                            // FUN_0207FB60's FUN_0207CCD4 loop (joints)
        _moves.CopyPositions();                                                     // FUN_0208317C (0xA6000)
        _floors?.CopyPositions();
        _shots?.SegmentTasks();                                                     // segment shots' tasks (0xA7000, BattleObjShotSegments.cs)
    }

    /// <summary>
    /// The motions and property controllers. Their priority 0xC0000 (ctor 0x0201B988) orders them only in a list of their own
    /// (0x020A1094); the world task 0x02012AB8 runs that list at 0xA0000, so before the move step (0xA1000), the joints
    /// (0xA2000) and the stage contact (0xA5000). A motion that switches a collision node off therefore releases a throw or a
    /// grip in the same frame, and an effect made by the later tasks takes its first step in the next frame. The list is newest
    /// first and a new motion goes in front (FUN_0201CCA0), where the runner has already been: the effects are stepped before
    /// the motions that make them.
    /// </summary>
    private void StepMotions()
    {
        _effects.Step(_hitStop.Runs);
        ObjectMotions();                                                           // the other objects (newer than the characters)
        for (int i = _fighters.Length - 1; i >= 0; i--)
        {
            if (_fighters[i] is not { } f) continue;
            if (!_hitStop.Runs(1u << i)) continue;                                  // motion node + pursuer: group 1 << player
            if (_pursuers.TryGetValue(f, out var pursuer)) pursuer.Node?.StepMotion();
            if (f.Paused && f.ClockSleeps) continue;                                // the node sleeps: its controller is off the run list (FUN_020123D8)
            f.Evaluate();                                                           // 0x0201C118: at the current time, collision and GN tracks
            f.Sprite.Update();                                                      // then advance (FUN_0201BDEC)
            if (!f.Sprite.LoopJumped) continue;                                     // 0x0201F7EC: back in a loop, evaluated again
            f.Evaluate();
        }
        StatusIconMotions();
        foreach (var window in _windows) window.StepMotions();
        foreach (var ui in _localDecks) ui?.StepMotions();
        _floorCol?.ApplyMotions();                                                  // the floors' motions
        if (_hitStop.Runs(BattleMapFloorSprites.TaskGroup)) _floorSprites?.Step();
        _effects.StepGenerated(_hitStop.Runs);                                      // 0xC1000: the generators' effects
    }

    /// <summary>
    /// The hit part of FUN_0207F480 (task 0x9E000), after the engine's FUN_0207B3EC (0x9D000) built the contact lists:
    /// per object the hit-field reset (<see cref="BattleHitObject.BeginFrame"/>) and per record +0x20 / +0x22 = 0 and
    /// +0x2A bit 0 cleared when its node has no rect; FUN_0207FBD0 on each object's contact list in object order
    /// (<see cref="BattleHitResolver.Dispatch"/>), the resolve passes (FUN_02080F14 and the guard / clash passes), the
    /// sums FUN_020821C4 and the end of FUN_0207F480 (+0x2A bit 0 again, <see cref="BattleHitObject.EndFrame"/>).
    /// The characters read the result next frame (FUN_0215A978 in <see cref="BattleFighterLink.BeforeStates"/>).
    /// FUN_020805E8 / FUN_020802D0 (stage objects) are GimmicksBouncePass / StageObjectsLand. The body passes FUN_020801FC / FUN_02080510 run in <see cref="BattleHitResolver.ResolveAll"/>.
    /// </summary>
    private void ResolveHits()
    {
        if (_hits is null) return;
        foreach (var f in _fighters)
        {
            if (f?.Col is not { } col) continue;
            col.BeginFrame();
            if (f.ColObj is { } at) (col.PixelX, col.PixelY) = (at.LatchedX, at.LatchedY);   // the node, not the move position
            col.FacingLeft = f.FacingLeft;
            col.Flags38 = f.Col38;                                                  // collision object +0x38 (body-push test)
            foreach (var r in f.Records)
            {
                if (r.Node is { Count: 0 }) r.Flags2A &= 0xFE;
                r.Mask22 = 0;
                r.Mask20 = 0;
            }
        }
        StageObjectsCapture();                                                      // list +0x98, floor tops, +0x78 (StageObjects.cs)
        BuildEdgeListAndRebuild78();                                                // list +0x90, the fighters' +0x78 rebuild (StageEdge.cs)
        ObjectsBeginHitPass();                                                      // the object manager's other objects (Objects.cs)
        StageObjectsBeginHitPass();                                                 // list +0x70 (walls, StageObjects.cs)
        var pairs = new List<BattleHitPair>();
        foreach (var f in _fighters)
            if (f?.ColObj is { } obj && (f.Col!.Flags34 & 0x10800) == 0)
                foreach (var c in obj.Contacts)
                    if (c.A.Record is { } ra && c.B.Record is { } rb)
                        pairs.Add(new BattleHitPair(ra, rb, c.Flags, c.RectA, c.RectB));
        ObjectPairs(pairs);
        _hits.ClearStatsRow0();                                                     // FUN_0207F480: FUN_020517FC(mgr + 0x154, 0, 0xC0)
        var lists = BattleHitResolver.Dispatch(pairs);                              // FUN_0207FBD0
        StageObjectsRoute();                                                        // its floor contacts → FUN_02080660
        _hits.ResolveAll(lists);
        GimmicksBouncePass();                                                       // FUN_020805E8 (list +0xD0, trampolines)
        StageObjectsLand();                                                         // FUN_020802D0 (list +0x80)
        _hits.BeginSum();
        foreach (var f in _fighters)
            if (f?.Col is { } c) _hits.Sum(c);
        ObjectsSum();
        _hits.EndSum();                                                             // FUN_020821C4's tail: record sums
        GripHangPass(lists);                                                        // FUN_020826A0 (list +0xA0, BattleScene.Gimmicks.cs)
        _hits.JointPass();                                                          // FUN_02082780 / FUN_02082984 (BattleColJoint.cs)
        foreach (var f in _fighters)
        {
            if (f?.Col is not { } col) continue;
            col.EndFrame();
            foreach (var r in f.Records)
            {
                if (r.Node is { Count: 0 }) r.Flags2A &= 0xFE;
                if(r.Node is {} node&&(node.Flags18&2)!=0)col.Flags40|=0x200; // FUN_0207F480 tail
            }
        }
        ObjectsEndHitPass();
    }

    public (int X, int Y) ToScreen(int wx, int wy) => _tileOrigin is { } tile ? (wx - tile.X, wy - tile.Y)
        : _party?.Project(wx, wy) ?? _camera.ToScreen(wx, wy);

    private void Draw()
    {
        var top = _game.Platform.TopScreen;
        DrawTop(top);                                                               // BG layers, OBJ, 3D layer, colour effects (Draw.cs)
        if (StageName is null) top.DrawText(8, 8, "stage table not supplied", 0xFFFFD166);
        var bottom = _game.Platform.BottomScreen;
        bottom.Clear(0xFF0B1220);
        if (_localDecks[0] is not null) DrawLocalDecks(bottom);
        else if (_comicDeckVisible) bottom.DrawText(8, 8, "Battle (no deck display)");
        _tutorial?.BottomStage.Draw(bottom);
        if (_pauseDimLevel != 0) Gfx.Shade(bottom, Gfx.BrightnessLut(_pauseDimLevel), everything: true);
        _battleOverlays?.Bottom.Draw(bottom);                                        // display 0x0203B3F4
    }

    /// <summary>The scene's side of the KO states (<see cref="IBattleKoWorld"/>).</summary>
    private sealed partial class KoWorld(BattleScene s) : IBattleKoWorld
    {
        public bool BattleActive => s._flow?.Rules.Active ?? false;
        public bool NoRecover => ((s._flow?.Rules.Flags ?? 0) & 0x10) != 0;
        public bool SuddenDeath => s._flow?.Rules.SuddenDeath ?? false;

        /// <summary>FUN_0215CE28(chara, fell): every player i with chara +0x106 bit (1 &lt;&lt; i) (hit by its character),
        /// bit (0x10 &lt;&lt; i) (hit by its support koma: CharaData entries of kind 1 carry 0x10 &lt;&lt; player, FUN_0215F3E0) or
        /// +0x108 bit (1 &lt;&lt; i) (status damage, FUN_02159594) is an attacker. Bonus 1
        /// when attacker i's current CharaData entry +0x19 (its battle-koma index, FUN_0215F3E0) is 0 and the hit was
        /// by the character or not by status/support; when not <paramref name="fell"/>, SE 0x7A/0x55 per attacker
        /// (+ effect 0x230017, not drawn). Then <see cref="BattleFlow.PlayerKo"/> with "koma left" =
        /// FUN_02078660(deck, 0, 1), and +0x106/+0x108 = 0. The KO counters +0x6C / +0x8C / +0x9C are in BattleRules.Ko; the pop-ups
        /// FUN_0215F744 (attacker: kind = bonus, in the loop; victim: kind 2 after it) are BattleScene.KoPopups.cs.</summary>
        public void Ko(int player, bool fell)
        {
            if (s._flow is null || s._fighters[player] is not { Chara: { } victim }) return;
            bool more = s._decks[player]?.NextBattleKoma(false, true) ?? false;
            int b106 = (ushort)victim.Value106, b108 = victim.Value108;
            var attackers = new List<(int, int)>();
            for (int i = 0; i < 4; i++)
            {
                bool direct = (b106 & (1 << i)) != 0, support = (b106 & (0x10 << i)) != 0, status = (b108 & (1 << i)) != 0;
                if (!direct && !support && !status) continue;
                if (!fell)
                {
                    s._fighters[i]?.Link?.AbilityEvent(0xC);                       // FUN_0215FC78(attacker +0x130, 0xC)
                    s._fighters[i]?.Link?.SpawnEffect(0x230017, true);              // FUN_0215F6E4(attacker, 0x230017, 1)
                    s._game.Platform.Sound.PlayEffect(0x7A, 0x55);
                }
                bool firstKoma = s._decks.ElementAtOrDefault(i)?.Current?.Index == 0;
                int bonus = firstKoma && (direct || !(status || support)) ? 1 : 0;
                attackers.Add((i, bonus));
                s.KoPopup(i, bonus);                                                // FUN_0215F744(attacker, bonus) (BattleScene.KoPopups.cs)
            }
            s.KoPopup(player, 2);                                                   // FUN_0215F744(chara, 2), before FUN_02153A18
            int dropped = s._flow.PlayerKo(player, attackers.ToArray(), fell, more,
                ((s._fighters[player]!.Col?.Received154 ?? 0) & 0xC0) != 0);              // FUN_0215AF04 / FUN_0215AF1C → +0x8C
            s.KoDrops(player, fell, dropped);                                       // FUN_0215CE28's item drops (BattleScene.Items.cs)
            victim.Value106 = 0;
            victim.Value108 = 0;
        }
        public bool Eliminate(int player) => s._flow?.Rules.Eliminate(player) ?? false;
        public void SelfKo(int player, bool hasKomaLeft) => s._flow?.Rules.SelfKo(player, hasKomaLeft);
        public void WaitDrops(int player) => s.WaitDrops(player);
        public void KoPopup(int player, int kind) => s.KoPopup(player, kind);

        public void Respawn(int player)
        {
            if (s._fighters[player] is not { } f) return;
            var m = f.Move;
            m.Vx = m.Vy = 0;
            m.X = m.PrevX = f.RespawnX;
            m.Y = m.PrevY = f.RespawnY;
            f.SetFacing(f.RespawnLeft);
        }
        public void SnapPursuer(int player) => s.SnapPursuer(player);              // FUN_02161888 (BattleScene.CharacterOverlays.cs)
        public void HoldCamera(int player, bool on) => s._camera.Hold(player, on);   // DAT_02172968 +0x2E bit 0
        public void CameraNext() => s._camera.FollowNext();
        public bool Local(int player) => player == s._setup.LocalPlayer;
        public void CancelHitStop() => s._flow?.CancelHitStop();
        public void SwapCharacter(int player, BattleDeckKoma koma) => s.SwapCharacter(player, koma);
        public void ResetGenerators(int player) => s.ResetGenerators(player);       // FUN_0206C650 (BattleScene.Generators.cs)
    }

    /// <summary>The scene's side of the flow, pause and rule interfaces.</summary>
    private sealed class Host(BattleScene s) : IBattleFlowHost, IBattlePauseHost, IBattleRuleWorld
    {
        private JusGame G => s._game;
        // IBattleFlowHost
        public bool FadeStep() => G.Fade.Step();
        public void FadeOut() => G.Fade.Start(FadeKind.ToBlack, 1);
        public void StartStageMusic()
        {
            s._display.SetAlphaBlend(1, 0x3E);                                       // FUN_0214D9C8 → FUN_0214DA28(top display, 1, 0x3E)
            if (s._music >= 0) G.PlayMusic(s._music, 0);
        }
        public void BattleBegin()
        {
            s._running = true;
            s._marker?.ShowAll(true);
            foreach (var window in s._windows) window.Show(true);
            foreach (var d in s._decks) if (d is not null) d.BattleRunning = true;
        }
        public void MarkerPulse(bool on)
        {
            // A watcher (slot 4..7) has no marker. The original writes behind its four records there: for slot 4 that replaces
            // the marker task's function, for 5..7 it hits other memory. That memory error is not copied.
            if (s._setup.LocalPlayer >= s._setup.PlayerCount) return;
            if (on) s._marker?.StartPulse(s._setup.LocalPlayer);
            else s._marker?.StopPulse(s._setup.LocalPlayer);
        }
        public void EnterHitStop(int moverMask)
        {
            s._objMan?.FreezeMoves(true);                                            // FUN_02083810(1)
            s._shots?.Freeze();                                                      // FUN_0216AC78
            if (s._stage is { } st) st.MapFlags |= 8;                                // FUN_02162D18(battle +0x104 = the map): conveyors off
            if (s._supports is { } sp) sp.Asleep = true;                             // FUN_02168CCC
            s._hitStop.Enter(moverMask, s._moves.Objects, [.. s._fighters.Select(f => f?.Move)]);
        }
        public void LeaveHitStop()
        {
            s._objMan?.FreezeMoves(false);                                           // FUN_02083810(0)
            s._shots?.Thaw();                                                        // FUN_0216ACA0
            if (s._stage is { } st) st.MapFlags &= ~8u;                              // FUN_02162D28
            if (s._supports is { } sp) sp.Asleep = false;                            // FUN_02168CE0
            s._hitStop.Leave(s._moves.Objects);
            BattleDisplay.SetMasterBrightness(G.Platform.TopScreen, 0);             // FUN_0214E374(top display, 0) at 0x0214DD2A
        }
        public void HitStopDisplay(int value) => BattleDisplay.SetMasterBrightness(G.Platform.TopScreen, value);   // FUN_0214E22C
        public void FreezeForEnd()
        {
            s._running = false;
            foreach (var d in s._decks) if (d is not null) d.BattleRunning = false;
        }
        public void WindowOff() { foreach (var window in s._windows) window.Show(false); }
        public bool CommError() => s.CommunicationError;                           // FUN_02086BD4() && FUN_02086C4C()
        public void Cleanup()
        {
            s.CharaInfoPopularSet();                                                 // 0x0214DFFC → FUN_02156DC4 → 0x0216002C
            G.Platform.Sound.FadeOutMusic(0);
            G.Platform.Sound.PauseSequences(false);
            s._tutorial?.Destroy();                                                  // 0x0214DFFC → 0x021512E4
            s._effects.Clear();                                                      // FUN_0206C5B4
            s._items?.DestroyAll();                                                  // FUN_021620C0 → FUN_02164CA8 → FUN_02165490
        }
        public bool Watching => s._setup.Watching;                                  // FUN_02087724() == 2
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
        public void SoundPause(bool on) => G.Platform.Sound.PauseSequences(on);
        public void Freeze(bool on) { }                                              // FUN_0214E1D4 / FUN_0214E204: RunFrame leaves the world out while paused
        public void ComicDeckVisible(bool visible) => s._comicDeckVisible = visible;
        public void DimStart(bool dim) => s.StartPauseDim(dim);
        public bool DimStep() => s.StepPauseDim();
        public void ApplyCpuLevel(int level)
        {
            if (s._ai is not { } ai) return;
            foreach (var player in ai.Players.Skip(1))
                if (player is not null) Ov11.BattleAi.SetMode(player, level); // FUN_0214F07C → 0x021731F0
        }

        public void DeckResume()
        {
            if (s._decks[0] is { } deck) deck.TouchDown = deck.TouchPrevious = true; // FUN_0214EA00
        }
        // IBattleRuleWorld
        public bool HasKomaLeft(int player) =>
            s._decks.ElementAtOrDefault(player)?.NextBattleKoma(false, true) == true; // FUN_02078660(deck, 0, 1)
        public int CharaState(int player) => s._fighters.ElementAtOrDefault(player)?.Chara?.Slot.Id ?? 0;
        public int CharaStateArg(int player) => s._fighters.ElementAtOrDefault(player)?.Link?.Combat.Reaction ?? 0;   // chara +0x100
        public int CurrentKomaByte41(int player) => s._decks.ElementAtOrDefault(player)?.Current?.Character ?? 0;     // deck +0x56C → +0x41
        public int DeckResult(int player) => s._decks.ElementAtOrDefault(player)?.Nodes   // FUN_020789C0: the leader's character
            .FirstOrDefault(k => k.Kind == 0 && (k.Node.Flags & 0x10) != 0)?.Character ?? 0;
        public uint MapFlags                                                        // battle +0x104 = the map, +0x3C
        {
            get => s._stage?.MapFlags ?? 0;
            set { if (s._stage is { } st) st.MapFlags = value; }
        }
        public bool TutorialFinished => s._tutorial?.Finished ?? false;
        public int TrainingDamage(int which) => s._hits?.TrainingDamage(which) ?? 0;   // FUN_02150E74 (BattleHitStats.cs)
        public void RefillDeck(int player)                                          // 0x02150D70
        {
            if (s._fighters.ElementAtOrDefault(player)?.Link is not { } link) return;
            link.DeckHeal(link.Combat, 0x80);                                       // FUN_020783CC(deck, 0x80)
            link.DeckGauge(link.Combat, 0x200);                                     // FUN_020781E4(deck, 0x200)
        }
        public void SetCharaFlag11D(int player, bool set)
        {
            if (s._fighters.ElementAtOrDefault(player)?.Link is not { } link) return;
            if (set) link.Combat.Flags11D |= 1; else link.Combat.Flags11D &= 0xFE;
        }
        /// <summary>FUN_02160A48 on chara 0's BattleCharaInfo (<see cref="Ov06.MissionClearCheck"/>).</summary>
        public void MissionClearCheck()
        {
            if (s._clearCheck is null || s._flow is null) return;
            s._clearCheck.Run(s._game.Globals, s._flow.Rules, s._setup.PlayerCount, new MissionClearWorld(s));
        }
        /// <summary>0x02150684 with +0x16E (read from the Thumb bytes): ov11 0x021731F0(+0x130, 1) — r1 still holds the 1
        /// set at 0x0215068A — then 0x0217329C(+0x130, −1, 1). +0x130 = battle +0x12C + 4 = player 1's AI object.</summary>
        public void TutorialCpuSetup()
        {
            if (s._ai is not { } ai || ai.Players.Length < 2) return;
            Ov11.BattleAi.SetMode(ai.Players[1], 1);
            ai.SetDisabled(ai.Players[1], 0xFFFFFFFF, true);
        }
    }

    /// <summary>What FUN_02160A48 reads: chara 0 (+0x1A4 BattleCharaInfo, created by Battle_CharaCreate only when its
    /// argument +0x1E is set, i.e. for the local player) and player 0's deck (battle +0x118).</summary>
    private sealed class MissionClearWorld(BattleScene s) : IMissionClearWorld
    {
        private BattleDeck? Deck => s._decks.ElementAtOrDefault(0);
        private BattleCharaInfo? Info => s._fighters.ElementAtOrDefault(0)?.Chara?.Info;
        public bool HasCharaInfo => Info is not null;
        /// <summary>The counters are kept (<see cref="BattleCharaInfo"/>), 0x18 by the support object's FUN_02157958
        /// (BattleFighterLink.Support.cs).</summary>
        public bool CharaInfoCountersKept => true;
        public int CharaInfoCounter(int id) => Info?.Counter(id) ?? 0;
        public (int Hp, int MaxHp) CurrentKomaHp => Deck?.Current is { } k ? (k.Hp, k.MaxHp) : (0, 0);
        public IReadOnlyList<MissionKoma> DeckKoma => Deck is { } d
            ? [.. d.Nodes.Select(k => new MissionKoma(k.Kind, k.Hp, k.MaxHp, k.Class, (sbyte)k.Node.Koma.ShapeGroup))] : [];
        /// <summary>FUN_02077610: +0x5DD counts every list node, +0x5E0/1/2 the kinds 0/1/2.</summary>
        public int DeckCount => Deck?.Nodes.Count ?? 0;
        public int DeckBattleCount => Deck?.Nodes.Count(k => k.Kind == 0) ?? 0;
        public int DeckSupportCount => Deck?.Nodes.Count(k => k.Kind == 1) ?? 0;
        public int DeckHelpCount => Deck?.Nodes.Count(k => k.Kind == 2) ?? 0;
        public int GaugeLevelMax => Deck?.GaugeLevelMax ?? 0;
        public int GaugeLevel => Deck?.GaugeLevel ?? 0;
    }
}

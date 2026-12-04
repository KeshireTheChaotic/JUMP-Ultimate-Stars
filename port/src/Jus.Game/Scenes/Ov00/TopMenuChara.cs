using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Scenes.Ov00;

/// <summary>
/// TopMenuChara.cpp (overlay 0): the battle characters of a random usable deck running about on TopMenu's
/// touch screen (the main 2D engine, display 0x0203B3E4, which TopMenu puts on the bottom LCD), with the
/// deck's name. TopMenu_CharaCreate 0x02155CB4 (work 0x224 bytes), destroyed by FUN_0215608C.
///
/// Translated:
/// - Create 0x02155CB4: every save deck (count FUN_02071F54 = save +0xAB4, record FUN_02071F10 = save
///   +0xB04 + n·0x5C) is loaded into a ComicDeck (FUN_020769CC) and kept in the list +0x140 when FUN_0207879C
///   returns 0 (usable; count +0x208). Then the deck object is reset (FUN_02076C18) and named "" (FUN_02076C7C,
///   0x02161318); with a usable deck one is drawn at random (FUN_02156060 = MT19937 FUN_02031070 mod n,
///   FUN_0200D338) into +0x20C and loaded. Slots: box size 0x20 × 0x30 (+0xC/+0xE), rank +0x218 = i. Ends
///   with FUN_02156180 (change request, with 0 characters).
/// - Change request FUN_02156180: active flags +0x35 cleared, +0x21E = 1 (leave), task FUN_02156378.
/// - Change task 0x02156378: until every slot has left (+0x44) it runs the frame task 0x021561D0. Then:
///   with more than one usable deck a different one is drawn (loop until ≠ +0x20C) and loaded; FUN_02078C34
///   lists up to 4 (character id = node +0x41, CharaData type = koma +8) of the deck's battle koma (node +0x40
///   == 0) in list order (+0x214 = count, unchanged when the list is empty); +0x21F = 1 (renew the name);
///   the old characters are destroyed (FUN_02156918) and, per slot i &lt; count, CharaData_Create(type, id,
///   display 0x0203B3E4, 0, 0) is parented to the feet node +0x12C, motion +0 (FUN_021568DC), draw priority
///   0x60 (FUN_02156960); x target +0x38 = clamp(0x80 + i·(0x90 / {0,2,2,2,3}[count])·8, 0x80, 0x500)
///   (table 0x021612E0, FUN_0200D12C), x = −0x100 − target, y = 0, state run-in. Then the frame task again.
/// - Frame task 0x021561D0: each slot's state function, request +0x10 = 0, node position (x &gt;&gt; 3, y &gt;&gt; 3)
///   (1/8 px units), touch box at (node x + parent x − 16, node y + parent y − 48) (truncating /4096). The
///   first slot touched this frame (+0x32) moves to rank 0, the ranks in front of its old rank move back by
///   one; every slot's draw priority = 0x60 + rank (FUN_02156960).
/// - States (motion = CharaData +0x88 base + n, FUN_021568DC; +0x31 = entered this frame, FUN_02156944):
///   run-in 0x02156D48 (+1, v = 0x50; step; past the target: x = target, v = 0, active +0x35, idle);
///   idle 0x02156984 (+0; leave request +0x21E → leave; request 1 held, 3 jump, 2 walk); held 0x02156A24
///   (+3; request 2 walk, 0 idle); walk 0x02156A84 (+1; request 3 jump; clamped or v = 0 → idle); jump
///   0x02156B74 (+4, airborne +0x33; prevY = y, y += vy, vy += 5, step; y ≥ 1 → y = vy = 0, land); land
///   0x02156C48 (+7, v = vy = 0; from the 17th frame on, when the motion has stopped → idle); leave
///   0x02156CD4 (+6; y += vy, vy += 5 until y &gt; 0x880, then +0x44 = 1 and the empty state 0x02156D44).
/// - Step FUN_02156B10 / FUN_02156DB4: x += v; facing (FUN_0207506C: v ≤ 0 → flipped, &gt; 0 → not; read
///   back from drawable +0x48, FUN_02156E50); v decays by 1 toward 0; x clamped to 0x80..0x500 (v = 0, true),
///   else true when v = 0.
/// - Touch task 0x02156E64 (pointer device FUN_020208EC(0): vfunc 0x128 = touch bits now 0x020493A4, 0x130 =
///   new touch 0x02049388): without touch the held slot +0x120 is dropped; on a new touch (and no active held
///   slot) the active slot whose box contains the point (inclusive, FUN_02157110/02157124) with the smallest
///   draw priority (drawable +6 = prio &gt;&gt; 4, FUN_02156048; ties: the later slot) is held. While held: dx =
///   touch x − x/8, dy = touch y − y/8 − 0xB6; on the ground dx ≥ 9 (x &lt; 0x500) → v = dx + 6, walk; dx &lt; −8
///   (x &gt; 0x80) → v = dx − 6, walk; else dy &lt; −40 → vy = max(dy/3 − 16, −80), jump; in the air the same dx
///   tests give v = dx &gt;&gt; 2 (request walk, which the jump state ignores).
/// - Deck name (text node +0x130, font/js8font.aft, width 0x100, alignment 0, palette 0, draw priority 0x60,
///   at (256, 184)): update 0x021566C8: when +0x21F is set and x ≥ 256: x = −256, a 15-frame 'LI'
///   "Position.x" controller to 0 (FUN_021567DC → FUN_02013BD4 → jus_TagIPMV flags 0xB), clear + print the
///   deck name (deck +0x5FE), +0x21F = 0, then 0x0215683C: when +0x21F is set and x ≥ 0: controller to 256,
///   back to 0x021566C8.
///
/// Not translated (with the reason):
/// - The jump's call of motion vfunc 0xFC (0x0201C06C, jump to the next "Marker" key) once the character
///   starts falling: the Marker track is not read (the battle port has the same gap); the jump motion plays on.
/// - Motion vfunc 0x68 (stop flag +0x28) in the land state: where the engine sets it at a motion's end is not
///   read; as in the battle port (BattleScene.Fighter.NodeMotionFinished) the end of a non-looping motion stands
///   for it.
/// - CharaData's facing texture swap (CharaData +0x8E from the arm9 table 0x020924B4 bit 0, FUN_020750D0) and
///   the character table itself: the archive is found from data like the battle does
///   (<see cref="Ov06KomaTable.BattleCharacterBase"/>, <see cref="Ov06CharaArchives.FindByBase"/>).
/// - CommonEffect_Init, DAT_020AFC41, ComicDeckCreate(0, 1) (+0x134) and the two engine frames
///   (DAT_020A0E18) the change task spends while loading: no visible effect on this screen was found.
/// </summary>
public sealed class TopMenuChara
{
    public const int SlotCount = 4;
    public const int FeetY = 0xB6;                          // parent node FUN_02020D90 at (0, 0xB6000)

    /// <summary>One 0x48-byte slot.</summary>
    public sealed class Slot
    {
        public Action<Slot>? State;                         // +0x00
        public CustomWidget? Node;                          // +0x04 CharaData (its sprite node +8)
        public Ov06CharaSprite? Sprite;
        public AlmtMotionSet? Motions;
        public int Base;                                    // CharaData +0x88
        public int BoxX, BoxY, BoxW = 0x20, BoxH = 0x30;    // +0x08 / +0x0A / +0x0C / +0x0E
        public int Request;                                 // +0x10
        public int Index;                                   // +0x14
        public int X, Y, PrevY, Vy, V;                      // +0x18 / +0x1C / +0x20 / +0x24 / +0x28 (1/8 px)
        public int TouchX, TouchY;                          // +0x2C / +0x2E
        public int LandCount;                               // +0x30
        public bool Entered;                                // +0x31
        public bool Touched;                                // +0x32
        public bool Airborne;                               // +0x33
        public bool Rising;                                 // +0x34
        public bool Active;                                 // +0x35
        public int Target;                                  // +0x38
        public bool Left;                                   // +0x44
        public string StateName => State?.Method.Name ?? "";
    }

    private readonly JusGame _game;
    private readonly ResourceManager _res;
    private readonly int _plane;
    private readonly Widget _feet;                          // +0x12C
    private readonly TextWidget _name;                      // +0x130
    private readonly ComicDeck _deck;                       // +0x138
    private readonly Ov06KomaTable _komas;
    private readonly List<int> _usable = [];                // +0x140 (count +0x208)
    private readonly Dictionary<int, (DstxBank Bank, AlmtMotionSet Motions)?> _charas = [];
    private bool _chrMounted;
    private Action _task;                                   // the task at +0x124
    private int _current;                                   // +0x20C
    private int _count;                                     // +0x214
    private readonly int[] _rank = new int[SlotCount];      // +0x218
    private bool _leave;                                    // +0x21E
    private bool _renewName;                                // +0x21F
    private Slot? _held;                                    // +0x120

    public Slot[] Slots { get; } = [new(), new(), new(), new()];
    public int Count => _count;
    public int UsableDecks => _usable.Count;
    public int CurrentDeck => _usable.Count == 0 ? -1 : _usable[_current];
    public IReadOnlyList<int> Ranks => _rank;
    public TextWidget NameWidget => _name;
    public bool Changing => _task != FrameTask;

    public TopMenuChara(JusGame game, Stage stage, int plane, ResourceManager res)
    {
        _game = game;
        _res = res;
        _plane = plane;
        var assets = game.Platform.Assets;
        try
        {
            var t = game.Tables?.ReadRange(0x021612E0, 5 * 4);
            if (t is not null) _spacing = [.. Enumerable.Range(0, 5).Select(k => BitConverter.ToInt32(t, 4 * k))];
        }
        catch (KeyNotFoundException) { }
        if (_spacing is null) game.Platform.Log("TopMenuChara: table 0x021612E0 not in the data (re-run jus extract); no characters");
        _komas = Ov06KomaTable.Load(assets);
        _deck = new ComicDeck(KomaTable.Load(assets), KomaShapes.Load(assets));
        var save = game.Globals.Save.Image.Data;
        int decks = save[0xAB4];                                                       // FUN_02071F54
        for (int i = 0; i < decks; i++)
        {
            _deck.Load(save.AsSpan(0xB04 + i * ComicDeck.RecordSize, ComicDeck.RecordSize)); // FUN_02071F10 + FUN_020769CC
            if (_deck.Validity() == 0) _usable.Add(i);                                   // FUN_0207879C
        }
        _deck.Reset();                                                                   // FUN_02076C18, name "" (0x02161318)
        if (_usable.Count != 0)
        {
            _current = Random(_usable.Count);
            LoadDeck(_usable[_current]);
        }
        // the deck name: font/js8font.aft, width 0x100 (vfunc 0x88), alignment 0 (0x84), palette 0 (0xA8)
        var font = AlftFont.Load(assets, "font/js8font.aft");
        _name = stage.Add(new TextWidget(new TextCanvas(font, 0x100, font.CellHeight) { Alignment = 0, PaletteIndex = 0 })
            { Layer = plane, DrawPrio = 0x60000, OnUpdate = NameSlideOut });
        _name.X = 0x100000;
        _name.Y = 0xB8000;
        _feet = stage.Add(new Widget { Layer = plane });
        _feet.X = 0;
        _feet.Y = FeetY << 12;
        for (int i = 0; i < SlotCount; i++) _rank[i] = i;
        _task = FrameTask;
        RequestChange();                                                                 // FUN_02156180
    }

    /// <summary>One frame of the two tasks (+0x124 then the touch task +0x128, in creation order).</summary>
    public void Update()
    {
        _task();
        TouchTask();
    }

    /// <summary>FUN_02156060: the game RNG (MT19937 FUN_02031070) modulo n (FUN_0200D338).</summary>
    private int Random(int n) => (int)BattleDiv.UMod(_game.BattleRandom.Next(), (uint)n);

    private void LoadDeck(int index)
    {
        var save = _game.Globals.Save.Image.Data;
        _deck.Load(save.AsSpan(0xB04 + index * ComicDeck.RecordSize, ComicDeck.RecordSize));
    }

    /// <summary>FUN_02156180 (top_jp's handler 0x02155C30 calls it too).</summary>
    public void RequestChange()
    {
        for (int i = 0; i < _count; i++) Slots[i].Active = false;
        _leave = true;
        _task = ChangeTask;
    }

    /// <summary>0x02156378.</summary>
    private void ChangeTask()
    {
        for (int i = 0; i < _count; i++)
            if (!Slots[i].Left) { FrameTask(); return; }
        for (int i = 0; i < _count; i++) Slots[i].Left = false;
        if (_usable.Count > 1)
        {
            int n = _current;
            while (n == _current) n = Random(_usable.Count);
            _current = n;
            LoadDeck(_usable[n]);
        }
        // FUN_02078C34: up to 4 battle koma in list order
        var list = new List<(int Character, int Type)>();
        if (_deck.Placed.Count != 0)
        {
            foreach (var node in _deck.Placed)
            {
                if (node.Kind != 0) continue;
                list.Add((node.Koma.Character, node.Koma.ShapeGroup));
                if (list.Count > 3) break;
            }
            _count = list.Count;
        }
        _renewName = true;
        if (_spacing is null) _count = 0;                                                // no table: no characters
        for (int i = 0; i < SlotCount; i++) Destroy(Slots[i]);                          // FUN_02156918
        for (int i = 0; i < SlotCount; i++)
        {
            if (i >= _count || i >= list.Count) continue;
            var s = Slots[i];
            Create(s, list[i].Character);
            SetPrio(s, 0);                                                               // FUN_02156960(slot, 0)
            s.Index = i;
            int x = 0x80 + i * BattleDiv.Div(0x90, _spacing![_count]) * 8;
            if (x < 0x80) x = 0x80;
            if (x > 0x500) x = 0x500;
            s.Target = x;
            s.X = -0x100 - x;
            s.Y = 0;
            s.Entered = true;
            s.State = RunIn;
            PlaceNode(s);
        }
        _task = FrameTask;
        _leave = false;
        FrameTask();
    }

    /// <summary>Table 0x021612E0 (5 × s32 divisors by character count; exported by jus extract).</summary>
    private readonly int[]? _spacing;

    /// <summary>CharaData_Create(type, id, 0x0203B3E4, 0, 0) (types 3–7 → FUN_02074728): the SP01 sprite with
    /// bank and motions at the character's base, parented to the feet node (vfunc 0xD4), shown (FUN_02074C98).</summary>
    private void Create(Slot s, int character)
    {
        int baseId = _komas.BattleCharacterBase(character);
        if (!_charas.TryGetValue(baseId, out var c))
        {
            c = null;
            string? name = baseId < 0 ? null : Ov06CharaArchives.FindByBase(_game.Platform.Assets, baseId);
            if (name is not null)
            {
                if (!_chrMounted) { _res.Mount("chr/ChrArc.aar"); _chrMounted = true; }
                _res.Mount(name);
                try { _res.Mount(name[..^4] + "c.aar"); } catch (IOException) { }
                try
                {
                    var bank = new DstxBank(_res.Read(baseId, (byte)'@'), id => _res.Read(id, (byte)'B'));
                    c = (bank, new AlmtMotionSet(_res.Read(baseId, (byte)'A')));
                }
                catch (FileNotFoundException) { }
            }
            if (c is null) _game.Platform.Log($"TopMenuChara: no sprite for character {character} (base 0x{baseId:X})");
            _charas[baseId] = c;
        }
        s.Base = baseId;
        if (c is not { } cd) { s.Sprite = null; s.Node = null; return; }
        var sprite = new Ov06CharaSprite(cd.Bank, cd.Motions, baseId);
        s.Sprite = sprite;
        s.Motions = cd.Motions;
        s.Node = _feet.Add(new CustomWidget((w, screen) =>
        {
            var (wx, wy) = w.WorldPosition;
            sprite.Draw(screen, wx >> 12, wy >> 12);
        }) { Layer = _plane, OnUpdate = _ => sprite.Update() });
        SetMotion(s, 0);
    }

    /// <summary>FUN_02156918 (FUN_02074608 destroys the CharaData).</summary>
    private static void Destroy(Slot s)
    {
        s.Node?.Destroy();
        s.Node = null;
        s.Sprite = null;
        s.Motions = null;
        s.Active = false;
    }

    /// <summary>FUN_021568DC: motion CharaData +0x88 + n (FUN_02023894; vfunc 0x6C clears the stop flag).</summary>
    private static void SetMotion(Slot s, int n)
    {
        if (s.Sprite is not { } sp || s.Motions is not { } ms) return;
        int id = s.Base + n;
        if (ms.Motions.Any(m => m.Id == id)) sp.SetMotion(id);
    }

    /// <summary>The land state's motion vfunc 0x68 stand-in: a non-looping motion at its end (see the class notes).</summary>
    private static bool MotionStopped(Slot s) =>
        s.Sprite is not { } sp || s.Motions is not { } ms || sp.Frame >= ms.Get(sp.MotionId).Length;

    /// <summary>FUN_02156960: draw priority (rank + 0x60) &lt;&lt; 12.</summary>
    private static void SetPrio(Slot s, int rank)
    {
        if (s.Node is not null) s.Node.DrawPrio = (rank + 0x60) << 12;
    }

    private void PlaceNode(Slot s)
    {
        if (s.Node is null) return;
        s.Node.X = (s.X >> 3) << 12;
        s.Node.Y = (s.Y >> 3) << 12;
    }

    private static int Trunc12(int v) => (v + (int)((uint)(v >> 11) >> 20)) >> 12;

    /// <summary>0x021561D0.</summary>
    private void FrameTask()
    {
        for (int i = 0; i < _count; i++)
        {
            var s = Slots[i];
            s.State?.Invoke(s);
            s.Request = 0;
            PlaceNode(s);
            int nx = (s.X >> 3) << 12, ny = (s.Y >> 3) << 12;
            s.BoxX = (short)Trunc12(_feet.X + nx - 0x10000);
            s.BoxY = (short)Trunc12(_feet.Y + ny - 0x30000);
        }
        for (int i = 0; i < _count; i++)
        {
            if (!Slots[i].Touched) continue;
            int old = _rank[i];
            _rank[i] = 0;
            for (int j = 0; j < _count; j++)
                if (j != i && _rank[j] < old) _rank[j]++;
            break;
        }
        for (int i = 0; i < _count; i++)
        {
            Slots[i].Touched = false;
            SetPrio(Slots[i], _rank[i]);
        }
    }

    /// <summary>FUN_02156944.</summary>
    private static bool TakeEntered(Slot s)
    {
        bool e = s.Entered;
        s.Entered = false;
        return e;
    }

    private static void Go(Slot s, Action<Slot> state)
    {
        s.Entered = true;
        s.State = state;
    }

    /// <summary>FUN_02156DB4.</summary>
    private static void StepX(Slot s)
    {
        s.X += s.V;
        if (s.Sprite is { } sp)
        {
            if (s.V < 1) { if (!sp.Flipped) sp.Flipped = true; }                     // FUN_0207506C(chara, 1)
            else if (sp.Flipped) sp.Flipped = false;                                // FUN_0207506C(chara, 0)
        }
        if (s.V < 0)
        {
            s.V++;
            if (s.V > 0) s.V = 0;
        }
        if (s.V < 1) return;
        s.V--;
        if (s.V < 0) s.V = 0;
    }

    /// <summary>FUN_02156B10.</summary>
    private static bool Step(Slot s)
    {
        StepX(s);
        if (s.X < 0x80) { s.X = 0x80; s.V = 0; return true; }
        if (s.X < 0x501) return s.V == 0;
        s.X = 0x500;
        s.V = 0;
        return true;
    }

    /// <summary>0x02156D48.</summary>
    private void RunIn(Slot s)
    {
        if (TakeEntered(s)) { SetMotion(s, 1); s.V = 0x50; }
        StepX(s);
        if (s.Target < s.X)
        {
            s.X = s.Target;
            s.V = 0;
            Go(s, Idle);
            s.Active = true;
        }
    }

    /// <summary>0x02156984.</summary>
    private void Idle(Slot s)
    {
        if (TakeEntered(s)) SetMotion(s, 0);
        if (_leave) { Go(s, Leave); return; }
        if (s.Request == 1) Go(s, Held);
        else if (s.Request == 3) Go(s, Jump);
        else if (s.Request == 2) Go(s, Walk);
    }

    /// <summary>0x02156A24.</summary>
    private void Held(Slot s)
    {
        if (TakeEntered(s)) SetMotion(s, 3);
        if (s.Request == 2) Go(s, Walk);
        else if (s.Request == 0) Go(s, Idle);
    }

    /// <summary>0x02156A84.</summary>
    private void Walk(Slot s)
    {
        if (TakeEntered(s)) SetMotion(s, 1);
        if (s.Request == 3) { Go(s, Jump); return; }
        if (Step(s)) { Go(s, Idle); return; }
        if (s.Request == 0 && s.V == 0) Go(s, Idle);
    }

    /// <summary>0x02156B74.</summary>
    private void Jump(Slot s)
    {
        if (TakeEntered(s))
        {
            SetMotion(s, 4);
            s.Airborne = true;
            s.Rising = true;
        }
        s.PrevY = s.Y;
        s.Y += s.Vy;
        s.Vy += 5;
        Step(s);
        if (s.Rising && s.Y - s.PrevY > 0)
            s.Rising = false;                       // + motion vfunc 0xFC (Marker jump): not translated
        if (s.Y < 1) return;
        s.Y = 0;
        s.Vy = 0;
        s.Airborne = false;
        Go(s, Land);
    }

    /// <summary>0x02156C48.</summary>
    private void Land(Slot s)
    {
        if (TakeEntered(s))
        {
            SetMotion(s, 7);
            s.V = 0;
            s.Vy = 0;
            s.LandCount = 0;
        }
        int c = s.LandCount;
        s.LandCount = (sbyte)(c + 1);
        if (c < 0x10) return;
        if (MotionStopped(s)) Go(s, Idle);
    }

    /// <summary>0x02156CD4.</summary>
    private void Leave(Slot s)
    {
        if (TakeEntered(s)) SetMotion(s, 6);
        s.Y += s.Vy;
        s.Vy += 5;
        if (s.Y < 0x881) return;
        s.Vy = 0;
        s.Left = true;
        Go(s, Gone);
    }

    /// <summary>0x02156D44.</summary>
    private static void Gone(Slot s) { }

    /// <summary>0x02156E64.</summary>
    private void TouchTask()
    {
        var input = _game.Platform.Input;
        if (!input.Touching) { _held = null; return; }
        if (_held is null || !_held.Active)
        {
            Slot? pick = null;
            if (input.TouchTrigger)
            {
                int tx = input.TouchX << 12, ty = input.TouchY << 12, best = int.MaxValue;
                for (int i = 0; i < _count; i++)
                {
                    var s = Slots[i];
                    if (!s.Active || s.Node is null) continue;
                    if (s.BoxX * 0x1000 <= tx && tx <= (s.BoxX + s.BoxW) * 0x1000
                        && s.BoxY * 0x1000 <= ty && ty <= (s.BoxY + s.BoxH) * 0x1000)
                    {
                        int prio = ((s.Node.DrawPrio >> 4) & 0xFFFF) << 4 >> 12;            // FUN_02156048
                        if (prio <= best) { pick = s; best = prio; }
                    }
                }
            }
            _held = pick;
        }
        if (_held is not { } h) return;
        h.TouchX = input.TouchX;
        h.TouchY = input.TouchY;
        h.Touched = true;
        int dx = h.TouchX - (h.X >> 3);
        int dy = h.TouchY - (h.Y >> 3) - FeetY;
        if (!h.Airborne)
        {
            if (dx >= 9 && h.X < 0x500) { h.V = dx + 6; h.Request = 2; }
            else if (dx < -8 && h.X > 0x80) { h.V = dx - 6; h.Request = 2; }
            else if (dy < -0x28)
            {
                int vy = BattleDiv.Div(dy, 3) - 0x10;
                h.Vy = vy < -0x50 ? -0x50 : vy;
                h.Request = 3;
            }
        }
        else if ((dx >= 9 && h.X < 0x500) || (dx < -8 && h.X > 0x80))
        {
            h.V = dx >> 2;
            h.Request = 2;
        }
    }

    /// <summary>0x021566C8 (the name node's update).</summary>
    private void NameSlideOut(Widget w)
    {
        if (!_renewName || w.X <= 0xFFFFF) return;
        w.X = unchecked((int)0xFFF00000);
        w.Y = 0xB8000;
        SlideX(0);
        _name.Canvas.Clear();                                                            // vfunc 0x70 (Clear)
        _name.Canvas.Print(_deck.Name);                                                  // vfunc 0x68 (Print), deck +0x5FE
        _renewName = false;
        w.OnUpdate = NameSlideIn;
    }

    /// <summary>0x0215683C.</summary>
    private void NameSlideIn(Widget w)
    {
        if (!_renewName || w.X < 0) return;
        SlideX(0x100000);
        w.OnUpdate = NameSlideOut;
    }

    /// <summary>FUN_021567DC(binding "Position.x", 'LI', &amp;to, 15, 0, 1) → jus_TagIPMV: from the current value, flags
    /// 1 &lt;&lt; 3 | 3 | 0 &lt;&lt; 2 = 0xB (FUN_02013B14).</summary>
    private void SlideX(int to) =>
        _name.Attach(new Tween(LinearInterpolator.Linear, [_name.X], [to], 15, 0xB, false, v => _name.X = v[0]));
}

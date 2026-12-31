using Jus.Game.Assets;
using Jus.Game.Scenes.Ov06;

namespace Jus.Game.Tests;

/// <summary>Note type 0 (<see cref="BattleNoteBranch"/>, FUN_02156188 / FUN_02155688) and the GN generator nodes
/// (<see cref="BattleGenerators"/>, FUN_0206CA8C).</summary>
public sealed class BattleNoteBranchTests
{
    private static IAssetSource Assets => RomAssetsForTests.Instance;
    private static readonly Lazy<JusTables> Tables = new(() => JusTables.Parse(Assets.Read(JusTables.FileName)));
    private static byte[] Table => Tables.Value.ReadRange(BattleNoteBranch.TableAddress, BattleNoteBranch.TableLength);

    private static (ResourceManager Res, AlmtMotionSet Set) Chara(string name, int id)
    {
        var res = new ResourceManager(Assets);
        res.Mount("chr/ChrArc.aar");
        res.Mount($"chr/{name}.aar");
        return (res, new AlmtMotionSet(res.Read(id, (byte)'A')));
    }

    private sealed class World(BattleInputController? ctrl) : IBattleNoteBranchWorld
    {
        public BattleInputController? Controller => ctrl;
        public bool Flipped { get; set; }
        public uint Contact78 { get; set; } = 2;
        public uint Flags40 => 0;
        public uint Dealt158 { get; set; }
        public uint Dealt15C => 0;
        public uint OwnerDealt164 => 0;
        public bool HasJoints => false;
        public bool? EdgeWithin(uint distance) => null;
        public bool HasCallback => true;
        public bool Callback(int code, int arg) => false;
        public uint Random() => 0;
    }

    [Fact]
    public void TablesMatchTheOverlay()
    {
        var t = Table;
        Assert.Equal(new byte[] { 0x80, 0, 0, 4 }, t[..4]);                     // B: press 0x80, held 0x400 (3 = Select 0x1000 / 0x2000)
        Assert.Equal(6, t[0x10]);                                               // kind 0 → slot 6
        Assert.Equal(5, t[0x11]);                                               // kind 1 → slot 5
        Assert.Equal(0x24, t[0x48]);                                            // 0x021710E0[0]
    }

    /// <summary>Runs a motion with its note track: the controller is fed pad(frame) each frame, then the note track
    /// updates (0x86000), then the motion advances (0xC0000). Returns the motion frame seen by each update.</summary>
    private static List<int> Run(AlmtMotionSet set, int motion, Func<int, PadButtons> pad, int frames)
    {
        var ctrl = new BattleInputController();
        var track = new BattleNoteTrack(set) { Branch = new BattleNoteBranch(Table), BranchWorld = new World(ctrl) };
        int frame = 0, len = set.Get(motion).Length;
        track.JumpToMarker = t =>
        {
            var j = BattleNoteBranch.MarkerJump(set, motion, t);
            if (j is { } jj) frame = jj.Frame;
            return j;
        };
        track.SetMotion(motion);
        var seen = new List<int>();
        PadButtons prev = 0;
        for (int i = 0; i < frames; i++)
        {
            var held = pad(i);
            ctrl.Update(held, prev, false, false, 0, 0);
            prev = held;
            track.Update(frame, new BattleMoveObject(), false);
            seen.Add(frame);
            if (frame < len) frame++;
        }
        return seen;
    }

    [Fact]
    public void APressCountNoteBranchesToItsMarkerWithinTheWindow()
    {
        var (_, set) = Chara("bb_b_01", 0x84100);
        // the first subtype-0 note (press count) whose target is a marker of the motion
        foreach (var m in set.Motions)
            foreach (var n in BattleNoteTrack.Read(set, m.Id))
            {
                if (n.Type != 0 || n.Subtype != 0 || n.S8(3) == 0) continue;
                if (BattleNoteBranch.MarkerJump(set, m.Id, n.U8(2)) is not { CurrentOnly: false } j) continue;
                var button = new[] { PadButtons.B, PadButtons.Y, PadButtons.X, PadButtons.Select }[n.U8(4)];   // masks 0x02171098
                // mash the button every other frame from the start: enough presses in the u8 +5 window
                var mashed = Run(set, m.Id, i => i % 2 == 0 ? button : 0, n.Frame + 3);
                Assert.Equal(n.Frame, mashed[n.Frame]);                            // the note arms slot 6 at its frame …
                Assert.Equal(j.Frame, mashed[n.Frame + 1]);                       // … and the next update jumps to the marker
                var idle = Run(set, m.Id, _ => 0, n.Frame + 3);
                Assert.Equal(n.Frame + 1, idle[n.Frame + 1]);                     // no presses: the motion runs on
                return;
            }
        Assert.Fail("no press-count branch note in bb_b_01");
    }

    [Fact]
    public void ConditionSlotsWaitForTheirConditionAndAreClearedByAMotionChange()
    {
        var b = new BattleNoteBranch(Table);
        var w = new World(new BattleInputController()) { Contact78 = 0 };
        b.Arm(new BattleNote(0, 0, [3, 0, 7]), w);                                // subtype 3: kind 2 (grounded) → 7
        Assert.Equal((2, 7), b.Slot(0));                                          // 0x021710A8[2] = slot 0
        Assert.Equal(-1, b.Evaluate(0, w));                                       // airborne: waits
        w.Contact78 = 2;
        Assert.Equal(7, b.Evaluate(0, w));
        Assert.Equal(-1, b.Slot(0).Target);                                       // disarmed
        b.Arm(new BattleNote(0, 0, [5, 0, 9]), w);                                // subtype 5: kind 6 (hit) → 9
        b.Reset();                                                                // FUN_021554E0
        w.Dealt158 = 1;
        Assert.Equal(-1, b.Evaluate(0, w));
    }

    [Fact]
    public void AHoldNoteBranchesByHowLongTheButtonWasHeld()
    {
        var ctrl = new BattleInputController();
        var b = new BattleNoteBranch(Table);
        var w = new World(ctrl);
        PadButtons prev = 0;
        void Pad(PadButtons h) { ctrl.Update(h, prev, false, false, 0, 0); prev = h; }
        // subtype 1: mask 0 (B held 0x400), wait while held; targets 4 / 5 / 6 above 10 / 20 / 30 frames; default 2
        byte[] note = [1, 0, 0, 1, 2, 0, 4, 0, 10, 0, 5, 0, 20, 0, 6, 0, 30, 0];
        Pad(PadButtons.B);
        b.Arm(new BattleNote(0, 0, note), w);
        for (int i = 0; i < 15; i++) { Pad(PadButtons.B); Assert.Equal(-1, b.Evaluate(0, w)); }
        Pad(0);                                                                   // released after 16 held frames
        Assert.Equal(4, b.Evaluate(0, w));
        Assert.Equal(8, b.InputFlags & 8);
    }

    [Fact]
    public void AGenerateIdKeySpawnsItsEffectAtTheNodePosition()
    {
        var (res, set) = Chara("bb_b_01", 0x84100);
        var tree = new AlodFile(res.Read(0x84100, (byte)'C'));
        var effects = new BattleEffects(res, Tables.Value);
        var gen = new BattleGenerators(set, tree);
        Assert.Contains(gen.Nodes, n => n.Name == "GN01");
        // motion 0x84121: a GN GenerateID key {16: 0x230000} with constant 2DPos / ParentLink 0 / DrawPrio 0x7F000
        var spawned = new List<(int Frame, uint Id, BattleEffect? E)>();
        for (int f = 0; f <= 20; f++)
        {
            int at = f;
            gen.Evaluate(0x84121, 1, f, (node, id) => spawned.Add((at, id, BattleGenerators.Spawn(effects, node, id, () => (300, 200), () => true, 2))));
        }
        var hit = Assert.Single(spawned, s => s.Id == 0x230000);
        Assert.Equal(16, hit.Frame);
        var node = gen.Nodes.First(n => n.Links.Count > 0);
        Assert.Equal(0x7F000, node.DrawPrio);
        var e = Assert.IsType<BattleEffect>(hit.E);
        Assert.Equal((300 - node.X, 200 + node.Y), (e.X, e.Y));                    // flipped character: x mirrored
        Assert.True(e.Flipped);
        Assert.Equal(0x7F000, e.DrawPrio);
        Assert.Equal(2u, e.Group);                                                 // the owner's group: it stands still with it
        effects.Step();                                                            // its motion runs after the others (0x0206CE0C)
        Assert.Equal(0, e.Time);
        effects.StepGenerated(g => g != 2);
        Assert.Equal(0, e.Time);
        effects.StepGenerated();
        Assert.Equal(1, e.Time);
        gen.Evaluate(0x84121, 1, 20, (_, _) => Assert.Fail("evaluated twice at one time"));
        gen.RemoveAll();                                                          // command 4, FUN_0206C650
        Assert.True(e.Dead);
    }
}

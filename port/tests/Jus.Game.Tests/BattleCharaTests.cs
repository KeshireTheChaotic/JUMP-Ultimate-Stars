using System.Buffers.Binary;
using Jus.Game.Scenes.Ov06;
using Jus.Nds;

namespace Jus.Game.Tests;

public sealed class BattleCharaTests
{
    /// <summary>The walk/jump speed tables ov06 0x02171108 / 0x02171118 (8 × s16 each), read from the ROM.</summary>
    private static readonly Lazy<(short[] Walk, short[] Jump)> Speeds = new(() =>
    {
        var rom = NdsRom.Load(Path.Combine(RomAssetsForTests.FindRoot(), "JUS.nds"));
        var ov = rom.Arm9Overlays[6];
        var b = rom.ReadOverlay(ov);
        short[] T(uint a) => [.. Enumerable.Range(0, 8).Select(i => BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan((int)(a - ov.RamAddress) + i * 2)))];
        return (T(0x02171108), T(0x02171118));
    });

    private static BattleCharaParams Params(int character, int type = 3) =>
        new(BattleChrBTable.Load(RomAssetsForTests.Instance), BattleAbilityTable.Load(RomAssetsForTests.Instance),
            character, type, Speeds.Value.Walk, Speeds.Value.Jump);

    private sealed class FlatBody : IBattleCharaBody
    {
        public const int Floor = 300 << 8;
        public BattleMoveObject Move { get; } = new() { X = 100 << 8, Y = Floor, FrictionX = 0x20, FrictionY = 8, MaxSpeed = 0x20, Flags = 1 | 8 };
        public uint Contact { get; set; } = 2;
        public bool FacingLeft { get; private set; }
        public int Motion { get; private set; }
        public List<int> Motions { get; } = [];
        public bool NoteTrackMotionEnded { get; set; }
        public bool NodeMotionFinished { get; set; } = true;
        public bool HsvActive { get; private set; }
        public void SetFacing(bool left) => FacingLeft = left;
        public void PlayMotion(int n) { Motion = n; Motions.Add(n); }
        public void SetHsv(int code) => HsvActive = true;
        public void ClearHsv() => HsvActive = false;

        /// <summary>Stand-in for the move manager + stage contact: gravity 0x29, a flat floor.</summary>
        public void Physics()
        {
            Move.Step(0x29);
            Contact = 0;
            if (Move.Y >= Floor && Move.Vy >= 0) { Move.Y = Floor; Move.Vy = 0; Contact = 2; }
        }
    }

    private static InputState Pad(PadButtons held, PadButtons prev) => InputState.Next(new InputState(prev, 0, 0, false, false, 0, 0), held, false, 0, 0);

    [Fact]
    public void PadMapsToTheBattleBits()
    {
        var c = new BattleInputController();
        c.Update(PadButtons.Left | PadButtons.A | PadButtons.Down, PadButtons.None, false, false, 0, 0);
        Assert.Equal(BattleInputController.Left | BattleInputController.APress | BattleInputController.AHeld | BattleInputController.Down, c.Bits);
        c.Update(PadButtons.Right | PadButtons.A | PadButtons.B, PadButtons.A, false, false, 0, 0);
        Assert.Equal(BattleInputController.Right | BattleInputController.AHeld | BattleInputController.BPress | BattleInputController.BHeld, c.Bits);
        c.Update(PadButtons.L | PadButtons.R | PadButtons.Select | PadButtons.X | PadButtons.Y, PadButtons.None, false, false, 0, 0);
        Assert.Equal(0x4000u | 0x8000 | 0x1000 | 0x2000 | 0x40 | 0x200 | 0x100 | 0x800, c.Bits);
        c.SwapLeftRight = true;                                          // status 0x1C
        c.Update(PadButtons.Left, PadButtons.Left, false, false, 0, 0);
        Assert.Equal(BattleInputController.Right, c.Bits);
    }

    [Fact]
    public void HistoryCountsRecentPresses()
    {
        var c = new BattleInputController();
        void F(PadButtons b) => c.Update(b, PadButtons.None, false, false, 0, 0);
        F(0); F(0); F(PadButtons.Down); F(0);                             // Down held for one frame, two frames ago
        Assert.Equal(1, c.CountRecent(2, 4));
        F(0); F(0); F(0); F(0); F(0);
        Assert.Equal(0, c.CountRecent(2, 4));                           // the current run is already longer than 4
        F(PadButtons.Down); F(PadButtons.Down); F(PadButtons.Down);
        Assert.False(c.NotHeld(2, out int frames));
        Assert.Equal(2, frames);                                         // run frames count from 0
    }

    [Fact]
    public void ParametersComeFromChrB()
    {
        var chr = BattleChrBTable.Load(RomAssetsForTests.Instance);
        Assert.Equal(74, chr.Count);
        var (walk, jump) = Speeds.Value;
        Assert.Equal(8, walk.Length);
        var p = Params(0);
        Assert.Equal(walk[chr.Record(0)[2]], p.WalkSpeed);
        Assert.Equal(jump[chr.Record(0)[1]], p.JumpSpeed);
        Assert.True(p.WalkSpeed > 0 && p.JumpSpeed < 0);                 // input velocities: right / up
        Assert.Equal(chr.Record(0)[0x10] << 6, p.Hp);
        // abilities: type 0 ids set their bit; +0xD8 = 2 only with bit 1
        foreach (int id in p.Abilities) Assert.True(id != 0);
        for (int ch = 0; ch < chr.Count; ch++)
        {
            var q = Params(ch);
            Assert.Equal(q.HasAbility(1) ? 2 : 1, q.MaxAirActions);
        }
        Assert.Contains(Enumerable.Range(0, chr.Count), ch => Params(ch).HasAbility(1));
    }

    private static (BattleCharacter C, FlatBody B) Make(int character = 0)
    {
        var b = new FlatBody();
        return (new BattleCharacter(b, Params(character)), b);
    }

    private static void Frame(BattleCharacter c, FlatBody b, PadButtons held, ref PadButtons prev)
    {
        c.Update(Pad(held, prev));
        b.Physics();
        prev = held;
    }

    [Fact]
    public void StandWalkAndBack()
    {
        var (c, b) = Make();
        var prev = PadButtons.None;
        Assert.Equal(0, b.Motion);
        Frame(c, b, 0, ref prev);
        Assert.Equal(BattleCharacter.StateStand, c.Slot.Id);
        Frame(c, b, PadButtons.Right, ref prev);                          // stand requests walk
        Frame(c, b, PadButtons.Right, ref prev);                          // walk runs: motion 1, input vx = +speed
        Assert.Equal(BattleCharacter.StateWalk, c.Slot.Id);
        Assert.Equal(1, b.Motion);
        Assert.True(b.Move.Vx > 0);
        Assert.False(b.FacingLeft);
        for (int i = 0; i < 3; i++) Frame(c, b, PadButtons.Left, ref prev);
        Assert.True(b.FacingLeft);                                       // FUN_0215EFC0 turns
        Frame(c, b, 0, ref prev);                                         // no input → FUN_0215D2E4
        Frame(c, b, 0, ref prev);
        Assert.Equal(BattleCharacter.StateStand, c.Slot.Id);
        Assert.Equal(0, b.Motion);
    }

    [Fact]
    public void JumpLaunchesOnTheFifthFrameAndLands()
    {
        var (c, b) = Make();
        var prev = PadButtons.None;
        Frame(c, b, 0, ref prev);
        Frame(c, b, PadButtons.A, ref prev);                              // stand: A pressed → jump requested
        int launch = -1;
        for (int i = 1; i <= 6; i++)
        {
            Frame(c, b, PadButtons.A, ref prev);                          // A held → full jump (+0xBA)
            if (launch < 0 && b.Move.Y < FlatBody.Floor) launch = i;
        }
        Assert.Equal(5, launch);
        Assert.Equal(new[] { 0, 8, 4 }, b.Motions.Take(3));
        Assert.Equal(9, c.LandingFrames);
        Assert.Equal(BattleCharacter.StateJump, c.Slot.Id);              // frame 6 requested the fall
        Frame(c, b, 0, ref prev);
        Assert.Equal(BattleCharacter.StateFall, c.Slot.Id);
        int top = b.Move.Y;
        for (int i = 0; i < 200 && c.Slot.Id == BattleCharacter.StateFall; i++)
        {
            Frame(c, b, 0, ref prev);
            top = Math.Min(top, b.Move.Y);
        }
        Assert.True(top < FlatBody.Floor - (20 << 8));
        Assert.Equal(BattleCharacter.StateLanding, c.Slot.Id);            // +0xDB = 9 → landing lag
        Assert.Equal(7, b.Motion);
        for (int i = 0; i < 12; i++) Frame(c, b, 0, ref prev);
        Assert.Equal(BattleCharacter.StateStand, c.Slot.Id);
    }

    [Fact]
    public void ShortHopIsLower()
    {
        int Peak(bool hold)
        {
            var (c, b) = Make();
            var prev = PadButtons.None;
            Frame(c, b, 0, ref prev);
            Frame(c, b, PadButtons.A, ref prev);
            int top = b.Move.Y;
            for (int i = 0; i < 120; i++)
            {
                Frame(c, b, hold && i < 6 ? PadButtons.A : 0, ref prev);
                top = Math.Min(top, b.Move.Y);
            }
            return FlatBody.Floor - top;
        }
        Assert.True(Peak(false) < Peak(true));
    }

    [Fact]
    public void DoubleTapForwardDashes()
    {
        var (c, b) = Make();
        var prev = PadButtons.None;
        Frame(c, b, 0, ref prev);
        Frame(c, b, PadButtons.Right, ref prev);                          // detector: forward held
        Frame(c, b, 0, ref prev);                                         // released
        Frame(c, b, 0, ref prev);
        Frame(c, b, PadButtons.Right, ref prev);                          // second press within 12 frames
        Frame(c, b, PadButtons.Right, ref prev);                          // window open → dash
        Frame(c, b, PadButtons.Right, ref prev);
        Assert.Equal(BattleCharacter.StateDash, c.Slot.Id);
        Assert.Equal(2, b.Motion);
        b.NoteTrackMotionEnded = true;                                    // the motion's end note
        Frame(c, b, 0, ref prev);
        Frame(c, b, 0, ref prev);
        Assert.Equal(BattleCharacter.StateStand, c.Slot.Id);
    }

    [Fact]
    public void WalkSpeedStatusModifiers()
    {
        var (c, _) = Make();
        c.WalkSpeed = 100;
        Assert.Equal(100, c.CurrentWalkSpeed());
        c.Status0 = 8;
        Assert.Equal(125, c.CurrentWalkSpeed());
        c.Status1 = 0x16;
        Assert.Equal(38, c.CurrentWalkSpeed());                          // 125 − 125·70/100 (87, truncated)
    }
}

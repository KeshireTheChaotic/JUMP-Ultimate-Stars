using System.Buffers.Binary;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The tutorial pad device CommonTutorial_Part_0209df0c (main, built by CommonTutorial_Create 0x0206B994, 0xE8 bytes on
/// the pad base jus_Class_02094864). The script writes +0xE0 (this frame's buttons, op 0) and +0xE4 (held buttons,
/// ops 1/2); the device update vfunc_05 0x0206C100 stores +0xE0 | +0xE4 as the device's word and clears +0xE0.
/// The word ring of the base class (+0x18 + 4·index, current index +0x70, previous +0x74, write index +0x78) is not
/// translated: the port keeps the word the battle controller FUN_02161148 reads as current ([+0x70]) and the one before
/// it ([+0x74]). Words are in the game pad layout (PadButtons, 0x0203A610).
/// </summary>
public sealed class CommonTutorialPad
{
    /// <summary>+0xE0: buttons for one frame (op 0 0x0206BF34); cleared by the update and by every script frame.</summary>
    public uint Hold { get; set; }
    /// <summary>+0xE4: buttons held until cleared (op 1 0x0206BF48 sets, op 2 0x0206BF64 clears).</summary>
    public uint Set { get; set; }
    /// <summary>The device word read as current (+0x18 + 4·[+0x70]).</summary>
    public uint Current { get; private set; }
    /// <summary>The word before it (+0x18 + 4·[+0x74]).</summary>
    public uint Previous { get; private set; }

    /// <summary>vfunc_05 0x0206C100: word = +0xE0 | +0xE4, +0xE0 = 0.</summary>
    public void Latch()
    {
        Previous = Current;
        Current = Hold | Set;
        Hold = 0;
    }
}

/// <summary>
/// The tutorial pointer device CommonTutorial_Part_0209df4c (main, 0x18 bytes on jus_Class_02095814; ctor in
/// CommonTutorial_Create 0x0206B994: +8/+0xA position, +0xC/+0xE slide target, +0x10 slide frames = 0x3C, +0x12 slide
/// time, +0x14 flags). Flags: bit 0 touch this frame, bit 1 touch held, bit 2 sliding. The update vfunc_22 0x0206C12C
/// moves the position towards the target by (target − pos) / (frames − time) (signed divide FUN_0200D12C) while time
/// &lt; frames, snaps at time == frames, and ends the slide (time = 0, bits 1/2 cleared) after; time then counts up;
/// the node gets the position, and the device's touch word +0x80 = bit 1 ? 1 : bit 0; bit 0 is then cleared.
/// The node position write (node +0x50, its "moved" flag) is the device's own cursor node, not drawn in the port.
/// </summary>
public sealed class CommonTutorialPointer
{
    public short X { get; private set; }               // +8
    public short Y { get; private set; }               // +0xA
    public short TargetX { get; private set; }         // +0xC
    public short TargetY { get; private set; }         // +0xE
    public short Duration { get; set; } = 0x3C;         // +0x10
    public short Time { get; private set; }            // +0x12
    public byte Flags { get; set; }                     // +0x14
    /// <summary>Device +0x80 after the update: touching.</summary>
    public bool Touching { get; private set; }
    /// <summary>Device +0x84: the previous +0x80 (the pointer base class's previous state).</summary>
    public bool PreviousTouching { get; private set; }

    /// <summary>FUN_0206BBD0(device, x, y, touch): position, flag bit 0 = touch.</summary>
    public void Place(short x, short y, bool touch)
    {
        X = x;
        Y = y;
        Flags = touch ? (byte)(Flags | 1) : (byte)(Flags & 0xFE);
    }

    /// <summary>FUN_0206C00C(device, x, y): slide target, flags |= 6, time = 0.</summary>
    public void SlideTo(short x, short y)
    {
        TargetX = x;
        TargetY = y;
        Flags |= 6;
        Time = 0;
    }

    /// <summary>vfunc_22 0x0206C12C.</summary>
    public void Latch()
    {
        if ((Flags & 4) != 0)
        {
            int d = Duration, t = Time;
            if (t < d)
            {
                X = (short)(X + (TargetX - X) / (d - t));
                Y = (short)(Y + (TargetY - Y) / (Duration - Time));
            }
            else if (t == d)
            {
                X = TargetX;
                Y = TargetY;
            }
            else
            {
                Time = 0;
                Flags &= 0xF9;
            }
            Time++;
        }
        PreviousTouching = Touching;
        Touching = (Flags & 2) != 0 || (Flags & 1) != 0;
        Flags &= 0xFE;
    }
}

/// <summary>
/// CommonTutorial.cpp (main): the tutorial script player shared by the battle tutorial (ov06 Battle_TutorialCreate
/// 0x02150FA0) and the DeckMake tutorial (ov05 0x02161184). CommonTutorial_Create 0x0206B994 (work 0x74 bytes, task
/// priority 0x80000, created asleep), script load FUN_0206BC98, controller swaps FUN_0206BB68 / FUN_0206BCF0, temporary
/// release FUN_0206BBEC, resume FUN_0206BC30, end FUN_0206BD14, destroy FUN_0206BAC8.
///
/// Script file: u32 +0 = offset of the text area (work +0xC = file + u32[0]); commands from +4 (work +8), 12 bytes
/// each {u32 op, u32 a, u32 b}, through the table 0x0209DECC:
/// 0 pad[b].+0xE0 = a · 1 pad[b].+0xE4 |= a · 2 pad[b].+0xE4 &amp;= ~a · 3/4 pointer at (s16 a, s16 a+2) touched, bit 1
/// clear/set · 5 bit 1 clear · 6 slide to (a) and wait · 7 place at (a), slide to (b) and wait · 8 slide frames = a ·
/// 9 message callback +0x14 with text + a · 10 wait a frames · 11 event callback +0x10 (s16 a, s16 a+2), waiting while
/// it returns non-zero · 12 +0x70 = a (one command per a+2 frames) · 13 end.
///
/// Task states (FUN_02028384 callbacks): run 0x0206BD8C, step 0x0206BDF4, slide 0x0206BE58, event 0x0206BE84, wait
/// 0x0206BEAC; FUN_0206BEE8 picks run or step by +0x70. Every state ends with the skip check FUN_0206BF14 (the saved
/// controller of slot 0 has a bit of +0x64 → end); no caller writes +0x64, so it is always 0 here.
/// </summary>
public sealed class CommonTutorial
{
    private enum TaskState { Run, Step, Slide, Event, Wait }

    private readonly byte[] _file;
    private readonly int _text;                     // +0xC: file + u32[0]
    private int _pc = 4;                            // +8
    private TaskState _task = TaskState.Run;        // the task callback (0x0206BD8D after create)
    private ushort _counter;                        // +0x6C
    private ushort _waitFrames;                     // +0x72
    private short _eventCode, _eventArg;            // +0x68 / +0x6A
    private readonly bool[] _registered = new bool[4];   // +0x50 + 4i ≠ 0: the character's controller slot
    private readonly bool[] _installed = new bool[4];    // the slot currently holds the tutorial pad
    private bool _pointerRegistered, _pointerInstalled;  // +0x60

    public CommonTutorialPad[] Pads { get; } = [new(), new(), new(), new()];   // +0x20..+0x2C
    public CommonTutorialPointer Pointer { get; } = new();                    // +0x30
    /// <summary>+0x6E: bit 0 keeps the tutorial devices attached at the end (FUN_0206BD14), bit 1 = the ov12 widget
    /// focus variant (CommonTutorial_Create's second argument; not used by the battle).</summary>
    public ushort Flags6E { get; set; }
    /// <summary>+0x64: the skip mask checked against the saved controller of slot 0 (FUN_0206BF14).</summary>
    public uint SkipMask { get; set; }
    /// <summary>+0x70: frames between commands (op 12).</summary>
    public ushort StepFrames { get; private set; }
    /// <summary>The task is asleep (FUN_020282F4) — created asleep, woken by FUN_0206BB68 / FUN_0206BC30.</summary>
    public bool Asleep
    {
        get => _asleep;
        private set
        {
            if (_asleep == value) return;
            _asleep = value;
            AsleepChanged?.Invoke(value);                                             // FUN_02027EDC → FUN_02027E7C
        }
    }
    private bool _asleep = true;
    /// <summary>Raised when the task leaves (true) or rejoins (false) the run list.</summary>
    public event Action<bool>? AsleepChanged;

    /// <summary>+0x10 (default 0x0206C0F4: returns 0): (code, arg) → non-zero = keep waiting.</summary>
    public Func<int, int, bool> Event { get; set; } = (_, _) => false;
    /// <summary>+0x14 (default 0x0206C0F8: nothing): the message text (Shift-JIS, up to the NUL).</summary>
    public Action<byte[]> Message { get; set; } = _ => { };
    /// <summary>+0x18 (default 0x0206C0FC: nothing): called by FUN_0206BD14.</summary>
    public Action End { get; set; } = () => { };

    /// <summary>The current command offset in the file (work +8 − file).</summary>
    public int Pc => _pc;

    /// <summary>CommonTutorial_Create 0x0206B994 + FUN_0206BC98: the script file, +8 = file + 4, +0x70 = 0.</summary>
    public CommonTutorial(byte[] script)
    {
        _file = script;
        _text = BinaryPrimitives.ReadInt32LittleEndian(script);
    }

    /// <summary>True when the tutorial pad currently replaces controller slot <paramref name="slot"/>'s pad
    /// (chara +0x1C of the battle character).</summary>
    public bool PadInstalled(int slot) => _installed[slot];
    /// <summary>True when the tutorial pointer currently replaces slot 0's pointer (chara +0x20).</summary>
    public bool PointerInstalled => _pointerInstalled;

    /// <summary>FUN_0206BB68(tut, padSlot, pointerSlot) with slot 0: both devices replace slot 0's, pad 0 +0xE0 = 0,
    /// pointer at (0, 0) untouched, the task is woken. (The +0x6E bit 1 ov12 focus calls are not used here.)</summary>
    public void AttachSlot0()
    {
        _registered[0] = _installed[0] = true;
        _pointerRegistered = _pointerInstalled = true;
        Pads[0].Hold = 0;
        Pointer.Place(0, 0, false);
        Asleep = false;
    }

    /// <summary>FUN_0206BCF0(tut, padSlot, i): the tutorial pad i replaces that slot's pad; pad i +0xE0 = 0.</summary>
    public void AttachPad(int i)
    {
        _registered[i] = _installed[i] = true;
        Pads[i].Hold = 0;
    }

    /// <summary>FUN_0206BBEC: the saved controllers go back (the saved pointers are kept) and the task sleeps.</summary>
    public void Release()
    {
        for (int i = 0; i < 4; i++) if (_registered[i]) _installed[i] = false;
        if (_pointerRegistered) _pointerInstalled = false;
        Asleep = true;
    }

    /// <summary>FUN_0206BC30: the tutorial devices replace the saved ones again (+0xE0 = +0xE4 = 0), the pointer is
    /// placed at (0, 0) untouched, the task is woken.</summary>
    public void Resume()
    {
        for (int i = 0; i < 4; i++)
        {
            if (!_registered[i]) continue;
            _installed[i] = true;
            Pads[i].Hold = 0;
            Pads[i].Set = 0;
        }
        if (_pointerRegistered) _pointerInstalled = true;
        Pointer.Place(0, 0, false);
        Asleep = false;
    }

    /// <summary>FUN_0206BAC8 (destroy): every saved controller goes back.</summary>
    public void Destroy()
    {
        for (int i = 0; i < 4; i++) { _installed[i] = false; _registered[i] = false; }
        _pointerInstalled = _pointerRegistered = false;
        Asleep = true;
    }

    /// <summary>The device latches (pad vfunc_05 0x0206C100, pointer vfunc_22 0x0206C12C), run with the other input
    /// devices before the task list.</summary>
    public void LatchDevices()
    {
        foreach (var p in Pads) p.Latch();
        Pointer.Latch();
    }

    /// <summary>The script task (priority 0x80000), once per frame. <paramref name="slot0SavedPad"/> is the word of the
    /// controller saved from slot 0 (the real pad), for the skip check.</summary>
    public void Update(uint slot0SavedPad)
    {
        if (Asleep) return;
        switch (_task)
        {
            case TaskState.Run: RunTask(); break;
            case TaskState.Step: StepTask(); break;
            case TaskState.Slide:                                                    // 0x0206BE58
                if ((Pointer.Flags & 4) == 0) Resched();
                break;
            case TaskState.Event:                                                    // 0x0206BE84
                if (!Event(_eventCode, _eventArg)) Resched();
                break;
            case TaskState.Wait:                                                     // 0x0206BEAC
            {
                ushort old = _counter++;
                if (_waitFrames <= old) { _counter = 0; Resched(); }
                break;
            }
        }
        SkipCheck(slot0SavedPad);
    }

    /// <summary>0x0206BD8C: clear the one-frame inputs, then run commands until one stops (or +0x70 ≠ 0).</summary>
    private void RunTask()
    {
        foreach (var p in Pads) p.Hold = 0;
        Pointer.Flags &= 0xFE;
        Resched();
        while (Execute() && StepFrames == 0) _pc += 0xC;
        _pc += 0xC;
    }

    /// <summary>0x0206BDF4: like the run task's clears, then count +0x6C up to +0x70 before running again.</summary>
    private void StepTask()
    {
        foreach (var p in Pads) p.Hold = 0;
        Pointer.Flags &= 0xFE;
        ushort old = _counter++;
        if (StepFrames < old)
        {
            _counter = 0;
            _task = TaskState.Run;
        }
    }

    /// <summary>FUN_0206BEE8.</summary>
    private void Resched() => _task = StepFrames == 0 ? TaskState.Run : TaskState.Step;

    /// <summary>FUN_0206BF14 (needs the saved slot-0 controller).</summary>
    private void SkipCheck(uint slot0SavedPad)
    {
        if (_registered[0] && (slot0SavedPad & SkipMask) != 0) Finish();
    }

    /// <summary>One command through the table 0x0209DECC; true = continue with the next command.</summary>
    private bool Execute()
    {
        int op = BinaryPrimitives.ReadInt32LittleEndian(_file.AsSpan(_pc));
        uint a = BinaryPrimitives.ReadUInt32LittleEndian(_file.AsSpan(_pc + 4));
        int b = BinaryPrimitives.ReadInt32LittleEndian(_file.AsSpan(_pc + 8));
        short a0 = (short)a, a1 = (short)(a >> 16);
        switch (op)
        {
            case 0: Pads[b].Hold = a; return true;                                   // 0x0206BF34
            case 1: Pads[b].Set |= a; return true;                                   // 0x0206BF48
            case 2: Pads[b].Set &= ~a; return true;                                  // 0x0206BF64
            case 3: Pointer.Place(a0, a1, true); Pointer.Flags &= 0xFD; return true; // 0x0206BF84
            case 4: Pointer.Place(a0, a1, true); Pointer.Flags |= 2; return true;    // 0x0206BFAC
            case 5: Pointer.Flags &= 0xFD; return true;                              // 0x0206BFD4
            case 6: Pointer.SlideTo(a0, a1); _task = TaskState.Slide; return false;  // 0x0206BFE4
            case 7:                                                                  // 0x0206C020
                Pointer.Place(a0, a1, true);
                Pointer.SlideTo((short)b, (short)(b >> 16));
                _task = TaskState.Slide;
                return false;
            case 8: Pointer.Duration = (short)a; return true;                        // 0x0206C05C
            case 9:                                                                  // 0x0206C068
            {
                int o = _text + (int)a;
                int end = Array.IndexOf(_file, (byte)0, o);
                Message(_file.AsSpan(o, (end < 0 ? _file.Length : end) - o).ToArray());
                return true;
            }
            case 10:                                                                 // 0x0206C078
                _task = TaskState.Wait;
                _waitFrames = (ushort)a;
                _counter = 0;
                return false;
            case 11:                                                                 // 0x0206C09C
                if (!Event(a0, a1)) return true;
                _task = TaskState.Event;
                _eventCode = a0;
                _eventArg = a1;
                return false;
            case 12: StepFrames = (ushort)a; return true;                            // 0x0206C0DC
            case 13: Finish(); return false;                                         // 0x0206C0E8
            default: throw new InvalidDataException($"CommonTutorial: op {op} at 0x{_pc:X} (table 0x0209DECC has 14)");
        }
    }

    /// <summary>FUN_0206BD14: unless +0x6E bit 0, the saved controllers go back for good; the command pointer is
    /// reset to the start (+8 = file + 4); the task sleeps; the end callback +0x18 runs.</summary>
    private void Finish()
    {
        if ((Flags6E & 1) == 0)
        {
            for (int i = 0; i < 4; i++) { _installed[i] = false; _registered[i] = false; }
            _pointerInstalled = _pointerRegistered = false;
        }
        _pc = 4;
        Asleep = true;
        End();
    }
}

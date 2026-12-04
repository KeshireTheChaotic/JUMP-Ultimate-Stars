using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov04;

/// <summary>
/// Dispatch 4, the single-play result: wrapper 0x0215AB94 → <c>JQuizResultSinglePlay_Add_Core</c> 0x0215ABA8
/// (JQuizResultSinglePlay.cpp; not a function in the export, decompiled with DecompileThumbAt / read with a
/// disassembler) with (0, 1), so FUN_0214F754 / FUN_0214F79C are not called.
///
/// Translated:
/// - J Power points FUN_0214F9F0: six slots at common work +0x20 are cleared; slots 0–2 = correct × 5; with one
///   player (+0x15 ≤ 1; single play, 0x02153120) a perfect round (correct == table 0x021603E4[item] &amp; 0xFF)
///   adds 50 to slot 3 (item 1), slot 5 (item 2) or slot 4 (otherwise).
/// - Win flag +0xB4 = correct ≠ 0; FUN_0214FC34: music 0x30 (win) / 0x31 (no correct answer). Its
///   FUN_02073744(0x7C) is not ported (no port equivalent known).
/// - Best record FUN_02071B64 (Thumb, arm9): (item, correct, (u16) total time): when correct &gt; best (save
///   +0x739C + item, byte) or equal with a time below the best (save +0x73A0 + 2·item, u16), both are stored,
///   0x020B02AC = 1 and the two fields are marked dirty (FUN_02073114(.., 1) / (.., 2)); the result is the
///   new-record flag +0xB5, and a new record sets work +0xD = item (FUN_0214F588).
/// - Fade from black (2, 1) at the end of Add.
/// - Task 0x0215BFC4: once the fade is done, input on (0x021B65CC), the win/lose plate's blend (0x0215A7DC),
///   event 0x10 on group +0x4C (slides in from x = −256, keys 0/8) and group +0x50 (hidden until frame 8, then
///   x 256 → 0 at frame 0x10; its end handler 0x0215BFB0 sets +0xB6). A new record waits 0x22 frames and
///   plays SE 0x7C/7. Then it waits for +0xB6, starts the back plate (FUN_02152694; JQuizStartBackPlate
///   0x021521E4: x −256 → 0 over 8 frames, end handler 0x021526C4) and waits for it (FUN_021526BC), then
///   event 0x10 on the button group +0x54 (x 256 → 0 over 8 frames). Its end handler 0x0215BC3C focuses the
///   group and button 0 (func_0x021B6214(.., 1)).
/// - Two buttons (0x820000 motion 0xB + i, dir_obj_2d.aar, bottom display 0x0203B3F4, at (0xA8, 0x50 + 0x20·i),
///   collision box (−0x38, −0x10)–(0x38, 0x10) from the stack record copied by FUN_0214E6D0). Index at +0x124.
///   Their +0xEC link callback 0x0215BE00: pad bit 1 (Up) → index &gt; 0 ? index − 1 : 1; bit 2 (Down) →
///   index &lt; 1 ? index + 1 : 0. A (decide mask 0x10) presses the focused button; a touch presses a focused
///   button and focuses an unfocused one (0x021B6FE4, see CommuMenuTopPage). The press (message 0x80011000,
///   flag 4) runs 0x0215BC6C: SE 0x78/0, next = 2 (button 0, a new round) or 1 (button 1, the top),
///   FUN_0214F984 adds every positive slot to the J Power record (FUN_02072870: current record +8 + 4·i,
///   clamped 0..99999, 0x020B02AC = 1, the record's 0x18 bytes dirty) and clears the slots, input lock, 4
///   frames, fade to black (3, 1), cleanup.
///
/// Not translated (graphics classes not read): the win/lose plate, score display, J Power graph, time display
/// (JQuizCommonTime), the new-record banner's Scale.y / Position.x motions (0x830028 / 0x830029), the back
/// plate's rotating sprite, the palette animation on the top display, and the BG widgets' slide (the BG widget
/// position → scroll path is not resolved, as in the other scenes). No SE on a focus move: the buttons have no
/// focus-in callback and ov04 registers no SE hook table (0x021B7260). Touch during the 8-frame slide-in of the
/// button group is not modelled (input starts with the group's end handler).
/// </summary>
public sealed partial class JQuizScene
{
    private enum ResultStep { WaitFade, RecordWait, WaitB6, Plate, Buttons, Input, Leaving }

    public const int ResultRecordWait = 0x22;                    // 0x0215BFC4
    private const int ResultGroupFrames = 0x10, ResultSlideFrames = 8;
    private const int ButtonX = 0xA8, ButtonY0 = 0x50, ButtonStep = 0x20;
    private static readonly (int X0, int Y0, int X1, int Y1) ButtonBox = (-0x38, -0x10, 0x38, 0x10);

    private readonly List<SpriteActor> _resultActors = [];
    private readonly List<SpriteActor> _resultTopActors = [];
    private readonly SpriteActor?[] _resultButtons = new SpriteActor?[2];
    private TileBackground? _resultPlate;
    private readonly PadRepeat _resultPad = new();
    private ResultStep _resultStep;
    private int _resultWait, _groupFrame = -1, _plateFrame = -1, _buttonFrame = -1;
    private int _item;                                           // common work +0xC
    private readonly int[] _jpowerSlots = new int[6];           // common work +0x20

    /// <summary>+0xB4: at least one correct answer.</summary>
    public bool ResultWin { get; private set; }
    /// <summary>+0xB5: FUN_02071B64 stored a new best.</summary>
    public bool NewRecord { get; private set; }
    /// <summary>Common work +0xD (FUN_0214F588): the item of the new record.</summary>
    public int RecordItem { get; private set; } = -1;
    /// <summary>The focused result button (+0x124 of the focused widget), −1 = none.</summary>
    public int ResultFocus { get; private set; } = -1;
    public IReadOnlyList<int> JPowerSlots => _jpowerSlots;
    public bool ResultInputEnabled => _resultStep == ResultStep.Input && !_closing;

    private void ClearResult()
    {
        _resultActors.Clear();
        _resultTopActors.Clear();
        _resultButtons[0] = _resultButtons[1] = null;
        _resultPlate = null;
        ResultFocus = -1;
    }

    private void StartResult()
    {
        _sub = Sub.Result;
        int correct = CorrectAnswers;                                    // FUN_0214F780
        ComputeJPower(correct);                                         // FUN_0214F9F0
        ResultWin = correct != 0;                                       // +0xB4
        _game.PlayMusic(ResultWin ? 0x30 : 0x31, 0);                    // FUN_0214FC34
        NewRecord = UpdateBestRecord(_item, correct, (ushort)TotalTime); // FUN_02071B64 → +0xB5
        if (NewRecord) RecordItem = _item;                              // FUN_0214F588(FUN_0214F540())

        // FUN_0214D6F8: FUN_02043264(0), main engine on top; BG2 result00 (FUN_0214E880 on 0x0203B414(2))
        _topBackground = new TileBackground(DsigImage.Load(_resources, "jquiz/result00.dig"), AltmMap.Load(_resources, "jquiz/result00.atm"));
        // JQuizStartBackPlateClass_Create 0x021521E4: bottom BG2 JArena/direction with jquiz/q_direction00.ncl
        // (FUN_0214E92C → FUN_0201710C)
        var plate = DsigImage.Load(_resources, "JArena/direction.dig");
        ApplyNcl(plate, _resources.Read("jquiz/q_direction00.ncl"));
        _resultPlate = new TileBackground(plate, AltmMap.Load(_resources, "JArena/direction.atm"));

        // group +0x50 sprites (0x830000, result_obj_a_3d.aar, 3D display 0x0203B404 = top)
        var top = LoadSprites("jquiz/result_obj_a_3d.aar", 0x830000);
        foreach (var (id, x, y) in new[] { (0x830003, 0x80, 0x3B), (0x830027, 0x58, 0x6A), (0x83001B, 0xA0, 0xB0) })
            _resultTopActors.Add(new SpriteActor(top.Bank, top.Motions, id) { X = x, Y = y, Visible = false });
        // buttons (0x820000, dir_obj_2d.aar, display 0x0203B3F4 = bottom)
        var dir = LoadSprites("jquiz/dir_obj_2d.aar", 0x820000);
        for (int i = 0; i < 2; i++)
            _resultButtons[i] = new SpriteActor(dir.Bank, dir.Motions, 0x82000B + i) { X = ButtonX, Y = ButtonY0 + ButtonStep * i, Visible = false };
        _resultActors.AddRange(_resultTopActors);
        _resultActors.AddRange(_resultButtons!);

        _resultStep = ResultStep.WaitFade;
        _groupFrame = _plateFrame = _buttonFrame = -1;
        ResultFocus = -1;
        FadeIn();                                                       // FUN_02073EBC(2, 1)
    }

    private (DstxBank Bank, AlmtMotionSet Motions) LoadSprites(string archivePath, int group)
    {
        var archive = new AlarArchive(_resources.Read(archivePath));
        var texture = archive.Find(group, (byte)'@') ?? throw new InvalidDataException($"Missing sprite group 0x{group:X6} in {archivePath}");
        var animation = archive.Find(group, (byte)'A') ?? throw new InvalidDataException($"Missing motion group 0x{group:X6} in {archivePath}");
        return (new DstxBank(archive.Read(texture)), new AlmtMotionSet(archive.Read(animation)));
    }

    /// <summary>FUN_0214F9F0 (single play: +0x15 ≤ 1).</summary>
    private void ComputeJPower(int correct)
    {
        Array.Clear(_jpowerSlots);
        int score = correct * 5;
        _jpowerSlots[0] = _jpowerSlots[1] = _jpowerSlots[2] = score;
        if (correct != (_tables.QuestionCounts[_item] & 0xFF)) return;
        if (_item == 1) _jpowerSlots[3] = 0x32;                         // +0x2C
        else if (_item == 2) _jpowerSlots[5] = 0x32;                    // +0x34
        else _jpowerSlots[4] = 0x32;                                    // +0x30
    }

    public const int BestCorrectOffset = 0x739C, BestTimeOffset = 0x73A0;

    /// <summary>FUN_02071B64 (arm9, Thumb).</summary>
    private bool UpdateBestRecord(int item, int correct, ushort time)
    {
        var save = _game.Globals.Save;
        var data = save.Image.Data;
        uint best = data[BestCorrectOffset + item];
        ushort bestTime = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(BestTimeOffset + item * 2));
        if (!((uint)correct > best || ((uint)correct == best && time < bestTime))) return false;
        data[BestCorrectOffset + item] = (byte)correct;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(BestTimeOffset + item * 2), time);
        save.AutoSaveRequested = true;                                  // 0x020B02AC
        save.Dirty.Add((BestCorrectOffset + item, 1));                  // FUN_02073114
        save.Dirty.Add((BestTimeOffset + item * 2, 2));
        return true;
    }

    /// <summary>FUN_0214F984 → FUN_02072870(i, slot) for every positive slot, then the slots are cleared.</summary>
    private void AddJPowerToRecord()
    {
        var save = _game.Globals.Save;
        int baseOff = SaveImage.RecordsOffset + save.Image.Record * SaveImage.RecordSize + 8;
        for (int i = 0; i < 6; i++)
        {
            int v = _jpowerSlots[i];
            if (v <= 0) continue;
            int off = baseOff + i * 4;
            long sum = (long)BinaryPrimitives.ReadInt32LittleEndian(save.Image.Data.AsSpan(off)) + v;
            BinaryPrimitives.WriteInt32LittleEndian(save.Image.Data.AsSpan(off), (int)Math.Clamp(sum, 0, 99999));
            save.AutoSaveRequested = true;                              // 0x020B02AC
            if (!save.Dirty.Contains((baseOff, 0x18))) save.Dirty.Add((baseOff, 0x18));   // FUN_02073114(.., 0x18)
        }
        Array.Clear(_jpowerSlots);
    }

    private void UpdateResult(bool fadeDone)
    {
        uint repeat = _resultPad.Update((uint)_game.Platform.Input.Held);   // the pad object runs every frame
        if (_groupFrame >= 0 && _groupFrame < ResultGroupFrames) _groupFrame++;
        if (_plateFrame >= 0 && _plateFrame < ResultSlideFrames) _plateFrame++;
        if (_buttonFrame >= 0 && _buttonFrame < ResultSlideFrames) _buttonFrame++;
        LayoutResult();

        switch (_resultStep)
        {
            case ResultStep.WaitFade:
                if (!fadeDone && _fadingIn) break;
                _groupFrame = 0;                                        // +0x4C / +0x50 vfunc 0x148(0x10)
                if (NewRecord) { _resultWait = ResultRecordWait; _resultStep = ResultStep.RecordWait; }
                else _resultStep = ResultStep.WaitB6;
                break;
            case ResultStep.RecordWait:
                if (--_resultWait > 0) break;
                _game.Platform.Sound.PlayEffect(0x7C, 7);
                _resultStep = ResultStep.WaitB6;
                break;
            case ResultStep.WaitB6:
                if (_groupFrame < ResultGroupFrames) break;             // 0x0215BFB0 sets +0xB6 at the end
                _plateFrame = 0;                                        // FUN_02152694
                _resultStep = ResultStep.Plate;
                break;
            case ResultStep.Plate:
                if (_plateFrame < ResultSlideFrames) break;             // FUN_021526BC (end handler 0x021526C4)
                _buttonFrame = 0;                                       // +0x54 vfunc 0x148(0x10)
                _resultStep = ResultStep.Buttons;
                break;
            case ResultStep.Buttons:
                if (_buttonFrame < ResultSlideFrames) break;
                ResultFocus = 0;                                        // 0x0215BC3C
                _resultStep = ResultStep.Input;
                break;
            case ResultStep.Input:
                ResultInput(repeat);
                break;
        }
    }

    private void ResultInput(uint repeat)
    {
        var input = _game.Platform.Input;
        if (input.TouchTrigger)
        {
            for (int i = 0; i < 2; i++)
            {
                int x = ButtonX, y = ButtonY0 + ButtonStep * i;
                if (input.TouchX < x + ButtonBox.X0 || input.TouchX >= x + ButtonBox.X1 ||
                    input.TouchY < y + ButtonBox.Y0 || input.TouchY >= y + ButtonBox.Y1) continue;
                if (ResultFocus == i) PressResultButton(i);             // 0x021B6FE4: focused → press
                else ResultFocus = i;                                   // otherwise focus only
                return;
            }
        }
        uint trgOrRepeat = (uint)input.Trigger | repeat;                // 0x80000002
        if ((trgOrRepeat & ((uint)PadButtons.Up | (uint)PadButtons.Down)) != 0)
        {
            int target = ResultFocus;                                   // 0x0215BE00
            if ((trgOrRepeat & (uint)PadButtons.Up) != 0) target = ResultFocus > 0 ? ResultFocus - 1 : 1;
            if ((trgOrRepeat & (uint)PadButtons.Down) != 0) target = ResultFocus < 1 ? ResultFocus + 1 : 0;
            ResultFocus = target;
            return;
        }
        if (((uint)input.Trigger & (uint)PadButtons.A) != 0) PressResultButton(ResultFocus);   // 0x80000000, mask 0x10
    }

    /// <summary>0x0215BC6C.</summary>
    private void PressResultButton(int index)
    {
        _game.Platform.Sound.PlayEffect(0x78, 0);
        int next = index == 0 ? 2 : 1;                                  // FUN_0214CE74
        AddJPowerToRecord();                                            // FUN_0214F984
        _resultStep = ResultStep.Leaving;                               // 0x021B65BC
        Close(next);                                                    // 4 frames, fade (3, 1), cleanup
    }

    /// <summary>Linear 20.12 slide like the 'LI' keys (FUN_02023C80(.., 0x494C)): from <paramref name="from"/> at
    /// frame 0 to 0 at <paramref name="frames"/>.</summary>
    private static int Slide(int from, int frame, int frames) =>
        frame < 0 ? from : frame >= frames ? 0 : from - (int)((long)from * frame / frames);

    private void LayoutResult()
    {
        // group +0x50: Disp 0 until frame 8, Position x 256 at frames 0/8 → 0 at frame 0x10
        bool shown = _groupFrame >= ResultSlideFrames;
        int gx = _groupFrame < ResultSlideFrames ? 256 : Slide(256, _groupFrame - ResultSlideFrames, ResultSlideFrames);
        int[] baseX = [0x80, 0x58, 0xA0];
        for (int i = 0; i < _resultTopActors.Count; i++)
        {
            _resultTopActors[i].Visible = shown;
            _resultTopActors[i].X = baseX[i] + gx;
        }
        // group +0x54: hidden until its event 0x10, then x 256 → 0 over 8 frames
        int bx = Slide(256, _buttonFrame, ResultSlideFrames);
        for (int i = 0; i < 2; i++)
            if (_resultButtons[i] is { } b) { b.Visible = _buttonFrame >= 0; b.X = ButtonX + bx; }
    }

    private void DrawResult(IScreen top, IScreen bottom)
    {
        if (_resultPlate is not null && _plateFrame >= 0)
            _resultPlate.DrawAt(bottom, Slide(-256, _plateFrame, ResultSlideFrames), 0);
        foreach (var a in _resultTopActors) a.Draw(top);
        foreach (var b in _resultButtons) b?.Draw(bottom);
    }

    /// <summary>FUN_0201710C palette file, as read in CommuMenuTopPage.ApplyNcl: "NCCL" header (0x10) and a
    /// "PALT" section whose colours start at +0x10.</summary>
    private static void ApplyNcl(DsigImage image, byte[] ncl)
    {
        if (ncl.Length < 0x20 || ncl[0x10] != (byte)'P') return;
        int n = Math.Min(image.Palette555.Length, (ncl.Length - 0x20) / 2);
        for (int i = 0; i < n; i++) image.Palette555[i] = BitConverter.ToUInt16(ncl, 0x20 + 2 * i);
        image.Refresh();
    }
}

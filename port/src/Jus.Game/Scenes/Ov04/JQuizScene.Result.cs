using System.Buffers.Binary;

namespace Jus.Game.Scenes.Ov04;

/// <summary>
/// Dispatch 4, the single-play result: wrapper 0x0215AB94 → <c>JQuizResultSinglePlay_Add_Core</c> 0x0215ABA8 with (0, 1), so
/// FUN_0214F754 / FUN_0214F79C are not called. What it works out before the screen (<see cref="JQuizSingleResultPage"/>):
/// - J Power points FUN_0214F9F0: six slots at common work +0x20 are cleared; slots 0–2 = correct × 5; with one
///   player (+0x15 ≤ 1; single play, 0x02153120) a perfect round (correct == table 0x021603E4[item] &amp; 0xFF)
///   adds 50 to slot 3 (item 1), slot 5 (item 2) or slot 4 (otherwise). The press of a button adds every positive slot to
///   the J Power record (FUN_0214F984 → FUN_02072870: current record +8 + 4·i, clamped 0..99999, 0x020B02AC = 1, the
///   record's 0x18 bytes dirty) and clears the slots.
/// - Win flag +0xB4 = correct ≠ 0; FUN_0214FC34: music 0x30 (win) / 0x31 (no correct answer). Its
///   FUN_02073744(0x7C) is not ported (no port equivalent known).
/// - Best record FUN_02071B64 (Thumb, arm9): (item, correct, (u16) total time): when correct &gt; best (save
///   +0x739C + item, byte) or equal with a time below the best (save +0x73A0 + 2·item, u16), both are stored,
///   0x020B02AC = 1 and the two fields are marked dirty (FUN_02073114(.., 1) / (.., 2)); the result is the
///   new-record flag +0xB5, and a new record sets work +0xD = item (FUN_0214F588), which the top menu shows once.
/// </summary>
public sealed partial class JQuizScene
{
    public const int BestCorrectOffset = 0x739C, BestTimeOffset = 0x73A0;

    private int _item;                                           // common work +0xC
    private readonly int[] _jpowerSlots = new int[6];           // common work +0x20

    /// <summary>+0xB4: at least one correct answer.</summary>
    public bool ResultWin { get; private set; }
    /// <summary>+0xB5: FUN_02071B64 stored a new best.</summary>
    public bool NewRecord { get; private set; }
    /// <summary>Common work +0xD (FUN_0214F588): the item of the new record.</summary>
    public int RecordItem { get; private set; } = -1;
    /// <summary>The focused result button, −1 = none.</summary>
    public int ResultFocus => (_page as JQuizSingleResultPage)?.Focus ?? -1;
    public bool ResultInputEnabled => _page is JQuizSingleResultPage { TakesButtons: true };
    public IReadOnlyList<int> JPowerSlots => _jpowerSlots;

    private void StartResult()
    {
        _sub = Sub.Result;
        int correct = CorrectAnswers;                                    // FUN_0214F780
        ComputeJPower(correct);                                         // FUN_0214F9F0
        ResultWin = correct != 0;                                       // +0xB4
        _game.PlayMusic(ResultWin ? 0x30 : 0x31, 0);                    // FUN_0214FC34
        NewRecord = UpdateBestRecord(_item, correct, (ushort)TotalTime); // FUN_02071B64 → +0xB5
        if (NewRecord) RecordItem = _item;                              // FUN_0214F588(FUN_0214F540())
        _page = new JQuizSingleResultPage(_game, _tables, _item, correct, TotalTime, NewRecord, _jpowerSlots, AddJPowerToRecord);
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
}

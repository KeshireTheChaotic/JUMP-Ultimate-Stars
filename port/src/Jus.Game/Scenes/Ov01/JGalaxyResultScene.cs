using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;
using Jus.Game.Scenes.Ov05;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// Scene 19, JGalaxyResult.cpp (ov01): JGalaxyResult::JGalaxyResult_Add 0x0214DCB0 (work 0x34 bytes).
/// <list type="bullet">
/// <item>Create: task 0x0214E19C; ResultMission_Create(0) (<see cref="ResultMissionPanel"/>, +0x28) with the callbacks
/// +0x3C = 0x0214E370 (→ FUN_0214F558, <see cref="JGalaxyClearList.Reveal"/>) and +0x40 = 0x0214E380; mounts
/// jgalaxy/jgalaxy.aar (+0xC) and common/button.aar (+8); the button group (ALWidgetBaseImp, +0x10) and the next button
/// (+0x14, see below) on display 0x0203B3F4; JGalaxyClearList_Create(DAT_020B4114, 1) (+0x2C,
/// <see cref="JGalaxyClearList"/> in result mode); CommonWindow_Create(1, 0, 1) (+0x30: sub engine BG0, the bottom
/// screen); bin/koma.bin (+0x24, FUN_02075F08) and bin/komatxt.bin (+0x1C, FUN_02075F60); fade FUN_02073EBC(2, 1);
/// input locked (0x021B65BC).</item>
/// <item>The next button: a sprite from bank 0x510000 with motion 0x510014, DrawPrio 0x5F000 (FUN_0214E6C0); an
/// ALWidgetImp around it with idle 0x510014 (0x021B3F78), disabled 0x510016 (0x021B400C: states 8 and 10), pressed
/// 0x510015 (0x021B3FC4), end handler 0x0214E328 for flag 4 (0x021B6760), +0xAA = 1, +0xB1 = 1, shortcut key 0x10 = A
/// (0x021B77A8), position (0x100000, 0xC0000) = the bottom-right corner, collision box (−48, −16)…(0, 0); disabled
/// (vfunc 0x148(8)); the group is locked (0x021B65D8).</item>
/// <item>Task 0x0214E19C: when the fade has ended, FUN_02168274 (ResultMission's slides), FUN_0214F538 (the clear list
/// slides in), 0x021B65CC (input unlocked), the task sleeps.</item>
/// <item>0x0214E380 (when the ResultMission banner's motion has ended), for each requirement i &lt; stage work +0x4B whose
/// bit is not yet in save +0x3DCC + mission and is set in stage work +0x4C: the bit is set (&amp; 0x3F, FUN_02073114);
/// the mission record's s16 +0x12 + 0x14·i = −1 → CommonWindow message 1 with the six u16 points +0x14… (0x021BAC28)
/// and FUN_02072870(j, points j) for j &lt; 6; else a koma already owned (save +0x8F4 bit) is skipped; otherwise message
/// 0 with the koma's komatxt.bin string (0x021BAC78) and FUN_02075F98(koma.bin + id·12, id) (FUN_02071360 owned/new
/// bits, FUN_02071240(entry +4) save +0x8E4 bit); the first time SE 0x78/0xC; then whole engine frames
/// (DAT_020A0E18) until the window has closed (0x021BAD2C). After the loop, with stage work +8 ≠ 0 and the mission's
/// s8 +0xD ≠ −1 not yet in save +0x9EC: FUN_02070C84 (the built-in deck record, name at +0x40) → message 4 with the
/// name, wait, FUN_020718FC (save +0x9EC / +0x9F8 bits). Then the group is unlocked (0x021B65E0) and the button's
/// state 8 cleared (vfunc 0x14C(8)).</item>
/// <item>The button's pressed motion ends → 0x0214E328: task 0x0214E1D8, SE 0x78/0, fade FUN_02073EBC(3, 1).
/// 0x0214E1D8 after the fade: FUN_02072870(i, s16 stage work +0x60 + 2i) for i &lt; 6, ResultMission destroyed
/// (FUN_021681D8: music faded), the rest released. It does not write the exit code DAT_020AFCB8; scene 19's exit
/// 0x0206F300 does not read it.</item>
/// </list>
/// Port notes: the A key puts the button into state 4 (the ov12 key dispatch is replaced by the trigger check, as in
/// <see cref="JGalaxyStageInfoScene"/>); 0x0214E380's blocking frame loop is an iterator advanced once per frame.
/// Not translated: touch on the button (ov12 dispatch), the CommonWindow art and its kind 7/8 handlers (the points and
/// "％" layouts; see <see cref="Ov05MessageWindow"/>), task-order details within a frame.
/// </summary>
public sealed class JGalaxyResultScene : ISceneTask
{
    private enum Phase { FadeIn, Showing, FadeOut }

    private readonly JusGame _game;
    private readonly byte[] _mission;
    private readonly byte[] _koma, _komaText;
    private readonly int _missionId, _stageId;
    private readonly List<string> _rewards = [];
    private readonly Stage _sub = new();
    private readonly SpriteWidget _button;
    private readonly Ov05MessageWindow _window;
    private IEnumerator<bool>? _rewardRun;
    private Phase _phase = Phase.FadeIn;
    private bool _groupLocked = true;

    public JGalaxyResultScene(JusGame game)
    {
        _game = game;
        var p = game.Platform;
        var res = new ResourceManager(p.Assets);
        res.Mount("jgalaxy/jgalaxy.aar");
        res.Mount("Common/button.aar");                                     // "common/button.aar" (NitroFS spelling)
        var data = JGalaxyData.Load(res);
        _missionId = game.Globals.Save.CurrentMission;                      // DAT_020B4114
        if ((uint)_missionId >= (uint)data.Missions.Count)
            throw new InvalidDataException($"mission {_missionId} not in jgalaxy.bin");
        _mission = data.Missions[_missionId].Raw;
        _stageId = data.Missions[_missionId].Stage;
        StageName = data.Stages[_stageId].Name;
        _koma = res.Read("bin/koma.bin");                                   // FUN_02075F08
        _komaText = res.Read("bin/komatxt.bin");                            // FUN_02075F60

        Panel = new ResultMissionPanel(game, 0)                              // ResultMission_Create(0)
        {
            OnBanner = () => ClearList!.Reveal(),                            // 0x0214E370 → FUN_0214F558
            OnBannerEnd = () => _rewardRun = ApplyMissionRewards().GetEnumerator(),   // 0x0214E380
        };

        // the next button (+0x14)
        var bank = new DstxBank(res.Read(0x510000, (byte)'@'));
        var motions = new AlmtMotionSet(res.Read(0x510000, (byte)'A'));
        _button = _sub.Add(new SpriteWidget(bank, motions, 0x510014) { DrawPrio = 0x5F000 });
        _button.State.SetIdleMotion(0x510014);                               // 0x021B3F78
        _button.State.SetStateMotion(8, 0x510016);                           // 0x021B400C: states 8 and 10
        _button.State.SetStateMotion(10, 0x510016);
        _button.State.SetPressedMotion(0x510015);                            // 0x021B3FC4
        _button.State.OnEnd(4, Next);                                        // 0x021B6760(…, 4, 0x0214E328)
        _button.State.LockAllOnPress = true;                                 // +0xB1 = 1
        _button.State.SetState(_button, 8);                                  // vfunc 0x148(8)
        _button.SetPixelPosition(0x100, 0xC0);
        _button.TouchBox = (-48, -16, 0, 0);                                 // ALCollision box (0xFFD0, 0xFFF0, 0, 0)

        ClearList = new JGalaxyClearList(game, res, data, _missionId, true, _sub);   // JGalaxyClearList_Create(mission, 1)
        _window = new Ov05MessageWindow(game, CommWinMessages.Load(p.Assets), AlftFont.Load(p.Assets, "font/jskfont.aft"));

        game.Fade.Start(FadeKind.FromBlack, 1);                             // FUN_02073EBC(2, 1)
        AlWidgetState.InputLockAll = true;                                   // 0x021B65BC
    }

    public bool Finished { get; private set; }
    public int MissionId => _missionId;
    public string StageName { get; }
    public ResultMissionPanel Panel { get; }
    public JGalaxyClearList ClearList { get; }
    public Ov05MessageWindow Window => _window;
    /// <summary>What 0x0214E380 has granted so far (for tests and the log).</summary>
    public IReadOnlyList<string> Rewards => _rewards;
    /// <summary>0x0214E380 has finished (the next button is enabled).</summary>
    public bool RewardsApplied { get; private set; }
    public bool NextEnabled => (_button.State.Flags & 8) == 0 && !_groupLocked;

    public void Update()
    {
        if (Finished) return;
        switch (_phase)
        {
            case Phase.FadeIn:
                if (_game.Fade.Step())                                       // 0x0214E19C
                {
                    Panel.Start();                                           // FUN_02168274
                    ClearList.Start();                                       // FUN_0214F538
                    AlWidgetState.InputLockAll = false;                      // 0x021B65CC
                    _phase = Phase.Showing;
                }
                break;
            case Phase.Showing:
                if (!AlWidgetState.InputLockAll && !_groupLocked && _rewardRun is null
                    && _game.Platform.Input.Trigger.HasFlag(PadButtons.A))
                    _button.State.SetState(_button, 4);                      // shortcut key 0x10
                break;
            case Phase.FadeOut:
                if (_game.Fade.Step()) { Leave(); return; }                  // 0x0214E1D8
                break;
        }
        Panel.Update();
        if (_rewardRun is not null && !_rewardRun.MoveNext()) _rewardRun = null;
        _window.Update();
        _sub.Update();
        Draw();
    }

    /// <summary>0x0214E328.</summary>
    private void Next()
    {
        _game.Platform.Sound.PlayEffect(0x78, 0);
        _game.Fade.Start(FadeKind.ToBlack, 1);
        _phase = Phase.FadeOut;
    }

    /// <summary>0x0214E380 as an iterator: each <c>yield</c> is one engine frame (DAT_020A0E18) of its wait loops.</summary>
    private IEnumerable<bool> ApplyMissionRewards()
    {
        var save = _game.Globals.Save;
        var raw = save.Image.Data;
        var stage = _game.Globals.Stage.Raw;
        int count = (sbyte)stage[0x4B];                                    // DAT_020AFF27
        int flagsOffset = 0x3DCC + _missionId;
        bool playedRewardSound = false;

        for (int i = 0; i < count; i++)
        {
            int bit = 1 << i;
            if ((raw[flagsOffset] & bit) != 0 || (stage[0x4C] & bit) == 0) continue;
            raw[flagsOffset] |= (byte)(bit & 0x3F);
            Changed(flagsOffset, 1);                                        // FUN_02073114
            _rewards.Add($"Objective {i + 1} completed");
            int off = 0x10 + i * 0x14;
            short komaId = BinaryPrimitives.ReadInt16LittleEndian(_mission.AsSpan(off + 2));
            if (komaId == -1)
            {
                _window.ShowJPower(Enumerable.Range(0,6).Select(j=>(int)BinaryPrimitives.ReadUInt16LittleEndian(_mission.AsSpan(off+4+j*2))).ToArray());                                             // 0x021BAC28(win, 1, six points)
                for (int j = 0; j < 6; j++)
                    AddScore(_game, j, BinaryPrimitives.ReadUInt16LittleEndian(_mission.AsSpan(off + 4 + j * 2)));
                _rewards.Add("Points awarded");
            }
            else
            {
                if (save.KomaOwned(komaId)) continue;                         // save +0x8F4 bit: next, no SE, no wait
                int t = komaId * 12;
                int str = t + BinaryPrimitives.ReadInt32LittleEndian(_komaText.AsSpan(t));
                int end = Array.IndexOf(_komaText, (byte)0, str);
                _window.Show(0, _komaText[str..(end < 0 ? _komaText.Length : end)]);   // 0x021BAC78(win, 0, komatxt)
                AwardKoma(komaId);                                           // FUN_02075F98(koma.bin + id·12, id)
            }
            if (!playedRewardSound)
            {
                _game.Platform.Sound.PlayEffect(0x78, 0x0C);
                playedRewardSound = true;
            }
            do yield return true; while (!_window.Closed);                  // 0x021BAD2C
        }

        int bonusDeck = (sbyte)_mission[0x0D];
        if (stage[8] != 0 && bonusDeck != -1)                               // DAT_020AFEE4, mission +0xD
        {
            int owned = 0x9EC + (bonusDeck >> 5) * 4;
            uint mask = 1u << (bonusDeck & 31);
            if ((BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(owned)) & mask) == 0)
            {
                _window.Show(4, DeckName(bonusDeck));                        // FUN_02070C84 → 0x021BAC78(win, 4, name)
                do yield return true; while (!_window.Closed);
                uint bits = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(owned));
                if ((bits & mask) == 0)                                      // FUN_020718FC
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(owned), bits | mask);
                    int justUnlocked = 0x9F8 + (bonusDeck >> 5) * 4;
                    bits = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(justUnlocked));
                    BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(justUnlocked), bits | mask);
                    Changed(owned, 4);
                    Changed(justUnlocked, 4);
                    _rewards.Add($"Deck {bonusDeck + 1} unlocked");
                }
            }
        }
        _groupLocked = false;                                                // 0x021B65E0(+0x10)
        _button.State.ClearState(_button, 8);                                // vfunc 0x14C(8)
        RewardsApplied = true;
    }

    /// <summary>FUN_02070C84(deck, buffer) = (*0x02070C98 = FUN_02070A28)(buffer, 1, deck): 0x5C bytes of
    /// deck/Deck.aar "deck/" + folder 1 (table 0x0209E590) + "/NNN.bin"; the name is at +0x40 (the deck layout).</summary>
    private byte[] DeckName(int deck)
    {
        var tables = _game.Tables ?? throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");
        var res = new ResourceManager(_game.Platform.Assets);
        res.Mount("deck/Deck.aar");
        var record = res.Read($"deck/{tables.DeckFolders[1]}/{deck % 1000:D3}.bin");
        int e = Array.IndexOf(record, (byte)0, 0x40);
        return record[0x40..(e < 0 ? record.Length : e)];
    }

    /// <summary>FUN_02075F98(entry, id): FUN_02071360(id) (save +0x8F4 owned / +0x968 new bits when not owned yet,
    /// FUN_02070FB4), then FUN_02071240(entry +4) (save +0x8E4 bit). The entry is bin/koma.bin + id·12 (JGalaxyResult
    /// +0x24, FUN_02075F08; corrected 2026-12-01 from komatxt.bin).</summary>
    private void AwardKoma(int id)
    {
        var raw = _game.Globals.Save.Image.Data;
        int off = 0x8F4 + (id >> 5) * 4;
        uint mask = 1u << (id & 31);
        uint bits = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(off));
        if ((bits & mask) == 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(off), bits | mask);
            int newly = 0x968 + (id >> 5) * 4;
            bits = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(newly));
            BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(newly), bits | mask);
            Changed(off, 4);
            Changed(newly, 4);
            _rewards.Add($"Koma {id} unlocked");
        }
        int entry = id * 12;
        if (entry + 4 >= _koma.Length) return;
        int companion = _koma[entry + 4];
        int companionOff = 0x8E4 + (companion >> 5) * 4;
        mask = 1u << (companion & 31);
        bits = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(companionOff));
        if ((bits & mask) == 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(companionOff), bits | mask);
            Changed(companionOff, 4);
        }
    }

    /// <summary>FUN_02072870(slot, delta): with delta ≠ 0 the current record's score +8 + 4·slot is clamped to
    /// 0..99999 and marked changed (also when the clamp leaves it unchanged).</summary>
    internal static void AddScore(JusGame game, int slot, int delta)
    {
        if (delta == 0) return;
        var save = game.Globals.Save;
        int rec = SaveImage.RecordsOffset + save.Image.Record * SaveImage.RecordSize;
        int off = rec + 8 + slot * 4;
        int before = BinaryPrimitives.ReadInt32LittleEndian(save.Image.Data.AsSpan(off));
        BinaryPrimitives.WriteInt32LittleEndian(save.Image.Data.AsSpan(off), (int)Math.Clamp((long)before + delta, 0L, 99999L));
        Changed(save, rec + 8, 0x18);
    }

    /// <summary>0x0214E1D8 after the fade.</summary>
    private void Leave()
    {
        var stage = _game.Globals.Stage.Raw;
        for (int i = 0; i < 6; i++)
            AddScore(_game, i, BinaryPrimitives.ReadInt16LittleEndian(stage.AsSpan(0x60 + i * 2)));   // FUN_02072870
        Panel.Destroy();                                                     // FUN_021681D8
        AlWidgetState.InputLockAll = false;                                  // 0x021B65CC
        Finished = true;
    }

    private void Changed(int offset, int length) => Changed(_game.Globals.Save, offset, length);

    private static void Changed(SaveWork save, int offset, int length)
    {
        save.AutoSaveRequested = true;                                       // DAT_020B02AC
        if (!save.Dirty.Contains((offset, length)))
            save.Dirty.Add((offset, length));                                // FUN_02073114
    }

    private void Draw()
    {
        var p = _game.Platform;
        Panel.Draw(p.TopScreen);                                             // main engine (FUN_02043264(0))
        ClearList.DrawLayers(p.BottomScreen);                                // sub engine
        _sub.Draw(p.BottomScreen);
        _window.Draw(p.BottomScreen);                                        // CommonWindow on sub BG0 (priority 0)
    }
}

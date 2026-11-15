using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// JGalaxy mode 2, JGalaxyBattle.cpp (ov02): JGalaxyBattle_Create 0x0214E3BC, the mission list of the cursor
/// stage (work +0x53). The list widget and its buttons are built in 0x0215001C:
/// - one entry per mission i of the stage (stage +0x30 count, ids at +0x31): shown when the mission's
///   prerequisite (mission +4, an index into the same stage list, −1 = none) has save +0x3DCC bit 0 set,
///   otherwise left out of the list; its label is the cleared-objective count (bits 0..n−1 of save
///   +0x3DCC + mission, n = mission +0xB, 5 when above 4) over n, then the MissionData name (record
///   mission +8 of jgalaxy/battle.bin when mission +0xC bit 2 is clear, else jgalaxy/mission.bin; the name is
///   the record's first string);
/// - the initial selection is the entry whose mission is the cursor mission (work +0x4C), else entry 0
///   (vfunc 0x1A0 / 0x198 with the found item);
/// - the list wraps (+0x140 = 1): the list key handler (ov12 0x021AE8DC) moves Down (key 2) +1 and Up
///   (key 1) −1, wrapping, and plays the key SE through 0x021B7714 — the list has no own key sounds, so
///   it is JGalaxy_Add's global 0x30078 = SE 0x78/3;
/// - A on the list (0x02150A3C): SE 0x78/0, cursor mission = stage +0x31 + selected index, action 3
///   (work +0x58), mode 6;
/// - B button (key 0x20, 0x02150910): SE 0x78/1, back to mode 1 (the zoomed planet view).
///
/// Not translated (unknown here): the graphics (BG layers, the ga_sel/ba_m objects, the text widget's
/// art and glyph control codes 0xF190/0xF080/0xF090/0x80F1), touch, the Y button (key 0x80, 0x0215093C →
/// JGalaxyMenu 0x02156280; disabled with motion 0x510013 unless save flag 0x020B0B90 bit 4), and the list's
/// disabled-item test in 0x02150A3C (widget +0x90 bit 2). The list is drawn as plain text.
/// </summary>
public sealed class JGalaxyMissionList
{
    public sealed record Entry(int Mission, int Cleared, int Total, string Name);

    private readonly JusGame _game;
    private readonly JGalaxyRules _rules;
    private readonly AlftFont _font;
    private readonly List<Entry> _entries = [];

    public JGalaxyMissionList(JusGame game, ResourceManager res, JGalaxyRules rules, AlftFont font)
    {
        _game = game;
        _rules = rules;
        _font = font;
        var d = rules.Data;
        var stage = d.Stages[rules.Stage].Raw;
        var save = game.Globals.Save.Image.Data;
        byte[]? battle = null, mission = null;
        int count = stage[0x30];
        for (int i = 0; i < count; i++)
        {
            int m = stage[0x31 + i];
            var mr = d.Missions[m].Raw;
            int pre = (sbyte)mr[4];
            if (pre != -1 && (save[0x3DCC + stage[0x31 + pre]] & 1) == 0) continue;
            int n = mr[0x0B] > 4 ? 5 : mr[0x0B];
            int cleared = 0;
            for (int b = 0; b < n; b++)
                if ((save[0x3DCC + m] & (1 << b)) != 0) cleared++;
            byte[] src = (mr[0x0C] & 4) == 0
                ? battle ??= res.Read("jgalaxy/battle.bin")
                : mission ??= res.Read("jgalaxy/mission.bin");
            _entries.Add(new Entry(m, cleared, n, RecordName(src, mr[8])));
        }
        Selected = Math.Max(0, _entries.FindIndex(e => e.Mission == rules.Mission));
    }

    /// <summary>MissionData record <paramref name="index"/> (0xA4 bytes after the u32 count): its first string.</summary>
    private static string RecordName(byte[] src, int index)
    {
        int o = 4 + index * 0xA4;
        if (o + 0xA4 > src.Length) throw new InvalidDataException($"MissionData record {index} out of range");
        int e = Array.IndexOf(src, (byte)0, o, 0xA4);
        return ShiftJis.Decode(src.AsSpan(o, (e < 0 ? o + 0xA4 : e) - o));
    }

    public IReadOnlyList<Entry> Entries => _entries;
    public int Selected { get; private set; }

    /// <summary>One frame of input. Returns +1 when a mission was chosen (0x02150A3C), −1 for B (0x02150910),
    /// 0 otherwise.</summary>
    public int HandleInput()
    {
        var t = _game.Platform.Input.Trigger;
        var sound = _game.Platform.Sound;
        int n = _entries.Count;
        if (t.HasFlag(PadButtons.B))
        {
            sound.PlayEffect(0x78, 1);
            return -1;
        }
        if (n > 0 && t.HasFlag(PadButtons.A))
        {
            sound.PlayEffect(0x78, 0);
            _rules.Mission = _rules.Data.Stages[_rules.Stage].Raw[0x31 + Selected];
            return 1;
        }
        if (n > 0 && t.HasFlag(PadButtons.Down))
        {
            sound.PlayEffect(0x78, 3);
            Selected = Selected < n - 1 ? Selected + 1 : 0;
        }
        else if (n > 0 && t.HasFlag(PadButtons.Up))
        {
            sound.PlayEffect(0x78, 3);
            Selected = Selected > 0 ? Selected - 1 : n - 1;
        }
        return 0;
    }

    /// <summary>Plain-text presentation (the original art is not translated).</summary>
    public void Draw(IScreen screen)
    {
        screen.Clear(0xFF000000);
        var c = new TextCanvas(_font, 240, 176);
        c.Print(_rules.Data.Stages[_rules.Stage].Name);
        for (int i = 0; i < _entries.Count; i++)
        {
            c.NewLine();
            var e = _entries[i];
            c.Print($"{(i == Selected ? ">" : " ")} {e.Cleared}/{e.Total} {e.Name}");
        }
        c.Draw(screen, 8, 8);
    }
}

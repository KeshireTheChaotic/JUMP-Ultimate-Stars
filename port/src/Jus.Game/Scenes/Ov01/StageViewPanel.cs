using System.Buffers.Binary;
using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov01;

/// <summary>
/// The parts of StageView.cpp (ov12) that JGalaxyStageInfo shows: StageView_Create 0x021C2B58(stage, mode, 1) and
/// FUN_021C3718(view, MissionData, index), on the main engine (displays 0x0203B3E4 / 0x0203B404).
/// <para>StageView_Create: archives stageselect/stageselect.aar, stage/stage.aar, item/item.aar,
/// common/title_icon_2d.aar, stageselect/st_top_obj.aar, stageselect/smallmap_obj.aar; StageData (bin/stage.bin, main
/// StageData_Create: 8-byte entries {u32 self-relative name offset, s8 series}). +0xA9 bit 4 = param 3 (1 here): the
/// texts use font/jskfont.aft (FUN_021C4588). The mode switch (asm 0x021C2D0E: mode 3 takes the mode-0 case) gives the
/// header bar motion 0x810000 and the title palette 2.</para>
/// <list type="bullet">
/// <item>+0x4C title text (FUN_021C4588) at (0x18, 0xA), palette 2, DrawPrio 0x20000;</item>
/// <item>+0x50 series icon (FUN_021C4644, bank 0xA01000, no motion yet) on 0x0203B3E4 at (0xE, 0x11), DrawPrio 0x20000;</item>
/// <item>+0x54 header bar (bank 0x810000, motion 0x810000) on 0x0203B404 at (0x80, 0), DrawPrio 0x81000;</item>
/// <item>all three parented (vfunc 0xD4) to node +8, which gets two code-built "Position" motions ('LI'): 0 = x 256 at
/// frame 0, 0 at 8, 0 at 0xF8, 256 at 0x100; 1 = x 256 at 0, 0 at 8, 0 at 0x100; then x = 256 and motion 0 bound
/// (FUN_02023894(node, 0, 0)).</item>
/// <item>Mode 3: +0x50 plays 0xA01029 and the title is the string 0x021D450C. Other modes: ALNodeImp::Create 0x021C3BA8;
/// its tail sets the title to the stage's name (FUN_02075190) and the icon to 0xA01000 + series (FUN_020751A4; −1 → 0x2F,
/// −2 → stage + 0x1D below stage 0x13, else stage + 0xE).</item>
/// </list>
/// <para>FUN_021C3718: node +8 bound to motion 1 (it plays from then on, so the panel slides in from the right over 8
/// frames); a panel sprite (bank 0x810000) motion 0x810003, +1 when the mission has descriptions (FUN_021C38B8: record
/// +0x20 or +0x48 not empty), +2 when record +0x77 ≠ −1, at (0x80, 0x60), DrawPrio 0x81000; the record's name (+0) at
/// (0xC, 0x46) or (0xC, 0x36) with descriptions, palette 6; the descriptions (+0x20, +0x48) at y = 0x45, 0x55, palette 0;
/// then the three rule lines of RuleData row +0x76 (FUN_02164454: rulemess.bin row·0x10 + 4i + u32) every 16 px from y =
/// 0x55 (0x65 with descriptions), palette 0. All are children of node +8, DrawPrio 0x20000 (texts) / 0x81000 (sprite).</para>
/// <para>Page change: FUN_021C35FC hides node +8; FUN_021C3564 sets its motion time to 0, plays it (vfunc 0xB8(0) +
/// vfunc 0x6C) and shows it.</para>
/// The stage preview behind it (ALNodeImp::Create 0x021C3BA8, the camera path and the page-2 scroll) is
/// <see cref="StageViewPreview"/>. The text node's anchor is taken as its top-left corner (<see cref="TextWidget"/>).
/// </summary>
public sealed class StageViewPanel
{
    public const int SlideFrom = 0x100000;

    private readonly DynamicMotionSet _motions = new();

    /// <summary>Node +8.</summary>
    public Widget Node { get; } = new();
    public SpriteWidget Bar { get; }
    public SpriteWidget Icon { get; }
    public SpriteWidget Panel { get; }
    public string Title { get; }
    /// <summary>The stage preview (null in mode 3, which does not call ALNodeImp::Create).</summary>
    public StageViewPreview? Preview { get; }
    /// <summary>The mission texts in creation order (name, descriptions, rule lines).</summary>
    public IReadOnlyList<string> Lines { get; }

    public StageViewPanel(JusGame game, Stage stage, int stageId, int mode, byte[] record, ResourceManager jgalaxy)
    {
        var p = game.Platform;
        var tables = game.Tables ?? throw new InvalidDataException("jus/arm9tables.json is missing: re-run `jus extract`");
        var res = new ResourceManager(p.Assets);
        res.Mount("stageselect/stageselect.aar");
        res.Mount("Common/title_icon_2d.aar");                                       // "common/title_icon_2d.aar"
        res.Mount("stageselect/st_top_obj.aar");
        var font = AlftFont.Load(p.Assets, "font/jskfont.aft");

        var barBank = new DstxBank(res.Read(0x810000, (byte)'@'));
        var barMotions = new AlmtMotionSet(res.Read(0x810000, (byte)'A'));
        var iconBank = new DstxBank(res.Read(0xA01000, (byte)'@'));
        var iconMotions = new AlmtMotionSet(res.Read(0xA01000, (byte)'A'));

        stage.Add(Node);
        // node +8's motions (FUN_02023940, FUN_02023C60 / C80 / C70, FUN_020239A0)
        Node.DynamicMotions = _motions;
        foreach (var (x, f) in new[] { (SlideFrom, 0), (0, 8), (0, 0xF8), (SlideFrom, 0x100) }) { Node.X = x; _motions.AddPositionKey(Node, f); }
        _motions.SetCurve(LinearInterpolator.Linear);
        _motions.SetId(0);
        _motions.NewMotion();
        foreach (var (x, f) in new[] { (SlideFrom, 0), (0, 8), (0, 0x100) }) { Node.X = x; _motions.AddPositionKey(Node, f); }
        _motions.SetCurve(LinearInterpolator.Linear);
        _motions.SetId(1);
        Node.X = SlideFrom;

        // header: title +0x4C, icon +0x50, bar +0x54
        string title;
        int iconMotion;
        if (mode == 3)
        {
            byte[] s = tables.ReadRange(0x021D450C, 0x1C);
            title = Show(font, s, 0x18, 0xA, 2);
            iconMotion = 0xA01029;
        }
        else
        {
            byte[] stageBin = res.Read("bin/stage.bin");
            int e = stageId * 8;
            byte[] name = Cstr(stageBin, e + BinaryPrimitives.ReadInt32LittleEndian(stageBin.AsSpan(e)));
            title = Show(font, name, 0x18, 0xA, 2);
            int series = (sbyte)stageBin[e + 4];
            if (series == -1) series = 0x2F;
            else if (series == -2) series = stageId < 0x13 ? stageId + 0x1D : stageId + 0xE;
            iconMotion = 0xA01000 + series;
            Preview = new StageViewPreview(game, stage, stageId);                         // +0xA9 |= 8, ALNodeImp::Create 0x021C3BA8
        }
        Title = title;
        Icon = Node.Add(new SpriteWidget(iconBank, iconMotions, iconMotion) { DrawPrio = 0x20000 });
        Icon.SetPixelPosition(0xE, 0x11);
        Bar = Node.Add(new SpriteWidget(barBank, barMotions, 0x810000) { DrawPrio = 0x81000 });
        Bar.SetPixelPosition(0x80, 0);

        // FUN_021C3718
        Bind(1);
        bool desc = record[0x20] != 0 || record[0x48] != 0;                                // FUN_021C38B8
        int panel = 0x810003 + (desc ? 1 : 0) + ((sbyte)record[0x77] != -1 ? 2 : 0);
        Panel = Node.Add(new SpriteWidget(barBank, barMotions, panel) { DrawPrio = 0x81000 });
        Panel.SetPixelPosition(0x80, 0x60);
        var lines = new List<string> { Show(font, Cstr(record, 0), 0xC, desc ? 0x36 : 0x46, 6) };
        int y = desc ? 0x45 : 0x55;
        if (desc)
            for (int i = 0; i < 2; i++, y += 0x10) lines.Add(Show(font, Cstr(record, 0x20 + i * 0x28), 0xC, y, 0));
        byte[] rules = jgalaxy.Read("bin/rulemess.bin");                                    // RuleData_Create 0x021643A4
        int row = record[0x76] * 0x10;
        for (int i = 0; i < 3; i++, y += 0x10)
            lines.Add(Show(font, Cstr(rules, row + 4 * i + BinaryPrimitives.ReadInt32LittleEndian(rules.AsSpan(row + 4 * i))), 0xC, y, 0));
        Lines = lines;
    }

    private string Show(AlftFont font, byte[] text, int x, int y, int palette)
    {
        var c = new TextCanvas(font, 0x100, 0x20) { PaletteIndex = palette };                 // vfunc 0xA8 → +0x173
        c.Print(text);
        var w = Node.Add(new TextWidget(c) { DrawPrio = 0x20000 });
        w.SetPixelPosition(x, y);
        return ShiftJis.Decode(text);
    }

    private static byte[] Cstr(byte[] d, int o)
    {
        int e = Array.IndexOf(d, (byte)0, o);
        return d[o..(e < 0 ? d.Length : e)];
    }

    private void Bind(int id)
    {
        _motions.Bind(id);                                                                  // FUN_02023894(node, id, 0)
        _motions.Restart();
    }

    /// <summary>FUN_021C35FC: the preview's scroll task started and its camera paused (<see cref="StageViewPreview.EnterScroll"/>),
/// node +8 hidden.</summary>
    public void Leave()
    {
        Preview?.EnterScroll();
        Node.Visible = false;
    }

    /// <summary>FUN_021C3564: motion time 0 and played (vfunc 0xB8(0), vfunc 0x6C), node shown.</summary>
    public void Return()
    {
        _motions.Restart();
        Node.Visible = true;
        Preview?.LeaveScroll();                                                             // FUN_021C3538
    }
}

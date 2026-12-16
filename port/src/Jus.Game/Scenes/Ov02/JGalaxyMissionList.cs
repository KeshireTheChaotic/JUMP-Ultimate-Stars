using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov02;

/// <summary>
/// JGalaxy mode 2, JGalaxyBattle.cpp (ov02): JGalaxyBattle_Create 0x0214E3BC, the mission list of the cursor
/// stage (work +0x53). The list widget and its buttons are built in 0x0215001C:
/// - one entry per mission i of the stage (stage +0x30 count, ids at +0x31): shown when the mission's
///   prerequisite (mission +4, an index into the same stage list, −1 = none) has save +0x3DCC bit 0 set,
///   otherwise left out of the list (and its top-screen marker hidden); its label is the cleared-objective count
///   (bits 0..n−1 of save +0x3DCC + mission, n = mission +0xB, 5 when above 4) over n, then the MissionData name
///   (record mission +8 of jgalaxy/battle.bin when mission +0xC bit 2 is clear, else jgalaxy/mission.bin; the
///   name is the record's first string, appended by FUN_020741C4);
/// - the initial selection is the entry whose mission is the cursor mission (work +0x4C), else entry 0
///   (vfunc 0x1A0 / 0x198 with the found item);
/// - Input (list widget ov12 class 0x021D149C; the list create 0x0215001C sets +0x13C margin 1, +0x140 wrap 1,
///   +0x141 paging 1, +0x144 0, +0x165 = 1 (second decide mask +0x16C = DAT_021D28EC = 0x20)):
///   - The whole widget container +0x10 is locked (+0xA8 = 1, func_0x021B65D8 in JGalaxyBattle_Create) until the
///     after function FUN_0214ED0C unlocks it (func_0x021B65E0), focuses it (FUN_021B6214) and focuses the list;
///     FUN_021B712C refuses input to a locked widget or one under a locked ancestor, and while the press lock
///     DAT_021D5160 is set.
///   - Key handler vfunc 0x138 = FUN_021AD1A4 (focused list, not pressed): on 0x80000000 (trigger) A (decide mask
///     +0x168 = 0x10) presses the list (vfunc 0x15C = FUN_021B6244 → state 4 → FUN_02150A3C); on 0x80000002
///     (trigger | repeat, PadRepeat FUN_02028F98: after 0xF frames held, then every 4) Down +1 (wrapping to 0),
///     Up −1 (wrapping to the last), Right / Left one page (vfunc 0x1A4 = FUN_021ADB60). Each move goes through
///     the key sound FUN_021B7714 → FUN_021B76AC: the first global mask JGalaxy_Add registered (1, 2, 8, 4,
///     0x10000 → 0x30078, func_0x021B7260) contained in the keys → the hook FUN_0214D524 = SE 0x78/3.
///   - B on the focused list would press it with mask 0x20 (+0xBC), which FUN_02150A3C ignores; it is not reached
///     in the port because the B button's shortcut (below) presses first and locks all input (+0xB1).
///   - Touch vfunc 0x134 = FUN_021ADD64 (touch-down, +0xA5 = 0) inside the list's collision box (ALWidget::
///     MakeFitCollision 0x021AC948: (0, 0)–(width, height), ALCollisionImp::vfunc_22 0x021B1398 tests x0 ≤ x &lt; x1,
///     y0 ≤ y &lt; y1): the row scroll/0x18 + y/0x18; the cursor row of a list with flags 1 and 2 is pressed, any
///     other row gets the key sound (mask 0x10000), the focus and the cursor.
///   - A press (0x02150A3C, the list's state-4 start handler, FUN_021B65E8): ignored when it came from the second
///     decide mask (+0x90 bit 4 and (+0x16C &amp; +0xBC) = +0x16C), else SE 0x78/0, cursor mission = stage +0x31 +
///     selected index (the item index, as the original does), action 3 (work +0x58), mode 6, and the container +0x10
///     is locked (func_0x021B65D8).
/// - B / Y buttons (0x0215001C → FUN_0214DA4C, records 0x0215C1D8 = {idle, pressed, disabled motion, bank 0x510000}
///   from <see cref="JGalaxyTables.MissionButtons"/>; positions (0x100, 0xC0) / (0xCE, 0xC0) and collision boxes
///   (−0x30, −0x10)–(0, 0) from the static initializer 0x0215B688): under node +0x14 (DrawPrio 0x4C, not under the
///   root), sprites at priority 0x4C, state motions 0/1/2/3 idle (FUN_021B3F78/3FB0), 4..7 pressed (FUN_021B3FC4),
///   8/10 disabled (FUN_021B400C); +0xAA = 1 (pressed without taking the focus first), +0xB1 = 1 (a press locks all
///   input). Shortcut keys (func_0x021B77A8) B 0x20, Y 0x80, checked on the key trigger by the widget update
///   0x021B54C4 (not disabled, +0xA8 clear); touch FUN_021B6FE4 (+0xAC = 1, +0xAA = 1, +0xAB = 1): the button and
///   its container take the focus (the list loses flag 1), then the press. The handlers run when the pressed motion
///   ends (FUN_021B6760(…, 4, …)): B FUN_02150910 = unlock (FUN_021B65CC), SE 0x78/1, mode 1 (the zoomed planet
///   view); Y FUN_0215093C = unlock, then lock +0x14 and the list and open JGalaxyMenu (FUN_02156280, not
///   translated: the port logs it and leaves the input unlocked). Y is disabled (motion 0x510013 + vfunc 0x148(8))
///   unless save flag 0x020B0B90 bit 0x10 (progress flags) is set.
///
/// Presentation (FUN_02043264(0): the main engine is on the top screen, the sub engine on the bottom):
/// - Root node +4 (ALNodeImp::Create 0x0214EDD4): a "Position" motion, x key 0 = 0x100000 and key 8 = 0 ('LI'),
///   paused at x = 256; the after function FUN_0214ED0C (table 0x0215BD80[2]) plays it, so everything under it
///   slides in from the right over 8 frames (<see cref="StartSlideIn"/>).
/// - Bottom BG layers (ALControllerImp::Create 0x0214EFE8, FUN_02156D08): BG0 jgalaxy/ba_m_sel01 (priority 1)
///   and BG2 jgalaxy/ba_m_sel00 (priority 2), both under the root; BG3 the galaxy's star field 0x0215C570[galaxy]
///   (priority 3), scrolled by a "Position" controller from (0, 0) to (256, −256) over 0x400 frames, flags 2
///   (wrap), not under the root, without a palette animation. FUN_0214F1BC gives BG2's tile rows 3·count..31
///   (x 0..31; count = the list's item count) palette 8 (layer vfunc 0x88) and moves BG2 to y 0x30 (FUN_0214F244).
///   JGalaxyBattle_Create sets the sub display's window 0 to (0, 0x30)–(0xFF, 0x98) (FUN_0214EDBC into
///   0x0215BEC8, display +0x8E0..+0x8E6) with inside 0x1F and outside 0x1B: BG2 shows only inside it.
/// - Bottom header (FUN_0214F264, bank 0x12000 = ba_m_obj00.aar, sub OBJ, under +8): [0] 0x12000 at (0x80, 0)
///   priority 0x4E; [1..6] the digits of FUN_0214DB0C(cursor stage) at the 0x0215CBA4 positions (FUN_0214DCD8,
///   base 0x12001), priority 0x4D; [7] 0x12014 at (0x9E, 7), shown iff (byte)cleared = (sbyte)total; and
///   0x1200B at 0x0215BF24 = (0xEE, 0x30), priority 0x4F, under the root.
/// - The list (0x0215001C): at (0x18, 0x34) under the root, 0xE2 × 0x60 (FUN_021B5900), rows 0x18 high
///   (FUN_021AD6CC), margin +0x13C = 1; its row text is [F1 80 when every objective is cleared] F1 90,
///   F0 (0x80 + cleared), F0 (0x90 + total), then the name. Those codes are inline glyphs registered by
///   FUN_0214FA1C in jskfont (box (0, −12, 0, 8): no advance; 0xF180 (0, −8, 0, 8)): sprites of bank 0x12000
///   in a node at x 0xCE (0xF080 + i → 0x12001 + i), 0xDC (0xF090 + i → 0x12001 + i), 0xD5 (0xF190 → 0x1200C)
///   and −8 (0xF180 → 0x12014), priority 0x50. The cursor and scroll follow the list widget's vfunc 0x198
///   FUN_021ACD04 / vfunc 0x1A0 FUN_021AD7C8 (as translated for <see cref="Ov05.KomaList"/>).
/// - Top (FUN_0214F264, main displays): a bobbing node linked to +8, "Position" IPCT from 0x0215BF00 = (0x80,
///   0x6C) to (0x80, 0x76), 0xB4 frames, flags 0 (ping-pong, repeating); under it the mission markers (bank
///   0x10000 = ga_map_obj.aar, motion 0x10005, or 0x10006 when mission +0xC bit 2 is set; at the mission's s16
///   +0 / +2; priority 99) and the stage's 3D picture (bank 0x20000 of jgalaxy/&lt;code&gt;_battle.aar, mounted by
///   FUN_0214EF80; motion 0x20000 + 6·(stage not cleared, FUN_0214DF2C) at priority 0xA1, then layers i = 1..5
///   with motion 0x20000 + i + 6·…, priority 0xA1 − i, until a motion is missing (that layer hidden)). The
///   markers' palette colours 0x1A..0x1F pulse (CommonPaletteAnime kind 3: +0x16 = 0x7FFF, +0x18 = 0xF, +0x19 =
///   1); the 3D picture's palette runs jgalaxy/&lt;code&gt;_battle.bin when the stage code is in 0x0215AFE8. Under the
///   root: 0x10003 at 0x0215BED0 = (0x80, 0), priority 0x60, and the stage icon (bank 0xA01000, FUN_0214DFA8)
///   at 0x0215BEDC = (0xE, 0x11), priority 0x21. The cursor callback FUN_02150970 gives the selected item's
///   marker motion +2 and restarts the marker palette animation (FUN_0206AF1C).
///
/// - Focus decoration (the skin 0x30, ALWidgetBase::RegistSkin 0x021B51D4 via FUN_021B3B7C(0x30, 0, deco, arrows),
///   global DAT_021D5154 = 0x30 when the list is created): the list ctor 0x021ACB3C clones it (FUN_021B67A4, vfunc
///   0x134 0x021AF2D4 → ALDrawLinkImp_021d0e50 0x021AF26C, whose ctor runs the create callback FUN_021506E4) and
///   parents it to the list (vfunc 0x138 0x021B8AEC / 0xD4). Create: sprite 0x12013 (bank 0x12000, sub display) at
///   (0x70, 8), priority 0x60, the node at DrawPrio 0x60. The list text's x is the decoration's +0x90 (0, ctor
///   0x021B88A4). On each cursor or scroll change (FUN_021ACD04 / FUN_021AD7C8 → vfunc 0x168 FUN_021AD6E0) the list
///   passes the rectangle (+0x90, cursor·0x18 − scroll, width, (cursor + 1)·0x18 − scroll) to vfunc 0x13C
///   (0x021B89F8, stored at +0xA0), whose update callback FUN_0215074C places the node at (x0, y0). Visible while the
///   list's state +0x90 is not 0 (vfunc 0x60 0x021B8B78, masks +0xBC/+0xBE = 0): from FUN_0214ED0C on. The
///   decoration's palette colours 0x31–0x36 glow (CommonPaletteAnime kind 5 to 0x8DF, 30 steps, +0x1B = +0x1C = 1;
///   work +0x78).
/// - Scroll arrows (the skin's third widget, ALWidget 0x021AF358 with the create callback FUN_021507B0): cloned on the
///   list's first update (FUN_021B80F4 → FUN_021B6110, list +0x114 = 1, ALWidget::Clone 0x021AF414) and parented to
///   the list; FUN_021507B0 puts the node at (0x74, −0x14), DrawPrio 0xC8, sprites 0x1200E at y 8 and 0x12010 at y
///   0x77 (priority 0x61). The same update's FUN_021B619C runs vfunc 0x178 = 0x021AD944, which (list +0x143 = 1 from
///   vfunc 0x1A8(1) = 0x021ADE70) shows them only when the item count is above the visible rows (FUN_021AD38C =
///   height / row height); arrows +0xB0 is 0 (ctor 0x021B8DF4), so nothing else changes them.
/// - Names (the second ALControllerImp::Create, FUN_0214FD34, main display = top): two texts (font 0, vfunc 0xA4(1))
///   in the text layer +0x68 (FUN_0203687C(0x20, 0x20) on main BG1, under the root): the stage name (stage record +0)
///   with palette 2 at 0x0215BF0C = (0x18, 0xA), DrawPrio 0x20; the planet name (work +0x34 + stage +0x2C·0x48, the
///   planet record +0) with palette 0, DrawPrio 0x61, at 0x0215BF18 = (0xFC, 0xA1) minus 12·L when L (FUN_02074294 =
///   bytes / 2) ≥ 7, else minus 0x48 − 6·(6 − L). The plate 0x10002 (bank 0x10000, FUN_0214F264, under the root,
///   priority 0x62, motion stopped by vfunc 0x70) sits at 0x0215BEF4 = (0x170, 0xA8) minus 12·max(6, L). The planet
///   name and the plate each get a "Position" jus_TagIPMV ('LI', from the current position to x + 0x100, 8 frames,
///   flags 0xB) behind a jus_TagDLST of 0x78 frames: they slide out to the right after two seconds.
///
/// Not translated (unknown here): the top screen's galaxy background (JGalaxyBack_Create 0x021566E0 under node
/// +0xC at (−planet x, −planet y): how that node's position reaches the affine BG3 is not traced for this
/// parent); JGalaxyMenu (FUN_02156280, the Y button); touching the scroll arrows (their ALCollision box (−0x14, 0)–
/// (0x14, 0x7F), jus_Class_0215bde0, overlaps the list; what the arrow widget does with a touch, vfunc 0x134
/// 0x021B8ED4, is not traced, so the port gives such touches to the list); whether the touch dispatcher skips a
/// disabled widget (FUN_021B6FE4 / FUN_021B6244 do not test flag 8; the dispatcher above them is not found), so the
/// port does not dispatch touches to the disabled Y button; the 2-frame press lock DAT_021D5160 of a press without
/// +0xB1 (only the list's A press, after which the scene leaves). The layering of the list text against BG0 and of
/// OBJ against the BG layers is not traced: BGs are drawn back to front, then the row text, then the widgets by
/// DrawPrio; on the top screen the name texts (main BG1, BG priority 0 from JGalaxyBattle_Create's vfunc 0x10(0))
/// are ordered with the sprites by DrawPrio. The row text's palette is 6: the list create 0x0215001C calls vfunc
/// 0xA8(6) on the list's text object (list widget +0x160 → FUN_0214D498 → +4 → +0x64). The root slide follows the
/// motion's keys; the one-frame phase of the motion clock against the widget update and of jus_TagDLST's wake-up
/// against the controller step are not traced.
/// </summary>
public sealed class JGalaxyMissionList
{
    public sealed record Entry(int Mission, int Cleared, int Total, string Name);

    public const int ListX = 0x18, ListY = 0x34, ListWidth = 0xE2, ListHeight = 0x60, RowHeight = 0x18, Margin = 1;
    public const int VisibleRows = ListHeight / RowHeight;

    private sealed record Glyph(int Motion, int OffsetX);

    private readonly JusGame _game;
    private readonly ResourceManager _res;
    private readonly AlarArchive _battleArchive;
    private readonly JGalaxyRules _rules;
    private readonly AlftFont _font;
    private readonly List<Entry> _entries = [];
    private readonly List<int> _slots = [];                 // stage mission slot of each entry (its marker)
    private readonly List<byte[]> _rowText = [];

    // bottom (sub engine)
    private readonly Stage _bottom = new();
    private readonly Widget _root = new(), _header = new();
    private readonly TileBackground _sel00, _sel01, _stars;
    private readonly (DstxBank Bank, AlmtMotionSet Motions) _obj;
    private readonly Dictionary<int, SpriteActor> _glyphActors = [];
    private readonly TextCanvas _row;
    private readonly Tween _slide;
    private int _starFrame;
    // top (main engine)
    private readonly Stage _top = new();
    private readonly Widget _topRoot = new(), _bob = new();
    private readonly SpriteWidget?[] _markers;
    private readonly PaletteAnimation _markerAnim;
    private readonly List<PaletteAnimation> _planetAnims = [];
    private readonly SpriteWidget[] _headerObjs = new SpriteWidget[8];
    // the list widget's own nodes: focus decoration, scroll arrows (children of the list node)
    private readonly Widget _listNode = new(), _focus = new(), _arrows = new();
    private readonly PaletteAnimation _focusGlow;
    private bool _arrowsCreated;
    // B / Y buttons under node +0x14
    private readonly Widget _buttonGroup = new();
    private readonly List<(SpriteWidget W, int Key)> _buttons = [];
    private readonly PadRepeat _pad = new();
    private uint _repeat;
    private bool _repeatSampled;
    private bool _locked = true;                            // container +0x10 +0xA8 (JGalaxyBattle_Create)
    private bool _listFocused;                              // list +0x90 bits 1 and 2
    private bool _back;                                     // FUN_02150910 ran
    // top: names, plate and their delayed slides (jus_TagDLST → jus_TagIPMV)
    private readonly List<(int Sleep, Widget Target, Tween Tween)> _sleeping = [];

    public JGalaxyMissionList(JusGame game, ResourceManager res, JGalaxyRules rules, AlftFont font)
    {
        _game = game;_res=res;
        _rules = rules;
        _font = font;
        var d = rules.Data;
        var tables = rules.Tables ?? throw new InvalidOperationException("JGalaxyMissionList needs JGalaxyRules with JGalaxyTables");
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
            var name = RecordName(src, mr[8]);
            _entries.Add(new Entry(m, cleared, n, ShiftJis.Decode(name)));
            _slots.Add(i);
            // 0x0215001C: the row text
            var text = new List<byte>();
            if (n == cleared) text.AddRange([0xF1, 0x80]);
            text.AddRange([0xF1, 0x90, (byte)((cleared + 0xF080) >> 8), (byte)(cleared + 0xF080),
                           (byte)((n + 0xF090) >> 8), (byte)(n + 0xF090)]);
            text.AddRange(name);
            _rowText.Add([.. text]);
        }

        // ---- bottom ----
        _bottom.Add(_root);
        _root.X = 0x100000;                                                           // 0x0214EDD4: paused at x = 256
        _slide = new Tween(LinearInterpolator.Linear, [0x100000, 0], [0, 0], 8, Tween.FlagWrap, false,
            v => { _root.X = v[0]; _topRoot.X = v[0]; });
        _bottom.Add(_header);                                                         // +8 (DrawPrio 0x4C)
        _sel01 = Picture(res, "jgalaxy/ba_m_sel01");                                  // BG0
        _sel00 = Picture(res, "jgalaxy/ba_m_sel00");                                  // BG2
        var stars = tables.Backgrounds[rules.Galaxy].Bg2;                             // BG3, 0x0215C570[galaxy]
        _stars = Picture(res, stars);
        // FUN_0214F1BC: rows 3·count..31 → palette 8
        for (int y = _entries.Count * 3; y < 0x20 && y < _sel00.Map.Height; y++)
            for (int x = 0; x < 0x20 && x < _sel00.Map.Width; x++)
            {
                ref ushort e = ref _sel00.Map.Entries[y * _sel00.Map.Width + x];
                e = (ushort)((e & 0x0FFF) | 8 << 12);
            }
        _obj = Bank(res, 0x12000);
        for (int i = 0; i < 8; i++)                                                   // FUN_0214F264
        {
            _headerObjs[i] = Sprite(_header, _obj, 0x12000, Header[i].X, Header[i].Y, 0x4D);
        }
        _headerObjs[0].DrawPrio = 0x4E << 12;
        _headerObjs[7].SetMotion(0x12014);
        var (c, t) = JGalaxyCountHeader.StageCounts(rules, rules.Stage);              // FUN_0214DB0C
        JGalaxyCountHeader.Digits((sbyte)c, _headerObjs[1], _headerObjs[2], _headerObjs[3], 0x12001);
        JGalaxyCountHeader.Digits(t, _headerObjs[4], _headerObjs[5], _headerObjs[6], 0x12001);
        _headerObjs[7].X = 0x9E << 12;
        _headerObjs[7].Visible = t == c;
        Sprite(_root, _obj, 0x1200B, 0xEE, 0x30, 0x4F);                               // 0x0215BF24
        // FUN_0214FA1C: the inline glyphs
        for (int i = 0; i < 10; i++)
        {
            font.RegisterInlineGlyph(0xF080 + i, new Glyph(0x12001 + i, 0xCE), 0, -12, 0, 8);
            font.RegisterInlineGlyph(0xF090 + i, new Glyph(0x12001 + i, 0xDC), 0, -12, 0, 8);
        }
        font.RegisterInlineGlyph(0xF190, new Glyph(0x1200C, 0xD5), 0, -12, 0, 8);
        font.RegisterInlineGlyph(0xF180, new Glyph(0x12014, -8), 0, -8, 0, 8);
        _row = new TextCanvas(font, ListWidth, RowHeight) { PaletteIndex = 6 };         // 0x0215001C: text vfunc 0xA8(6)
        _bottom.Add(new CustomWidget((_, scr) => DrawRowGlyphs(scr)) { DrawPrio = 0x50 << 12 });   // FUN_0214FA1C priority

        // 0x0215001C: the list node (FUN_0214D4C0 (0x18, 0x34), linked to the root by FUN_0214D678)
        _root.Add(_listNode);
        _listNode.SetPixelPosition(ListX, ListY);
        // focus decoration: FUN_021506E4 (sprite 0x12013 at (0x70, 8), priority 0x60; node DrawPrio 0x60)
        _listNode.Add(_focus);
        _focus.DrawPrio = 0x60 << 12;
        _focus.Visible = false;                                                       // list +0x90 = 0 until FUN_0214ED0C
        Sprite(_focus, _obj, 0x12013, 0x70, 8, 0x60);
        _focusGlow = new PaletteAnimation(_obj.Bank.Texture, 0x31, 6, 5)              // 0x0215001C: work +0x78
            { P16 = 0x8DF, P18 = 0, P1A = 0x1E, Dir1B = 1, Flags1C = 1 };
        // scroll arrows: FUN_021507B0 (created on the list's first update, FUN_021B6110)
        _listNode.Add(_arrows);
        _arrows.SetPixelPosition(0x74, -0x14);
        _arrows.DrawPrio = 0xC8 << 12;
        _arrows.Visible = false;
        Sprite(_arrows, _obj, 0x1200E, 0, 8, 0x61);
        Sprite(_arrows, _obj, 0x12010, 0, 0x77, 0x61);

        // B / Y buttons: FUN_0214DA4C with the records 0x0215C1D8 under +0x14 (DrawPrio 0x4C, not under the root)
        _bottom.Add(_buttonGroup);
        _buttonGroup.DrawPrio = 0x4C << 12;
        BuildButtons(res, tables);

        // ---- top ----
        _top.Add(_topRoot);
        _topRoot.X = 0x100000;
        _top.Add(_bob);                                                               // linked to +8 at (0, 0)
        _bob.SetPixelPosition(Vec0215BF00.X, Vec0215BF00.Y);
        _bob.Attach(Tween.Position(_bob, Vec0215BF00.X << 12, (Vec0215BF00.Y << 12) + 0xA000, 0xB4, 0, true));
        int code = stage[0x2D];
        string stem = StageStem(game, tables, code);                                   // FUN_0214E008
        _battleArchive=res.Mount($"jgalaxy/{stem}_battle.aar");                                      // FUN_0214EF80
        var planet = (new DstxBank(res.Read(0x20000, (byte)'@'), id => res.Read(id, (byte)'B')),
                      new AlmtMotionSet(res.Read(0x20000, (byte)'A')));
        int add = CountsCleared(rules, rules.Stage) ? 0 : 6;                          // FUN_0214DF2C
        var first = Sprite(_bob, planet, 0x20000 + add, 0, 0, 0xA1);
        for (int i = 1, prio = 0xA1; i < 6; i++)
        {
            prio--;
            var layer = Sprite(_bob, planet, 0x20000, 0, 0, prio);
            if (!layer.Actor.HasMotion(0x20000 + i + add)) { layer.Visible = false; break; }   // FUN_02023894 = 0
            layer.SetMotion(0x20000 + i + add);
        }
        if (tables.BattlePaletteCodes.Contains(code))                                 // 0x0215AFE8
            _planetAnims.AddRange(PaletteAnimation.Load(first.Actor.Bank.Texture, res.Read($"jgalaxy/{stem}_battle.bin")));
        var map = Bank(res, 0x10000);
        _markers = new SpriteWidget?[count];
        for (int i = 0; i < count; i++)
        {
            var mr = d.Missions[stage[0x31 + i]].Raw;
            var w = Sprite(_bob, map, (mr[0xC] & 4) == 0 ? 0x10005 : 0x10006,
                           BitConverter.ToInt16(mr, 0), BitConverter.ToInt16(mr, 2), 99);
            _markers[i] = w;
            if (!_slots.Contains(i)) w.Visible = false;                                 // 0x0215001C: locked
        }
        _markerAnim = new PaletteAnimation(map.Bank.Texture, 0x1A, 6, 3) { P16 = 0x7FFF, P18 = 0xF, Dir19 = 1 };
        Sprite(_topRoot, map, 0x10003, 0x80, 0, 0x60);                                // 0x0215BED0
        var ico = Bank(res, 0xA01000);
        Sprite(_topRoot, ico, JGalaxyCountHeader.IconMotion(stage), 0xE, 0x11, 0x21);  // 0x0215BEDC
        BuildNames(map, stage);

        int index = Math.Max(0, _entries.FindIndex(e => e.Mission == rules.Mission));
        SetScroll(index);                                                             // vfunc 0x1A0(item, 0)
        SetCursor(index);                                                             // vfunc 0x198(item)
        CursorChanged();                                                              // FUN_02150970(list, 0)
    }

    /// <summary>The 0x2C-byte name at the start of a jgalaxy.bin record, up to its terminator.</summary>
    private static byte[] RecordString(byte[] raw)
    {
        int e = Array.IndexOf(raw, (byte)0, 0, Math.Min(0x2C, raw.Length));
        return raw.AsSpan(0, e < 0 ? Math.Min(0x2C, raw.Length) : e).ToArray();
    }

    /// <summary>FUN_0214FD34 (the texts) and the plate part of FUN_0214F264.</summary>
    private void BuildNames((DstxBank Bank, AlmtMotionSet Motions) map, byte[] stage)
    {
        var planetName = RecordString(_rules.Data.Planets[stage[0x2C]].Raw);           // work +0x34 + stage +0x2C·0x48
        int len = planetName.Length >> 1;                                             // FUN_02074294
        // the plate 0x10002: 0x0215BEF4 = (0x170, 0xA8), x − 12·max(6, L), motion stopped (vfunc 0x70)
        var plate = Sprite(_topRoot, map, 0x10002, 0x170 - Math.Max(6, len) * 0xC, 0xA8, 0x62);
        plate.Actor.FixedCell = plate.Actor.Cell;
        Slide(plate);
        // the text layer +0x68 (FUN_0203687C(0x20, 0x20) on main BG1, linked to the root)
        var layer = _topRoot.Add(new Widget());
        // the stage name: palette 2, 0x0215BF0C = (0x18, 0xA), DrawPrio 0x20
        var stageText = new TextCanvas(_font, 0x100, 0x20) { PaletteIndex = 2 };
        stageText.Print(RecordString(stage));
        var t1 = layer.Add(new TextWidget(stageText) { DrawPrio = 0x20 << 12 });
        t1.SetPixelPosition(0x18, 0xA);
        // the planet name: palette 0, DrawPrio 0x61, 0x0215BF18 = (0xFC, 0xA1) minus the length-dependent offset
        var planetText = new TextCanvas(_font, 0x100, 0x20) { PaletteIndex = 0 };
        planetText.Print(planetName);
        var t2 = layer.Add(new TextWidget(planetText) { DrawPrio = 0x61 << 12 });
        t2.SetPixelPosition(0xFC - (len < 7 ? 0x48 - (6 - len) * 6 : len * 0xC), 0xA1);
        Slide(t2);
        PlanetNameText = t2;
        Plate = plate;
    }

    /// <summary>jus_TagIPMV(binding "Position", 'LI', (x + 0x100, y, 0), 8, 0, 1) (from the current position, flags
    /// 0xB) behind jus_TagDLST(…, 0x78, 0) (0x02014150: the IPMV sleeps until 0x78 frames have passed).</summary>
    private void Slide(Widget w)
        => _sleeping.Add((0x78, w, Tween.Position(w, w.X + 0x100000, w.Y, 8, 0xB, false)));

    /// <summary>FUN_0214DA4C for the two records 0x0215C1D8 (B, Y).</summary>
    private void BuildButtons(ResourceManager res, JGalaxyTables tables)
    {
        if (tables.MissionButtons.Length < 2)
            throw new InvalidDataException("jus/arm9tables.json has no J Galaxy mission buttons: re-run `jus extract`");
        // positions and boxes: the static initializer 0x0215B688; keys: func_0x021B77A8 in 0x0215001C
        (int X, int Y, int Key, Action Handler)[] layout = [(0x100, 0xC0, 0x20, OnB), (0xCE, 0xC0, 0x80, OnY)];
        for (int i = 0; i < 2; i++)
        {
            var r = tables.MissionButtons[i];
            int idle = r[0], pressed = r[1], disabled = r[2], bank = r[3];
            var w = new SpriteWidget(new DstxBank(res.Read(bank, (byte)'@')), new AlmtMotionSet(res.Read(bank, (byte)'A')), idle)
            {
                DrawPrio = 0x4C << 12,
                TouchBox = (-0x30, -0x10, -1, -1),                                   // (−0x30, −0x10)–(0, 0), x1/y1 exclusive
            };
            w.SetPixelPosition(layout[i].X, layout[i].Y);
            w.State.LockAllOnPress = true;                                            // +0xB1 = 1
            w.State.SetIdleMotion(idle);                                              // FUN_021B3F78
            w.State.SetPressedMotion(pressed);                                        // FUN_021B3FC4
            w.State.SetStateMotion(3, idle);                                          // FUN_021B3FB0
            w.State.SetStateMotion(8, disabled);                                      // FUN_021B400C
            w.State.SetStateMotion(10, disabled);
            var handler = layout[i].Handler;
            w.State.OnEnd(4, handler);                                                // FUN_021B6760(…, 4, …)
            _buttonGroup.Add(w);
            if (i == 0) w.State.SetState(w, 1);                                       // AddChild 0x021B7A58: first child
            _buttons.Add((w, layout[i].Key));
        }
        if ((_game.Globals.Save.ProgressFlags & 0x10) == 0)                           // DAT_020B0B90 & 0x10
        {
            var y = _buttons[1].W;
            y.State.SetState(y, 8);                                                   // vfunc 0x148(8), motion 0x510013
        }
    }

    /// <summary>FUN_02150910: unlock (FUN_021B65CC), SE 0x78/1, mode 1.</summary>
    private void OnB()
    {
        AlWidgetState.InputLockAll = false;
        _game.Platform.Sound.PlayEffect(0x78, 1);
        _back = true;
    }

    /// <summary>FUN_0215093C: unlock (FUN_021B65CC), then lock +0x14 and the list and open JGalaxyMenu
    /// (FUN_02156280) — the menu is not translated, so only the unlock runs.</summary>
    private void OnY()
    {
        AlWidgetState.InputLockAll = false;
        _game.Platform.Log("JGalaxyMissionList: Y → JGalaxyMenu (FUN_02156280) is not translated");
    }

    /// <summary>0x0215CBA4 as written by FUN_0215B0A0 (see <see cref="JGalaxyCountHeader"/>).</summary>
    private static readonly (int X, int Y)[] Header =
        [(0x80, 0), (0xD4, 0xB), (0xDC, 0xB), (0xD8, 0xB), (0xEC, 0xB), (0xF4, 0xB), (0xF0, 0xB), (0x87, 7)];

    /// <summary>0x0215BF00 as written by the static initializer FUN_0215B2A8.</summary>
    private static readonly (int X, int Y) Vec0215BF00 = (0x80, 0x6C);

    private static TileBackground Picture(ResourceManager res, string name)                 // FUN_02156D08
        => new(DsigImage.Load(res, name + ".dig"), AltmMap.Load(res, name + ".atm"));

    private static (DstxBank Bank, AlmtMotionSet Motions) Bank(ResourceManager res, int id)
        => (new DstxBank(res.Read(id, (byte)'@')), new AlmtMotionSet(res.Read(id, (byte)'A')));

    /// <summary>FUN_0214D53C(motion, bank, display, parent, prio).</summary>
    private static SpriteWidget Sprite(Widget parent, (DstxBank B, AlmtMotionSet M) bank, int motion, int x, int y, int prio)
    {
        var w = parent.Add(new SpriteWidget(bank.B, bank.M, motion));
        w.SetPixelPosition(x, y);                                                     // FUN_0214F960 / FUN_0214D4C0
        w.DrawPrio = prio << 12;
        return w;
    }

    /// <summary>FUN_0214E008: the file stem of a stage code (the series codes arm9 0x0209E840 below 0x2B, else
    /// ov02 0x0215BD9C[code − 0x2B]).</summary>
    private static string StageStem(JusGame game, JGalaxyTables tables, int code)
    {
        string? s = code < 0x2B
            ? (game.Tables is { } t && code < t.SeriesCodes.Length ? t.SeriesCodes[code] : null)
            : code - 0x2B < tables.StageCodesHigh.Length ? tables.StageCodesHigh[code - 0x2B] : null;
        return s ?? throw new InvalidDataException($"stage code 0x{code:X} has no file stem (re-run `jus extract`)");
    }

    /// <summary>FUN_0214DF2C: 1 for a warp stage (+0x2F ≠ −1) or when every mission has save +0x3DCC bit 0.</summary>
    private static bool CountsCleared(JGalaxyRules rules, int stage)
    {
        var st = rules.Data.Stages[stage].Raw;
        if ((sbyte)st[0x2F] != -1) return true;
        for (int i = 0; i < st[0x30]; i++)
            if (!rules.Save.MissionCleared(st[0x31 + i])) return false;
        return true;
    }

    /// <summary>MissionData record <paramref name="index"/> (0xA4 bytes after the u32 count): its first string.</summary>
    private static byte[] RecordName(byte[] src, int index)
    {
        int o = 4 + index * 0xA4;
        if (o + 0xA4 > src.Length) throw new InvalidDataException($"MissionData record {index} out of range");
        int e = Array.IndexOf(src, (byte)0, o, 0xA4);
        return src.AsSpan(o, (e < 0 ? o + 0xA4 : e) - o).ToArray();
    }

    public void Dispose()=>_res.Unmount(_battleArchive);

    public IReadOnlyList<Entry> Entries => _entries;
    /// <summary>The list cursor (vfunc 0x194).</summary>
    public int Selected { get; private set; }
    /// <summary>The list scroll in pixels.</summary>
    public int Scroll { get; private set; }
    private int ScrollRow => Scroll / RowHeight;
    /// <summary>The root node's x (20.12): 256 until <see cref="StartSlideIn"/>, then 0 after 8 frames.</summary>
    public int RootX => _root.X;
    /// <summary>The top-screen mission markers by stage slot (for tests).</summary>
    public IReadOnlyList<SpriteWidget?> Markers => _markers;
    /// <summary>The bottom header sprites [0..7] (for tests).</summary>
    public IReadOnlyList<SpriteWidget> HeaderSprites => _headerObjs;
    /// <summary>The focus decoration node (FUN_021506E4 / FUN_0215074C).</summary>
    public Widget Focus => _focus;
    /// <summary>The scroll arrow node (FUN_021507B0).</summary>
    public Widget Arrows => _arrows;
    /// <summary>The B (0) and Y (1) buttons.</summary>
    public IReadOnlyList<SpriteWidget> Buttons => [.. _buttons.Select(b => b.W)];
    /// <summary>The planet name text (FUN_0214FD34) and the plate 0x10002 (FUN_0214F264).</summary>
    public Widget PlanetNameText { get; private set; } = null!;
    public SpriteWidget Plate { get; private set; } = null!;

    /// <summary>FUN_0214ED0C: unlock and focus the container +0x10, show the focus decoration, focus the list, play
    /// the root's "Position" motion.</summary>
    public void StartSlideIn()
    {
        _locked = false;                                                              // func_0x021B65E0(+0x10)
        _focus.Visible = true;                                                        // vfunc 0xD8(1); +0x90 ≠ 0 (0x021B8B78)
        _listFocused = true;                                                          // func_0x021B6214(list, 1)
        _root.Attach(_slide);
    }

    /// <summary>True once (and cleared) when the B button's handler FUN_02150910 has run: the scene goes to mode 1.</summary>
    public bool TakeBack()
    {
        bool b = _back;
        _back = false;
        return b;
    }

    private bool Blocked => _locked || AlWidgetState.InputLockAll;                    // FUN_021B712C

    /// <summary>The pad repeat bits of this frame (FUN_02028F98, sampled once per frame).</summary>
    private uint Repeat()
    {
        if (!_repeatSampled) { _repeat = _pad.Update((uint)_game.Platform.Input.Held); _repeatSampled = true; }
        return _repeat;
    }

    private void KeySound() => _game.Platform.Sound.PlayEffect(0x78, 3);              // FUN_021B7714 → FUN_0214D524(0x30078)

    /// <summary>One frame of input. Returns +1 when a mission was chosen (0x02150A3C), 0 otherwise; B goes through
    /// the button (see <see cref="TakeBack"/>).</summary>
    public int HandleInput()
    {
        var input = _game.Platform.Input;
        uint trg = (uint)input.Trigger, trgOrRepeat = trg | Repeat();
        if (Blocked) return 0;
        // the buttons' shortcut keys (update 0x021B54C4: key trigger, not disabled, +0xA8 clear; +0xAA → vfunc 0x15C)
        foreach (var (w, key) in _buttons)
        {
            if (((uint)key & trg) != (uint)key || (w.State.Flags & 8) != 0) continue;
            PressButton(w);
            if (Blocked) return 0;
        }
        if (input.TouchEdge())
        {
            foreach (var (w, _) in _buttons)
            {
                if (!w.Contains(input.TouchX, input.TouchY) || (w.State.Flags & 8) != 0) continue;
                // FUN_021B6FE4 (+0xAC = 1, +0xAA = 1, +0xAB = 1): FUN_021B7714(0x20000) has no sound registered;
                // the button takes the focus (its container +0x14 too, so the list loses flag 1), then the press
                w.State.SetState(w, 1);
                _listFocused = false;
                PressButton(w);
                return 0;
            }
            int r = ListTouch(input.TouchX, input.TouchY);                             // vfunc 0x134 = FUN_021ADD64
            if (r != 0) return r;
        }
        if (Blocked || !_listFocused) return 0;
        int n = _entries.Count;
        // FUN_021AD1A4, 0x80000000: A presses the list (B: see the class summary)
        if ((trg & (uint)PadButtons.A) != 0) return Press();
        if (n == 0) return 0;
        // 0x80000002
        if ((trgOrRepeat & (uint)PadButtons.Down) != 0)
        {
            if (Selected < n - 1) { KeySound(); SetCursor(Selected + 1); }
            else { KeySound(); SetCursor(0); }                                        // +0x140 wrap
        }
        if ((trgOrRepeat & (uint)PadButtons.Up) != 0)
        {
            if (Selected < 1) { KeySound(); SetCursor(n - 1); }
            else { KeySound(); SetCursor(Selected - 1); }
        }
        if ((trgOrRepeat & (uint)PadButtons.Right) != 0 && Page(1)) KeySound();       // +0x141: vfunc 0x1A4
        if ((trgOrRepeat & (uint)PadButtons.Left) != 0 && Page(-1)) KeySound();
        return 0;
    }

    /// <summary>vfunc 0x15C = FUN_021B6244 on a button: state 4 (+0xB1 locks all input), the pressed motion.</summary>
    private static void PressButton(SpriteWidget w)
    {
        if ((w.State.Flags & 0x24) != 0) return;
        w.State.SetState(w, 4);
    }

    /// <summary>FUN_021ADD64 (+0xA5 = 0: touch-down; +0xAA = 0, +0xAB = 1).</summary>
    private int ListTouch(int x, int y)
    {
        var (lx, ly) = _listNode.WorldPosition;
        int dx = x - (lx >> 12), dy = y - (ly >> 12);
        if (dx < 0 || dx >= ListWidth || dy < 0 || dy >= ListHeight) return 0;       // ALCollisionImp::vfunc_22
        int row = ScrollRow + dy / RowHeight;
        if (row < 0 || row >= _entries.Count) return 0;
        if (row == Selected && _listFocused)
        {
            SetCursor(row);
            return Press();
        }
        KeySound();                                                                   // FUN_021B7714(0x10000)
        _listFocused = true;                                                          // FUN_021B6214(list, 1)
        SetCursor(row);
        return 0;
    }

    /// <summary>vfunc 0x15C → state 4 → 0x02150A3C (a press by A or touch: +0xBC is not the second mask).</summary>
    private int Press()
    {
        if (_entries.Count == 0) return 0;
        _game.Platform.Sound.PlayEffect(0x78, 0);
        _rules.Mission = _entries[Selected].Mission;
        _locked = true;                                                               // func_0x021B65D8(+0x10)
        return 1;
    }

    // ---- the list widget: FUN_021ACD04 / FUN_021AD7C8 / FUN_021ADB60, as in KomaList ----

    private void SetCursor(int index)
    {
        if (index == Selected) return;
        Selected = index;
        int scroll = Scroll * 0x1000, h = ListHeight, rh = RowHeight;
        while (h != 0)
        {
            int below = (Selected + Margin) * rh * 0x1000 - scroll;
            if (!(h * 0x1000 <= below)) break;                                        // FUN_021ACE7C
            if ((uint)(rh * _entries.Count - h) < (uint)((scroll >> 12) + rh)) break;
            scroll += rh * 0x1000;
        }
        while (rh * (Selected - Margin) * 0x1000 - scroll < 0 && scroll - rh * 0x1000 >= 0)
            scroll -= rh * 0x1000;
        Scroll = scroll >> 12;
        CursorChanged();                                                              // +0x14C = FUN_02150970
        PlaceFocus();                                                                 // vfunc 0x168
    }

    private void SetScroll(int row)
    {
        if (row < 0 || _entries.Count < VisibleRows) row = 0;
        else if (_entries.Count - VisibleRows < row) row = _entries.Count - VisibleRows;
        int scroll = row * RowHeight;
        if (scroll == Scroll) return;
        Scroll = scroll;
        if (Selected < row + Margin) SetCursor(row + Margin);
        else if (row - Margin + VisibleRows - 1 < Selected) SetCursor(row - Margin + VisibleRows - 1);
        else PlaceFocus();                                                            // vfunc 0x168
    }

    /// <summary>vfunc 0x1A4 = FUN_021ADB60 (+0x140 wrap = 1, +0x144 = 0).</summary>
    private bool Page(int dir)
    {
        int count = _entries.Count, vis = VisibleRows;
        int i1, i2;
        if (dir < 1)
        {
            i1 = Selected - vis;
            i2 = ScrollRow - vis;
            if (i1 < 0)
            {
                if (Selected == 0) { i1 = count - 1; i2 = count - vis; }
                else { i1 = 0; i2 = 0; }
            }
        }
        else
        {
            i1 = Selected + vis;
            i2 = ScrollRow + vis;
            if (count < i1)
            {
                if (count - 1 == Selected) { i1 = 0; i2 = 0; }
                else { i2 = count - vis; i1 = count - 1; }
            }
        }
        i1 = Math.Min(i1, count - 1) < 0 ? 0 : count - 1 <= i1 ? count - 1 : i1;
        i2 = Math.Min(i2, count - vis) < 0 ? 0 : count - vis <= i2 ? count - vis : i2;
        if (i1 == Selected) return false;
        SetScroll(i2);
        SetCursor(i1);
        return true;
    }

    /// <summary>vfunc 0x168 = FUN_021AD6E0 → decoration vfunc 0x13C (0x021B89F8) → FUN_0215074C: the decoration node
    /// at (+0x90 = 0, cursor·0x18 − scroll) in the list.</summary>
    private void PlaceFocus() => _focus.SetPixelPosition(0, Selected * RowHeight - Scroll);

    /// <summary>FUN_02150970: marker motions (+2 on the selected item's marker), then FUN_0206AF1C on the marker
    /// palette animation.</summary>
    private void CursorChanged()
    {
        if (_markers is null) return;                                                 // SetCursor during construction
        var stage = _rules.Data.Stages[_rules.Stage].Raw;
        int sel = Selected < _slots.Count ? _slots[Selected] : -1;
        for (int i = 0; i < _markers.Length; i++)
        {
            var w = _markers[i];
            if (w is null) continue;
            int m = (_rules.Data.Missions[stage[0x31 + i]].Raw[0xC] & 4) != 0 ? 0x10006 : 0x10005;
            w.SetMotion(i == sel ? m + 2 : m);
        }
        _markerAnim?.Reset();
    }

    public void Update()
    {
        Repeat();
        _repeatSampled = false;
        if (!_arrowsCreated)                                                          // FUN_021B80F4: FUN_021B6110, FUN_021B619C
        {
            _arrowsCreated = true;
            _arrows.Visible = VisibleRows < _entries.Count;                           // vfunc 0x178 = 0x021AD944 (+0x143 = 1)
        }
        for (int i = _sleeping.Count - 1; i >= 0; i--)                                // jus_TagDLST (DLSE 0x020140E0)
        {
            var (sleep, target, tween) = _sleeping[i];
            if (--sleep > 0) { _sleeping[i] = (sleep, target, tween); continue; }
            target.Attach(tween);
            _sleeping.RemoveAt(i);
        }
        _bottom.Update();
        _top.Update();
        _starFrame = (_starFrame + 1) % 0x400;
        _markerAnim.Update();
        _focusGlow.Update();
        foreach (var a in _planetAnims) a.Update();
    }

    /// <summary>The row glyph sprites (FUN_0214FA1C's inline glyphs, priority 0x50) of the visible rows.</summary>
    private void DrawRowGlyphs(IScreen screen)
    {
        int rx = _root.X >> 12;
        int first = ScrollRow;
        for (int r = 0; r < VisibleRows && first + r < _entries.Count; r++)
        {
            int x = ListX + rx, y = ListY + r * RowHeight;
            _row.Clear();
            _row.Print(_rowText[first + r]);
            foreach (var g in _row.Inline)
            {
                if (g.Node is not Glyph node) continue;
                if (!_glyphActors.TryGetValue(node.Motion, out var a))
                    _glyphActors[node.Motion] = a = new SpriteActor(_obj.Bank, _obj.Motions, node.Motion);
                a.X = x + g.X + node.OffsetX;
                a.Y = y + g.Y;
                a.Draw(screen);
            }
        }
    }

    /// <summary>The bottom screen (sub engine).</summary>
    public void Draw(IScreen screen)
    {
        screen.Clear(0xFF000000);
        int rx = _root.X >> 12;
        // BG3: the star field, (256, −256)·frame / 0x400 (wrap), as in the planet view
        int sx = LinearInterpolator.Integer(0, 256, _starFrame, 0, 0x400);
        int sy = LinearInterpolator.Integer(0, -256, _starFrame, 0, 0x400);
        for (int oy = -256; oy <= 256; oy += 256)
            for (int ox = -256; ox <= 256; ox += 256)
                _stars.DrawAt(screen, ox + (sx & 255), oy + (sy & 255));
        _sel00.DrawAt(screen, rx, 0x30, 0x30, 0x98);                                  // BG2 inside window 0
        _sel01.DrawAt(screen, rx, 0);                                                 // BG0
        // the list rows' text
        int first = ScrollRow;
        for (int r = 0; r < VisibleRows && first + r < _entries.Count; r++)
        {
            int x = ListX + rx, y = ListY + r * RowHeight;
            _row.Clear();
            _row.Print(_rowText[first + r]);
            _row.DrawClipped(screen, x, y, 0, 0x30, 255, 0x98);
        }
        _bottom.Draw(screen);
    }

    /// <summary>The top screen (main engine).</summary>
    public void DrawTop(IScreen screen)
    {
        screen.Clear(0xFF000000);
        _top.Draw(screen);
    }
}

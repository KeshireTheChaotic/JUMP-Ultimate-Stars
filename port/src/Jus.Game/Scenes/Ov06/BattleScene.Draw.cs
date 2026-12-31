using Jus.Game.Assets;
using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

/// <summary>
/// The top screen's composition (<see cref="BattleTopCompositor"/>): the stage BG layers by their priorities, the
/// characters as 2D OBJ, and one 3D layer holding every widget of display 0x0203B404 in draw-list order.
///
/// <list type="bullet">
/// <item>Characters (OBJ): the current koma's CharaData SP01 node, DrawPrio 0xA2000 (FUN_0215F578 with the entry's
/// +0x14 = 0xA2 from FUN_0215F3E0) → OBJ priority 2. Draw-list sequence: inserted at creation in player order
/// (Battle_CharaCreate per player), re-inserted when shown again (FUN_0215F3C0 / FUN_0215F364 → vfunc 0xD8(1) →
/// FUN_02014AE0, e.g. the invincibility blink of FUN_0215A978) and when the koma switch shows the new koma's node.</item>
/// <item>Moving floors (OBJ): <see cref="BattleMapFloorSprites"/>, DrawPrio 0xA3000, behind the characters.</item>
/// <item>3D layer: the HUD window and markers (Battle_WindowCreate 0x02153F68 / Battle_MarkerCreate 0x02167F20 on
/// display 0x0203B404, DrawPrio 0x48 / 0x49 / 0x4C), the tutorial's top stage (Battle_TutorialCreate 0x02150FA0), the
/// effects (<see cref="BattleEffects"/>), shots (0x8A000) and gimmick objects (0x89000). Items 0x4E000 / boxes 0x4F000 and
/// grips 0xA3000 come from FUN_02085AAC's last argument (BattleMapItemInit 0x021652D8, FUN_021657D4, BattleMapGripInit
/// 0x02166EC8). Other nodes with no traced DrawPrio (<see cref="IBattleObjNode.DrawPrio"/> null) are drawn first,
/// behind the ordered drawables (a port placement).</item>
/// <item>Support objects (OBJ): FUN_0215F3E0 gives a support deck entry +0x14 = 0xA1 (battle koma 0xA2), which
/// FUN_0215F578 sets as the CharaData node's DrawPrio (0xA1000 → OBJ priority 2, in front of the characters), and the
/// support object uses that CharaData node (FUN_021690CC → FUN_020839C0(obj, CharaData +8)). Both kinds are created on
/// the display Battle_CharaCreate passes (0x0203B3E4 +0x88), and the DSTX create 0x020433EC takes the sprite class from
/// that display, so supports are OBJ like the characters. No support display set has an SP01 DrawPrio track.</item>
/// </list>
/// Stage priority bands (FUN_02085314) feed the compositor by scanline.
/// Not applied: the SP01 Alpha tracks (a few support display sets, 8 character motions): the OBJ draw
/// jus_TagSPD2::vfunc_07 0x0203F5C8, which draws the characters and supports, reads no colour alpha.
/// </summary>
public sealed partial class BattleScene
{
    private readonly BattleTopCompositor _compositor = new();
    private readonly Dictionary<Fighter, (Widget Order, Ov06CharaSprite Sprite, bool Shown)> _fighterOrder = [];
    private readonly Dictionary<IBattleObjNode, (Widget Order, bool Shown)> _objectOrder = [];

    /// <summary>The CharaData SP01 DrawPrio of a battle koma (FUN_0215F3E0: entry +0x14 = 0xA2).</summary>
    public const int CharaDrawPrio = 0xA2 << 12;
    /// <summary>The CharaData SP01 DrawPrio of a support koma (FUN_0215F3E0: entry +0x14 = 0xA1).</summary>
    public const int SupportDrawPrio = 0xA1 << 12;

    private void DrawTop(IScreen top)
    {
        PrepareHud();
        _wallSprites?.Sync();                                                       // FUN_02167E10's blocks into BG1 (BattleMapWallSprites.cs)
        if (_party is not null)
        {
            DrawShared(top, _party);
            return;
        }
        SideTiles = null;
        DrawWorld(top);
    }

    private void DrawWorld(IScreen top)
    {
        var layers = new List<BattleTopCompositor.BgLayer>();
        foreach (var (bg, x, y, prio, index) in _layers)
        {
            var (sx, sy) = ToScreen(x, y);
            var anims = _layerAnims?.Layer(index - 1);
            var band = anims?.LastOrDefault(a => a.Record.Kind == 4);
            // Continue the parallax scenery into the side views, but stop the
            // foreground at the outer walls so adjacent comic panels stay hidden.
            int first = 0, last = IScreen.Width;
            if (index == 1 && SideTiles is not null && _arena is { } arena && _tileOrigin is { } tile)
            {
                first = Math.Clamp(arena.Left - tile.X, 0, IScreen.Width);
                last = Math.Clamp(arena.Left + arena.Width - tile.X, 0, IScreen.Width);
            }
            layers.Add(new(index, band?.Priority ?? prio, s => _layerView.Draw(s, bg, index - 1, sx, sy, anims,
                sharedView: _party is not null, first, last),
                band?.PriorityLines));
        }
        _compositor.Compose(top, TileBackground.Black, layers, ObjDrawables(), GfxDrawables(), _display);
    }

    /// <summary>The characters in OAM order (back to front).</summary>
    private IEnumerable<BattleTopCompositor.Drawable> ObjDrawables()
    {
        var list = new List<(Widget Order, BattleTopCompositor.Drawable D)>();
        foreach (var f in _fighters)
        {
            if (f is null) continue;
            if (!_fighterOrder.TryGetValue(f, out var o))
                o = (new Widget { DrawPrio = CharaDrawPrio }, f.Sprite, f.Sprite.Visible);
            bool shown = f.Sprite.Visible;
            if (shown && (!o.Shown || !ReferenceEquals(o.Sprite, f.Sprite)))
            {
                o.Order.Visible = false;                                            // FUN_02014AE0 on the next show
                o.Order.Visible = true;
            }
            _fighterOrder[f] = (o.Order, f.Sprite, shown);
            if (!shown) continue;
            var (sx, sy) = ToScreen(f.Move.ShownX >> 8, f.Move.ShownY >> 8);
            var sprite = f.Sprite;
            int player = Array.IndexOf(_fighters, f);
            bool outline = _game.LocalPlay.Hud.Outlines && _tutorial is null;
            list.Add((o.Order, new(o.Order.DrawPrio, 0xFF, s =>
            {
                if (outline) sprite.DrawOutlined(s, sx, sy, OutlineInk[player]);
                else sprite.Draw(s, sx, sy);
            }, 1u << player)));   // FUN_0215F578 (recursive FUN_020249D0)
        }
        if (_objMan is not null)
            foreach (var o in _objMan.Live)
            {
                if (o.Node is not BattleSupportNode node || o.Move is not { } m) continue;
                if (!_objectOrder.TryGetValue(node, out var e)) e = (new Widget { DrawPrio = SupportDrawPrio }, node.Visible);
                if (node.Visible && !e.Shown) { e.Order.Visible = false; e.Order.Visible = true; }   // FUN_02014AE0 on show
                _objectOrder[node] = (e.Order, node.Visible);
                if (!node.Visible) continue;
                var (sx, sy) = ToScreen(m.ShownX >> 8, m.ShownY >> 8);
                list.Add((e.Order, new(e.Order.DrawPrio, 0xFF, s => node.Draw(s, sx, sy), node.TaskGroup)));   // 0x10 << p (FUN_0215F3E0)
            }
        if (_floors is not null && _floorSprites is { } sprites)                    // FUN_02085AAC(…, 0x400, 0xA3)
            for (int i = 0; i < sprites.Actors.Count; i++)
            {
                var a = sprites.Actors[i];
                var m = _floors.Floors[i].Move;
                var (sx, sy) = ToScreen(m.ShownX >> 8, m.ShownY >> 8);
                list.Add((_floorOrder[i], new(BattleMapFloorSprites.DrawPrio, 0xFF, s => { a.X = sx; a.Y = sy; a.Draw(s); }, BattleMapFloorSprites.TaskGroup)));
            }
        return Sorted(list).Where(DrawGroupShown);
    }

    /// <summary>Every drawable of display 0x0203B404 in draw-list order (back to front).</summary>
    private IEnumerable<BattleTopCompositor.Drawable> GfxDrawables()
    {
        var unordered = new List<BattleTopCompositor.Drawable>();
        var list = new List<(Widget Order, BattleTopCompositor.Drawable D)>();
        if (_objMan is not null)
        {
            var live = new HashSet<IBattleObjNode>();
            foreach (var o in _objMan.Live)
            {
                if (o.Chara is not null || o.Node is not { } node || o.Move is not { } m) continue;
                live.Add(node);
                if (node is BattleSupportNode) continue;                            // OBJ (ObjDrawables)
                var (sx, sy) = ToScreen(m.ShownX >> 8, m.ShownY >> 8);
                var d = new BattleTopCompositor.Drawable(node.DrawPrio ?? 0, 0xFF, s => node.Draw(s, sx, sy), node.TaskGroup);
                if (node.DrawPrio is not { } dp) { unordered.Add(d); continue; }
                if (!_objectOrder.TryGetValue(node, out var e)) e = (new Widget { DrawPrio = dp }, node.Visible);
                if (e.Order.DrawPrio != dp) e.Order.DrawPrio = dp;
                if (node.Visible && !e.Shown) { e.Order.Visible = false; e.Order.Visible = true; }
                _objectOrder[node] = (e.Order, node.Visible);
                if (node.Visible) list.Add((e.Order, d));
            }
            foreach (var k in _objectOrder.Keys.Where(k => !live.Contains(k)).ToList()) _objectOrder.Remove(k);
        }
        // FUN_0206CA8C flag 8 is relative to the middle of the whole view.
        // Give all tiles the same centre, retaining the effect's priority and alpha.
        var fixedOffset = _party is { } view && _tileOrigin is { } tile
            ? (view.Left + (view.Width - IScreen.Width) / 2 - tile.X,
               view.Top + (view.Height - IScreen.Height) / 2 - tile.Y)
            : (0, 0);
        foreach (var (order, d) in _effects.Drawables(ToScreen, fixedOffset)) list.Add((order, d));
        if (_party is null)
        {
            if (CustomHud && _window is { } window)
            {
                var order = window.FixedSprites[0];
                list.Add((order, new(order.DrawPrio, 0xFF, s => window.DrawPlate(s, _game.LocalPlay.Hud, -1, true, 0, 0), 0x1000)));
            }
            AddStage(_window?.Stage, _ => 0x1000);
            AddStage(_marker?.Stage, w => _marker!.Group(w));
            AddStage(_tutorial?.TopStage, _ => 0x800);
            AddStage(_battleOverlays?.Top, _ => 0x800);
        }
        PlaceStatusIcons();
        AddStage(_statusIconStage, StatusIconGroup);                                // FUN_021586D0: vfunc 0x94(1 << player)
        foreach (var (pf, pursuer) in _pursuers)
            if (pursuer.Node is { } node && pursuer.Order.Visible)
            {
                var (x, y) = ToScreen(pursuer.X >> 8, pursuer.Y >> 8);
                list.Add((pursuer.Order, new(pursuer.Order.DrawPrio, 0xFF, s => node.Draw(s, x, y), 1u << Array.IndexOf(_fighters, pf))));   // FUN_021618E4
            }
        return unordered.Where(DrawGroupShown).Concat(Sorted(list).Where(DrawGroupShown));

        void AddStage(Stage? stage, Func<Widget, uint?>? groupOf = null)
        {
            if (stage is null) return;
            foreach (var w in stage.DrawOrder(0))
            {
                if (CustomHud && stage == _window?.Stage && _window.InPlate(w)) continue;
                var widget = w;
                list.Add((widget, new(widget.DrawPrio, BattleDrawable.Alpha8(widget.Alpha), s =>
                {
                    int a = widget.Alpha;                                           // the compositor applies the alpha
                    widget.Alpha = 0x1000;
                    widget.Draw(s);
                    widget.Alpha = a;
                }, groupOf?.Invoke(widget))));
            }
        }
    }

    /// <summary>The draw walk's group test (jus_Class_02096658::vfunc_06 0x02031EAC): an entry is drawn when its owner
    /// (+0x38, the widget: ALWidgetBase ctor 0x02021848 → FUN_02021FF4 → ctor 0x02014604, or the clone's new widget via
    /// 0x0201476C) is null or display +0x4C &amp; widget +0x3C ≠ 0. FUN_0214E284 sets +0x4C = (battle +0x14C &amp; +0x150) | 0x800
    /// on both displays. Drawables whose group is not traced (null) are always drawn.</summary>
    private bool DrawGroupShown(BattleTopCompositor.Drawable d) =>
        DrawGroupVisible(ObjectGroups14C, ObjectGroups150, d.Group);

    /// <summary>The test of <see cref="DrawGroupShown"/> for battle +0x14C / +0x150 and a drawable's group.</summary>
    public static bool DrawGroupVisible(uint groups14C, uint groups150, uint? group) =>
        group is not { } g || (((groups14C & groups150) | 0x800u) & g) != 0;

    /// <summary>Draw-list order (FUN_02031EAC): higher DrawPrio &gt;&gt; 4 first, equal keys oldest insertion first.</summary>
    private static IEnumerable<BattleTopCompositor.Drawable> Sorted(List<(Widget Order, BattleTopCompositor.Drawable D)> list) =>
        list.OrderByDescending(x => x.Order.DrawPrio >> 4).ThenBy(x => x.Order.Sequence).Select(x => x.D);
}

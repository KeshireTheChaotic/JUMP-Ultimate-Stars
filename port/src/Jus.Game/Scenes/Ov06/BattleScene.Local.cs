using Jus.Game.Engine;

namespace Jus.Game.Scenes.Ov06;

public sealed partial class BattleScene
{
    private SharedCamera? _party;
    private (int X, int Y)? _tileOrigin;
    private DsSurface? _tile;
    public SharedCamera? PartyCamera => _party;

    // BG1 includes the surrounding comic pages, often 1408 pixels wide. Use the
    // inner edges of the two outer walls (BattleMapInitWall 0x021671E8) to frame
    // the arena. Reuse the original bounds even after a wall is broken.
    private (int Left, int Top, int Width, int Height)? _arena;
    private void FindArena(BattleStageObjects map)
    {
        var layer = _layers.FirstOrDefault(l => l.Index == 1);
        if (layer.Bg is null) return;
        int left = layer.X, right = left + layer.Bg.Map.Width * 8;
        if (map.Walls.Count > 1)
        {
            int first = map.Walls.MinBy(w => map.RecordX(w.Record)).Record;
            int insideLeft = (map.RecordX(first) + map.RecordWidth(first) + 255) >> 8;
            int insideRight = map.Walls.Max(w => map.RecordX(w.Record)) >> 8;
            if (insideRight - insideLeft >= IScreen.Width)
            {
                left = insideLeft - 8;
                right = insideRight + 8;
            }
        }
        else if (_layers.FirstOrDefault(l => l.Index == 2) is { Bg: { } scenery } bg)
        {
            left = bg.X;
            right = left + scenery.Map.Width * 8;
        }
        _arena = (left, layer.Y, right - left, layer.Bg.Map.Height * 8);
    }

    private void FrameParty()
    {
        if (_tutorial is not null || _setup.Net || (!_game.LocalPlay.SharedCamera && LocalPlayers <= 1))
        {
            _party = null;
            return;
        }
        Span<(int, int)> points = stackalloc (int, int)[4];
        int count = 0;
        for (int i = 0; i < _fighters.Length; i++)
        {
            if (_fighters[i] is not { } f || f.Chara?.Slot.Id == 0x1B) continue; // eliminated, FUN_0215CD2C
            if (_flow?.Rules is { SuddenDeath: true } rules && rules.Rank[i] != 0) continue;
            points[count++] = (f.Move.ShownX >> 8, f.Move.ShownY >> 8);
        }
        if (count == 0) return;
        int qx = ((_camera.NodeAX - _camera.NodeBX) >> 12) - 128;
        int qy = ((_camera.NodeAY - _camera.NodeBY) >> 12) - 120;
        (_party ??= new()).Frame(points[..count], Math.Clamp(qx, 0, 8), Math.Clamp(qy, 0, 8), cornerHud: LocalPlayers > 1);
        if (_arena is { } arena)
            _party.FitStage(arena.Left, arena.Top, arena.Width, arena.Height, points[..count]);
    }

    private DsSurface[]? _detail;
    private DsSurface? _overlay;
    /// <summary>Four quadrants of the 512x384 battle picture, before presentation brightness.</summary>
    public DsSurface[]? ZoomTiles => _party is { Width: > IScreen.Width } ? _detail : null;

    private DsSurface[]? _sideTiles;
    public DsSurface[]? SideTiles { get; private set; }

    private bool CustomHud => _game.LocalPlay.Hud.CustomWindow && _tutorial is null && _window is { Kind: not 4 };

    private void PrepareHud()
    {
        if (!CustomHud) return;
        for (int i = 0; i < _windows.Length; i++)
        {
            int corner = LocalPlayers > 1 ? HudCorners[i] : -1;
            _windows[i].PreparePlate(_game.LocalPlay.Hud, corner,
                corner >= 0 ? _marker?.Players[i].CornerTag : null, _localDecks[i]);
        }
    }

    // The centre and the extensions sample the same world. Draw the scaled HUD
    // directly at the tile resolution so sub-100% sizes keep the small labels.
    private void DrawSides(SharedCamera view, int extra)
    {
        SideTiles = null;
        if (extra <= 0) return;
        int detail = view.Width == IScreen.Width ? 1 : 2;
        int perSide = detail * detail;
        _sideTiles ??= [new(), new(), new(), new(), new(), new(), new(), new()];
        SideTiles = _sideTiles;
        for (int side = 0; side < 2; side++)
        {
            int origin = side == 0 ? -IScreen.Width : IScreen.Width;
            if (!CustomHud && LocalPlayers > 1)
            {
                (_overlay ??= new()).Clear(0);
                DrawCorners(_overlay, extra, origin);
            }
            for (int q = 0; q < perSide; q++)
            {
                var dst = _sideTiles[side * perSide + q];
                int column = q % detail;
                int near = (side == 0 ? detail - 1 - column : column) * IScreen.Width;
                int keep = Math.Clamp(extra * detail - near, 0, IScreen.Width);
                if (keep == 0) continue;
                if (detail == 1)
                {
                    DrawTile(dst, view, origin, 0);
                    if (CustomHud) DrawCorners(dst, extra, origin);
                    else if (LocalPlayers > 1) Gfx.Merge(dst, _overlay!);
                }
                else
                {
                    RenderQuadrant(dst, view, q, origin * 2, side == 0 ? IScreen.Width - keep : 0,
                        side == 0 ? IScreen.Width : keep);
                    if (CustomHud) DrawCorners(dst, extra, origin, q);
                    else if (LocalPlayers > 1) Gfx.DoubleQuadrant(dst, _overlay!, q);
                }
            }
        }
    }

    private void DrawShared(IScreen top, SharedCamera view)
    {
        var columns = _game.LocalPlay.SideColumns;
        int extra = CanHideDeck ? view.Width == IScreen.Width ? columns.Native : columns.Zoom : 0;
        DrawSides(view, extra);
        if (view.Width == IScreen.Width)
        {
            DrawTile(top, view, 0, 0);
            DrawInterface(top, extra);
            return;
        }

        // Reconstruct directly from the world, before any 256x192 reduction. Each quadrant
        // is a regular DS layer, so compositing and clipping still work on every renderer.
        _detail ??= [new(), new(), new(), new()];
        _overlay ??= new();
        _overlay.Clear(0);
        if (CustomHud) _marker?.Stage.Draw(_overlay);
        else DrawInterface(_overlay, extra);
        for (int q = 0; q < 4; q++)
        {
            var dst = _detail[q];
            RenderQuadrant(dst, view, q);
            // Snapshots and small displays still need a full DS image. Average each
            // 2x2 block and draw the HUD afterwards to retain crisp native text.
            Gfx.Merge(top, dst, (q & 1) * 128, HalfX, (q >> 1) * 96, HalfY, MergeMode.Linear);
            Gfx.DoubleQuadrant(dst, _overlay, q);
            if (CustomHud) DrawCorners(dst, extra, 0, q);
        }
        if (CustomHud)
        {
            Gfx.Merge(top, _overlay);
            DrawCorners(top, 0, 0);
            _overlay.Clear(0);
            DrawHudExtras(_overlay);
            Gfx.Merge(top, _overlay);
            for (int q = 0; q < 4; q++) Gfx.DoubleQuadrant(_detail[q], _overlay, q);
        }
        else if (extra > 0 && LocalPlayers > 1) DrawInterface(top, 0);
        else Gfx.Merge(top, _overlay);
    }

    private void DrawTile(IScreen target, SharedCamera view, int x, int y)
    {
        _tileOrigin = (view.Left + x, view.Top + y);
        try
        {
            _layerAnims?.Reproject(view.Left + view.Width / 2, view.Top + view.Height / 2, view.Top + y);
            DrawWorld(target);
        }
        finally { _tileOrigin = null; }
    }

    private static readonly short[] HalfX = [.. Enumerable.Range(0, 128).Select(i => (short)(128 * i + 32))];
    private static readonly short[] HalfY = [.. Enumerable.Range(0, 96).Select(i => (short)(128 * i + 32))];

    private void RenderQuadrant(DsSurface dst, SharedCamera view, int q, int offsetX = 0, int x0 = 0, int x1 = IScreen.Width)
    {
        int left = offsetX + (q & 1) * IScreen.Width, top = (q >> 1) * IScreen.Height;
        if (view.Width == 512) { DrawTile(dst, view, left, top); return; }
        Span<short> columns = stackalloc short[IScreen.Width], rows = stackalloc short[IScreen.Height];
        var mode = view.Width < 512 ? MergeMode.Scale2X : MergeMode.Linear;
        for (int y = 0; y < IScreen.Height;)
        {
            int h = Samples(rows, y, top, out int ty);
            for (int x = x0; x < x1;)
            {
                int w = Samples(columns, x, left, out int tx, x1);
                DrawTile(_tile ??= new(), view, tx, ty);
                Gfx.Merge(dst, _tile, x, columns[..w], y, rows[..h], mode);
                x += w;
            }
            y += h;
        }

        // Screen pixel centres in the same coordinate system for all four quadrants.
        // One extra neighbour on both edges avoids seams at tile boundaries.
        int Samples(Span<short> axis, int start, int offset, out int origin, int end = IScreen.Height)
        {
            int Source(int i) => ((2 * (i + offset) + 1) * view.Width >> 4) - (mode == MergeMode.Linear ? 32 : 0);
            origin = (Source(start) >> 6) - 1;
            int n = 0;
            while (start + n < end)
            {
                int v = Source(start + n) - origin * 64;
                if (v >= (axis.Length - 1) * 64) break;
                axis[n++] = (short)v;
            }
            return n;
        }
    }

    private void DrawCorners(IScreen screen, int extra, int origin, int quadrant = -1)
    {
        if (CustomHud)
        {
            if (DrawGroupVisible(ObjectGroups14C, ObjectGroups150, 0x1000))
                for (int i = 0; i < _windows.Length; i++)
                    _windows[i].DrawPlate(screen, _game.LocalPlay.Hud, LocalPlayers > 1 ? HudCorners[i] : -1, i == 0, extra, origin, quadrant);
            return;
        }
        if (_marker is null) return;
        for (int i = 0; i < _windows.Length; i++)
            _windows[i].DrawCorner(screen, HudCorners[i], origin == 0 && i == 0, _marker.Players[i].CornerTag!, extra, origin);
    }

    private void DrawInterface(IScreen screen, int extra)
    {
        _marker?.Stage.Draw(screen);
        if (CustomHud)
        {
            DrawCorners(screen, extra, 0);
            DrawHudExtras(screen);
            return;
        }
        if (LocalPlayers > 1 && _marker is not null) DrawCorners(screen, extra, 0);
        else _window?.Draw(screen);
        _battleOverlays?.Top.Draw(screen);
    }

    private void DrawHudExtras(IScreen screen)
    {
        if (_window is { } window && DrawGroupVisible(ObjectGroups14C, ObjectGroups150, 0x1000))
            foreach (var w in window.Stage.DrawOrder(0)) if (!window.InPlate(w)) w.Draw(screen);
        _battleOverlays?.Top.Draw(screen);
    }

    private static readonly uint[] Colours = [0xFFFF6767, 0xFF60B8FF, 0xFFFFD961, 0xFF6AECAC];
    private static readonly uint[][] OutlineInk = Colours.Select(c => Enumerable.Repeat(c, 256).ToArray()).ToArray();
    private static readonly short[] Columns = [.. Enumerable.Range(0, 128).Select(i => (short)(2 * i))];
    private static readonly short[] Rows = [.. Enumerable.Range(0, 96).Select(i => (short)(2 * i))];
    private DsSurface? _page;

    private void DrawLocalDecks(IScreen bottom)
    {
        bool split = LocalPlayers > 1 && _flow?.Pause.Paused != true;
        foreach (int i in LocalSlots)
        {
            if (_localDecks[i] is not { } ui) continue;
            IScreen page = split ? _page ??= new() : bottom;
            ui.Draw(page, _comicDeckVisible);
            if (_game.LocalPlay.Cursors[i] is (var x, var y, true) && _flow?.Pause.Paused != true)
            {
                // Touch grid of FUN_02076510: five columns of 48 px from x=8, four rows.
                int l = x - 22, t = y - 22;
                Gfx.Fill(page, l, t, 44, 3, Colours[i]); Gfx.Fill(page, l, t + 41, 44, 3, Colours[i]);
                Gfx.Fill(page, l, t, 3, 44, Colours[i]); Gfx.Fill(page, l + 41, t, 3, 44, Colours[i]);
            }
            if (!split) break;
            int left = i % 2 * 128, top = i / 2 * 96;
            Gfx.Merge(bottom, page, left, Columns, top, Rows, MergeMode.Copy);
            Gfx.Fill(bottom, left, top, 128, 2, Colours[i]);
            Gfx.Fill(bottom, left, top + 2, 17, 13, 0xFF101928);
            bottom.DrawText(left + 1, top + 1, $"P{i + 1}", Colours[i]);
        }
    }
}

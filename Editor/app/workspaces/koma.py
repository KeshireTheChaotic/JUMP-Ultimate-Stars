"""Koma Editor: comic-panel art (``koma/koma.aar``) and card shapes (``bin/koma.bin``).

Layout follows the Unity Sprite Editor / Aseprite-lite pattern:
asset browser (left dock) · card canvas with Select / Pencil / Picker tools ·
inspector with card, shape picker and palette · bottom dock with the panel
strip, the shape dictionary and problems.

* Panel art: DSTX v1 flags 0x04, byte-exact on 898/898 files (Direct).
* Card shape: ``bin/kshape.bin`` 66 shapes on a 5×4 grid (5 columns × 4 rows, the deck board width) and ``bin/koma.bin``
  890 cards selecting (size, variant) — both rebuild byte-exactly (Direct).
  Choosing an existing shape changes bytes +0x08/+0x09 of one card.
  Editing the shape dictionary writes kshape.bin and may update multiple cards.
* Card ↔ art: series id → art prefix from the ARM9 table 0x0209E840, art index →
  `koma/<prefix>_<NN>.dtx` (FUN_020790F0) — Direct.
* Deck placement is handled by the game and is outside the editor.
* New shape variants are format-valid but their runtime capacity is unverified.
"""
from __future__ import annotations

import re
import tkinter as tk
from pathlib import Path
from tkinter import colorchooser, filedialog, messagebox, simpledialog, ttk

from PIL import Image

from jus_formats import bintables, dsig as dsigmod, jpower, koma, kshape
from jus_package import images, komacards, passivekoma
from jus_package.project import join

from .. import theme as T
from .base import SuiteWorkspace

ARCHIVE = 'koma/koma.aar'
GAP = 8          # strip mode
CGAP = 3         # card mode, between grid cells
CELL = 48


class KomaWorkspace(SuiteWorkspace):
    key = 'koma'
    title = 'Koma'
    browser_title = 'Koma assets'

    def __init__(self, app, host, browser_host, k):
        self.path: str | None = None
        self.kf: koma.KomaFile | None = None
        self.panel = 0
        self.tool = tk.StringVar(value='select')
        self.layout_mode = tk.StringVar(value='Card')
        self.colour = 1
        self.show_grid = tk.BooleanVar(value=True)
        self._dirty = False                       # art edited, not applied
        self._cards_dirty = False                 # koma.bin edited, not applied
        self._shape_dirty = False                 # kshape.bin edited, not applied
        self._stroke = None
        self._dragging_panel = None
        self._drag_target = None
        self._problems = []
        self._cache: dict[int, Image.Image] = {}
        self.cat: komacards.KomaCatalog | None = None
        self.cat_error = ''
        self._passive_catalog = None
        self._passive_error = ''
        self._jpower = None
        self._jpower_error = ''
        self._jpower_dirty = False
        self._source_art_unillustrated = False
        self.card_choices: list[tuple[kshape.Card, bool]] = []
        self.card: kshape.Card | None = None
        super().__init__(app, host, browser_host, k)

    # ------------------------------------------------------------ layout
    def build(self, host):
        ws = self.standard_layout(host, right_title='Koma Info', with_bottom=False)
        h = self.view_panel.header
        for key, label, tip in (('picker', 'Picker', 'Pick a palette index from the panel (I)'),
                                ('pencil', 'Pencil', 'Paint the current palette index (B)'),
                                ('select', 'Select', 'Select a panel (V)')):
            b = ttk.Radiobutton(h, text=label, value=key, variable=self.tool, style='ToolToggle.TRadiobutton',
                                command=lambda: self.view.redraw())
            b.pack(side='right', padx=1)
            T.Tooltip(b, tip)
        ttk.Checkbutton(h, text='Grid', variable=self.show_grid, style='Toolbar.TCheckbutton',
                        command=lambda: self.view.redraw()).pack(side='right', padx=8)
        for key, tip in (('Strip', 'Panels in a row (art order)'),
                         ('Card', 'Panels placed on the card shape (bin/kshape.bin 5×4 grid)')):
            b = ttk.Radiobutton(h, text=key, value=key, variable=self.layout_mode, style='ToolToggle.TRadiobutton',
                                command=self.frame_view)
            b.pack(side='right', padx=1)
            T.Tooltip(b, tip)
        ttk.Button(h, text='Frame', style='Tool.TButton', command=self.frame_view).pack(side='right', padx=4)
        self.view = self.make_viewport(on_draw=self._draw, on_press=self._press, on_drag=self._drag,
                                       on_release=self._release, origin_frac=(0.1, 0.1), zoom=3)
        # Roster Koma view is full height; controls formerly in the bottom
        # strip/dictionary now live in the main toolbar and right inspector.
        t = self.view_panel.header
        # Keep the viewport usable at the minimum window width: all former
        # bottom-dock actions remain available through one compact menu.
        tools = ttk.Menubutton(t, text='Koma Tools', style='Tool.TButton')
        actions = tk.Menu(tools, tearoff=False)
        for caption, action in (
            ('Import selected panel PNG…', self.import_panel),
            ('Export selected panel PNG…', self.export_panel),
            ('Export all panels…', self.export_all),
            ('Export composed Koma…', self.export_card),
            ('Edit selected shape…', self.edit_shape_variant),
            ('New shape variant…', self.add_shape_variant),
            ('Remove shape variant…', self.remove_shape_variant)):
            actions.add_command(label=caption, command=action)
        tools.configure(menu=actions)
        tools.pack(side='right', padx=2)
        T.tool_button(t, 'Apply', self.apply,
                      'Stage Koma edits in original data archives (Ctrl+Enter)',
                      style='Accent.TButton')
        return ws

    def build_browser(self, parent):
        self.tree = self.browser_tree(parent, ('panels',), (50,), ('Panels',))
        self.tree.bind('<<TreeviewSelect>>', self._browse)
        self.filter_var.trace_add('write', lambda *_: self.populate())

    # ------------------------------------------------------------ browser
    def on_root(self):
        self._names = []
        self._koma_names = None          # bin/komatxt.bin, loaded on first use
        self.cat, self.cat_error = None, ''
        self._passive_catalog, self._passive_error = None, ''
        self._jpower, self._jpower_error, self._jpower_dirty = None, '', False
        root = self.app.root_data
        if root is not None:
            try:
                self._jpower = jpower.parse(root.read(jpower.PATH))
            except (OSError, ValueError, KeyError) as exc:
                self._jpower_error = str(exc)
        if root is not None:
            try:
                self._passive_catalog = passivekoma.PassiveCatalog(root)
            except (OSError, ValueError, KeyError) as exc:
                self._passive_error = str(exc)
        if root and (root.root / ARCHIVE).is_file():
            try:
                arc = root.archive(ARCHIVE)
                self._names = [(e.name, e.payload()[6] | (e.payload()[7] << 8))
                               for e in arc.entries if e.ext == '.dtx']
            except (OSError, ValueError, KeyError) as exc:
                self.app.status.set(f'koma.aar: {exc}')
            try:
                self.cat = komacards.load(root)
            except (OSError, ValueError, KeyError) as exc:
                self.cat_error = str(exc)
        self.populate()

    def populate(self):
        t = self.tree
        t.delete(*t.get_children())
        flt = self.filter_var.get().strip().lower()
        groups = {}
        for name, n in getattr(self, '_names', []):
            stem = name.split('/')[-1]
            if flt and flt not in stem.lower():
                continue
            m = re.match(r'([a-z]+)_', stem)
            g = m.group(1) if m else 'other'
            if g not in groups:
                groups[g] = t.insert('', 'end', 'g:' + g, text=g, open=bool(flt))
            t.insert(groups[g], 'end', name, text=stem.rsplit('.', 1)[0], values=(n,))
        for g, iid in groups.items():
            t.item(iid, text=f'{g}  ({len(t.get_children(iid))})')

    def _browse(self, _e=None):
        sel = self.tree.selection()
        if sel and not sel[0].startswith('g:'):
            self.load(sel[0])

    def load(self, name):
        if self.dirty and self.kf is not None:
            answer = messagebox.askyesnocancel(
                'Koma edits', 'Apply the current Koma art/shape edits before switching?\n'
                'Yes: stage them in the data archive. No: discard. Cancel: stay here.')
            if answer is None:
                return
            if answer:
                self.apply()
                if self.dirty:
                    return
            else:
                self._revert_cards()
        self.path = join(ARCHIVE, name)
        try:
            self.kf = koma.parse(self.app.root_data.read(self.path))
        except (ValueError, KeyError) as exc:
            self.kf = None
            messagebox.showerror('Koma', f'{name}: {exc}')
            return
        self._orig = self.app.root_data.read(self.path)
        self._source_art_unillustrated = komacards.is_unillustrated_original_dt_art(
            self.path, self._orig)
        self._dirty = False
        self._shape_dirty = False
        self.panel = 0
        self._cache.clear()
        self.card_choices = self.cat.cards_for_art(name) if self.cat else []
        self.card = self.card_choices[0][0] if self.card_choices else None
        self.layout_mode.set('Card' if self._shape() else 'Strip')
        self.refresh(frame=True)
        self.app.status.set(f'{self.path}: {len(self.kf.panels)} panels, {self.kf.tile_count} tiles' +
                            (f' · card {self.card.index}' if self.card else ' · no card record'))
        self.app._update_undo_label()

    # ------------------------------------------------------------ card shape
    def _shape(self) -> kshape.Shape | None:
        if not (self.cat and self.card and self.kf):
            return None
        try:
            return self.cat.shapes.get(self.card.size, self.card.variant)
        except ValueError:
            return None

    def _card_mode(self) -> bool:
        return self.layout_mode.get() == 'Card' and self._shape() is not None

    def _placements(self) -> list[tuple[int, int, int, str]]:
        """(panel index, world x, world y, kind) — kind 'cell', 'dup' (repeated label) or 'unplaced'."""
        n = len(self.kf.panels) if self.kf else 0
        if not self._card_mode():
            out, x = [], 0
            for i in range(n):
                out.append((i, x, 0, 'cell'))
                x += self.kf.panels[i].size[0] + GAP
            return out
        out, seen = [], set()
        for col, row, label in self._shape().coordinates():
            i = label - 1
            if i >= n:
                continue
            out.append((i, col * (CELL + CGAP), row * (CELL + CGAP), 'dup' if i in seen else 'cell'))
            seen.add(i)
        x = 0
        for i in range(n):                         # panels the shape does not place (shape 59)
            if i not in seen:
                out.append((i, x, kshape.ROWS * (CELL + CGAP) + 16, 'unplaced'))
                x += CELL + GAP
        return out

    # ------------------------------------------------------------ view
    def refresh(self, frame=False):
        n = len(self.kf.panels) if self.kf else 0
        self.view_panel.set_title(f'Viewport — {self.path.split("|")[-1]}' if self.path else 'Viewport')
        probs = [(p, 'warn') for p in self.kf.problems()] if self.kf else []
        self._source_art_unillustrated = bool(
            self.kf and self.path and
            komacards.is_unillustrated_original_dt_art(self.path, self.kf.build()))
        if self._source_art_unillustrated:
            probs.append((
                'ROM artwork placeholder: both panels have only one visible '
                'flat colour; no original character illustration exists in this asset.',
                'warn'))
        shape = self._shape()
        if shape:
            probs += [(p, 'warn') for p in shape.problems()]
            if shape.size != n:
                probs.append((f'card shape has {shape.size} cells but the art has {n} panels', 'bad'))
        if self.kf and not self.card_choices:
            probs.append(('no koma.bin card uses this art (dt_20..dt_27 are extra art with no card)', 'muted'))
        if len({c.index for c, _ in self.card_choices}) > 1:
            probs.append((f'ambiguous series: cards {", ".join(str(c.index) for c, _ in self.card_choices)} may '
                          'use this art; pick one in the Inspector', 'warn'))
        if self.cat_error:
            probs.append((f'card tables unavailable: {self.cat_error}', 'bad'))
        self._problems = probs
        self.refresh_inspector()
        if frame:
            self.frame_view()
        else:
            self.view.redraw()

    def frame_view(self):
        if self.kf and self.kf.panels:
            pl = self._placements()
            w = max(x for _, x, _, _ in pl) + CELL
            h = max(y for _, _, y, _ in pl) + CELL
            if self._card_mode():
                w = max(w, kshape.COLS * (CELL + CGAP))
                h = max(h, kshape.ROWS * (CELL + CGAP))
            self.view.frame_rect((-4, -14, w + 4, h + 4))
        else:
            self.view.frame_origin()

    def _panel_rgba(self, i):
        if i not in self._cache:
            img = self.kf.panel_image(i)
            w, h = self.kf.panels[i].size
            self._cache[i] = Image.frombytes('RGBA', (w, h), img.to_rgba(self.kf.image.palettes))
        return self._cache[i]

    def _origin(self, i):
        for pi, x, y, _ in self._placements():
            if pi == i:
                return x, y
        return 0, 0

    def _panel_at(self, wx, wy):
        if not self.kf:
            return None
        for i, x, y, _ in self._placements():
            w, h = self.kf.panels[i].size
            if x <= wx < x + w and y <= wy < y + h:
                return i, x, y
        return None

    def _draw(self, vp):
        if not self.kf:
            vp.hud.configure(text='Select a koma asset in the browser.')
            return
        card = self._card_mode()
        if card:                                   # the 5×4 card grid underneath
            for r in range(kshape.ROWS):
                for c in range(kshape.COLS):
                    x, y = c * (CELL + CGAP), r * (CELL + CGAP)
                    vp.rect(x, y, x + CELL, y + CELL, outline='#30353B', dash=(2, 3))
        for i, x, y, kind in self._placements():
            p = self.kf.panels[i]
            vp.add_image(self._panel_rgba(i), x, y)
            sel = i == self.panel
            col = T.BAD if kind in ('dup', 'unplaced') else (T.ACCENT if sel else T.LINE)
            vp.rect(x, y, x + p.size[0], y + p.size[1], outline=col, width=2 if sel or kind != 'cell' else 1)
            tag = f'{i + 1}' if card else f'{i}'
            if kind == 'dup':
                tag += ' dup'
            elif kind == 'unplaced':
                tag += ' unplaced'
            vp.text(x, y - 2, tag, anchor='sw', fill=T.BAD if kind != 'cell' else (T.FG if sel else T.MUTED),
                    font=T.MONO_SMALL)
        if self._drag_target is not None and card:
            pos = self._drag_target
            x, y = (pos % kshape.COLS) * (CELL + CGAP), (pos // kshape.COLS) * (CELL + CGAP)
            vp.rect(x, y, x + CELL, y + CELL, outline=T.ACCENT, width=3)
        if self.show_grid.get() and vp.zoom >= 6 and self.kf.panels:
            x0, y0 = self._origin(self.panel)
            w, h = self.kf.panels[self.panel].size
            for i in range(1, w):
                sx, sy = vp.to_screen(x0 + i, y0)
                vp.canvas.create_line(sx, sy, sx, sy + h * vp.zoom, fill='#202020' if i % 8 else '#3A6EA5')
            for j in range(1, h):
                sx, sy = vp.to_screen(x0, y0 + j)
                vp.canvas.create_line(sx, sy, sx + w * vp.zoom, sy, fill='#202020' if j % 8 else '#3A6EA5')
        s = self._shape()
        where = (f'card {self.card.index} · shape {s.index} (size {s.size}, variant {s.variant})'
                 if card else 'strip (art order)' + ('' if self.card else ' · no card record'))
        vp.hud.configure(text=f'{len(self.kf.panels)} panels · {where} · tool {self.tool.get()} · '
                              f'colour {self.colour}')

    # Shared shape variants are selected in the right-side Koma Inspector.
    def set_shape(self, size, variant):
        if not (self.cat and self.card and self.kf):
            self.app.status.set('No card record for this art: nothing to reshape.')
            return
        if size != len(self.kf.panels):
            self.app.status.set(f'This art has {len(self.kf.panels)} panels; pick a {len(self.kf.panels)}-cell shape.')
            return
        if (size, variant) == (self.card.size, self.card.variant):
            return
        self.checkpoint('change card shape')
        self.cat.cards.set_shape(self.card.index, size, variant, self.cat.shapes)
        self._cards_dirty = self.cat.cards.build() != self.app.root_data.read(komacards.CARDS)
        self.layout_mode.set('Card')
        self.refresh(frame=True)
        self.app.update_dirty()
        self.app.status.set(f'Card {self.card.index}: shape → size {size}, variant {variant} '
                            '(bytes +8/+9 only; Apply to stage bin/koma.bin)')

    def _pick_card(self, label):
        for c, _ in self.card_choices:
            if label.startswith(f'{c.index} '):
                self.card = c
        self.refresh(frame=True)

    def open_card_by_id(self, card_index: int) -> bool:
        """Navigate a text-linked ALMT resource back to its owning Koma art/card."""
        if self.cat is None or not 0 <= card_index < len(self.cat.cards.cards):
            self.app.status.set(f'Koma card #{card_index} unavailable')
            return False
        card = self.cat.cards.cards[card_index]
        candidates = self.cat.art_for_card(card)
        if len(candidates) != 1:
            self.app.status.set(f'Koma card #{card_index} has {len(candidates)} matching art sources')
            return False
        target = candidates[0]
        if self.path != target or self.kf is None:
            self.load(target.split('|')[-1])
            if self.path != target or self.kf is None:
                return False
        linked = next((c for c, _ in self.card_choices if c.index == card_index), None)
        if linked is None:
            self.app.status.set(f'Koma #{card_index} is not present for {target}')
            return False
        self.card = linked
        self.refresh(frame=True)
        self.app.status.set(f'Koma card #{card_index}: {self.koma_name(card_index)}')
        return True

    # ------------------------------------------------------------ authored shape variants
    def _update_shape_dirty(self):
        if self.cat:
            self._shape_dirty = self.cat.shapes.build() != self.app.root_data.read(komacards.SHAPES)
            self._cards_dirty = self.cat.cards.build() != self.app.root_data.read(komacards.CARDS)

    def _shape_dialog(self, *, create=False):
        if not (self.cat and self.card and self.kf):
            self.app.status.set('Select a koma card before editing shape variants.')
            return
        size = self.card.size
        original = self._shape()
        if original is None:
            return
        dlg = tk.Toplevel(self.frame)
        dlg.title(('New' if create else 'Edit') + f' {size}-panel shape')
        dlg.transient(self.frame.winfo_toplevel())
        dlg.resizable(False, False)
        f = ttk.Frame(dlg, padding=14)
        f.pack(fill='both', expand=True)
        ttk.Label(f, text='5 × 4 shape · 0 = empty · each numbered art panel appears once').grid(
            row=0, column=0, columnspan=5, sticky='w', pady=(0, 10))
        vars_ = []
        for y in range(kshape.ROWS):
            for x in range(kshape.COLS):
                var = tk.StringVar(value=str(original.cells[y * kshape.COLS + x]))
                cb = ttk.Combobox(f, textvariable=var, width=3, state='readonly',
                                  values=tuple(str(i) for i in range(size + 1)))
                cb.grid(row=y + 1, column=x, padx=3, pady=3)
                vars_.append(var)
        status = ttk.Label(f, text='', foreground='#F18A77', wraplength=320)
        status.grid(row=5, column=0, columnspan=5, sticky='w', pady=(8, 2))

        def commit():
            values = tuple(int(v.get()) for v in vars_)
            try:
                kshape.ShapeTable._validated_cells(size, values)
            except ValueError as exc:
                status.config(text=str(exc))
                return
            if not create and values == original.cells:
                dlg.destroy()
                return
            # Multiple cards may reference a shared shape variant.
            users = [c.index for c in self.cat.cards.cards
                     if c.size == size and c.variant == original.variant]
            if not create and len(users) > 1 and not messagebox.askyesno(
                    'Shared shape', f'This shape is used by {len(users)} Komas. Change all of them?', parent=dlg):
                return
            self.checkpoint('add shape variant' if create else 'edit shape variant')
            if create:
                new = self.cat.shapes.append_variant(size, values)
                self.cat.cards.set_shape(self.card.index, size, new.variant, self.cat.shapes)
            else:
                new = self.cat.shapes.replace_variant(size, original.variant, values)
            self._update_shape_dirty()
            self.layout_mode.set('Card')
            dlg.destroy()
            self.refresh(frame=True)
            self.app.update_dirty()
            self.app.status.set(f'Shape {new.index} ({size} panels, variant {new.variant}) staged; '
                                'Apply, then Save. New variants require in-game validation.')

        controls = ttk.Frame(f)
        controls.grid(row=6, column=0, columnspan=5, sticky='e', pady=(8, 0))
        ttk.Button(controls, text='Cancel', command=dlg.destroy).pack(side='right', padx=(6, 0))
        ttk.Button(controls, text='Create variant' if create else 'Update shape',
                   command=commit).pack(side='right')
        dlg.grab_set()
        dlg.focus_set()

    def edit_shape_variant(self):
        self._shape_dialog(create=False)

    def add_shape_variant(self):
        self._shape_dialog(create=True)

    def remove_shape_variant(self):
        if not (self.cat and self.card and self.kf):
            self.app.status.set('Select a koma card before removing a shape variant.')
            return
        from tkinter import simpledialog
        size, variant = self.card.size, self.card.variant
        group = self.cat.shapes.groups[size - 1]
        if len(group) <= 1:
            messagebox.showerror('Remove shape', 'A size group must retain at least one variant.')
            return
        refs = [c.index for c in self.cat.cards.cards
                if c.size == size and c.variant == variant]
        options = [n for n in range(len(group)) if n != variant]
        replacement = None
        if refs:
            replacement = simpledialog.askinteger(
                'Reassign shape references',
                f'Variant {variant} is used by {len(refs)} Komas.\n'
                f'Choose a replacement variant from {options}.\n'
                'All those cards will be reassigned, and later variant IDs renumbered.',
                parent=self.frame)
            if replacement is None:
                return
            if replacement not in options:
                messagebox.showerror('Invalid replacement', f'Choose one of {options}.')
                return
        if not messagebox.askyesno('Remove shape',
                                  f'Remove size {size} variant {variant}?\n'
                                  f'{len(refs)} cards will be reassigned; later variants will shift.',
                                  parent=self.frame):
            return
        self.checkpoint('remove shape variant')
        self.cat.shapes.delete_variant(size, variant, self.cat.cards, replacement)
        self._update_shape_dirty()
        self.refresh(frame=True)
        self.app.update_dirty()
        self.app.status.set('Shape variant removed; Apply, then Save. Verify against the game.')

    # ------------------------------------------------------------ tools
    def _pixel(self, wx, wy):
        hit = self._panel_at(wx, wy)
        if hit is None:
            return None
        i, x0, y0 = hit
        return i, int(wx - x0), int(wy - y0)

    def _press(self, wx, wy, e):
        hit = self._pixel(wx, wy)
        if hit is None:
            return
        i, px, py = hit
        if i != self.panel:
            self.select_panel(i)
        tool = self.tool.get()
        if tool == 'select' and self._card_mode():
            self._dragging_panel = i
            self._drag_target = None
        if tool == 'picker':
            w = self.kf.panels[i].size[0]
            self.colour = self.kf.panel_colours(i)[py * w + px]
            self.refresh_inspector()
            self.view.redraw()
        elif tool == 'pencil':
            self.checkpoint('paint panel')
            self._stroke = (i, self.kf.panel_colours(i))
            self._paint(px, py)

    def _drag(self, wx, wy, e):
        if self._dragging_panel is not None:
            self._drag_target = self._grid_index(wx, wy)
            self.view.redraw()
            return
        if self._stroke is None:
            return
        hit = self._pixel(wx, wy)
        if hit and hit[0] == self._stroke[0]:
            self._paint(hit[1], hit[2])

    @staticmethod
    def _grid_index(wx, wy):
        col, row = int(wx // (CELL + CGAP)), int(wy // (CELL + CGAP))
        if 0 <= col < kshape.COLS and 0 <= row < kshape.ROWS:
            return row * kshape.COLS + col
        return None

    def rearrange_panel(self, panel, destination, *, shared=None):
        """Swap/move a panel label on the original 5×4 koma.bin shape grid.

        Does NOT reorder the source DSTX tiles or silently mutate other cards.
        When shared, the caller explicitly decides clone versus shared edit.
        """
        if self.cat is None or self.card is None or not self._card_mode():
            return False
        shape = self._shape()
        if shape is None or not 0 <= destination < kshape.COLS * kshape.ROWS:
            return False
        cells = list(shape.cells)
        if cells.count(panel + 1) != 1:
            raise ValueError('Original shape contains a duplicate/missing panel label; edit it explicitly.')
        source = cells.index(panel + 1)
        if source == destination:
            return False
        cells[source], cells[destination] = cells[destination], cells[source]
        # Reject disconnected or duplicate polyomino layouts before checkpoint/mutation.
        kshape.ShapeTable._validated_cells(shape.size, cells)
        users = [c for c in self.cat.cards.cards
                 if c.size == shape.size and c.variant == shape.variant]
        if shared is None and len(users) > 1:
            choice = messagebox.askyesnocancel(
                'Shared Koma shape',
                f'{len(users)} Koma share shape #{shape.index}.\n\n'
                'Yes: create a separate variant for this card (new variant game capacity unverified).\n'
                'No: edit the shared shape for every Koma using it.\n'
                'Cancel: make no change.')
            if choice is None:
                return False
            shared = not choice
        self.checkpoint('rearrange Koma panels')
        if not shared and len(users) > 1:
            variant = self.cat.shapes.append_variant(shape.size, cells)
            self.cat.cards.set_shape(self.card.index, shape.size, variant.variant, self.cat.shapes)
        else:
            self.cat.shapes.replace_variant(shape.size, shape.variant, cells)
        self._update_shape_dirty()
        self.refresh()
        self.app.update_dirty()
        self.app.status.set(f'Koma {self.card.index}: moved panel {panel + 1} on original 5×4 grid; Apply to stage.')
        return True

    def _paint(self, px, py):
        i, cols = self._stroke
        w = self.kf.panels[i].size[0]
        if cols[py * w + px] == self.colour:
            return
        cols[py * w + px] = self.colour
        img = self._panel_rgba(i)
        rgba = self.kf.image.palette_rgba(0)[self.colour]
        img.putpixel((px, py), rgba)
        self.view.redraw()

    def _release(self, wx, wy, e):
        if self._dragging_panel is not None:
            panel = self._dragging_panel
            target = self._grid_index(wx, wy)
            self._dragging_panel = None
            self._drag_target = None
            if target is not None:
                try:
                    self.rearrange_panel(panel, target)
                except ValueError as exc:
                    messagebox.showwarning('Koma layout', str(exc))
            self.view.redraw()
            return
        if self._stroke is None:
            return
        i, cols = self._stroke
        self._stroke = None
        self.kf.set_panel_colours(i, cols)
        self._dirty = True
        self._cache.pop(i, None)
        self.app.update_dirty()

    def select_panel(self, i):
        self.panel = i
        self.refresh_inspector()
        self.view.redraw()

    # ------------------------------------------------------------ inspector
    def koma_name(self, index: int) -> str:
        """Card name from bin/komatxt.bin ('|' is the game's word separator)."""
        if getattr(self, '_koma_names', None) is None:
            try:
                self._koma_names = bintables.koma_names(self.app.root_data) if self.app.root_data else []
            except (ValueError, KeyError, OSError):
                self._koma_names = []
        names = self._koma_names
        return names[index].replace('|', ' ').strip() if 0 <= index < len(names) else ''

    def refresh_inspector(self):
        ins = self.inspector
        ins.clear()
        if not self.kf:
            ins.section('Koma')
            ins.text('Choose a Koma from the list to edit its artwork, shape, '
                     'upgrades, and available moves.')
            ins.section('Evidence')
            ins.evidence('Panel art', 'Direct', 'DSTX v1 flags 0x04 rebuilds byte-exactly on 898/898 files')
            ins.evidence('Card shapes', 'Direct', 'kshape.bin 66 shapes / koma.bin 890 cards rebuild byte-exactly')
            ins.evidence('Mission rewards', 'Direct', 'J-Galaxy mission reward grant IDs')
            ins.evidence('Koma evolution / purchase', 'Direct',
                         'J-Power type-1 cells, ov05 021653AC/021646F4; '
                         'full prerequisites and physical UI positions remain unproven')
            return
        k = self.kf
        ins.section('Asset', note=self.path.split('|')[-1])
        ins.value('Panels', str(len(k.panels)))
        ins.value('Tiles', str(k.tile_count), tip='The first tile is reserved.')
        ins.value('Palette', f'{k.image.banks} color group(s), 16 colors each')
        state = []
        if self._dirty:
            state.append('art edited')
        if self._cards_dirty:
            state.append('Koma shape changed')
        if self._shape_dirty:
            state.append('shared shape changed')
        if self._jpower_dirty:
            state.append('upgrade costs changed')
        ins.value('Changes', ('● ' + ', '.join(state) + ', ready to apply') if state else 'No changes',
                  colour=T.WARN if state else T.MUTED)
        self._inspect_card(ins)
        if self._source_art_unillustrated:
            ins.section('Artwork not provided',
                        note='This Koma uses a blank placeholder in the original game.')
            ins.value('Original source', self.path.split('|')[-1], colour=T.WARN)
            ins.value('Visible artwork', 'Flat-fill placeholder; neither panel contains an illustration',
                      colour=T.WARN)
            ins.text('The game does not include finished artwork for this Koma. '
                     'You can import new artwork or edit the existing placeholder.')
            if self.card is not None and self.card.index == 889:
                ins.value('Other source', 'Dr. Mashirito card #428: ds_09.dtx (different support Koma)')
                ins.buttons(('View different Mashirito 2-Koma (#428)',
                             lambda: self.app.open_koma_card(428)))
        if k.panels:
            p = k.panels[self.panel]
            ins.section(f'Panel {self.panel}' + (f'  (label {self.panel + 1})' if self._card_mode() else ''))
            ins.value('Size', f'{p.size[0]}×{p.size[1]} px ({p.width_tiles}×{p.height_tiles} tiles)')
            ins.value('Tiles', f'{p.first_tile}..{p.first_tile + p.tile_count - 1}')
        ins.section('Palette', note='Click: paint colour. Double-click: edit colour. Index 0 is transparent.')
        ins.widget(self._swatches)
        ins.value('Colour', f'{self.colour}  {hx4(k.image.palettes[0][self.colour])}')
        if self._problems:
            ins.section('Problems')
            for problem, level in self._problems:
                ins.value('Warning' if level == 'warn' else 'Issue', problem,
                          colour=T.BAD if level == 'bad' else T.WARN if level == 'warn' else T.MUTED)
        ins.section('Evidence')
        ins.evidence('Panel art', 'Direct', 'byte-exact rebuild 898/898; panel edits leave neighbours intact')
        ins.evidence('Card shape', 'Direct', 'kshape.bin / koma.bin byte-exact; occupancy masks match all 66 shapes')
        ins.evidence('Card ↔ art', 'Direct', 'prefix table 0x0209E840 + art index (FUN_020790F0); '
                                              'art index = file number')
        ins.evidence('J-Power card unlocks', 'Direct',
                     'bin/jpower.bin type-1 target at cell+4, ov05 021646F4; '
                     'source family records read below')

    def _inspect_card(self, ins):
        if self.cat is None:
            ins.section('Card')
            ins.value('Tables', self.cat_error or 'bin/kshape.bin / bin/koma.bin not found', colour=T.BAD)
            return
        ins.section('Card (bin/koma.bin)', note='Selecting a variant changes this card; editing a shared variant affects its users.')
        if not self.card_choices:
            ins.text('This artwork is not assigned to a Koma. You can still edit or export it.')
            return
        if len({c.index for c, _ in self.card_choices}) > 1:
            labels = [f'{c.index}  (series {c.series_id})' for c, _ in self.card_choices]
            self._card_var = tk.StringVar(value=next(l for l in labels if l.startswith(f'{self.card.index} ')))
            ins.combo('Card', self._card_var, labels, 'Series ids with identical panel counts cannot be told apart '
                      'yet; every candidate is listed', on_change=lambda: self._pick_card(self._card_var.get()),
                      width=18)
        else:
            ins.value('Card', str(self.card.index))
        c = self.card
        name = self.koma_name(c.index)
        if name:
            ins.value('Name', name, tip='bin/komatxt.bin word 0 of record ' + str(c.index))
        cands = self.cat.series.get(c.series_id, [])
        ins.value('Series id', f'{c.series_id}  → ' + (' / '.join(cands) if cands else '?'),
                  colour=T.WARN if len(cands) != 1 else None,
                  tip='byte +4; prefix inferred from panel-count sequences')
        ins.value('Art index', str(c.art_index))
        s = self._shape()
        if s:
            ins.value('Shape', f'#{s.index}: size {s.size}, variant {s.variant}  ({s.bounds[0]}×{s.bounds[1]} cells)')
            for p in s.problems():
                ins.value('Anomaly', p, colour=T.BAD)
        ins.evidence('Additional Koma data', 'Limited',
                     'Original 12-byte Koma entry: ' + bytes(c.raw).hex(' ') +
                     '. Unidentified fields are preserved unchanged.')
        if c.raw[6] == passivekoma.PASSIVE_KIND:
            self._inspect_passive_ability(ins, c)
        else:
            self._inspect_linked_moves(ins, c)
        self._inspect_jpower(ins, c)
        if s:
            ins.section(f'Shape picker ({s.size} cells)', note='Click a shape. The Shapes tab below lists all 66.')
            ins.widget(self._picker)

    def _inspect_jpower(self, ins, card):
        """Show the original J-Power family and type-1 Koma purchase links."""
        if self._jpower is None:
            ins.value('J-Power', self._jpower_error or 'No source table', colour=T.WARN)
            return
        family = self._jpower.family(card.index)
        if family is None:
            ins.section('J-Power evolution / purchase')
            ins.value('Upgrades', 'No known upgrade path for this Koma')
            return
        root_id = family.root_card
        unlocks = family.koma_targets
        ins.section('Koma upgrades and costs',
                    note='Choose an upgrade to see what it unlocks and costs.')
        ins.value('Family root', f'#{root_id}: {self.koma_name(root_id)}')
        ins.value('Known Koma unlocks', str(len(unlocks)))
        ins.value('Other unlock kinds', str(sum(c.active and c.kind != 1 for c in family.cells)))
        if card.index != root_id:
            ins.buttons(('View base Koma', lambda idx=root_id: self.app.open_koma_card(idx)))
        if not unlocks:
            return
        choices = [f'{self.koma_name(c.target_id) or "Koma"} (#{c.target_id})'
                   for c in unlocks]
        lookup = dict(zip(choices, unlocks))
        prior = getattr(self, '_jpower_selected', '')
        initial = next((k for k, c in lookup.items() if c.target_id == card.index), None)
        chosen = prior if prior in lookup and card.index == root_id else (initial or choices[0])
        self._jpower_selected = chosen
        self._jpower_choice_var = tk.StringVar(value=chosen)
        def select():
            self._jpower_selected = self._jpower_choice_var.get()
            self.refresh_inspector()
        ins.combo('Unlock link', self._jpower_choice_var, choices,
                  'Choose the Koma that becomes available after this upgrade.', on_change=select, width=40)
        cell = lookup[chosen]
        ins.value('Selected target', f'#{cell.target_id} · {self.koma_name(cell.target_id)}')
        ins.value('Upgrade costs', ', '.join(map(str, cell.prices)),
                  tip='Six resource amounts. The game data does not identify their names yet.')
        ins.evidence('Other unlock requirements', 'Unknown',
                     f'Original group {cell.group}, slot {cell.slot}; '
                     f'gate 0x{cell.gate_raw:02X}; placement 0x{cell.placement_raw:02X}; '
                     f'file position 0x{cell.offset:05X} in bin/jpower.bin')
        ins.buttons(('View upgraded Koma', lambda idx=cell.target_id: self.app.open_koma_card(idx)),
                    ('Change upgrade costs…', lambda c=cell: self._edit_jpower_costs(c)))
        ins.evidence('J-Power Koma link', 'Direct',
                     'ov05 021653AC indexes 0x130 rows / 0x14 cells; '
                     '02164234 tests kind, 021646F4 grants kind=1 target at +4 via 02075F98')
        ins.evidence('Six resource costs', 'Direct',
                     'ov05 02164458 reads six consecutive u16 costs from cell +8; '
                     'resource name/meaning not inferred')
        ins.evidence('Upgrade dependencies', 'Unknown',
                     'ov05 0216458C traverses previous rows and placement modifiers; '
                     'family grouping does not prove a linear prerequisites chain')

    def _edit_jpower_costs(self, cell):
        if self._jpower is None:
            return
        initial = ', '.join(map(str, cell.prices))
        raw = simpledialog.askstring('Upgrade costs',
                                     'Enter six costs (0–65535), separated by commas.\n'
                                     'Resource names are not confirmed. Only these costs will change.',
                                     initialvalue=initial, parent=self.app)
        if raw is None:
            return
        try:
            values = [int(v.strip()) for v in raw.replace(',', ' ').split()]
            updated = self._jpower.replace_costs(cell.row, cell.group, cell.slot, values)
        except (ValueError, IndexError) as exc:
            messagebox.showerror('J-Power costs', str(exc), parent=self.app)
            return
        if updated.raw == self._jpower.raw:
            return
        self.checkpoint('edit J-Power resource costs')
        self._jpower = updated
        self._jpower_dirty = updated.raw != self.app.root_data.read(jpower.PATH)
        self.refresh_inspector()
        self.app.update_dirty()
        self.app.status.set('Upgrade costs changed. Select Apply, then Save to keep your changes.')

    def _inspect_passive_ability(self, ins, card):
        """Decoded original ability text and numeric descriptor, never invented bonuses."""
        ins.section('Passive Koma ability')
        if self._passive_catalog is None:
            ins.value('Source', self._passive_error or 'ability tables unavailable',
                      colour=T.BAD)
            return
        try:
            ability = self._passive_catalog.for_card(card)
        except ValueError as exc:
            ins.value('Ability', str(exc), colour=T.BAD)
            return
        if ability is None:
            return
        ins.value('Ability ID', str(ability.id))
        ins.value('Name', ability.display_name or '(blank source text)',
                  tip=f'bin/ability_t.bin record {ability.id}, string 0; raw: {ability.name!r}')
        for index, line in enumerate(ability.description_lines, 1):
            if line:
                ins.value(f'Description {index}', line.replace('|', ' '),
                          tip=f'bin/ability_t.bin record {ability.id}, string {index}; raw: {line!r}')
        meta = self._passive_catalog.semantics[ability.id]
        ins.section('What this ability does',
                    note='ROM-backed descriptions; precise behavior is labeled by verification status.')
        ins.value('Readable name', meta['name'])
        ins.value('Gameplay effect', meta['mechanic'])
        ins.value('Affects', ', '.join(meta['domains']))
        ins.value('Verification', meta['verification'],
                  colour=T.WARN if meta['verification'] != 'direct native runtime path' else None)
        ins.value('Koma using it', str(meta['assigned_count']),
                  tip='Original project Koma IDs: ' + ', '.join(map(str, meta['used_by_koma'])))
        if meta['notes']:
            ins.value('Research caution', meta['notes'], colour=T.WARN)
        if meta['raw_hex'] != ability.raw.hex(' '):
            ins.value('Changed descriptor', 'Raw ability bytes differ from the researched catalog.',
                      colour=T.WARN)
        ins.evidence('Gameplay mechanic', 'Direct' if meta['verification'] == 'direct native runtime path' else 'Limited',
                     'Code: ' + ', '.join(meta['code_addresses']) +
                     '. Full evidence: docs/Research/PASSIVE_ABILITY_57_ENUMERATION_2026-11-23.md')
        ins.section('Native ability descriptor',
                    note='Original 4-byte record; unchanged to preserve native behavior.')
        ins.value('Category +0', str(ability.category),
                  tip='Original dispatch family: FUN_02077768, byte[0]. Numeric identity retained.')
        ins.value('Subtype +1', str(ability.subtype),
                  tip='Original dispatch subtype; category2 uses PTR_FUN_0209F544[subtype].')
        ins.value('Parameter +2', f'{ability.parameter_raw} (signed {ability.parameter_signed})',
                  tip='Native raw byte. The effect unit/scale is not uniformly established.')
        ins.value('Reserved +3', str(ability.raw[3]))
        ins.evidence('Additional ability data', 'Limited',
                     f'Original ability bytes: {ability.raw.hex(" ")}; '
                     f'bin/ability.bin, bytes [{ability.id*4}:{ability.id*4+4}]')
        ins.evidence('Ability ID', 'Direct',
                     'bin/koma.bin type2 +0x07; main FUN_02077768 indexes ability.bin by card+0x41')
        ins.evidence('Descriptions', 'Direct',
                     'bin/ability_t.bin: 57 groups × 3 original CP932 strings')
        ins.evidence('Stat magnitude', 'Limited',
                     'Only raw parameter bytes shown; no fabricated percent, HP, SP or duration units')

    def _inspect_linked_moves(self, ins, card):
        """Read-only, original game source links; no inferred attack names."""
        ins.section('Moves (BIN / ALMT)', note='Card size determines Special A/B or support action')
        if card.raw[6] == 2:
            ins.text('Passive Koma provide abilities rather than battle or support moves.')
            return
        svc = self.app._move_xref() if hasattr(self.app, '_move_xref') else None
        if svc is None:
            msg = getattr(self.app, '_move_xrefs_error', '') or 'Move lookup unavailable'
            ins.value('Cross-reference', msg, colour=T.WARN)
            return
        try:
            linked = svc.card_moves(card)
        except (ValueError, KeyError, OSError) as exc:
            ins.value('Cross-reference', str(exc), colour=T.BAD)
            return
        self._move_link_choices = {}
        ins.value('Character', f'{svc.character_name(linked[0].form)} ({linked[0].form})')
        ins.value('Animation file', linked[0].almt_member)
        if card.raw[6] == 0:
            specs = {x.variant: x for x in linked if x.category == 'battle-special'}
            for variant in ('A', 'B'):
                x = specs.get(variant)
                if x is not None:
                    title = x.text.display_title if x.text else ''
                    ins.value(f'Special {variant}', f'{title or "(blank source title)"}  '
                              f'[0x{x.resource_id:08X}]',
                              tip=f'{x.text.source} / record {x.text.record}, '
                                  f'title slot {x.text.title_slot}' if x.text else '')
                    if x.text:
                        ins.value(f'Type {variant}', x.text.type_label or '(blank BIN type)')
                        ins.value(f'Description {variant}',
                                  x.text.display_description or '(none in BIN)')
            if len(specs) == 2:
                ins.buttons(('Open Special A', lambda x=specs['A']:
                             self.app.open_move_resource(x.form, x.resource_id, x.almt_member, card_index=card.index)),
                            ('Open Special B', lambda x=specs['B']:
                             self.app.open_move_resource(x.form, x.resource_id, x.almt_member, card_index=card.index)))
            ins.value('Shared moves', f'{len(linked)-len(specs)} moves available to this character', colour=T.MUTED)
        else:
            x = linked[0]
            title = x.text.display_title if x.text else ''
            ins.value('Support action', f'{title or "(blank source title)"}  [0x{x.resource_id:08X}]')
            if x.text:
                ins.value('Type', x.text.type_label or '(blank BIN type)')
                ins.value('Description', x.text.display_description or '(none in BIN)')
                ins.value('Text source', f'{x.text.source} row {x.text.record} / '
                          f'title slot {x.text.title_slot}')
            ins.buttons(('Open support move', lambda x=x:
                         self.app.open_move_resource(x.form, x.resource_id, x.almt_member, card_index=card.index)))
        for x in linked:
            label = f'0x{x.offset:02X}  {x.display_name}  [{x.duration} ticks]'
            self._move_link_choices[label] = x
        options = list(self._move_link_choices)
        if options:
            self._move_link_var = tk.StringVar(value=options[-1] if card.raw[6] == 0 else options[0])
            ins.combo('Go to move', self._move_link_var, options,
                      'Source move identity and authored ticks, not observed runtime duration',
                      width=34)
            ins.buttons(('Open selected ALMT move', self._open_linked_move))
        ins.evidence('Card ? ALMT', 'Direct',
                     'koma.bin +6 kind, +7 roster, +8 size; ROM resource offsets and actual AMT IDs')
        ins.evidence('Move ? BIN', 'Direct',
                     'chr_b_t.bin 53-slot or chr_s_t.bin 9-slot self-relative text definitions')

    def _open_linked_move(self):
        x = getattr(self, '_move_link_choices', {}).get(self._move_link_var.get())
        if x is not None:
            return self.app.open_move_resource(x.form, x.resource_id, x.almt_member,
                                               card_index=self.card.index if self.card else None)
        return False

    def _picker(self, parent):
        f = tk.Frame(parent, bg=T.PANEL)
        cur = self._shape()
        group = self.cat.shapes.groups[cur.size - 1]
        cell = int(6 * self.k)
        for i, s in enumerate(group):
            cv = tk.Canvas(f, width=cell * kshape.COLS + 6, height=cell * kshape.ROWS + 6, bg=T.CANVAS_BG, highlightthickness=2,
                           highlightbackground=T.ACCENT if s.index == cur.index else T.PANEL)
            for cx, cy, _ in s.coordinates():
                cv.create_rectangle(3 + cx * cell, 3 + cy * cell, 3 + (cx + 1) * cell - 1, 3 + (cy + 1) * cell - 1,
                                    fill=T.BAD if s.problems() else T.GOOD, outline='')
            cv.grid(row=i // 7, column=i % 7, padx=2, pady=2)
            cv.bind('<Button-1>', lambda e, ss=s: self.set_shape(ss.size, ss.variant))
            T.Tooltip(cv, f'shape {s.index}: variant {s.variant}' + (' — ' + s.problems()[0] if s.problems() else ''))
        return f

    def _swatches(self, parent):
        f = tk.Frame(parent, bg=T.PANEL)
        pal = self.kf.image.palettes[0]
        cell = int(18 * self.k)
        for i, v in enumerate(pal):
            r, g, b = dsigmod.rgb555_to_rgb(v)
            c = tk.Canvas(f, width=cell, height=cell, highlightthickness=2,
                          highlightbackground=T.ACCENT if i == self.colour else T.PANEL, bg=f'#{r:02X}{g:02X}{b:02X}')
            if i == 0:
                c.create_line(0, cell, cell, 0, fill=T.BAD)
            c.grid(row=i // 8, column=i % 8, padx=1, pady=1)
            c.bind('<Button-1>', lambda e, n=i: self._pick_colour(n))
            c.bind('<Double-Button-1>', lambda e, n=i: self._edit_colour(n))
            T.Tooltip(c, f'{i}: {hx4(v)}')
        return f

    def _pick_colour(self, n):
        self.colour = n
        if self.tool.get() == 'select':
            self.tool.set('pencil')
        self.refresh_inspector()
        self.view.redraw()

    def _edit_colour(self, n):
        r, g, b = dsigmod.rgb555_to_rgb(self.kf.image.palettes[0][n])
        res = colorchooser.askcolor(f'#{r:02X}{g:02X}{b:02X}', title=f'Palette index {n}')
        if not res or not res[0]:
            return
        self.checkpoint('edit palette')
        self.kf.image.palettes[0][n] = dsigmod.rgb_to_rgb555(*[int(c) for c in res[0]])
        self.kf.image_dirty = True
        self._dirty = True
        self._cache.clear()
        self.refresh()
        self.app.update_dirty()

    # ------------------------------------------------------------ import / export
    def export_panel(self):
        if not self.kf:
            return
        stem = self.path.split('/')[-1].rsplit('.', 1)[0]
        out = filedialog.asksaveasfilename(defaultextension='.png', initialfile=f'{stem}_p{self.panel}.png',
                                           filetypes=[('PNG', '*.png')])
        if out:
            img = self.kf.panel_image(self.panel)
            images.save_png(img, self.kf.image.palettes, Path(out))
            self.app.status.set(f'Exported panel {self.panel} → {out}')

    def export_all(self):
        if not self.kf:
            return
        d = filedialog.askdirectory(title='Folder for the panel PNGs')
        if not d:
            return
        stem = self.path.split('/')[-1].rsplit('.', 1)[0]
        for i in range(len(self.kf.panels)):
            images.save_png(self.kf.panel_image(i), self.kf.image.palettes, Path(d) / f'{stem}_p{i}.png')
        self.app.status.set(f'Exported {len(self.kf.panels)} panels → {d}')

    def card_image(self) -> Image.Image | None:
        """RGBA picture of the art laid out on its card shape (cells touching, no gaps)."""
        s = self._shape()
        if not s:
            return None
        cols, rows = s.bounds
        img = Image.new('RGBA', (cols * CELL, rows * CELL), (0, 0, 0, 0))
        for cx, cy, label in s.coordinates():
            if label - 1 < len(self.kf.panels):
                img.alpha_composite(self._panel_rgba(label - 1), (cx * CELL, cy * CELL))
        return img

    def export_card(self):
        img = self.card_image() if self.kf else None
        if img is None:
            self.app.status.set('No card shape for this art.')
            return
        stem = self.path.split('/')[-1].rsplit('.', 1)[0]
        out = filedialog.asksaveasfilename(defaultextension='.png', initialfile=f'{stem}_card.png',
                                           filetypes=[('PNG', '*.png')])
        if out:
            img.save(out)
            self.app.status.set(f'Exported card layout → {out}')

    def import_panel(self):
        if not self.kf:
            return
        src = filedialog.askopenfilename(filetypes=[('PNG', '*.png')])
        if not src:
            return
        w, h = self.kf.panels[self.panel].size
        warn: list[str] = []
        try:
            img = images.load_png(Path(src), self.kf.image.palettes, 0, 0, warn)
        except (OSError, ValueError) as exc:
            messagebox.showerror('Import panel', str(exc))
            return
        if (img.width, img.height) != (w, h):
            messagebox.showerror('Import panel', f'The PNG is {img.width}×{img.height}; panels are {w}×{h}.')
            return
        self.checkpoint('import panel')
        self.kf.set_panel_colours(self.panel, [v & 15 for v in img.pixels])
        self._dirty = True
        self._cache.pop(self.panel, None)
        self.refresh()
        self.app.update_dirty()
        self.app.status.set(f'Imported panel {self.panel} from {src}' + (f' ({warn[0]})' if warn else ''))

    # ------------------------------------------------------------ undo / apply
    def doc(self):
        return f'koma:{self.path}' if self.kf else None

    def snapshot(self):
        if not self.kf:
            return None
        return (self.kf.build(), self.panel, self._dirty,
                self.cat.cards.build() if self.cat else None,
                self.cat.shapes.build() if self.cat else None,
                self._jpower.build() if getattr(self, '_jpower', None) is not None else None)

    def restore(self, snap):
        data, panel, _, cards, shapes = snap[:5]
        purchase_data = snap[5] if len(snap) >= 6 else None
        if purchase_data is not None:
            self._jpower = jpower.parse(purchase_data)
            self._jpower_dirty = purchase_data != self.app.root_data.read(jpower.PATH)
        self.kf = koma.parse(data)
        self.kf.image_dirty = True
        self._dirty = data != getattr(self, '_orig', None)
        if self.cat and shapes is not None:
            self.cat.shapes = kshape.ShapeTable.parse(shapes)
            self._shape_dirty = shapes != self.app.root_data.read(komacards.SHAPES)
        if cards is not None and self.cat:
            self.cat.cards = kshape.CardTable.parse(cards, self.cat.shapes)
            self.card_choices = self.cat.cards_for_art(self.path.split('|')[-1])
            idx = self.card.index if self.card else None
            self.card = next((c for c, _ in self.card_choices if c.index == idx),
                             self.card_choices[0][0] if self.card_choices else None)
            self._cards_dirty = cards != self.app.root_data.read(komacards.CARDS)
        self.panel = min(panel, len(self.kf.panels) - 1)
        self._cache.clear()
        self.refresh()

    def _revert_cards(self):
        if getattr(self, '_jpower_dirty', False):
            self._jpower = jpower.parse(self.app.root_data.read(jpower.PATH))
            self._jpower_dirty = False
        if self.cat and (self._cards_dirty or self._shape_dirty):
            self.cat.shapes = kshape.ShapeTable.parse(self.app.root_data.read(komacards.SHAPES))
            self.cat.cards = kshape.CardTable.parse(self.app.root_data.read(komacards.CARDS), self.cat.shapes)
            self._shape_dirty = False
            self._cards_dirty = False

    @property
    def dirty(self):
        return (self._dirty or self._cards_dirty or self._shape_dirty or
                getattr(self, '_jpower_dirty', False))

    def apply(self):
        if not self.kf or not self.dirty:
            self.app.status.set('Koma: nothing to apply.')
            return
        done = []
        if self._dirty:
            blob = self.kf.build()
            koma.parse(blob)                       # validate before writing
            self.app.root_data.write(self.path, blob)
            self._orig = blob
            self._dirty = False
            done.append('koma.aar')
        if self._shape_dirty and self.cat:
            blob = self.cat.shapes.build()
            checked = kshape.ShapeTable.parse(blob)
            kshape.CardTable.parse(self.cat.cards.build(), checked)
            self.app.root_data.write_file(komacards.SHAPES, blob)
            self._shape_dirty = False
            done.append('bin/kshape.bin')
        if self._cards_dirty and self.cat:
            blob = self.cat.cards.build()
            kshape.CardTable.parse(blob, self.cat.shapes)
            self.app.root_data.write_file(komacards.CARDS, blob)
            self._cards_dirty = False
            done.append('bin/koma.bin')
            # Rebuild reverse card?move references from staged source bytes.
            if hasattr(self.app, '_move_xrefs'):
                self.app._move_xrefs = None
                self.app._move_xrefs_error = ''
        if getattr(self, '_jpower_dirty', False) and self._jpower is not None:
            if self.cat is not None:
                problems = self._jpower.validate_cards(self.cat.cards.cards)
                if problems:
                    messagebox.showerror('J-Power', '; '.join(problems[:5]), parent=self.app)
                    return
            self.app.root_data.write_file(jpower.PATH, self._jpower.build())
            self._jpower_dirty = False
            done.append(jpower.PATH)
        self.refresh()
        if hasattr(self.app, 'roster_browser'):
            self.app.roster_browser.refresh_from_staged()
        self.app.update_dirty()
        self.app.status.set(f'Applied {self.path} → {" + ".join(done)} — Save (Ctrl+S) to write the files.')


def hx4(v):
    return f'0x{v:04X}'

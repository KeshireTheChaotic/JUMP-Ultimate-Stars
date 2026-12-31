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
from tkinter import colorchooser, filedialog, messagebox, ttk

from PIL import Image

from jus_formats import bintables, dsig as dsigmod, jpower, koma, kshape
from jus_package import images, komacards, passivekoma
from jus_package.project import join

from .. import ability_copy, move_copy, names, theme as T, upgrade_copy
from ..widgets.number_form import ask_numbers
from .base import SuiteWorkspace
from app.problems import reason

ARCHIVE = 'koma/koma.aar'
GAP = 8          # strip mode
CGAP = 3         # card mode, between grid cells
CELL = 48


class KomaWorkspace(SuiteWorkspace):
    key = 'koma'
    title = 'Koma'
    browser_title = 'Koma'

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
        for key, label, tip in (('picker', 'Picker', 'Pick a colour from the picture (I)'),
                                ('pencil', 'Pencil', 'Paint with the chosen colour (B)'),
                                ('select', 'Select', 'Select a panel, or drag it to another place (V)')):
            b = ttk.Radiobutton(h, text=label, value=key, variable=self.tool, style='ToolToggle.TRadiobutton',
                                command=lambda: self.view.redraw())
            b.pack(side='right', padx=1)
            T.Tooltip(b, tip)
        ttk.Checkbutton(h, text='Grid', variable=self.show_grid, style='Toolbar.TCheckbutton',
                        command=lambda: self.view.redraw()).pack(side='right', padx=8)
        for key, tip in (('Strip', 'All panels in a row'),
                         ('Card', 'The panels as they lie in a deck')):
            b = ttk.Radiobutton(h, text=key, value=key, variable=self.layout_mode, style='ToolToggle.TRadiobutton',
                                command=self.frame_view)
            b.pack(side='right', padx=1)
            T.Tooltip(b, tip)
        ttk.Button(h, text='Fit', style='Tool.TButton', command=self.frame_view).pack(side='right', padx=4)
        self.view = self.make_viewport(on_draw=self._draw, on_press=self._press, on_drag=self._drag,
                                       on_release=self._release, origin_frac=(0.1, 0.1), zoom=3)
        # Roster Koma view is full height; controls formerly in the bottom
        # strip/dictionary now live in the main toolbar and right inspector.
        t = self.view_panel.header
        # Keep the viewport usable at the minimum window width: all former
        # bottom-dock actions remain available through one compact menu.
        tools = ttk.Menubutton(t, text='Tools ▾', style='Tool.TButton')
        actions = tk.Menu(tools, tearoff=False)
        for caption, action in (
            ('Replace selected panel…', self.import_panel),
            ('Export selected panel…', self.export_panel),
            ('Export all panels…', self.export_all),
            ('Export whole Koma…', self.export_card),
            ('Edit this shape…', self.edit_shape_variant),
            ('New shape…', self.add_shape_variant),
            ('Remove this shape…', self.remove_shape_variant)):
            actions.add_command(label=caption, command=action)
        tools.configure(menu=actions)
        tools.pack(side='right', padx=2)
        T.tool_button(t, 'Apply', self.apply,
                      'Keep the changes. Save writes them (Ctrl+Enter)',
                      style='Accent.TButton')
        self.wrap_bars()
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
                self.app.status.set(f'The Koma pictures could not be read. {reason(exc)}')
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
                'Changes not applied', 'Keep the changes of this Koma?')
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
            messagebox.showerror('Koma', f'This Koma could not be opened.\n{reason(exc)}')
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
        self.app.status.set(f'{names.stem(self.path)}: {len(self.kf.panels)} panels' +
                            ('' if self.card else ', not used by any Koma'))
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
        self.view_panel.set_title(self._title())
        probs = [('A panel is damaged or incomplete.', 'warn')] if self.kf and self.kf.problems() else []
        self._source_art_unillustrated = bool(
            self.kf and self.path and
            komacards.is_unillustrated_original_dt_art(self.path, self.kf.build()))
        if self._source_art_unillustrated:
            probs.append((
                'The game has no picture for this Koma, only plain colours.',
                'warn'))
        shape = self._shape()
        if shape:
            probs += [(p, 'warn') for p in shape_problems(shape)]
            if shape.size != n:
                probs.append((f'The shape has room for {shape.size} panels, but the picture has {n}.', 'bad'))
        if self.kf and not self.card_choices:
            probs.append(('No Koma uses this picture.', 'muted'))
        if len({c.index for c, _ in self.card_choices}) > 1:
            probs.append(('More than one Koma may use this picture. Choose one above.', 'warn'))
        if self.cat_error:
            probs.append(('The Koma list could not be read.', 'bad'))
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
            vp.hud.configure(text='Choose a Koma on the left.')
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
            tag = f'{i + 1}'
            if kind == 'dup':
                tag += ' twice'
            elif kind == 'unplaced':
                tag += ' not placed'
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
        tool = self.tool.get()
        vp.hud.configure(text=f'{len(self.kf.panels)} panels · panel {self.panel + 1} selected' +
                              (f' · colour {self.colour}' if tool != 'select' else ''))

    # Shared shape variants are selected in the right-side Koma Inspector.
    def set_shape(self, size, variant):
        if not (self.cat and self.card and self.kf):
            self.app.status.set('No Koma uses this picture, so it has no shape.')
            return
        if size != len(self.kf.panels):
            self.app.status.set(f'Choose a shape with {len(self.kf.panels)} panels.')
            return
        if (size, variant) == (self.card.size, self.card.variant):
            return
        self.checkpoint('change Koma shape')
        self.cat.cards.set_shape(self.card.index, size, variant, self.cat.shapes)
        self._cards_dirty = self.cat.cards.build() != self.app.root_data.read(komacards.CARDS)
        self.layout_mode.set('Card')
        self.refresh(frame=True)
        self.app.update_dirty()
        self.app.status.set(f'Shape changed to {variant + 1}. Apply to keep it.')

    def _pick_card(self, label):
        for c, _ in self.card_choices:
            if label == self._card_label(c):
                self.card = c
        self.refresh(frame=True)

    def open_card_by_id(self, card_index: int) -> bool:
        """Navigate a text-linked ALMT resource back to its owning Koma art/card."""
        if self.cat is None or not 0 <= card_index < len(self.cat.cards.cards):
            self.app.status.set(f'Koma #{card_index} does not exist')
            return False
        card = self.cat.cards.cards[card_index]
        candidates = self.cat.art_for_card(card)
        if len(candidates) != 1:
            self.app.status.set(f'The picture of Koma #{card_index} could not be found')
            return False
        target = candidates[0]
        if self.path != target or self.kf is None:
            self.load(target.split('|')[-1])
            if self.path != target or self.kf is None:
                return False
        linked = next((c for c, _ in self.card_choices if c.index == card_index), None)
        if linked is None:
            self.app.status.set(f'Koma #{card_index} could not be opened')
            return False
        self.card = linked
        self.refresh(frame=True)
        self.app.status.set(f'Koma #{card_index}: {self.koma_name(card_index)}')
        return True

    # ------------------------------------------------------------ authored shape variants
    def _update_shape_dirty(self):
        if self.cat:
            self._shape_dirty = self.cat.shapes.build() != self.app.root_data.read(komacards.SHAPES)
            self._cards_dirty = self.cat.cards.build() != self.app.root_data.read(komacards.CARDS)

    def _shape_dialog(self, *, create=False):
        if not (self.cat and self.card and self.kf):
            self.app.status.set('Choose a Koma first.')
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
        ttk.Label(f, text='Where each panel lies. 0 is empty, and every panel is used once.').grid(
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
                status.config(text='Use every panel exactly once, and keep them next to each other.')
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
            self.checkpoint('add shape' if create else 'edit shape')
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
            self.app.status.set(f'Shape {new.variant + 1} with {size} panels ' + (
                'added. Test it in the game: new shapes are not proven to work.' if create else 'changed.'))

        controls = ttk.Frame(f)
        controls.grid(row=6, column=0, columnspan=5, sticky='e', pady=(8, 0))
        ttk.Button(controls, text='Cancel', command=dlg.destroy).pack(side='right', padx=(6, 0))
        ttk.Button(controls, text='Create shape' if create else 'Change shape',
                   command=commit).pack(side='right')
        dlg.grab_set()
        dlg.focus_set()

    def edit_shape_variant(self):
        self._shape_dialog(create=False)

    def add_shape_variant(self):
        self._shape_dialog(create=True)

    def remove_shape_variant(self):
        if not (self.cat and self.card and self.kf):
            self.app.status.set('Choose a Koma first.')
            return
        size, variant = self.card.size, self.card.variant
        group = self.cat.shapes.groups[size - 1]
        if len(group) <= 1:
            messagebox.showerror('Remove shape', 'This is the last shape with this number of panels.')
            return
        refs = [c.index for c in self.cat.cards.cards
                if c.size == size and c.variant == variant]
        options = [n for n in range(len(group)) if n != variant]
        replacement = None
        if refs:
            answer = ask_numbers(self.frame, 'Remove shape', [
                ('Use instead', options[0], 0, len(group) - 1, {f'Shape {n + 1}': n for n in options})],
                f'{len(refs)} Koma use this shape. Choose the shape they get instead.')
            if answer is None:
                return
            replacement = answer[0]
        if not messagebox.askyesno('Remove shape', f'Remove shape {variant + 1} with {size} panels?',
                                  parent=self.frame):
            return
        self.checkpoint('remove shape')
        self.cat.shapes.delete_variant(size, variant, self.cat.cards, replacement)
        self._update_shape_dirty()
        self.refresh(frame=True)
        self.app.update_dirty()
        self.app.status.set('Shape removed. Test the Koma in the game.')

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
            raise ValueError('A panel of this shape is missing or used twice. Correct it with Tools, Edit this shape.')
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
                'Shared shape',
                f'{len(users)} Koma use this shape.\n\n'
                'Yes: make a new shape for this Koma only. New shapes are not proven to work in the game.\n'
                'No: change all of these Koma.')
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
        self.app.status.set(f'Panel {panel + 1} moved. Apply to keep it.')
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
                    messagebox.showwarning('Koma shape', 'The panels have to stay next to each other.'
                                           if 'Correct it' not in str(exc) else str(exc))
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
    def _title(self) -> str:
        if not self.path:
            return 'Koma'
        name = self.koma_name(self.card.index) if self.card else ''
        return name or names.stem(self.path)

    def _card_label(self, card) -> str:
        return f'{self.koma_name(card.index) or "Koma"} (#{card.index})'

    def koma_name(self, index: int) -> str:
        """Card name from bin/komatxt.bin ('|' is the game's word separator)."""
        if getattr(self, '_koma_names', None) is None:
            try:
                self._koma_names = bintables.koma_names(self.app.root_data) if self.app.root_data else []
            except (ValueError, KeyError, OSError):
                self._koma_names = []
        titles = self._koma_names
        return titles[index].replace('|', ' ').strip() if 0 <= index < len(titles) else ''

    def refresh_inspector(self):
        """Evidence: DSTX v1 pictures, kshape.bin, koma.bin and jpower.bin rebuild byte-exactly
        (898/898 pictures); art prefix table 0x0209E840 with FUN_020790F0."""
        ins = self.inspector
        ins.clear()
        if not self.kf:
            ins.section('Koma')
            ins.text('Choose a Koma on the left to edit its picture, shape, upgrades and moves.')
            return
        k = self.kf
        state = [text for on, text in ((self._dirty, 'picture'), (self._cards_dirty, 'shape of this Koma'),
                                       (self._shape_dirty, 'shared shape'), (self._jpower_dirty, 'upgrade costs')) if on]
        self._inspect_card(ins)
        if state:
            ins.value('Changed', ', '.join(state), colour=T.WARN)
        if self._source_art_unillustrated:
            ins.section('No picture')
            ins.text('The game has no finished picture for this Koma. You can add one with Tools, Replace selected panel.')
            if self.card is not None and self.card.index == 889:
                ins.buttons(('Open the other Mashirito Koma (#428)', lambda: self.app.open_koma_card(428)))
        if self._problems:
            ins.section('Problems')
            for problem, level in self._problems:
                ins.value('Error' if level == 'bad' else 'Note', problem,
                          colour=T.BAD if level == 'bad' else T.WARN if level == 'warn' else T.MUTED)
        ins.section('Colours', note='Click a colour to paint with it. Double-click to change it. The first one is transparent.')
        ins.widget(self._swatches)

    def _inspect_card(self, ins):
        if self.cat is None:
            ins.section('Koma')
            ins.value('Koma list', 'Could not be read', colour=T.BAD)
            return
        ins.section('Koma')
        if not self.card_choices:
            ins.text('No Koma uses this picture. You can still edit and export it.')
            return
        c = self.card
        if len({choice.index for choice, _ in self.card_choices}) > 1:
            self._card_var = tk.StringVar(value=self._card_label(c))
            ins.combo('Koma', self._card_var, [self._card_label(choice) for choice, _ in self.card_choices],
                      'More than one Koma may use this picture.',
                      on_change=lambda: self._pick_card(self._card_var.get()), width=18)
        else:
            ins.value('Name', self.koma_name(c.index) or '–')
            ins.value('Number', str(c.index))
        s = self._shape()
        ins.value('Kind', {0: 'Battle Koma', 1: 'Support Koma', 2: 'Help Koma'}.get(c.raw[6], '–'))
        ins.value('Panels', str(len(self.kf.panels)))
        # koma.bin fields the research has not named stay as they are
        ins.evidence('Koma record', 'Direct', bytes(c.raw).hex(' '))
        if s:
            ins.section('Shape', note='Click a shape to use it for this Koma.')
            ins.widget(self._picker)
        if c.raw[6] == passivekoma.PASSIVE_KIND:
            self._inspect_passive_ability(ins, c)
        else:
            self._inspect_linked_moves(ins, c)
        self._inspect_jpower(ins, c)

    def _inspect_jpower(self, ins, card):
        """Upgrades of the Koma family. ov05 021653AC (0x130 rows, 0x14 cells), 02164234 (kind),
        021646F4 (what is unlocked), 0216458C (what is needed before), 02164458 (six costs at +8)."""
        if self._jpower is None:
            return
        family = self._jpower.family(card.index)
        if family is None:
            return
        root_id = family.root_card
        unlocks = [c for c in family.cells if c.kind]
        ins.section('Upgrades')
        if card.index != root_id:
            ins.value('Starts from', self.koma_name(root_id) or f'Koma #{root_id}')
            ins.buttons(('Open the first Koma', lambda idx=root_id: self.app.open_koma_card(idx)))
        if not unlocks:
            ins.text('This Koma has no upgrades.')
            return
        root = self.app.root_data
        choices = [upgrade_copy.target(root, self._jpower, c) for c in unlocks]
        lookup = dict(zip(choices, unlocks))
        prior = getattr(self, '_jpower_selected', '')
        initial = next((k for k, c in lookup.items() if c.kind == 1 and c.target_id == card.index), None)
        chosen = prior if prior in lookup and card.index == root_id else (initial or choices[0])
        self._jpower_selected = chosen
        self._jpower_choice_var = tk.StringVar(value=chosen)

        def select():
            self._jpower_selected = self._jpower_choice_var.get()
            self.refresh_inspector()
        ins.combo('Upgrade', self._jpower_choice_var, choices, on_change=select, width=30)
        cell = lookup[chosen]
        ins.value('Costs', upgrade_copy.costs(cell), tip='The game has six kinds of points.')
        needs = upgrade_copy.conditions(root, self._jpower, cell)
        ins.value('Before that', '\n'.join(needs) or 'Nothing')
        ins.buttons(('Change costs…', lambda c=cell: self._edit_jpower_costs(c)),
                    *([('Open this Koma', lambda idx=cell.target_id: self.app.open_koma_card(idx))]
                      if cell.kind == 1 else []))

    def _edit_jpower_costs(self, cell):
        if self._jpower is None:
            return
        values = ask_numbers(self.app, 'Upgrade costs', [
            (f'Points of kind {i + 1}', price, 0, 65535) for i, price in enumerate(cell.prices)],
            'The game shows each kind of points with its own icon.')
        if values is None:
            return
        try:
            updated = self._jpower.replace_costs(cell.row, cell.group, cell.slot, values)
        except (ValueError, IndexError) as exc:
            messagebox.showerror('Upgrade costs', reason(exc, 'These costs cannot be stored.'), parent=self.app)
            return
        if updated.raw == self._jpower.raw:
            return
        self.checkpoint('change upgrade costs')
        self._jpower = updated
        self._jpower_dirty = updated.raw != self.app.root_data.read(jpower.PATH)
        self.refresh_inspector()
        self.app.update_dirty()
        self.app.status.set('Upgrade costs changed. Apply to keep them.')

    def _inspect_passive_ability(self, ins, card):
        ins.section('Ability')
        if self._passive_catalog is None:
            ins.value('Ability', 'Could not be read', colour=T.BAD)
            return
        try:
            ability = self._passive_catalog.for_card(card)
        except ValueError:
            ins.value('Ability', 'Not in the game data', colour=T.BAD)
            return
        if ability is None:
            return
        meta = self._passive_catalog.semantics[ability.id]
        ins.value('Name', ability.display_name if ability.display_name.isascii() and ability.display_name
                  else meta['name'] or '–')
        text = ability_copy.description(ability)
        if text:
            ins.value('Description', text)
        # The amounts belong to the original descriptor; a changed one may differ.
        detail = ability_copy.detail(ability) if meta['raw_hex'] == ability.raw.hex(' ') else ''
        if detail:
            ins.value('In detail', detail)
        ins.evidence('Ability', meta['verification'], 'bin/ability.bin, main FUN_02077768; ' +
                     ', '.join(meta['code_addresses']))

    def _inspect_linked_moves(self, ins, card):
        """Moves of the card. koma.bin +6 kind, +7 roster, +8 size; texts from chr_b_t.bin and chr_s_t.bin."""
        ins.section('Moves')
        svc = self.app._move_xref() if hasattr(self.app, '_move_xref') else None
        if svc is None:
            ins.value('Moves', 'Could not be read', colour=T.WARN)
            return
        try:
            linked = svc.card_moves(card)
        except (ValueError, KeyError, OSError):
            ins.value('Moves', 'The animations of this Koma are missing', colour=T.BAD)
            return
        ins.value('Character', svc.character_name(linked[0].form) or linked[0].form)

        def open_move(x):
            return self.app.open_move_resource(x.form, x.resource_id, x.almt_member, card_index=card.index)
        named = [x for x in linked if x.category in ('battle-special', 'support-action')]
        for x in named:
            caption = {'A': 'Special A', 'B': 'Special B'}.get(x.variant, 'Support move')
            ins.value(caption, x.text.display_title if x.text and x.text.display_title else '–')
            if x.text and x.text.type_label:
                ins.value('', x.text.type_label.replace('|', ' '))
            if x.text and x.text.display_description:
                ins.value('', x.text.display_description)
        ins.buttons(*(({'A': 'Open special A', 'B': 'Open special B'}.get(x.variant, 'Open support move'),
                       lambda x=x: open_move(x)) for x in named))
        if card.raw[6] != 0:
            self._move_link_choices = {}
            return
        self._move_link_choices = {f'{move_copy.button(x.resource_id)}, {x.duration} frames': x for x in linked}
        options = list(self._move_link_choices)
        self._move_link_var = tk.StringVar(value=options[0])
        ins.combo('All moves', self._move_link_var, options, width=30)
        ins.buttons(('Open this move', self._open_linked_move))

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
            T.Tooltip(cv, ' '.join([f'Shape {s.variant + 1}'] + [f'· {p}' for p in shape_problems(s)]))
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
            T.Tooltip(c, 'Transparent' if i == 0 else f'Colour {i}')
        return f

    def _pick_colour(self, n):
        self.colour = n
        if self.tool.get() == 'select':
            self.tool.set('pencil')
        self.refresh_inspector()
        self.view.redraw()

    def _edit_colour(self, n):
        r, g, b = dsigmod.rgb555_to_rgb(self.kf.image.palettes[0][n])
        res = colorchooser.askcolor(f'#{r:02X}{g:02X}{b:02X}', title=f'Colour {n}')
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
        out = filedialog.asksaveasfilename(defaultextension='.png', initialfile=f'{stem}_panel{self.panel + 1}.png',
                                           filetypes=[('PNG', '*.png')])
        if out:
            img = self.kf.panel_image(self.panel)
            images.save_png(img, self.kf.image.palettes, Path(out))
            self.app.status.set(f'Panel {self.panel + 1} exported to {out}')

    def export_all(self):
        if not self.kf:
            return
        d = filedialog.askdirectory(title='Folder for the pictures')
        if not d:
            return
        stem = self.path.split('/')[-1].rsplit('.', 1)[0]
        for i in range(len(self.kf.panels)):
            images.save_png(self.kf.panel_image(i), self.kf.image.palettes, Path(d) / f'{stem}_panel{i + 1}.png')
        self.app.status.set(f'{len(self.kf.panels)} panels exported to {d}')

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
            self.app.status.set('No Koma uses this picture, so it has no shape.')
            return
        stem = self.path.split('/')[-1].rsplit('.', 1)[0]
        out = filedialog.asksaveasfilename(defaultextension='.png', initialfile=f'{stem}.png',
                                           filetypes=[('PNG', '*.png')])
        if out:
            img.save(out)
            self.app.status.set(f'Koma exported to {out}')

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
            messagebox.showerror('Replace panel', reason(exc, 'The file is not a picture that the Editor can read.'))
            return
        if (img.width, img.height) != (w, h):
            messagebox.showerror('Replace panel', f'The picture has to be {w}×{h} pixels. This one is {img.width}×{img.height}.')
            return
        self.checkpoint('replace panel')
        self.kf.set_panel_colours(self.panel, [v & 15 for v in img.pixels])
        self._dirty = True
        self._cache.pop(self.panel, None)
        self.refresh()
        self.app.update_dirty()
        self.app.status.set(f'Panel {self.panel + 1} replaced' + (f' ({warn[0]})' if warn else ''))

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
            self.app.status.set('There are no changes to apply.')
            return
        if self._dirty:
            blob = self.kf.build()
            koma.parse(blob)                       # validate before writing
            self.app.root_data.write(self.path, blob)
            self._orig = blob
            self._dirty = False
        if self._shape_dirty and self.cat:
            blob = self.cat.shapes.build()
            checked = kshape.ShapeTable.parse(blob)
            kshape.CardTable.parse(self.cat.cards.build(), checked)
            self.app.root_data.write_file(komacards.SHAPES, blob)
            self._shape_dirty = False
        if self._cards_dirty and self.cat:
            blob = self.cat.cards.build()
            kshape.CardTable.parse(blob, self.cat.shapes)
            self.app.root_data.write_file(komacards.CARDS, blob)
            self._cards_dirty = False
            # Rebuild reverse card?move references from staged source bytes.
            if hasattr(self.app, '_move_xrefs'):
                self.app._move_xrefs = None
                self.app._move_xrefs_error = ''
        if getattr(self, '_jpower_dirty', False) and self._jpower is not None:
            if self.cat is not None:
                problems = self._jpower.validate_cards(self.cat.cards.cards)
                if problems:
                    messagebox.showerror('Koma upgrades', '\n'.join(problems[:5]), parent=self.app)
                    return
            self.app.root_data.write_file(jpower.PATH, self._jpower.build())
            self._jpower_dirty = False
        self.refresh()
        if hasattr(self.app, 'roster_browser'):
            self.app.roster_browser.refresh_from_staged()
        self.app.update_dirty()
        self.app.status.set('Koma applied. Save (Ctrl+S) writes it.')


def shape_problems(shape) -> list[str]:
    """Panels a shape uses twice or not at all."""
    used = [n for n in shape.cells if n]
    return [f'Panel {n} is used twice.' for n in sorted(set(used)) if used.count(n) > 1] + [
        f'Panel {n} is not used.' for n in range(1, shape.size + 1) if n not in used]

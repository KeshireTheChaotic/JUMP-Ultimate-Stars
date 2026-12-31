"""Editor for the objects of a stage (fields and offsets: jus_formats.stageauthoring)."""
from __future__ import annotations

import tkinter as tk
from tkinter import ttk, messagebox

from jus_formats.stageauthoring import StageObjects
from .. import stage_copy, theme as T

class _Entry(ValueError):
    """A typing error, worded for the user."""


GROUPS = (
    ('spawns', 'Items and J-Symbols', ('spawner', 'itemweights', 'itemjpower', 'itemcategory', 'item', 'symbol')),
    ('triggers', 'Switches and hazards', ('trigger', 'gimmick', 'gimmick-visual')),
    ('collisions', 'Collision areas and walls', ('collider', 'wallhp')),
    ('physics', 'Moving platforms', ('floor', 'floor-shape', 'path', 'conveyor')),
    ('grips', 'Grip points', ('grip',)),
)


class MapObjectsPanel(ttk.Frame):
    """Changes stay in the Editor until Apply and Save."""
    EMPTY = 'Choose an object in the list or in the stage.'

    def __init__(self, workspace, parent):
        super().__init__(parent)
        self.ws = workspace
        self.model = StageObjects()
        self.selected: tuple[str, int] | None = None
        self.fields: dict[str, tk.StringVar] = {}
        self._shown: dict[str, str] = {}
        listing = ttk.Frame(self)
        listing.pack(side='left', fill='both', expand=True, padx=6, pady=5)
        self.tree = ttk.Treeview(listing, columns=('position',), show='tree headings', height=7)
        self.tree.heading('#0', text='Object')
        self.tree.column('#0', width=int(225 * workspace.k), stretch=True)
        self.tree.heading('position', text='Position')
        self.tree.column('position', width=int(95 * workspace.k), stretch=False)
        sb = ttk.Scrollbar(listing, orient='vertical', command=self.tree.yview)
        self.tree.configure(yscrollcommand=sb.set)
        self.tree.pack(side='left', fill='both', expand=True)
        sb.pack(side='right', fill='y')
        self.tree.bind('<<TreeviewSelect>>', self._selected)
        side = ttk.Frame(self, width=int(260 * workspace.k))
        side.pack(side='right', fill='y', padx=6, pady=5)
        self.header = ttk.Label(side, text=self.EMPTY, font=T.UI_BOLD, wraplength=int(240 * workspace.k))
        self.header.pack(fill='x', pady=3)
        actions = ttk.Frame(side)
        actions.pack(side='bottom', fill='x', pady=4)      # stays visible when the form is long
        self.detail = ttk.Frame(side)
        self.detail.pack(fill='x', expand=False)
        ttk.Button(actions, text='Change', command=self.commit).pack(side='left', padx=(0, 6))
        copy = ttk.Button(actions, text='Duplicate', command=self.clone)
        copy.pack(side='left')
        T.Tooltip(copy, 'Add a copy of this object to the stage. Test it in the game: added objects are not proven to work.')
        self.pack(fill='both', expand=True)

    def load(self, mob: bytes | None, geo: bytes | None):
        self.model = StageObjects(mob, geo)
        self.selected = None
        self.refresh()

    def refresh(self, select=None):
        sel = select if select is not None else self.selected
        self.tree.delete(*self.tree.get_children())
        records = [r for r in self.model.records() if r.kind not in stage_copy.HIDDEN_KINDS]
        for group, title, kinds in GROUPS:
            entries = [rec for rec in records if rec.kind in kinds]
            parent = self.tree.insert('', 'end', f'group:{group}', text=f'{title} ({len(entries)})', open=True)
            for item in entries:
                iid = f'{item.kind}:{item.index}'
                fields = self.model.fields(item.kind, item.index)
                xy = (f'{stage_copy.number(fields["x"])}, {stage_copy.number(fields["y"])}'
                      if 'x' in fields and 'y' in fields else '')
                self.tree.insert(parent, 'end', iid, text=stage_copy.title(self.model, item.kind, item.index), values=(xy,))
        if sel and self.tree.exists(f'{sel[0]}:{sel[1]}'):
            self.tree.selection_set(f'{sel[0]}:{sel[1]}')
            self.tree.see(f'{sel[0]}:{sel[1]}')
        else:
            self.selected = None
            self._render()

    def _selected(self, _evt=None):
        current = self.tree.selection()
        if not current or current[0].startswith('group:'):
            return
        kind, i = current[0].split(':')
        self.selected = kind, int(i)
        self._render()
        self.ws.focus = 'objects'
        self.ws.app._update_undo_label()
        # Selection is mirrored in the viewport and panned into view if needed.
        self.ws.focus_map_object(kind, int(i))
        self.ws.view.redraw()

    def _render(self):
        for child in self.detail.winfo_children():
            child.destroy()
        self.fields = {}
        self._shown = {}
        if not self.selected:
            self.header.configure(text=self.EMPTY)
            return
        kind, i = self.selected
        self.header.configure(text=stage_copy.title(self.model, kind, i))
        gimmick = self.model.m.gimmicks[i].type_id if kind in ('trigger', 'gimmick', 'gimmick-visual') else None
        shown = [(name, value, caption) for name, value in self.model.fields(kind, i).items()
                 if (caption := stage_copy.field(name, gimmick)) is not None]
        pairs = 1 if len(shown) < 6 else 2                  # a long form gets two columns
        for n, (name, value, caption) in enumerate(shown):
            row, column = n // pairs, n % pairs * 2
            ttk.Label(self.detail, text=caption).grid(row=row, column=column, sticky='w', pady=2,
                                                      padx=(12 if column else 0, 6))
            choices = stage_copy.choices(name)
            text = choices.get(value, str(value)) if choices else stage_copy.number(value)
            var = tk.StringVar(value=text)
            if choices:
                entry = ttk.Combobox(self.detail, textvariable=var, values=list(choices.values()), state='readonly', width=26)
                entry.bind('<<ComboboxSelected>>', lambda _e: self.commit())
            else:
                entry = ttk.Entry(self.detail, textvariable=var, width=13 if pairs == 1 else 5)
                entry.bind('<Return>', lambda _e: self.commit())
            entry.grid(row=row, column=column + 1, sticky='ew', pady=2)
            self.fields[name] = var
            self._shown[name] = text
        row = len(shown)
        text = self._note(kind, i, gimmick)
        if text:
            ttk.Label(self.detail, text=text, wraplength=int((240 if pairs == 1 else 330) * self.ws.k),
                      justify='left', style='Muted.TLabel').grid(row=row, column=0, columnspan=4, sticky='w', pady=(4, 0))
        what = {'floor': 'Stand on it now', 'trigger': 'Hit it now', 'gimmick': 'Hit it now', 'wallhp': 'Hit it now'}.get(kind)
        if what:
            tests = ttk.Frame(self.detail)
            tests.grid(row=row + 1, column=0, columnspan=4, sticky='w', pady=(6, 0))
            ttk.Button(tests, text=what, command=lambda: self.ws.preview_hit(kind, i)).pack(side='left')
            ttk.Button(tests, text='Clear', command=self.ws.clear_preview_hits).pack(side='left', padx=4)
            T.Tooltip(tests.winfo_children()[0], 'Show in the preview what happens from this frame on. The stage does not change.')
        self.detail.columnconfigure(1, weight=1)

    def _note(self, kind, i, gimmick):
        if kind == 'collider':
            box = self.model.g.collision_boxes[i]
            text = stage_copy.COLLIDERS.get(box.type_id, ('', ''))[1]
            if box.wall_index >= 0:
                text += (f' It belongs to moving platform {box.wall_index + 1}.' if box.type_id == 12 else
                         f' It belongs to wall {box.wall_index + 1}.')
            return text
        if kind in ('trigger', 'gimmick'):
            return stage_copy.GIMMICKS.get(gimmick, ('', ''))[1]
        return stage_copy.NOTES.get(kind, '')

    def _values(self, kind, i):
        """All stored values, with the changed ones read from the form."""
        values = dict(self.model.fields(kind, i))
        for name, var in self.fields.items():
            text = var.get().strip()
            if text == self._shown[name]:
                continue
            choices = stage_copy.choices(name)
            if choices:
                values[name] = next((n for n, caption in choices.items() if caption == text), values[name])
                continue
            try:                                   # positions are kept in steps of 1/256 pixel
                values[name] = round(float(text) * 256) / 256 if isinstance(values[name], float) else int(text)
            except ValueError:
                raise _Entry(f'{stage_copy.field(name)}: enter a number.') from None
        return values

    def commit(self):
        if not self.selected:
            return
        kind, i = self.selected
        try:
            values = self._values(kind, i)
            trial = StageObjects(*self.model.snapshot())
            trial.edit(kind, i, values)
        except (ValueError, IndexError, OverflowError) as exc:
            messagebox.showerror('Stage object', str(exc) if isinstance(exc, _Entry) else
                                 'A value is too large or too small for the game.')
            return
        if trial.snapshot() == self.model.snapshot():
            return
        self.ws.checkpoint_objects('change stage object')
        self.model = trial
        self.ws.objects_changed(f'{stage_copy.title(self.model, kind, i)} changed. Apply to keep it.')
        self.refresh(select=(kind, i))

    def clone(self):
        if not self.selected:
            return
        kind, i = self.selected
        if kind not in ('item', 'grip', 'floor', 'trigger', 'gimmick', 'collider'):
            self.ws.app.status.set('This entry cannot be duplicated.')
            return
        try:
            trial = StageObjects(*self.model.snapshot())
            new_index = trial.clone(kind, i)
        except (ValueError, IndexError, OverflowError):
            messagebox.showerror('Duplicate', 'This object cannot be duplicated.')
            return
        if not messagebox.askyesno('Duplicate',
              f'Add a copy of {stage_copy.title(self.model, kind, i)}?\n'
              'Added objects are not proven to work in the game, so test the stage afterwards.'):
            return
        self.ws.checkpoint_objects('duplicate stage object')
        self.model = trial
        self.ws.objects_changed(f'{stage_copy.title(self.model, kind, new_index)} added. Test it in the game.')
        self.refresh(select=(kind, new_index))

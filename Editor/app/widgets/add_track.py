"""Add a property to an animation part."""
import tkinter as tk
from tkinter import ttk, messagebox
from jus_formats import almt
from app.widgets.inspector import Inspector
from app import theme as T, ui_copy
from app.inspectors.track_controls import ValueControls, default_value


class AddTrackDialog(tk.Toplevel):
    def __init__(self, editor):
        super().__init__(editor)
        self.editor = editor
        self.title('Add property')
        self.configure(bg=T.PANEL)
        self.geometry('470x600')
        self._parts = {ui_copy.part_name(n): n for n in editor.almt.node_names}
        self.node = tk.StringVar(master=self, value=ui_copy.part_name(
            editor.almt.node_names[editor.sel_track[0] if editor.sel_track else 0]))
        self.field = tk.StringVar(master=self, value=ui_copy.field_label('BoundsIndex'))
        self.keyed = tk.BooleanVar(master=self, value=True)
        bar = ttk.Frame(self, padding=8)
        bar.pack(fill='x')
        ttk.Label(bar, text='Part').grid(row=0, column=0)
        ttk.Combobox(bar, textvariable=self.node, values=list(self._parts), state='readonly',
                     width=34).grid(row=0, column=1, pady=2, padx=6)
        ttk.Label(bar, text='Property').grid(row=1, column=0)
        fields = sorted(set(almt.FIELD_WIDTHS) | {f'Collision{kind}{i}' for kind in ('Rect', 'Enable', 'Type') for i in range(7)}
                        | {f for f in editor.almt.field_names if almt.field_width(f) is not None})
        self._field_by_label = {}
        choices = []
        for field in fields:
            caption = ui_copy.field_label(field)
            if caption in self._field_by_label and self._field_by_label[caption] != field:
                caption = f'{caption} ({field})'
            self._field_by_label[caption] = field
            choices.append(caption)
        choices.sort()
        combo = ttk.Combobox(bar, textvariable=self.field, values=choices, state='readonly', width=34, height=20)
        combo.grid(row=1, column=1, pady=2, padx=6)
        combo.bind('<<ComboboxSelected>>', lambda e: self.rebuild())
        ttk.Checkbutton(bar, text=f'Change over time, starting at frame {editor.tick}',
                        variable=self.keyed).grid(row=2, column=1, sticky='w', padx=6)
        self.ins = Inspector(self)
        self.ins.pack(fill='both', expand=True)
        ttk.Button(self, text='Cancel', command=self.destroy).pack(pady=6)
        self.rebuild()
        self.transient(editor)
        self.grab_set()

    def rebuild(self):
        self.ins.clear()
        field = self._selected_field()
        self.ins.section(ui_copy.field_label(field),
                         note=ui_copy.field_help(field))
        dialog = self
        class NodeContext:
            @property
            def sel_track(self):
                return (dialog.editor.almt.node_names.index(dialog._part()), 0)
            def __getattr__(self, name):
                return getattr(dialog.editor, name)
        self.controls = ValueControls(NodeContext(), self.ins, field, default_value(field), self.create,
                                      button='Add')

    def _selected_field(self):
        return self._field_by_label.get(self.field.get(), self.field.get())

    def _part(self):
        return self._parts.get(self.node.get(), self.node.get())

    def create(self, value):
        editor, field = self.editor, self._selected_field()
        ni = editor.almt.node_names.index(self._part())
        node = editor.move.nodes[ni]
        if node and node.track(field):
            messagebox.showerror('Add property', f'{self.node.get()} already has “{ui_copy.field_label(field)}”.', parent=self)
            return
        if field not in editor.almt.field_names and len(editor.almt.field_names) >= 255:
            raise ValueError('This animation already has the maximum number of properties')
        if self.keyed.get() and not 0 <= editor.tick <= 65534:
            raise ValueError('The frame must be between 0 and 65534.')
        editor.checkpoint(f'add {ui_copy.field_label(field)}')
        editor.almt.field_index(field)
        if node is None:
            node = editor.move.nodes[ni] = almt.NodeAnim()
        node.tracks.append(almt.Track(field, self.keyed.get(),
                           value=None if self.keyed.get() else value,
                           keys=[almt.Key(editor.tick, value)] if self.keyed.get() else [], dirty=True))
        editor.sel_track = (ni, len(node.tracks)-1)
        editor.sel_key = editor.tick if self.keyed.get() else None
        editor.sel_virtual = None
        self.destroy()
        editor._track_done()

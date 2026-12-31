"""Settings of a character's projectiles; numbers its behaviour does not use are kept."""
import struct
import tkinter as tk
from tkinter import ttk, messagebox
from app import hit_copy, names, shot_copy, theme as T
from jus_formats import chrbin
from jus_package import sourceassets
from app.widgets.inspector import Inspector
from app.widgets.resource_picker import ResourcePicker, preview_widget
from app.problems import reason


FIELDS = (
    ('Behaviour', 0, 'B'), ('Direction', 1, 'B'),
    ('How many at once', 2, 'H'), ('Speed', 4, 'H'),
    ('Lasts (frames)', 6, 'h'),
    ('Options', 8, 'I'), ('Animation', 12, 'I'),
    ('Second animation', 16, 'I'), ('Ending animation', 20, 'I'),
    ('Animation after a hit', 24, 'I'),
    ('Next projectile', 28, 'B'),
    ('Shift, sound, shadow or next projectile', 29, 'B'),
    ('Wait, distance or next projectile', 30, 'H'))


def update_record(raw, values):
    if len(raw) != 32:
        raise ValueError('This projectile could not be read.')
    result = bytearray(raw)
    for name, offset, fmt in FIELDS:
        if offset in values:
            try:
                struct.pack_into('<' + fmt, result, offset, values[offset])
            except struct.error as exc:
                raise ValueError(f'{name}: this number is too large or too small.') from exc
    return bytes(result)


class ShotEditor(tk.Toplevel):
    def __init__(self, editor, path, record=0):
        super().__init__(editor)
        self.editor, self.path = editor, path
        self.title('Projectiles')
        self.configure(bg=T.PANEL)
        self.geometry('520x760')
        self.original = editor.root_data.read(path)
        self.table = chrbin.parse(self.original, path)
        if self.table.stride != 32 or not self.table.count:
            self.destroy()
            raise ValueError('This character has no projectiles.')
        self.undo_stack = []
        self.loaded_index = max(0, min(self.table.count - 1, record))
        bar = ttk.Frame(self, padding=8)
        bar.pack(fill='x')
        ttk.Label(bar, text='Projectile').pack(side='left')
        self.record = ttk.Combobox(bar, state='readonly', width=52, height=20)
        self.record.pack(side='left', padx=8, fill='x', expand=True)
        self.record.bind('<<ComboboxSelected>>', self.select_record)
        foot = ttk.Frame(self, padding=8)
        foot.pack(side='bottom', fill='x')
        ttk.Button(foot, text='OK', style='Accent.TButton', command=self.stage).pack(side='right')
        ttk.Button(foot, text='Cancel', command=self.destroy).pack(side='right', padx=6)
        ttk.Button(foot, text='Undo', command=self.undo).pack(side='left')
        self.ins = Inspector(self)
        self.ins.pack(fill='both', expand=True)
        self.transient(editor)
        self.grab_set()
        self.load()

    def load(self):
        i = self.loaded_index
        self.record['values'] = [f'{n + 1}: {shot_copy.summary(self.table.shot_record(n))}'
                                 for n in range(self.table.count)]
        self.record.current(i)
        ins, rec = self.ins, self.table.shot_record(i)
        ins.clear()
        raw, handler = self.table.record(i), rec.handler_id
        self.vars = {}
        ins.section('Movement')
        choices, current = hit_copy.with_current(shot_copy.behaviours(), handler, shot_copy.behaviour(handler))
        kind = tk.StringVar(master=self, value=current)
        self.vars[0] = tk.StringVar(master=self, value=str(handler))
        ins.combo('Behaviour', kind, list(choices), 'Decides how the projectile moves and which settings it has.',
                  on_change=lambda: (self.vars[0].set(str(choices[kind.get()])), self.refresh()), width=38)
        if shot_copy.has_direction(handler):
            self.direction(raw, handler)
        if shot_copy.has_speed(handler):
            self.number(raw, 4, 'Speed', 0, 65535, '256 is one pixel per frame.')
        extra = shot_copy.extra_number(handler)
        if extra:
            self.number(raw, 30, extra[0], 0, 32767, extra[1] or None)
        elif handler == 0x02:
            self.number(raw, 28, 'Pieces after the first', 0, 127)
        ins.section('Time and number')
        lasts = shot_copy.time_caption(handler)
        if lasts:
            self.number(raw, 6, lasts[0], -32768, 32767, lasts[1])
        else:
            ins.value('Lasts', 'Until the attack removes it')
        self.number(raw, 2, 'How many at once', 0, 65535, '0 means no limit.')
        self.option_controls(raw, handler)
        ins.section('Pictures')
        for offset, caption in shot_copy.animations(handler, rec.flags):
            value = struct.unpack_from('<I', raw, offset)[0]
            self.vars[offset] = tk.StringVar(master=self, value=str(value))
            ins.value(caption, names.animation(self.editor, value))
            if value:
                ins.widget(lambda parent, v=value: preview_widget(parent, self.editor, 'GenerateID', v))
            ins.buttons(('Choose…', lambda offset=offset: self.pick(offset)))

    def direction(self, raw, handler):
        choices = shot_copy.directions(handler)
        if choices is None:
            self.number(raw, 1, 'Direction', 0, 255, 'From 0 to 255: 0 forward, 64 down, 128 back, 192 up.')
            return
        self.choice(raw, 1, 'Direction', {**choices, shot_copy.direction(handler, raw[1]): raw[1]})

    def choice(self, raw, offset, caption, choices, tip=None):
        """A list whose entries stand for the number stored at this place."""
        choices, current = hit_copy.with_current(choices, raw[offset])
        shown = tk.StringVar(master=self, value=current)
        store = self.vars[offset] = tk.StringVar(master=self, value=str(raw[offset]))
        self.ins.combo(caption, shown, list(choices), tip,
                       on_change=lambda: store.set(str(choices[shown.get()])), width=38)

    def next_projectile(self, raw, offset, caption):
        fmt = next(f for _n, o, f in FIELDS if o == offset)
        value = struct.unpack_from('<' + fmt, raw, offset)[0]
        choices, current = hit_copy.with_current(
            {text: n for n, text in enumerate(self.record['values'])}, value, f'{value + 1}: not in the list')
        shown = tk.StringVar(master=self, value=current)
        store = self.vars[offset] = tk.StringVar(master=self, value=str(value))
        self.ins.combo(caption, shown, list(choices), 'A projectile from the list above.',
                       on_change=lambda: store.set(str(choices[shown.get()])), width=38)

    def number(self, raw, offset, caption, low, high, tip=None):
        fmt = next(f for _n, o, f in FIELDS if o == offset)
        var = tk.StringVar(master=self, value=str(struct.unpack_from('<' + fmt, raw, offset)[0]))
        self.vars[offset] = var
        self.ins.spin(caption, var, low, high, tip)

    def option_controls(self, raw, handler):
        flags = struct.unpack_from('<I', raw, 8)[0]
        store = self.vars[8] = tk.StringVar(master=self, value=str(flags))
        self.ins.section('Options')
        boxes = []

        def changed():
            value = flags
            for bit, var in boxes:
                value = value | bit if var.get() else value & ~bit
            store.set(str(value))
            self.refresh()
        for bit, text in shot_copy.options(handler):
            var = tk.BooleanVar(master=self, value=bool(flags & bit))
            boxes.append((bit, var))
            self.ins.check(text, var, on_change=changed)
        if flags & shot_copy.AFTER_END and any(bit == shot_copy.AFTER_END for bit, _ in boxes):
            self.next_projectile(raw, 28, 'Next one at the end')
        if handler == 0x16:
            self.next_projectile(raw, 30, 'Created on a player')
        self.shared_number(raw, [use for use, on in shot_copy.shared_uses(handler, flags).items() if on])

    def shared_number(self, raw, uses):
        """One stored number serves the sound, the random start, the shadow and the next projectile."""
        if not uses:
            return
        if 'next' in uses:
            self.next_projectile(raw, 29, 'Next one after a hit, block or landing')
        elif 'sound' in uses:
            self.number(raw, 29, 'Sound number', 0, 255,
                        'Below 200: battle sounds. From 200: sounds of the character.')
        elif 'shift' in uses:
            self.number(raw, 29, 'Up to this far away (pixels)', 0, 127)
        else:
            self.number(raw, 29, 'Shadow reaches down (pixels)', 0, 127,
                        'The shadow is hidden when the floor is farther below.')
        if len(uses) > 1:
            words = {'next': 'the next projectile', 'sound': 'the sound', 'shift': 'the random start',
                     'shadow': 'the shadow'}
            self.ins.text('The game uses this one number for ' + ' and '.join(words[u] for u in uses) + '.')

    def pick(self, offset):
        def chosen(rid):
            self.vars[offset].set(str(rid))
            self.refresh()
        ResourcePicker(self, self.editor, 'GenerateID', chosen)

    def refresh(self):
        """Keep the change and draw the settings that belong to it."""
        if self.apply_record():
            self.load()

    def apply_record(self):
        try:
            i = self.loaded_index
            try:
                values = {offset: int(v.get()) for offset, v in self.vars.items()}
            except ValueError:
                raise ValueError('Enter whole numbers.') from None
            raw = update_record(self.table.record(i), values)
            if raw != self.table.record(i):
                self.undo_stack.append(self.table)
                self.table = self.table.replace_record(i, raw)
            return True
        except (ValueError, IndexError) as exc:
            messagebox.showerror('Projectiles', reason(exc, 'These values cannot be stored.'), parent=self)
            return False

    def select_record(self, _event=None):
        wanted = self.record.current()
        if self.apply_record():
            self.loaded_index = wanted
            self.load()
        else:
            self.record.current(self.loaded_index)

    def undo(self):
        if self.undo_stack:
            self.table = self.undo_stack.pop()
            self.load()

    def stage(self):
        if not self.apply_record():
            return
        try:
            if self.editor.root_data.read(self.path) != self.original:
                raise ValueError('The projectiles were changed elsewhere. Close this window and open it again.')
            if self.table.build() != self.original:
                sourceassets.stage_asset(self.editor.root_data, self.path, self.table.build())
                self.editor.update_dirty()
                self.editor.refresh_animation()
                if hasattr(self.editor, 'status'):
                    self.editor.status.set('Projectiles changed. Save to write them.')
            self.destroy()
        except (ValueError, OSError, KeyError) as exc:
            messagebox.showerror('Projectiles', reason(exc, 'These values cannot be stored.'), parent=self)

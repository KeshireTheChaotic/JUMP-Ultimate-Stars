"""Window for the timed events of one animation part."""
from __future__ import annotations

import tkinter as tk
from tkinter import messagebox, ttk

from app import event_copy, theme as T
from app.widgets.audio_cues import AUDIO_OPS, AudioCuePicker, CuePreview
from app.problems import reason
from jus_formats import eventops, notetrack


class NoteEventEditor(tk.Toplevel):
    """List of events by frame with a form for the selected one.

    The stored track stays as it is until Save events; the parent saves the
    file. An event whose stored form is not understood can be moved,
    duplicated and removed, and keeps its contents.
    """
    def __init__(self, master, node_name, track, duration, initial_tick=0,
                 on_done=None, operation='edit', format_command=None):
        super().__init__(master)
        self.title(f'Events — {node_name}')
        self.configure(bg=T.BG)
        self.geometry('960x640')
        self.minsize(820, 520)
        self.track = track
        self.duration = duration
        self.on_done = on_done
        self.original = track.encoded()
        self.data = notetrack.parse(self.original)
        self.labels = event_copy.marker_labels(getattr(master, 'move', None))
        self.format_command = format_command or (lambda command: event_copy.describe(command, self.labels))
        self._locations = []
        self._selected = None
        self.tick_var = tk.StringVar(master=self, value=str(initial_tick))
        self.op_var = tk.StringVar(master=self)
        self.detail_var = tk.StringVar(master=self)
        self.arg_vars: list[tk.StringVar] = []
        self._readers = []
        self.audio_status = tk.StringVar(master=self)
        self.audio_preview = CuePreview(self, master, self.audio_status)
        self._build()
        self._populate(select_tick=initial_tick)
        if operation == 'add':
            # Preselection may have changed the frame to the nearest existing row.
            self.tick_var.set(str(initial_tick))
            self.add_event()
        self.bind('<Escape>', lambda e: self.destroy())
        self.transient(master)
        self.grab_set()

    def _build(self):
        footer = ttk.Frame(self)
        footer.pack(side='bottom', fill='x', padx=9, pady=7)
        ttk.Button(footer, text='Save events', style='Accent.TButton', command=self.commit).pack(side='right', padx=4)
        ttk.Button(footer, text='Cancel', command=self.destroy).pack(side='right', padx=4)
        outer = ttk.PanedWindow(self, orient='horizontal')
        outer.pack(fill='both', expand=True, padx=9, pady=(9, 0))
        left = ttk.Frame(outer)
        right = ttk.Frame(outer)
        outer.add(left, weight=3)
        outer.add(right, weight=2)

        controls = ttk.Frame(left)
        controls.pack(side='bottom', fill='x', pady=5)
        ttk.Button(controls, text='Add event', command=self.add_event).pack(side='left', padx=2)
        ttk.Button(controls, text='Duplicate', command=self.duplicate_event).pack(side='left', padx=2)
        ttk.Button(controls, text='Remove', command=self.remove_event).pack(side='left', padx=2)
        self.tree = ttk.Treeview(left, columns=('tick', 'category', 'event'), show='headings', height=20)
        for col, caption, width in (('tick', 'Frame', 60), ('category', 'Kind', 90), ('event', 'What happens', 400)):
            self.tree.heading(col, text=caption)
            self.tree.column(col, width=width, stretch=col == 'event')
        self.tree.pack(fill='both', expand=True)
        self.tree.bind('<<TreeviewSelect>>', self._select)

        form = ttk.Frame(right)
        form.pack(fill='both', expand=True, padx=(12, 0))
        row = ttk.Frame(form)
        row.pack(fill='x', pady=(0, 8))
        ttk.Label(row, text='Frame', width=22).pack(side='left')
        ttk.Spinbox(row, from_=0, to=self.duration, textvariable=self.tick_var, width=8).pack(side='left')
        row = ttk.Frame(form)
        row.pack(fill='x', pady=(0, 6))
        ttk.Label(row, text='Event', width=22).pack(side='left')
        self.opcodes = event_copy.event_choices()
        self.op_combo = ttk.Combobox(row, values=list(self.opcodes), textvariable=self.op_var,
                                     state='readonly', width=40, height=24)
        self.op_combo.pack(side='left', fill='x', expand=True)
        self.op_combo.bind('<<ComboboxSelected>>', self._switch_opcode)
        self.details = ttk.Label(form, textvariable=self.detail_var, style='Muted.TLabel', wraplength=365,
                                 justify='left')
        self.details.pack(fill='x', pady=(0, 7))
        self.args_frame = ttk.Frame(form)
        self.args_frame.pack(fill='x')
        ttk.Button(form, text='Apply to this event', command=self.apply_event).pack(anchor='w', pady=(8, 2))

    def _populate(self, select_tick=None, select_command=None):
        self.tree.delete(*self.tree.get_children())
        self._locations = eventops.list_events(self.data)
        target = None
        for idx, ev in enumerate(self._locations):
            self.tree.insert('', 'end', iid=str(idx), values=(ev.tick, event_copy.category(ev.command.opcode),
                                                              self.format_command(ev.command)))
            if select_command is ev.command or (select_command is None and target is None and ev.tick == select_tick):
                target = str(idx)
        if target is None and self._locations:
            target = '0'
        if target is not None:
            self.tree.selection_set(target)
            self.tree.focus(target)
            self.tree.see(target)
            self._select()
        else:
            self._selected = None
            self.op_var.set(event_copy.event_choice(0x0300))
            self._update_arg_form(0x0300, event_copy.new_values(0x0300))
        self.tree.update_idletasks()

    def _selected_location(self):
        sel = self.tree.selection()
        return self._locations[int(sel[0])] if sel else None

    def _select(self, _event=None):
        selected = self._selected_location()
        if selected is None or selected is self._selected:
            return
        self._selected = selected
        cmd = selected.command
        self.tick_var.set(str(selected.tick))
        caption = event_copy.event_choice(cmd.opcode)
        if caption not in self.opcodes:
            self.opcodes[caption] = cmd.opcode
            self.op_combo['values'] = list(self.opcodes)
        self.op_var.set(caption)
        self._update_arg_form(cmd.opcode, cmd.values())

    def _switch_opcode(self, _event=None):
        opcode = self.opcodes.get(self.op_var.get())
        if opcode is None:
            return
        selected = self._selected_location()
        current = selected.command if selected else None
        same = current is not None and current.opcode == opcode
        self._update_arg_form(opcode, current.values() if same else event_copy.new_values(opcode))

    def _update_arg_form(self, opcode, values):
        self.audio_preview.stop()
        self.audio_status.set('')
        for child in self.args_frame.winfo_children():
            child.destroy()
        self.arg_vars, self._readers = [], []
        if values is None or opcode not in notetrack.OPCODES:
            self.detail_var.set('The Editor cannot show what this event does. You can move, duplicate or '
                                'remove it; its contents are kept.')
            return
        self.detail_var.set(event_copy.help_text(opcode))
        for field in event_copy.settings(opcode, values, self.labels):
            value = values[field.index]
            if field.choices:
                var = tk.StringVar(master=self, value=next(k for k, v in field.choices.items() if v == value))
                self._readers.append(lambda var=var, choices=field.choices: choices[var.get()])
            else:
                var = tk.StringVar(master=self, value=str(value))
                self._readers.append(lambda var=var: int(var.get()))
            self.arg_vars.append(var)
            if field.hidden:
                continue
            r = ttk.Frame(self.args_frame)
            r.pack(fill='x', pady=2)
            ttk.Label(r, text=field.caption, width=22, wraplength=170).pack(side='left')
            if field.choices:
                box = ttk.Combobox(r, values=list(field.choices), width=40, textvariable=var, state='readonly',
                                   height=20)
                box.pack(side='left', fill='x', expand=True)
                if opcode == 0x0300 and field.index == 0:
                    box.bind('<<ComboboxSelected>>', lambda e: self._switch_action())
            else:
                ttk.Spinbox(r, from_=field.low, to=field.high, textvariable=var, width=10).pack(side='left')
        if opcode in AUDIO_OPS:
            controls = ttk.Frame(self.args_frame)
            controls.pack(fill='x', pady=6)
            ttk.Button(controls, text='Choose sound…', command=self._choose_audio).pack(side='left')
            ttk.Button(controls, text='▶ Play', command=self._preview_audio).pack(side='left', padx=4)
            ttk.Button(controls, text='■ Stop', command=self._stop_audio).pack(side='left')
            ttk.Label(self.args_frame, textvariable=self.audio_status, wraplength=365).pack(fill='x')

    def _switch_action(self):
        """A character action decides which settings the form shows."""
        self._update_arg_form(0x0300, [self._readers[0]()] + [0] * 6)

    def _preview_audio(self):
        try:
            _, command = self._command_from_form()
            values = command.values()
            if command.opcode not in AUDIO_OPS or not values:
                raise ValueError('Choose a sound to play.')
            self.audio_preview.play(command.opcode, values[0])
        except (ValueError, OverflowError) as exc:
            self.audio_status.set(reason(exc, 'This sound cannot be played here.'))

    def _stop_audio(self):
        self.audio_preview.stop()
        self.audio_status.set('Stopped.')

    def _choose_audio(self):
        opcode = self.opcodes.get(self.op_var.get())
        if opcode not in AUDIO_OPS:
            return
        if self.audio_preview.resolver is None:
            self.audio_status.set('The game folder has no sound list.')
            return
        try:
            current = self._readers[0]() if self._readers else 0
        except ValueError:
            current = 0

        def choose(seq):
            self._update_arg_form(opcode, [seq])
            cue = self.audio_preview.resolve(opcode, seq)
            self.audio_status.set(f'{cue.label}. Choose “Apply to this event” to keep it.')
        AudioCuePicker(self, self.audio_preview, opcode, current, choose)

    def destroy(self):
        if hasattr(self, 'audio_preview'):
            self.audio_preview.close()
        super().destroy()

    def _frame(self) -> int:
        try:
            tick = int(self.tick_var.get())
        except ValueError:
            raise ValueError('Enter the frame as a number.') from None
        if not 0 <= tick <= self.duration:
            raise ValueError(f'The frame must be between 0 and {self.duration}.')
        return tick

    def _command_from_form(self) -> tuple[int, notetrack.Command]:
        tick = self._frame()
        opcode = self.opcodes.get(self.op_var.get())
        if opcode is None:
            raise ValueError('Choose an event from the list.')
        selected = self._selected_location()
        old = selected.command if selected else None
        if not self._readers:
            if old is None or old.opcode != opcode:
                raise ValueError('Choose an event from the list.')
            return tick, old                    # contents not understood: only the frame changes
        try:
            values = [read() for read in self._readers]
        except ValueError:
            raise ValueError('Enter whole numbers.') from None
        if old and old.opcode == opcode and old.values() == values:
            # Unused parts of an untouched event stay as they are.
            return tick, old
        return tick, notetrack.Command.from_values(opcode, values)

    def apply_event(self):
        selected = self._selected_location()
        if selected is None:
            messagebox.showerror('Events', 'Select an event first.', parent=self)
            return
        try:
            tick, command = self._command_from_form()
            eventops.change_event(self.data, selected.key_index, selected.command_index, tick, command)
            self._populate(select_tick=tick, select_command=command)
        except (ValueError, OverflowError, IndexError) as exc:
            messagebox.showerror('Events', reason(exc, 'These values cannot be stored.'), parent=self)

    def add_event(self):
        try:
            tick = self._frame()
            opcode = self.opcodes.get(self.op_var.get(), 0x0300)
            if opcode not in notetrack.OPCODES:
                opcode = 0x0300
            command = notetrack.Command.from_values(opcode, event_copy.new_values(opcode))
            eventops.add_event(self.data, tick, command)
            self._populate(select_tick=tick, select_command=command)
        except (ValueError, OverflowError) as exc:
            messagebox.showerror('Add event', reason(exc, 'These values cannot be stored.'), parent=self)

    def remove_event(self):
        selected = self._selected_location()
        if selected is None:
            return
        tick = selected.tick
        eventops.remove_event(self.data, selected.key_index, selected.command_index)
        self._selected = None
        self._populate(select_tick=tick)

    def duplicate_event(self):
        selected = self._selected_location()
        if selected is None:
            return
        command = notetrack.Command(selected.command.opcode, selected.command.args)
        eventops.add_event(self.data, selected.tick, command)
        self._populate(select_tick=selected.tick, select_command=command)

    def commit(self):
        try:
            for ev in eventops.list_events(self.data):
                if ev.tick > self.duration:
                    raise ValueError(f'The event at frame {ev.tick} is after the end of the animation '
                                     f'(frame {self.duration}).')
                eventops.validate_event(self.data, ev, self.duration)
            raw = self.data.build()
            notetrack.parse(raw)
        except (ValueError, OverflowError) as exc:
            messagebox.showerror('Save events', reason(exc, 'An event has values that cannot be stored.'), parent=self)
            return
        if raw != self.original:
            self.track.raw = raw
            self.track.opaque = True
            self.track.keyed = True
            self.track.touch()
            if self.on_done:
                self.on_done()
        self.destroy()

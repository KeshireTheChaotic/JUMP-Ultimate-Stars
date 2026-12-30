"""Viewer for the pictures and animations of the demo scenes (demo/demo.aar)."""
from __future__ import annotations

import tkinter as tk
from tkinter import messagebox, ttk

from PIL import Image, ImageTk

from app import names, theme as T
from jus_formats import altm, dsig, mdf, mdfclock, mdfinspect
from jus_package.mdfvisual import AnimationPreview
from jus_package.tilemap import render

ARCHIVE = 'demo/demo.aar'
WORDS = {'opening': 'Opening story', 'quiz': 'J-Quiz', 'world': 'World', 'galaxy': 'Galaxy', 'space': 'Space',
         'blackhole': 'Black hole'}


def title(root, name: str) -> str:
    """'demo/bb.mdf' -> 'Bobobo-bo Bo-bobo', 'demo/world_01.mdf' -> 'World 1'."""
    stem = names.stem(name)
    word, _, number = stem.partition('_')
    if word in WORDS:
        return WORDS[word] + (f' {int(number)}' if number.isdigit() else '')
    return names.series(root, stem) or stem


class DemoViewer(tk.Toplevel):
    def __init__(self, editor, root, scripts):
        super().__init__(editor)
        self.root_data = root
        self.title('Demo scenes')
        self.configure(bg=T.PANEL)
        self.geometry('1100x640')
        self.scripts = {title(root, name): name for name in scripts}
        self.animation_preview = AnimationPreview(self.read)
        self.rows = {}
        self.current = None
        self.tick = tk.IntVar(master=self, value=0)
        self.choice = tk.StringVar(master=self, value=next(iter(self.scripts)))
        head = ttk.Frame(self)
        head.pack(fill='x', padx=12, pady=(12, 6))
        ttk.Label(head, text='Scene').pack(side='left', padx=(0, 8))
        box = ttk.Combobox(head, textvariable=self.choice, values=list(self.scripts), state='readonly', width=34)
        box.pack(side='left')
        box.bind('<<ComboboxSelected>>', self.load)
        ttk.Label(head, text='View only', style='Muted.TLabel').pack(side='right')
        panes = ttk.Panedwindow(self, orient='horizontal')
        panes.pack(fill='both', expand=True, padx=12, pady=(0, 12))
        frame, self.table = T.tree(panes, ('time', 'name', 'kind'), (110, 230, 110),
                                   headings=('Appears at', 'Name', 'Kind'))
        panes.add(frame, weight=1)
        self.table.bind('<<TreeviewSelect>>', self.select)
        right = ttk.Frame(panes)
        panes.add(right, weight=2)
        self.preview = ttk.Label(right, anchor='center')
        self.preview.pack(fill='both', expand=True)
        self.caption = ttk.Label(right, style='Muted.TLabel')
        self.caption.pack(padx=8, pady=(4, 0))
        self.scale = ttk.Scale(right, from_=0, to=1, variable=self.tick, command=self.draw)
        self.scale.pack(fill='x', padx=8, pady=8)
        self.load()

    def read(self, name):
        return self.root_data.read(ARCHIVE + '|' + name)

    def load(self, _event=None):
        self.table.delete(*self.table.get_children())
        self.rows = {}
        self.show(None, 'Choose a picture or an animation.')
        try:
            script = mdf.parse(self.read(self.scripts[self.choice.get()]))
            animations = {(a.track, a.index): a for a in mdfinspect.animation_events(script, self.read)}
            times = {(t.track, t.index): t.frame for t in mdfclock.schedule(script)}
            events = [e for e in mdfinspect.events(script) if e.resource]
        except (ValueError, KeyError, IndexError, OSError):
            self.show(None, 'This scene cannot be read.')
            return
        for event in events:
            key = event.track, event.index
            animation = animations.get(key)
            if animation is None and not event.texture:
                continue
            frame = times.get(key)
            row = self.table.insert('', 'end', values=(
                f'Frame {frame}' if frame is not None else 'After an animation', names.stem(event.resource),
                'Animation' if animation else 'Picture'))
            self.rows[row] = event, animation

    def select(self, _event=None):
        chosen = self.table.selection()
        if not chosen:
            return
        event, animation = self.rows[chosen[0]]
        if animation is not None:
            self.current = animation
            self.scale.configure(to=max(1, animation.duration))
            self.scale.state(['!disabled'])
            self.tick.set(0)
            self.draw(0)
            return
        try:
            picture, _notes = render(altm.parse(self.read(event.resource)), dsig.parse(self.read(event.texture)))
        except (ValueError, KeyError, IndexError, OSError):
            self.show(None, 'This picture cannot be shown.')
            return
        self.show(picture, f'{picture.width} × {picture.height} pixels')

    def draw(self, value=None):
        if self.current is None:
            return
        frame = max(0, min(self.current.duration, int(float(value or 0))))
        try:
            picture = self.animation_preview.frame(self.current, frame)[0]
        except (ValueError, KeyError, IndexError, OSError):
            self.caption.configure(text='This frame cannot be shown.')
            return
        self.show(picture, f'Frame {frame} of {self.current.duration}', keep=True)

    def show(self, picture, text, keep=False):
        """Draw a picture; ``keep`` leaves the time slider on for an animation."""
        if not keep:
            self.current = None
            self.scale.state(['disabled'])
        photo = None
        if picture is not None:
            picture = picture.copy()
            picture.thumbnail((620, 460), Image.Resampling.NEAREST)
            photo = ImageTk.PhotoImage(picture, master=self)
        self.preview.configure(image=photo or '')
        self.preview.image = photo
        self.caption.configure(text=text)


def open_inspector(editor):
    root = editor.root_data
    if root is None:
        messagebox.showinfo('Demo scenes', 'Open a game data folder first.', parent=editor)
        return None
    try:
        scripts = sorted(e.name for e in root.archive(ARCHIVE).entries if e.ext == '.mdf')
    except (ValueError, KeyError, OSError):
        scripts = []
    if not scripts:
        messagebox.showinfo('Demo scenes', 'This game data has no demo scenes.', parent=editor)
        return None
    return DemoViewer(editor, root, scripts)

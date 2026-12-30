"""Read-only text windows (keyboard shortcuts)."""
from __future__ import annotations

import tkinter as tk
from tkinter import ttk

from . import theme as T


class TextWindow(tk.Toplevel):
    """Shows a text; nothing in it can be edited."""

    def __init__(self, master, title, text):
        super().__init__(master)
        self.title(title)
        self.configure(bg=T.PANEL)
        self.txt = tk.Text(self, width=84, height=min(38, text.count('\n') + 2), bg=T.PANEL2, fg=T.FG,
                           font=T.MONO, relief='flat', padx=10, pady=8)
        self.txt.pack(fill='both', expand=True, padx=8, pady=8)
        self.txt.insert('1.0', text)
        self.txt.configure(state='disabled')
        ttk.Button(self, text='Close', style='Accent.TButton', command=self.destroy).pack(
            side='right', padx=8, pady=(0, 8))
        self.bind('<Escape>', lambda e: self.destroy())
        self.transient(master)
        self.grab_set()


SHORTCUTS = """\
Everywhere
  Ctrl+1 / 2 / 3     Roster animation / Roster sprite / Archive
  Ctrl+4 / 5 / 6     Roster Koma / Level / Screen
  Ctrl+Z, Ctrl+Y     Undo / redo
  Ctrl+Enter         Apply the changes of this workspace
  Ctrl+S             Save (asks first)
  Ctrl+Shift+S       Save to another folder

Animation
  Space              Play / pause
  \u2190 / \u2192              Previous / next frame
  Shift+\u2190 / \u2192        Previous / next key
  Home / End         First / last frame
  Ctrl+D             Duplicate the animation
  K                  Add a key on the selected property
  E                  Add an event
  Delete             Delete the selected key

Timeline
  Click              Go to a frame, or select a key
  Drag a key         Move it to another frame
  Double-click       Edit
  Right-click        Menu
  Ctrl+wheel         Zoom
  Shift+wheel        Scroll through time

Sprite
  \u2190 / \u2192              Previous / next frame
  Space              Play / pause the frames
  Click a piece      Select it; drag to move it
  Arrow keys         Move the piece (with Shift: 8 pixels)
  Delete             Delete the frame

Koma
  V / B / I          Select / draw / pick a colour
  Palette            Click to paint with a colour, double-click to change it

Level and Screen
  Layers             Click the dot to show or hide a layer

View
  Wheel              Zoom
  Middle-drag        Move the view (or Space and drag)
"""

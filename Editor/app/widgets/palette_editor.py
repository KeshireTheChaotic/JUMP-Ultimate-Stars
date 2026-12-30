"""Colours of a sprite: one row of 16 swatches per palette."""
from __future__ import annotations

import tkinter as tk
from tkinter import colorchooser, ttk

from app import theme as T
from jus_formats import dsig

CELL = 26


class PaletteEditor(tk.Toplevel):
    """Click a colour to change it. Nothing changes in the sprite until Save colours."""
    def __init__(self, master, palettes, on_save):
        super().__init__(master)
        self.title('Palette')
        self.configure(bg=T.PANEL)
        self.palettes = [list(bank) for bank in palettes]
        self.on_save = on_save
        ttk.Label(self, text='Click a colour to change it. The first colour of each row is transparent.',
                  style='Muted.TLabel').pack(anchor='w', padx=12, pady=(10, 4))
        rows = min(len(self.palettes), 16)
        frame = ttk.Frame(self)
        frame.pack(fill='both', expand=True, padx=12, pady=4)
        self.canvas = tk.Canvas(frame, width=16 * CELL + 34, height=rows * CELL + 2, bg=T.PANEL,
                                highlightthickness=0,
                                scrollregion=(0, 0, 16 * CELL + 34, len(self.palettes) * CELL + 2))
        self.canvas.pack(side='left', fill='both', expand=True)
        if len(self.palettes) > rows:
            bar = ttk.Scrollbar(frame, command=self.canvas.yview)
            bar.pack(side='right', fill='y')
            self.canvas.configure(yscrollcommand=bar.set)
        self.canvas.bind('<Button-1>', self._click)
        self.draw()
        foot = ttk.Frame(self)
        foot.pack(fill='x', padx=12, pady=(4, 10))
        ttk.Button(foot, text='Save colours', style='Accent.TButton', command=self.save).pack(side='right')
        ttk.Button(foot, text='Cancel', command=self.destroy).pack(side='right', padx=6)
        self.bind('<Escape>', lambda _e: self.destroy())
        self.transient(master)
        self.grab_set()

    @staticmethod
    def shown(value: int) -> str:
        return '#%02x%02x%02x' % dsig.rgb555_to_rgb(value)

    def draw(self):
        self.canvas.delete('all')
        for row, bank in enumerate(self.palettes):
            y = row * CELL
            self.canvas.create_text(24, y + CELL // 2, text=str(row), anchor='e', fill=T.MUTED, font=T.UI_FONT)
            for column, value in enumerate(bank):
                x = 32 + column * CELL
                self.canvas.create_rectangle(x, y + 1, x + CELL - 3, y + CELL - 2, fill=self.shown(value),
                                             outline=T.LINE)
                if column == 0:
                    self.canvas.create_line(x, y + CELL - 2, x + CELL - 3, y + 1, fill=T.MUTED)

    def _click(self, event):
        column = (event.x - 32) // CELL
        row = int(self.canvas.canvasy(event.y)) // CELL
        if 0 <= column < 16 and 0 <= row < len(self.palettes):
            self.choose(row, column)

    def choose(self, row, column):
        picked, _text = colorchooser.askcolor(self.shown(self.palettes[row][column]), parent=self,
                                              title=f'Palette {row}, colour {column}')
        if picked:
            self.set_colour(row, column, tuple(int(c) for c in picked))

    def set_colour(self, row, column, rgb):
        old = self.palettes[row][column]
        if rgb == dsig.rgb555_to_rgb(old):
            return
        self.palettes[row][column] = old & 0x8000 | dsig.rgb_to_rgb555(*rgb)
        self.draw()

    def save(self):
        if self.on_save(self.palettes) is not False:
            self.destroy()

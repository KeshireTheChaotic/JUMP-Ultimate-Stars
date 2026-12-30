"""Small window that asks for a few labelled numbers."""
from __future__ import annotations

import tkinter as tk
from tkinter import messagebox, ttk

from app import theme as T


class NumberForm(tk.Toplevel):
    """``fields``: (caption, value, lowest, highest[, choices]); a choice list maps wording to numbers."""
    def __init__(self, master, title, fields, note=''):
        super().__init__(master)
        self.title(title)
        self.configure(bg=T.PANEL)
        self.resizable(False, False)
        self.fields = fields
        self.result = None
        self.variables = []
        if note:
            ttk.Label(self, text=note, style='Muted.TLabel', wraplength=380, justify='left').pack(
                anchor='w', padx=14, pady=(12, 2))
        grid = ttk.Frame(self)
        grid.pack(fill='x', padx=14, pady=8)
        for row, (caption, value, low, high, *choices) in enumerate(fields):
            ttk.Label(grid, text=caption).grid(row=row, column=0, sticky='w', pady=3, padx=(0, 12))
            if choices:
                shown = next((k for k, v in choices[0].items() if v == value), str(value))
                var = tk.StringVar(master=self, value=shown)
                ttk.Combobox(grid, textvariable=var, values=list(choices[0]), state='readonly', width=26).grid(
                    row=row, column=1, sticky='w')
            else:
                var = tk.StringVar(master=self, value=str(value))
                ttk.Spinbox(grid, textvariable=var, from_=low, to=high, width=10).grid(row=row, column=1, sticky='w')
            self.variables.append(var)
        foot = ttk.Frame(self)
        foot.pack(fill='x', padx=14, pady=(2, 12))
        ttk.Button(foot, text='OK', style='Accent.TButton', command=self.accept).pack(side='right')
        ttk.Button(foot, text='Cancel', command=self.destroy).pack(side='right', padx=6)
        self.bind('<Return>', lambda _e: self.accept())
        self.bind('<Escape>', lambda _e: self.destroy())

    def values(self) -> list[int]:
        out = []
        for (caption, value, low, high, *choices), var in zip(self.fields, self.variables):
            text = var.get().strip()
            if choices:
                out.append(choices[0].get(text, value))
                continue
            try:
                number = int(text)
            except ValueError:
                raise ValueError(f'{caption}: enter a whole number.') from None
            if not low <= number <= high:
                raise ValueError(f'{caption}: enter a number from {low} to {high}.')
            out.append(number)
        return out

    def accept(self):
        try:
            self.result = self.values()
        except ValueError as exc:
            messagebox.showerror(self.title(), str(exc), parent=self)
            return
        self.destroy()


def ask_numbers(master, title, fields, note='') -> list[int] | None:
    """Show the window and wait; None when cancelled."""
    form = NumberForm(master, title, fields, note)
    form.transient(master.winfo_toplevel())
    form.grab_set()
    form.wait_window()
    return form.result

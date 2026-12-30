"""The files behind a screen (export and replace) and the game's help texts.

Both windows keep changes in memory; the main Save writes them.
"""
from __future__ import annotations

import tkinter as tk
from pathlib import Path
from tkinter import filedialog, messagebox, ttk

from app import screen_copy, theme as T
from app.inspectors.archive_member import kind_of, size_text
from app.problems import reason
from jus_formats import infotext
from jus_package import sourceassets
from jus_package.project import split

LARGEST = 128 * 1024 * 1024


class SourceAssetEditor(tk.Toplevel):
    """Lists the files a screen uses; each can be exported or replaced as a whole."""

    def __init__(self, parent, root, paths: list[str], on_staged=None):
        super().__init__(parent)
        self.root_data = root
        self.on_staged = on_staged
        self.paths = list(dict.fromkeys(p for p in paths if root.exists(p)))
        if not self.paths:
            raise ValueError('This screen has no files of its own.')
        self.title('Files of this screen')
        self.configure(bg=T.PANEL)
        self.geometry('760x520')
        self.minsize(560, 320)
        self.path = tk.StringVar(master=self, value=self.paths[0])
        self.filter = tk.StringVar(master=self)
        self.filter.trace_add('write', lambda *_: self._fill())
        ttk.Label(self, text='Export a file to work on it in another program, then replace it here. '
                             'To change a background as a PNG, right-click it in the Screen workspace.',
                  style='Muted.TLabel', wraplength=700, justify='left').pack(anchor='w', padx=12, pady=(12, 6))
        ttk.Entry(self, textvariable=self.filter).pack(fill='x', padx=12, pady=(0, 6))
        frame, self.files = T.tree(self, ('name', 'kind', 'size', 'archive'), (230, 100, 80, 260), height=12,
                                   headings=('File', 'Kind', 'Size', 'Archive'))
        frame.pack(fill='both', expand=True, padx=12)
        self.files.bind('<<TreeviewSelect>>', self._pick)
        foot = ttk.Frame(self)
        foot.pack(fill='x', padx=12, pady=12)
        ttk.Button(foot, text='Export…', command=self._export).pack(side='left')
        ttk.Button(foot, text='Replace…', command=self._import).pack(side='left', padx=6)
        self.notice = ttk.Label(foot, style='Muted.TLabel')
        self.notice.pack(side='left', padx=6)
        ttk.Button(foot, text='Close', command=self.destroy).pack(side='right')
        self._fill()

    def _fill(self):
        words = self.filter.get().strip().lower()
        self.files.delete(*self.files.get_children())
        for index, path in enumerate(self.paths):
            if words and words not in path.lower():
                continue
            parts = split(path)
            try:
                size = size_text(len(self.root_data.read(path)))
            except (KeyError, OSError, ValueError):
                size = ''
            self.files.insert('', 'end', str(index), values=(
                parts[-1].rsplit('/', 1)[-1], kind_of(parts[-1]), size,
                parts[-2].rsplit('/', 1)[-1] if len(parts) > 1 else ''))
        self._select_path()

    def _select_path(self, _event=None):
        """Show ``self.path`` as the selected row."""
        if self.path.get() in self.paths:
            row = str(self.paths.index(self.path.get()))
            if self.files.exists(row):
                self.files.selection_set(row)
                self.files.see(row)

    def _pick(self, _event=None):
        rows = self.files.selection()
        if rows:
            self.path.set(self.paths[int(rows[0])])

    def _stage(self, data: bytes) -> bool:
        path = self.path.get()
        try:
            sourceassets.stage_asset(self.root_data, path, data)
        except (ValueError, KeyError, IndexError, OverflowError, UnicodeError, OSError):
            messagebox.showerror('Replace file', 'The game cannot read this file in place of '
                                 f'{split(path)[-1].rsplit("/", 1)[-1]}. Nothing was changed.', parent=self)
            return False
        if self.on_staged:
            self.on_staged(path)
        self._fill()
        self.notice.configure(text='Replaced. Use Save to keep it.')
        return True

    def _import(self):
        name = split(self.path.get())[-1].rsplit('/', 1)[-1]
        chosen = filedialog.askopenfilename(parent=self, title=f'Replace {name}')
        if not chosen:
            return
        try:
            if Path(chosen).stat().st_size > LARGEST:
                raise OSError('The file is too large.')
            data = Path(chosen).read_bytes()
        except OSError as exc:
            messagebox.showerror('Replace file', reason(exc), parent=self)
            return
        self._stage(data)

    def _export(self):
        name = split(self.path.get())[-1].rsplit('/', 1)[-1]
        chosen = filedialog.asksaveasfilename(parent=self, title=f'Export {name}', initialfile=name)
        if not chosen:
            return
        try:
            Path(chosen).write_bytes(self.root_data.read(self.path.get()))
        except OSError as exc:
            messagebox.showerror('Export file', reason(exc), parent=self)
            return
        self.notice.configure(text=f'Exported to {Path(chosen).name}.')


class InfoRecordEditor(tk.Toplevel):
    """The help texts shared by the menus, three lines each."""

    def __init__(self, parent, root, on_staged=None, record=0):
        super().__init__(parent)
        self.root_data = root
        self.on_staged = on_staged
        self.title('Help texts')
        self.configure(bg=T.PANEL)
        self.resizable(True, False)
        self.record = tk.IntVar(master=self, value=max(0, min(infotext.SHARED_RECORD_COUNT - 1, record)))
        self.columnconfigure(1, weight=1)
        ttk.Label(self, text='Text').grid(row=0, column=0, sticky='w', padx=(14, 8), pady=(14, 6))
        self.selector = ttk.Combobox(self, state='readonly', width=58)
        self.selector.grid(row=0, column=1, sticky='ew', padx=(0, 14), pady=(14, 6))
        self.selector.bind('<<ComboboxSelected>>', self._pick)
        self.entries = []
        for i in range(3):
            ttk.Label(self, text=f'Line {i + 1}').grid(row=i + 1, column=0, sticky='w', padx=(14, 8), pady=4)
            line = tk.StringVar(master=self)
            ttk.Entry(self, textvariable=line).grid(row=i + 1, column=1, sticky='ew', padx=(0, 14), pady=4)
            self.entries.append(line)
        self.info = ttk.Label(self, text='', style='Muted.TLabel', wraplength=520, justify='left')
        self.info.grid(row=4, column=0, columnspan=2, sticky='w', padx=14, pady=6)
        foot = ttk.Frame(self)
        foot.grid(row=5, column=0, columnspan=2, sticky='ew', padx=14, pady=(4, 14))
        ttk.Button(foot, text='Change text', style='Accent.TButton', command=self.apply).pack(side='left')
        ttk.Button(foot, text='Close', command=self.destroy).pack(side='right')
        self._fill()
        self.load_record()

    def _fill(self):
        titles = []
        for number in range(infotext.SHARED_RECORD_COUNT):
            try:
                lines = infotext.read_shared_explanation(self.root_data, number)
            except (ValueError, IndexError, KeyError, OSError):
                lines = ()
            text = ' '.join(screen_copy.words(line) for line in lines if line)
            titles.append(f'{number}: {text or "(empty)"}')
        self.selector.configure(values=titles)

    def _pick(self, _event=None):
        self.record.set(self.selector.current())
        self.load_record()

    def load_record(self):
        number = self.record.get()
        try:
            lines = infotext.read_shared_explanation(self.root_data, number)
        except (ValueError, IndexError, KeyError, OSError):
            self.info.configure(text='This text cannot be read.')
            return
        self.selector.current(number)
        for var, line in zip(self.entries, lines):
            var.set(screen_copy.words(line))
        self.info.configure(text='')

    def apply(self):
        number = self.record.get()
        try:
            infotext.stage_shared_explanation(
                self.root_data, number, tuple(screen_copy.stored(v.get()) for v in self.entries))
        except (ValueError, UnicodeError, KeyError, IndexError, OSError):
            messagebox.showerror('Help texts', screen_copy.TEXT_PROBLEM, parent=self)
            return
        self._fill()
        self.selector.current(number)
        self.info.configure(text='Changed. Use Save to keep it.')
        if self.on_staged:
            self.on_staged(infotext.INFO_ARCHIVE)

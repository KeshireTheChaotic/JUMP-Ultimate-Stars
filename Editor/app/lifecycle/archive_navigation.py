"""Source-preserving original EditorApp workflows (R08 Phase 9).
Actual ALMT/BIN authority and Tk selection behavior are unchanged.
"""
from __future__ import annotations

import struct
from tkinter import messagebox
from jus_formats import alar
from app import names, table_copy
from app.inspectors.archive_member import kind, size_text
from app.widgets.number_form import ask_numbers
from jus_package.project import split


def populate_archive(editor, *, hx):
    t = editor.member_tree
    t.delete(*t.get_children())
    if not editor.container:
        return
    arc = editor.root_data.archive(editor.container)
    editor.archive_info.configure(text=f'{split(editor.container)[-1]}: {len(arc.entries)} files')
    for k, e in enumerate(arc.entries):
        t.insert('', 'end', str(k), values=(e.name, kind(e), size_text(len(e.data))))
    editor._member_details()


def _selected_member(editor):
    sel = editor.member_tree.focus()
    if not sel or not editor.container or getattr(editor, '_table', None):
        return None
    return editor.root_data.archive(editor.container).entries[int(sel)]


def _table_details(editor, ins, path, tv):
    changeable = path in ('bin/secret.bin', 'bin/commwin.bin')
    note = table_copy.NOTES.get(path, 'Choose an entry to change it.' if changeable else 'This list can only be viewed.')
    ins.section(table_copy.title(path, tv), note=f'{len(tv.records)} entries. {note}')
    sel = editor.member_tree.focus()
    if sel.startswith('t') and sel[1:].isdigit():
        r = tv.records[int(sel[1:])]
        ins.section('Entry', note=table_copy.label(r))
        for k, v in table_copy.fields(r):
            ins.value(k, v)
        if changeable and table_copy.settings(editor.root_data, path, int(sel[1:])):
            ins.buttons(('Change…', lambda: _change_entry(editor, path, int(sel[1:]))))


def _change_entry(editor, path, index):
    """Change the numbers of one entry; the file is saved with the project."""
    blob = editor.root_data.read(path)
    settings = table_copy.settings(editor.root_data, path, index)
    form = [(caption, struct.unpack_from(layout, blob, offset)[0], low, high, *([choices] if choices else []))
            for caption, offset, layout, low, high, choices in settings]
    values = ask_numbers(editor, table_copy.title(path), form)
    if values is None:
        return
    changed = table_copy.change(blob, settings, values)
    if changed == blob:
        return
    editor.root_data.write_file(path, changed)
    editor.update_dirty()
    editor.open_table(path)
    editor.member_tree.selection_set(f't{index}')
    editor.member_tree.focus(f't{index}')
    editor.member_tree.see(f't{index}')
    editor._member_details()
    editor.status.set(f'{table_copy.title(path)}: entry {index} changed. Save the project to keep it.')


def rebuild_check(editor):
    if not editor.container:
        return
    arc = editor.root_data.archive(editor.container)
    built = arc.build()
    again = alar.Archive.parse(built)
    same = [a.data == b.data for a, b in zip(arc.entries, again.entries)]
    if all(same):
        messagebox.showinfo('Check archive', f'{names.stem(editor.container)} can be saved: '
                                             f'all {len(same)} files stay complete.')
    else:
        damaged = [e.name for e, ok in zip(arc.entries, same) if not ok]
        messagebox.showwarning('Check archive', 'These files would change when the archive is saved:\n'
                               + '\n'.join(damaged[:20]))

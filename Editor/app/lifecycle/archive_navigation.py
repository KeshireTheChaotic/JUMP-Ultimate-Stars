"""Source-preserving original EditorApp workflows (R08 Phase 9).
Actual ALMT/BIN authority and Tk selection behavior are unchanged.
"""
from __future__ import annotations

from tkinter import messagebox
from jus_formats import alar
from app import names, table_copy
from app.inspectors.archive_member import kind, size_text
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
    ins.section(table_copy.title(path, tv), note=f'{len(tv.records)} entries. This list can only be viewed.')
    sel = editor.member_tree.focus()
    if sel.startswith('t') and sel[1:].isdigit():
        r = tv.records[int(sel[1:])]
        ins.section('Entry', note=table_copy.label(r))
        for k, v in table_copy.fields(r):
            ins.value(k, v)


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

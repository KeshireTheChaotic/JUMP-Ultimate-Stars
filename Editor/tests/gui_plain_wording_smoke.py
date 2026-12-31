"""GUI: open every workspace and check that no visible text uses developer wording.

usage: py -3 tests/gui_plain_wording_smoke.py <game folder>   (reads only, saves nothing)
"""
import re
import sys
import time
import tkinter as tk
import traceback
from pathlib import Path
from tkinter import ttk

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from app import ui_copy
from app.editor import EditorApp
from jus_package import movecombat

SIZE = re.compile(r'\b[\d.,]+ bytes\b')                       # a file size is plain
STORED_NAME = re.compile(r'\b[A-Za-z]{4,}(?:_[A-Za-z]+)+\b(?!\.\w{3}\b)')          # knockback_y; file names are shorter or numbered
HEX_DUMP = re.compile(r'\b[0-9A-F]{2}(?: [0-9A-F]{2}){2,}\b')


def visible_texts(widget):
    """Texts of a widget and everything mapped inside it."""
    if not widget.winfo_ismapped() and widget is not widget.winfo_toplevel():
        return
    if isinstance(widget, ttk.Notebook):
        yield from (widget.tab(t, 'text') for t in widget.tabs())
    if isinstance(widget, ttk.Treeview):
        yield from (widget.heading(c, 'text') for c in ('#0', *widget['columns']))
        rows = list(widget.get_children())[:200]
        while rows:
            row = rows.pop()
            yield str(widget.item(row, 'text'))
            # The first column of file lists holds the real file name.
            yield from (str(v) for v in widget.item(row, 'values')[1:])
            if widget.item(row, 'open'):
                rows += widget.get_children(row)[:200]
    elif isinstance(widget, ttk.Combobox):
        yield from (widget.get(), *map(str, widget['values']))
    elif isinstance(widget, (tk.Entry, ttk.Entry)):
        yield widget.get()
    elif isinstance(widget, tk.Text):
        yield widget.get('1.0', 'end')
    elif isinstance(widget, tk.Canvas):
        yield from (widget.itemcget(i, 'text') for i in widget.find_all() if widget.type(i) == 'text')
    elif 'text' in widget.keys():
        yield str(widget.cget('text'))
    for child in widget.winfo_children():
        yield from visible_texts(child)


def main(root):
    app = EditorApp(root)
    errors, found, seen = [], [], 0
    app.report_callback_exception = lambda *exc: errors.append(''.join(traceback.format_exception(*exc)))

    def pump(n=5):
        for _ in range(n):
            app.update()
            time.sleep(.02)

    def check(place):
        nonlocal seen
        pump()
        for text in visible_texts(app):
            seen += 1
            text = SIZE.sub('', text)
            if ui_copy.is_technical(text) or HEX_DUMP.search(text) or (
                    not place.startswith(('screen', 'archive')) and STORED_NAME.search(text)):   # those list files
                found.append(f'{place}: {text[:120]}')

    try:
        pump(12)
        app.select_container('chr/ChrArc.aar|chr/bb_b_01.aar', 'bb_b_01')
        app.populate_moves(select=24)
        check('animation')
        hit = next(i for i, m in enumerate(app.almt.moves) if any(
            link.record is not None for link in movecombat.collisions_for_move(app.root_data, 'bb_b_01', m)))
        app.populate_moves(select=hit)
        check('animation with a hit')
        app.populate_moves(select=24)
        for ni, node in enumerate(app.move.nodes):
            for ti, track in enumerate(node.tracks if node else ()):
                app.sel_track, app.sel_key = (ni, ti), None
                app.refresh_animation()
                check(f'animation, {track.field}')
        app.show_roster_sprite()
        check('sprite')
        app.show_workspace('koma')
        for card in (0, 1, 60, 300, 428, 692, 889):
            app.suite['koma'].open_card_by_id(card)
            check(f'Koma {card}')
        app.show_workspace('level')
        level = app.suite['level']
        for tab in ('objects', 'tiles', 'tutorial', 'problems'):
            level.bottom.show(tab)
            check(f'level, {tab}')
        for kind in ('floor', 'collider', 'item', 'gimmick', 'grip'):
            try:
                level.select_map_object(kind, 0)
            except (IndexError, KeyError):
                continue                                     # this stage has none
            check(f'level, {kind}')
        app.show_workspace('screen')
        screen = app.suite['screen']
        for scene in (2, 3, 7, 14, 21, 30):
            screen.load_scene(scene)
            check(f'screen {scene}')
        for path in ('chr/ChrArc.aar|chr/bb_b_01.aar', 'chr/ChrBin.aar', 'deck/Deck.aar', 'stage/stage.aar'):
            app.select_container(path, None)
            app.show_workspace('archive')
            pump()
            tree, kinds = app.member_tree, set()
            for row in tree.get_children(''):
                kind = tree.item(row, 'values')[1]
                if kind not in kinds:
                    kinds.add(kind)
                    tree.selection_set(row)
                    check(f'archive {path}, {kind}')
        assert not errors, '\n'.join(errors)
        assert not found, '\n'.join(dict.fromkeys(found))
        assert seen > 2000, seen
        assert not app.root_data.dirty_files()
        print(f'OK: {seen} visible texts in all workspaces, none with developer wording')
    finally:
        app.destroy()


if __name__ == '__main__':
    main(sys.argv[1])

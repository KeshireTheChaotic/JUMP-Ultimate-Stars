"""GUI: the named settings that came from the port are shown and change only their own bytes.

usage: py -3 tests/gui_port_values_smoke.py <game folder>   (reads only, saves nothing)
"""
import sys
import time
import tkinter as tk
import traceback
from pathlib import Path
from tkinter import messagebox, ttk
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
sys.path.insert(0, str(Path(__file__).resolve().parent))
from app.editor import EditorApp
from app.ui_copy import is_technical
from gui_plain_wording_smoke import visible_texts
from jus_formats import jpower


def changed_bytes(a, b):
    assert len(a) == len(b)
    return [i for i, (x, y) in enumerate(zip(a, b)) if x != y]


def main(root, shots=None):
    app = EditorApp(root)
    errors = []
    app.report_callback_exception = lambda *exc: errors.append(''.join(traceback.format_exception(*exc)))

    def pump(n=6):
        for _ in range(n):
            app.update()
            time.sleep(.02)

    def plain(where, widget):
        pump()
        texts = [t for t in visible_texts(widget) if t]
        bad = [t for t in texts if is_technical(t)]
        assert not bad, (where, bad)
        return texts

    def button(widget, text):
        if isinstance(widget, ttk.Button) and str(widget.cget('text')) == text:
            return widget
        return next((b for w in widget.winfo_children() if (b := button(w, text))), None)

    try:
        pump(12)
        missions(app, pump, plain)
        lists(app, pump, plain, button)
        upgrades(app, pump, plain)
        assert not errors, '\n'.join(errors)
        print('OK: missions, lists and Koma upgrades')
    finally:
        app.destroy()


def missions(app, pump, plain):
    app.show_workspace('level')
    lv = app.suite['level']
    w = lv.missions
    assert w.catalog is not None, w.load_error
    graph = w.catalog.graph
    seen = set()
    for i in range(graph.node_count):                # every mission shows without a change
        lv.tree.selection_set(f'n:{i}') if lv.tree.exists(f'n:{i}') else w.ws.select_mission(i)
        app.update()
        d = w.definition(i)
        seen.add(d.rule)
        table = w.catalog.missions if graph.get(i).mission else w.catalog.battles
        before = table.build()
        w.update_battle()
        table = w.catalog.missions if graph.get(i).mission else w.catalog.battles
        assert table.build() == before, f'mission {i} changed without an edit'
        w.update_computer() if d.opponents > 1 else None
        table = w.catalog.missions if graph.get(i).mission else w.catalog.battles
        assert table.build() == before, f'mission {i}: fighter changed without an edit'
    assert not lv.dirty
    print('missions', graph.node_count, 'rules', sorted(seen))
    node = next(i for i in range(graph.node_count) if w.definition(i).opponents > 1 and graph.get(i).mission)
    w.ws.select_mission(node)
    plain('mission', app)
    index = graph.get(node).definition_id
    before = w.catalog.missions.build()
    with patch.object(messagebox, 'askyesno', return_value=True):
        w.items_var.set(not w.items_var.get())
        w.player_deck_var.set(list(w.player_deck_box.choices)[2])
        w.update_battle()
        where = [p - w.catalog.missions._start(index) for p in changed_bytes(before, w.catalog.missions.build())]
        assert set(where) <= {0x77, 0x7C} and 0x7C in where, where
        app.undo()
        assert w.catalog.missions.build() == before
        w.teams_var.set(True)
        w._teams_changed()
        w.team_var.set('Team 4')
        w.personality_var.set(list(w.personality_box.choices)[5])
        dict(w.switched_off)[4].set(True)
        w.update_computer()
        where = [p - w.catalog.missions._start(index) for p in changed_bytes(before, w.catalog.missions.build())]
        assert set(where) <= set(range(0x80, 0x8C)), where
        entry = w.definition(node).computer(0)
        assert entry.team == 3 and entry.personality == 5 and entry.switched_off & 0x10, entry
        app.undo()
        assert w.catalog.missions.build() == before
        # a fighter that is added gets an entry of its own
        few = next(i for i in range(graph.node_count) if graph.get(i).mission and w.definition(i).opponents == 2)
        w.ws.select_mission(few)
        assert not w.definition(few).computer(1).present
        w.opponents_var.set('3')
        w.update_battle()
        assert w.definition(few).computer(1).present and w.definition(few).opponents == 3
        app.undo()
        assert w.catalog.missions.build() == before


def lists(app, pump, plain, button):
    data = app.root_data
    for path in ('bin/jpower.bin', 'bin/secret.bin', 'bin/commwin.bin'):
        app.open_table(path)
        for row in list(app.member_tree.get_children())[:12]:
            app.member_tree.selection_set(row)
            app.member_tree.focus(row)
            app._member_details()
            plain(f'{path} {row}', app)
    app.open_table('bin/secret.bin')
    app.member_tree.focus('t7')
    app._member_details()
    pump()
    before = data.read('bin/secret.bin')
    with patch('app.lifecycle.archive_navigation.ask_numbers', return_value=[250, 1]):
        button(app.member_details, 'Change…').invoke()
    assert changed_bytes(before, data.read('bin/secret.bin')) in ([58, 59], [58]), changed_bytes(before, data.read('bin/secret.bin'))
    assert 'After 250 battles' in app.member_tree.item('t7', 'values')[0]
    data.write_file('bin/secret.bin', before)


def upgrades(app, pump, plain):
    catalog = jpower.parse(app.root_data.read(jpower.PATH))
    kinds = {}
    for row in catalog.rows:
        for c in row.cells:
            kinds.setdefault(c.kind, row.root_card)
    for kind, card in kinds.items():
        if kind:
            app.open_koma_card(card)
            texts = plain(f'upgrade kind {kind}', app)
            assert 'Costs' in texts and 'Before that' in texts, kind


if __name__ == '__main__':
    main(*sys.argv[1:])

"""J-Galaxy mission panel (hosted by the Level workspace's right inspector).

A mission is a progression node in ``jgalaxy.bin`` that points at a 0xA4-byte
mission/battle definition; definition ``+0x75`` is the battle stage index
(``FUN_0207538C`` → battle object +0x160 → stage table 0x02092D08), so every
mission belongs to one stage of ``stage/stage.aar``.  The Level workspace
lists missions next to stages and loads the mission's stage when one is
selected.

Missions can be duplicated and deleted, which needs a new save file. Place, battle
settings, goals and rewards can be edited. Unknown bytes and flags are kept.
The wording comes from app.mission_copy.
"""
from __future__ import annotations

import tkinter as tk
from tkinter import ttk, messagebox

from jus_formats import roster
from jus_formats.progression import DefinitionTable, GalaxyGraph
from jus_package import progression as prog

from .. import hit_copy, mission_copy as copy, names, theme as T
from app.problems import reason

DOC = 'missions:galaxy'


_number = copy.leading


def _note(label, text: str) -> None:
    """An empty explanation takes no room."""
    label.configure(text=text)
    if text:
        label.grid()
    else:
        label.grid_remove()


NEW_SAVE = 'Existing save files will no longer fit. Test the change in the game with a new save file.'


def _tutorial_slot(text) -> int:
    """'Tutorial 5' -> 4; a plain number is the slot itself."""
    text = str(text).strip()
    return _number(text.removeprefix('Tutorial ')) - 1 if text.startswith('Tutorial ') else _number(text)



class MissionPanel:
    """Mission data, reward editor and its undo/apply state (no browser of its own)."""

    def __init__(self, workspace, parent):
        self.ws = workspace
        self.app = workspace.app
        self.catalog: prog.ProgressionCatalog | None = None
        self.load_error = ''
        self.node_id: int | None = None
        self.slot: int | None = None
        self._decks_of = None                    # game data the lists below were read from
        self._decks = {'player': {}, 'computer': {}, 'personality': {}}
        self._original: tuple[bytes, bytes, bytes] | None = None
        self._koma_values: list[str] = []
        self.kind_var = tk.StringVar(value='Koma')
        self.koma_var = tk.StringVar()
        self.resources = [tk.StringVar(value='0') for _ in range(6)]
        self.title_var = tk.StringVar()
        self.planet_var = tk.StringVar()
        self.node_kind_var = tk.StringVar(value='Mission')
        self.definition_var = tk.StringVar()
        self.stage_var = tk.StringVar()
        self.rule_var = tk.StringVar()
        self.tutorial_slot_var = tk.StringVar(value='0')
        self.opponents_var = tk.StringVar()
        self.time_var = tk.StringVar()
        self.environment_var = tk.BooleanVar(value=False)
        self.items_var = tk.BooleanVar(value=False)
        self.teams_var = tk.BooleanVar(value=False)
        self.player_deck_var = tk.StringVar()
        self.rule_number_var = tk.StringVar()
        self.rule_item_var = tk.StringVar()
        self.computer_var = tk.StringVar()
        self.computer_deck_var = tk.StringVar()
        self.personality_var = tk.StringVar()
        self.team_var = tk.StringVar()
        self.switched_off = [(bit, tk.BooleanVar(value=False)) for bit, _text in copy.SWITCHED_OFF]
        self.goal_code_var = tk.StringVar()
        self.prune_definition_var = tk.StringVar()
        self.frame = self._build(parent)

    # ------------------------------------------------------------ layout
    def _build(self, parent):
        """Scrollable form in the Inspector of the Level workspace."""
        body = ttk.Frame(parent)
        body.pack(fill='both', expand=True)
        canvas = tk.Canvas(body, bg=T.PANEL, highlightthickness=0)
        scrollbar = ttk.Scrollbar(body, orient='vertical', command=canvas.yview)
        canvas.configure(yscrollcommand=scrollbar.set)
        canvas.pack(side='left', fill='both', expand=True)
        scrollbar.pack(side='right', fill='y')
        main = ttk.Frame(canvas)
        window = canvas.create_window((0, 0), window=main, anchor='nw')
        main.bind('<Configure>', lambda _e: canvas.configure(scrollregion=canvas.bbox('all')))
        canvas.bind('<Configure>', lambda e: canvas.itemconfigure(window, width=e.width))
        wrap = int(280 * self.ws.k)
        self.heading = ttk.Label(main, text='Open game data to see the missions.', font=T.UI_BOLD, wraplength=wrap)
        self.heading.pack(fill='x', padx=8, pady=(9, 0))
        self.planet_label = ttk.Label(main, text='', wraplength=wrap, style='Muted.TLabel')
        self.planet_label.pack(fill='x', padx=8, pady=(0, 5))

        def section(title):
            frame = ttk.LabelFrame(main, text=title)
            frame.pack(fill='x', padx=6, pady=4)
            frame.columnconfigure(1, weight=1)
            return frame

        def caption(frame, row, text):
            ttk.Label(frame, text=text).grid(row=row, column=0, sticky='w', padx=6, pady=2)

        def choice(frame, row, text, var, command=None, state='readonly'):
            caption(frame, row, text)
            box = ttk.Combobox(frame, textvariable=var, state=state, width=16)
            box.grid(row=row, column=1, sticky='ew', padx=(4, 6), pady=2)
            if command:
                box.bind('<<ComboboxSelected>>', lambda _e: command())
            return box

        def spin(frame, row, text, var, low, high):
            caption(frame, row, text)
            box = ttk.Spinbox(frame, textvariable=var, from_=low, to=high, width=8)
            box.grid(row=row, column=1, sticky='w', padx=(4, 6), pady=2)
            return box

        def button(frame, row, text, command, tip=''):
            box = ttk.Button(frame, text=text, command=command)
            box.grid(row=row, column=0, columnspan=2, sticky='ew', padx=6, pady=(3, 6))
            if tip:
                T.Tooltip(box, tip)

        def note(frame, row):
            label = ttk.Label(frame, text='', wraplength=wrap, justify='left', style='Muted.TLabel')
            label.grid(row=row, column=0, columnspan=2, sticky='w', padx=6)
            label.grid_remove()
            return label

        place = section('Name and place')
        caption(place, 0, 'Name')
        title_row = ttk.Frame(place)
        title_row.grid(row=0, column=1, sticky='ew', padx=(4, 6), pady=2)
        self.title_entry = ttk.Entry(title_row, textvariable=self.title_var, width=12)
        self.title_entry.pack(side='left', fill='x', expand=True)
        self.title_entry.bind('<Return>', lambda _e: self.rename_definition())
        ttk.Button(title_row, text='Rename', command=self.rename_definition).pack(side='left', padx=(4, 0))
        self.planet_box = choice(place, 1, 'World', self.planet_var)
        choice(place, 2, 'Type', self.node_kind_var, self._kind_changed).configure(values=('Mission', 'Battle'))
        self.definition_box = choice(place, 3, 'Uses settings of', self.definition_var)
        button(place, 4, 'Change place', self.reassign_node, 'Move this entry to another world or give it other settings.')

        battle = section('Battle')
        self.shared_label = note(battle, 0)
        self.stage_box = choice(battle, 1, 'Stage', self.stage_var)
        self.rule_box = choice(battle, 2, 'Rule', self.rule_var, self._rule_changed)
        self.rule_label = note(battle, 3)
        spin(battle, 4, 'Fighters, with player', self.opponents_var, 1, 4)
        spin(battle, 5, 'Time limit', self.time_var, 0, 65535)
        self.time_label = note(battle, 6)
        self.time_var.trace_add('write', lambda *_: self._time_changed())
        self.tutorial_slot_entry = choice(battle, 7, 'Tutorial', self.tutorial_slot_var)
        self.tutorial_slot_entry.configure(values=[f'Tutorial {i + 1}' for i in range(6)])
        self.rule_number_label = ttk.Label(battle, text='')
        self.rule_number_label.grid(row=8, column=0, sticky='w', padx=6, pady=2)
        self.rule_number_entry = ttk.Spinbox(battle, textvariable=self.rule_number_var, from_=0, to=99999, width=8)
        self.rule_number_entry.grid(row=8, column=1, sticky='w', padx=(4, 6), pady=2)
        self.rule_number_note = note(battle, 9)
        self.rule_item_label = ttk.Label(battle, text='')
        self.rule_item_label.grid(row=10, column=0, sticky='w', padx=6, pady=2)
        self.rule_item_box = ttk.Combobox(battle, textvariable=self.rule_item_var, state='readonly', width=16)
        self.rule_item_box.grid(row=10, column=1, sticky='ew', padx=(4, 6), pady=2)
        self.player_deck_box = choice(battle, 11, 'Deck of the player', self.player_deck_var)
        for row, (text, var) in enumerate((('Items appear', self.items_var), ('Team battle', self.teams_var),
                                           ('Stage hazards and switches on', self.environment_var)), 12):
            ttk.Checkbutton(battle, text=text, variable=var, command=self._teams_changed).grid(
                row=row, column=0, columnspan=2, sticky='w', padx=6, pady=1)
        button(battle, 15, 'Change battle', self.update_battle)

        goals = section('Goals and rewards')
        table = ttk.Frame(goals)
        table.grid(row=0, column=0, columnspan=2, sticky='ew', padx=4, pady=4)
        self.goals = ttk.Treeview(table, columns=('code', 'detail'), show='tree headings', height=5, selectmode='browse')
        for col, text, width, stretch in (('#0', 'No.', 38, False), ('code', 'Goal', 170, True),
                                          ('detail', 'Reward', 110, True)):
            self.goals.heading(col, text=text, anchor='w')
            self.goals.column(col, width=int(width * self.ws.k), stretch=stretch)
        sb = ttk.Scrollbar(table, command=self.goals.yview)
        self.goals.configure(yscrollcommand=sb.set)
        self.goals.pack(side='left', fill='x', expand=True)
        sb.pack(side='right', fill='y')
        self.goals.bind('<<TreeviewSelect>>', self.select_goal)
        # text from bin/clearlst.bin, check from bin/clear.bin (ov06 FUN_02160A48)
        self.goal_combo = choice(goals, 1, 'Goal', self.goal_code_var)
        self.goal_rule = note(goals, 2)
        row = ttk.Frame(goals)
        row.grid(row=3, column=0, columnspan=2, sticky='ew', padx=6, pady=(3, 6))
        ttk.Button(row, text='Change goal', command=self.update_goal_code).pack(side='left')
        ttk.Button(row, text='Add goal', command=self.add_goal).pack(side='left', padx=4)
        ttk.Button(row, text='Remove last', command=self.remove_goal).pack(side='left')
        choice(goals, 4, 'Reward', self.kind_var, self._update_kind).configure(values=('Koma', 'Points'))
        self.koma_entry = choice(goals, 5, 'Koma', self.koma_var, state='normal')
        self.koma_entry.bind('<KeyRelease>', self._filter_koma)
        self.koma_info = note(goals, 6)
        self.koma_var.trace_add('write', lambda *_: self._update_koma_info())
        self.resource_grid = ttk.Frame(goals)
        self.resource_grid.grid(row=7, column=0, columnspan=2, sticky='ew', padx=6)
        self.resource_entries = []
        for i, var in enumerate(self.resources):
            ttk.Label(self.resource_grid, text=f'Points {i + 1}').grid(row=i // 3 * 2, column=i % 3, sticky='w', padx=(0, 6))
            entry = ttk.Spinbox(self.resource_grid, textvariable=var, from_=0, to=65535, width=7)
            entry.grid(row=i // 3 * 2 + 1, column=i % 3, sticky='w', padx=(0, 6), pady=(0, 4))
            self.resource_entries.append(entry)
        button(goals, 8, 'Change reward', self.update_reward)

        computer = section('Computer players')
        self.computer_box = choice(computer, 0, 'Fighter', self.computer_var, self._show_computer)
        self.computer_deck_box = choice(computer, 1, 'Deck', self.computer_deck_var)
        self.personality_box = choice(computer, 2, 'Personality', self.personality_var)
        T.Tooltip(self.personality_box, 'Decides how the fighter plays. The strength goes from 0 to 7.')
        self.team_box = choice(computer, 3, 'Team', self.team_var)
        self.team_box.configure(values=list(copy.TEAMS))
        ttk.Label(computer, text='This fighter does not use:').grid(
            row=4, column=0, columnspan=2, sticky='w', padx=6, pady=(4, 0))
        boxes = ttk.Frame(computer)
        boxes.grid(row=5, column=0, columnspan=2, sticky='ew', padx=6)
        for row, ((_bit, text), (_same, var)) in enumerate(zip(copy.SWITCHED_OFF, self.switched_off)):
            ttk.Checkbutton(boxes, text=text, variable=var).grid(row=row, column=0, sticky='w')
        button(computer, 6, 'Change fighter', self.update_computer)

        structural = section('Add or remove missions')
        ttk.Label(structural, text='These changes need a new save file.', style='Muted.TLabel').grid(
            row=0, column=0, columnspan=2, sticky='w', padx=6)
        button(structural, 1, 'Duplicate this mission', self.duplicate_node)
        button(structural, 2, 'Delete this mission', self.delete_node)
        self.unused_box = choice(structural, 3, 'Unused settings', self.prune_definition_var)
        button(structural, 4, 'Delete unused settings', self.delete_unused_definition)
        self._update_kind()
        return body


    # ------------------------------------------------------------ data
    def on_root(self):
        self.catalog = None
        self._original = None
        self._decks_of = None
        self.load_error = ''
        self.node_id = None
        self.slot = None
        root = self.app.root_data
        if root and root.exists(prog.GRAPH) and root.exists(prog.MISSIONS) and root.exists(prog.BATTLES):
            try:
                self.catalog = prog.ProgressionCatalog.load(root)
                self._original = self._blobs()
            except (OSError, ValueError, IndexError, KeyError) as exc:
                self.load_error = 'The missions could not be read.'
                self.app.status.set(f'{self.load_error} {reason(exc)}')
        elif root:
            self.load_error = 'The game data has no missions.'
        self.refresh()

    def _blobs(self):
        c = self.catalog
        return c.graph.build(), c.missions.build(), c.battles.build()

    def definition(self, node_id):
        return self.catalog.definition(self.catalog.graph.get(node_id))

    def stage_of(self, node_id) -> str | None:
        """Stage stem the node's battle runs on (definition +0x75 → stage table)."""
        return roster.stage_stem(self.definition(node_id).stage_index)

    def nodes_by_stage(self) -> dict[str, list[int]]:
        out: dict[str, list[int]] = {}
        if self.catalog is not None:
            for i in range(self.catalog.graph.node_count):
                stem = self.stage_of(i)
                if stem:
                    out.setdefault(stem, []).append(i)
        return out

    def node_label(self, i):
        return f'{i}: {self.definition(i).name}'

    # ------------------------------------------------------------ view
    def select_node(self, node_id):
        if node_id != self.node_id:
            self.node_id = node_id
            self.slot = None
        self.refresh()

    def refresh(self):
        c = self.catalog
        self.goals.delete(*self.goals.get_children())
        if c is None:
            self.heading.configure(text=self.load_error or 'Open game data to see the missions.')
            return
        self._fill_choices()
        if self.node_id is None:
            self.heading.configure(text='Choose a mission on the left.')
            self.planet_label.configure(text='')
            for label in (self.shared_label, self.rule_label, self.time_label, self.goal_rule):
                _note(label, '')
            for var in (self.title_var, self.planet_var, self.definition_var, self.stage_var, self.rule_var,
                        self.tutorial_slot_var, self.opponents_var, self.time_var, self.goal_code_var,
                        self.player_deck_var, self.computer_var, self.computer_deck_var, self.personality_var,
                        self.team_var):
                var.set('')
            self._show_rule_numbers(None)
            return
        n = c.graph.get(self.node_id)
        d = c.definition(n)
        self.heading.configure(text=d.name)
        location = c.graph.planet_location_id(n.planet_id)
        self.planet_label.configure(text=f'{"Mission" if n.mission else "Battle"} in {c.graph.planet_name(n.planet_id)}'
                                    + (f', {c.graph.location_name(location)}' if location < c.graph.location_count else ''))
        self.title_var.set(d.name)
        self.planet_var.set(f'{n.planet_id}: {c.graph.planet_name(n.planet_id)}')
        self.node_kind_var.set('Mission' if n.mission else 'Battle')
        self._kind_changed(n.definition_id)
        linked = self._linked(n)
        _note(self.shared_label, f'{linked} missions use these settings. A change applies to all of them.'
              if linked > 1 else '')
        self.stage_var.set(self._stage_label(d.stage_index))
        self.rule_var.set(copy.rule(d.rule))
        self.tutorial_slot_var.set(f'Tutorial {int.from_bytes(d.data[0x70:0x74], "little") + 1}' if d.rule == 3 else '')
        self.opponents_var.set(str(d.opponents))
        self.time_var.set(str(d.time_value))
        self._rule_changed()
        self.environment_var.set(bool(d.data[0x7C] & 0x02))
        self.items_var.set(d.items_on)
        self.teams_var.set(d.teams_on)
        self._pick(self.player_deck_box, self.player_deck_var, self._decks['player'], d.player_deck)
        self._show_rule_numbers(d)
        self._show_computers(d)
        old_slot = self.slot
        for reward in n.rewards:
            detail = (names.koma(self.app.root_data, reward.koma_id) if reward.is_koma else
                      ', '.join(str(v) for v in reward.resources if v) + ' points')
            goal = copy.goal(c.goals, reward.goal_code).split(': ', 1)[1]
            self.goals.insert('', 'end', iid=f's:{reward.slot}', text=f'{reward.slot + 1}', values=(goal, detail))
        self.slot = None
        if old_slot is not None and old_slot < n.goal_count:
            self.goals.selection_set(f's:{old_slot}')
            self.select_goal()
        elif n.goal_count:
            self.goals.selection_set('s:0')
            self.select_goal()

    def _fill_choices(self):
        """Lists of worlds, stages, rules, goals, Koma and unused settings."""
        c, root = self.catalog, self.app.root_data
        self.planet_box.configure(values=[f'{i}: {c.graph.planet_name(i)}' for i in range(c.graph.planet_count)])
        self.stage_box.configure(values=[self._stage_label(i) for i in range(len(roster.STAGES))])
        self.rule_box.configure(values=[copy.rule(i) for i in range(len(copy.RULES))])
        self.goal_combo.configure(values=[copy.goal(c.goals, g.id) for g in c.goals.goals] if c.goals else [])
        if len(self._koma_values) != c.card_count:
            self._koma_values = [f'{i}: {names.koma(root, i)}' for i in range(c.card_count)]
        self.koma_entry.configure(values=self._koma_values)
        if self._decks_of is not root:
            self._decks_of = root
            self._decks = {'player': {'Own deck': copy.OWN_DECK, **copy.decks(root, 'priv')},
                           'computer': copy.decks(root, 'jadv'), 'personality': copy.personalities(root)}
        used = {(n.mission, n.definition_id) for n in map(c.graph.get, range(c.graph.node_count))}
        mission = self.node_kind_var.get() == 'Mission'
        table = c.missions if mission else c.battles
        self.unused_box.configure(values=[f'{i}: {table.get(i).name}' for i in range(table.count)
                                          if (mission, i) not in used])

    def _stage_label(self, index: int) -> str:
        stem = roster.stage_stem(index)
        return f'{index}: {names.stage(self.app.root_data, stem) if stem else "Unknown stage"}'

    def _linked(self, node) -> int:
        """Number of entries that use the same settings."""
        graph = self.catalog.graph
        return sum(1 for i in range(graph.node_count)
                   if (other := graph.get(i)).mission == node.mission and other.definition_id == node.definition_id)

    def _kind_changed(self, chosen: int | None = None):
        """The mission and the battle settings are two lists."""
        if self.catalog is None:
            return
        table = self.catalog.missions if self.node_kind_var.get() == 'Mission' else self.catalog.battles
        values = [f'{i}: {table.get(i).name}' for i in range(table.count)]
        self.definition_box.configure(values=values)
        self.definition_var.set(values[chosen] if chosen is not None and chosen < len(values) else values[0])
        self.prune_definition_var.set('')
        self._fill_choices()

    def _rule_changed(self):
        """Explanation of the rule; only battles with the tutorial rule play a script (ov06 02171C20)."""
        try:
            rule = _number(self.rule_var.get())
        except ValueError:
            return
        _note(self.rule_label, copy.rule_text(self.app.root_data, rule))
        tutorial = rule == 3 and self.node_kind_var.get() == 'Battle'
        self.tutorial_slot_entry.configure(state='readonly' if tutorial else 'disabled')
        if tutorial and not self.tutorial_slot_var.get():
            self.tutorial_slot_var.set('Tutorial 1')
        elif not tutorial:
            self.tutorial_slot_var.set('')
        self._time_changed()
        if hasattr(self, 'rule_item_box') and self.node_id is not None:
            self._show_rule_numbers(self.definition(self.node_id))

    # ------------------------------------------------------------ numbers of the rule, computer players
    @staticmethod
    def _pick(box, var, choices, value):
        """Show a stored number in its list; one that is not in the list stays as it is."""
        choices, current = hit_copy.with_current(choices, value, f'{value}: Not in the game data')
        box.choices = choices
        box.configure(values=list(choices))
        var.set(current)

    @staticmethod
    def _picked(box, var, otherwise):
        return getattr(box, 'choices', {}).get(var.get(), otherwise)

    def _show_rule_numbers(self, d):
        """Only the numbers the chosen rule reads."""
        try:
            rule = _number(self.rule_var.get()) if d is not None else -1
        except ValueError:
            rule = -1
        number, item = copy.rule_number(rule), copy.rule_item(rule)
        for widget in (self.rule_number_label, self.rule_number_entry):
            (widget.grid if number else widget.grid_remove)()
        _note(self.rule_number_note, number[1] if number else '')
        if number:
            self.rule_number_label.configure(text=number[0])
            self.rule_number_var.set(str(d.rule_number if rule == d.rule else 0))
        for widget in (self.rule_item_label, self.rule_item_box):
            (widget.grid if item else widget.grid_remove)()
        if item:
            self.rule_item_label.configure(text=item[0])
            self._pick(self.rule_item_box, self.rule_item_var, item[1],
                       d.rule_item if rule == d.rule else next(iter(item[1].values())))

    def _show_computers(self, d):
        fighters = [f'Fighter {i + 2}' for i in range(min(d.opponents - 1, 3))]
        self.computer_box.configure(values=fighters)
        if self.computer_var.get() not in fighters:
            self.computer_var.set(fighters[0] if fighters else '')
        self._show_computer()

    def _computer_slot(self) -> int | None:
        text = self.computer_var.get()
        return int(text.removeprefix('Fighter ')) - 2 if text else None

    def _show_computer(self):
        slot = self._computer_slot()
        if self.catalog is None or self.node_id is None or slot is None:
            for var in (self.computer_deck_var, self.personality_var, self.team_var):
                var.set('')
            for _bit, var in self.switched_off:
                var.set(False)
            return
        entry = self.definition(self.node_id).computer(slot)
        self._pick(self.computer_deck_box, self.computer_deck_var, self._decks['computer'], entry.deck)
        self._pick(self.personality_box, self.personality_var, self._decks['personality'], entry.personality)
        self._pick(self.team_box, self.team_var, copy.TEAMS, entry.team)
        for bit, var in self.switched_off:
            var.set(bool(entry.switched_off & (1 << bit)))
        self._teams_changed()

    def _teams_changed(self):
        """The team of a fighter only counts in a team battle."""
        self.team_box.configure(state='readonly' if self.teams_var.get() else 'disabled')

    def _set_computer(self, trial, node):
        slot = self._computer_slot()
        if slot is None:
            raise copy.Problem('This battle has no computer players.')
        old = trial.get(node.definition_id).computer(slot)
        off = old.switched_off
        for bit, var in self.switched_off:
            off = off | (1 << bit) if var.get() else off & ~(1 << bit)
        trial.set_computer(node.definition_id, slot, deck=self._picked(self.computer_deck_box, self.computer_deck_var, old.deck),
                           personality=self._picked(self.personality_box, self.personality_var, old.personality),
                           switched_off=off, team=self._picked(self.team_box, self.team_var, old.team))

    def update_computer(self):
        self._edit_shared_definition(self._set_computer, error_title='Computer player',
                                     checkpoint_label='change computer player',
                                     status='Computer player changed. Apply to keep it.')

    def _set_extras(self, trial, node):
        """Items, teams, the deck of the player and the numbers of the rule."""
        d = trial.get(node.definition_id)
        trial.set_switches(node.definition_id, items=self.items_var.get(), teams=self.teams_var.get())
        trial.set_player_deck(node.definition_id, self._picked(self.player_deck_box, self.player_deck_var, d.player_deck))
        number, item = copy.rule_number(d.rule), copy.rule_item(d.rule)
        trial.set_rule_numbers(
            node.definition_id, number=_number(self.rule_number_var.get(), number[0]) if number else None,
            item=self._picked(self.rule_item_box, self.rule_item_var, d.rule_item) if item else None)
        for slot in range(min(d.opponents - 1, 3)):
            entry = d.computer(slot)
            if not entry.present:                # a fighter that was added needs an entry of its own
                trial.set_computer(node.definition_id, slot, deck=0, personality=0, switched_off=0, team=slot + 1)

    def _time_changed(self):
        if not hasattr(self, 'time_label'):
            return
        try:
            text = copy.time_text(self.app.root_data, _number(self.rule_var.get()), _number(self.time_var.get()))
        except ValueError:
            text = ''
        _note(self.time_label, text)

    def _filter_koma(self, _event=None):
        """Typing part of a name shortens the list."""
        text = self.koma_var.get().strip().lower()
        self.koma_entry.configure(values=[v for v in self._koma_values if text in v.lower()] or self._koma_values)

    def select_goal(self, _event=None):
        selected = self.goals.selection()
        if not selected or self.catalog is None or self.node_id is None:
            self.slot = None
            return
        slot = int(selected[0][2:])
        reward = self.catalog.graph.get(self.node_id).rewards[slot]
        self.slot = slot
        goals = self.catalog.goals
        self.goal_code_var.set(copy.goal(goals, reward.goal_code))
        _note(self.goal_rule, copy.goal_check(goals.get(reward.goal_code) if goals else None))
        self.kind_var.set('Koma' if reward.is_koma else 'Points')
        koma = max(0, reward.koma_id)
        self.koma_var.set(f'{koma}: {names.koma(self.app.root_data, koma)}')
        for var, quantity in zip(self.resources, reward.resources):
            var.set(str(quantity))
        self._update_kind()

    def _update_kind(self):
        is_koma = self.kind_var.get() == 'Koma'
        self.koma_entry.configure(state='normal' if is_koma else 'disabled')
        if is_koma:
            self.resource_grid.grid_remove()
        else:
            self.resource_grid.grid()
        self._update_koma_info()

    def _update_koma_info(self):
        if not hasattr(self, 'koma_info'):
            return
        if self.catalog is None or self.kind_var.get() != 'Koma':
            _note(self.koma_info, '')
            return
        try:
            id_ = _number(self.koma_var.get())
            if not 0 <= id_ < self.catalog.card_count:
                raise ValueError
        except ValueError:
            _note(self.koma_info, 'Choose a Koma from the list.')
            return
        try:
            card = self.app.root_data.read(prog.CARD_TABLE)[id_ * 12:id_ * 12 + 12]
            known = roster.KOMA_SERIES_PREFIXES
            series = names.series(self.app.root_data, known[card[4]] if card[4] < len(known) else '')
            typ = ('Battle Koma', 'Support Koma', 'Help Koma')[min(card[6], 2)]
            _note(self.koma_info, ', '.join(x for x in (series, typ, f'{card[8] + 1} panels') if x))
        except (OSError, KeyError, IndexError):
            _note(self.koma_info, '')

    # ------------------------------------------------------------ edits
    def checkpoint(self, label):
        snap = self.snapshot()
        if snap is not None:
            self.ws.focus = 'mission'
            self.app.history.push(DOC, label, snap)
            self.app._update_undo_label()

    def _edited(self, status):
        self.ws.focus = 'mission'
        self.ws.mission_changed()
        self.app.update_dirty()
        self.app.status.set(status)

    def update_reward(self):
        if self.catalog is None or self.node_id is None or self.slot is None:
            self.app.status.set('Choose a goal first.')
            return
        try:
            reward = self.catalog.graph.get(self.node_id).rewards[self.slot]
            if self.kind_var.get() == 'Koma':
                arg = _number(self.koma_var.get(), 'Koma')
                if reward.koma_id == arg:
                    return
                if not 0 <= arg < self.catalog.card_count:
                    raise copy.Problem('Choose a Koma from the list.')
                self.checkpoint('change Koma reward')
                self.catalog.graph.grant_koma(self.node_id, self.slot, arg, card_count=self.catalog.card_count)
            else:
                quantities = tuple(_number(v.get(), f'Points {i + 1}') for i, v in enumerate(self.resources))
                if reward.koma_id == -1 and reward.resources == quantities:
                    return
                if len(quantities) != 6 or any(not 0 <= x <= 0xFFFF for x in quantities):
                    raise copy.Problem('Points must be from 0 to 65535.')
                self.checkpoint('change points reward')
                self.catalog.graph.grant_resources(self.node_id, self.slot, quantities)
        except (ValueError, IndexError) as exc:
            messagebox.showerror('Reward', copy.problem(exc, 'This reward cannot be used.'))
            return
        self.refresh()
        self._edited(f'Reward {self.slot + 1} changed. Apply to keep it.')

    def rename_definition(self):
        if self.catalog is None or self.node_id is None:
            return
        node = self.catalog.graph.get(self.node_id)
        table = self.catalog.missions if node.mission else self.catalog.battles
        title = self.title_var.get()
        if title == table.get(node.definition_id).name:
            return
        try:
            # Validate on a copy, so malformed titles never create an undo entry.
            DefinitionTable.parse(table.build()).rename(node.definition_id, title)
        except ValueError:
            messagebox.showerror('Name', 'The name is empty, too long, or has characters the game does not know.')
            return
        self.checkpoint('rename mission')
        table.rename(node.definition_id, title)
        self.refresh()
        self._edited(f'Renamed to {title}. Apply to keep it.')

    # ------------------------------------------------------------ place and battle
    def reassign_node(self):
        if self.catalog is None or self.node_id is None:
            return
        try:
            c = self.catalog
            planet = _number(self.planet_var.get(), 'World')
            definition = _number(self.definition_var.get(), 'Uses settings of')
            mission = self.node_kind_var.get() == 'Mission'
            check = GalaxyGraph.parse(c.graph.build())
            check.place_node(self.node_id, planet_id=planet, definition_id=definition,
                             mission=mission, missions=c.missions, battles=c.battles)
            if check.build() == c.graph.build():
                return
        except (ValueError, IndexError) as exc:
            messagebox.showerror('Place', copy.problem(exc, 'The world is full or these settings cannot be used here.'))
            return
        self.checkpoint('change mission place')
        c.graph = check
        self._edited('Mission moved. Apply to keep it.')
        self.ws.select_mission(self.node_id)

    def _edit_shared_definition(self, mutate, *, error_title, checkpoint_label, status):
        """Validate and stage an edit that retains the original definition ID.

        The trial table is byte-identical until mutation is validated.
        A shared-reference prompt occurs before the undo checkpoint/commit,
        so cancellation, invalid data and unchanged serialization leave all
        staged data, history and selections untouched.

        Do NOT use for create/remove/compact operations: those have distinct
        fresh-save compatibility and progression-reference requirements.
        """
        if self.catalog is None or self.node_id is None:
            return False
        catalog = self.catalog
        node = catalog.graph.get(self.node_id)
        table = catalog.missions if node.mission else catalog.battles
        try:
            trial = DefinitionTable.parse(table.build())
            mutate(trial, node)
            if trial.build() == table.build():
                return False
        except (ValueError, IndexError) as exc:
            messagebox.showerror(error_title, copy.problem(exc, 'The game cannot store these settings.'))
            return False

        linked = self._linked(node)
        if linked > 1 and not messagebox.askyesno(
                error_title, f'{linked} missions use these settings. Change all of them?'):
            return False
        self.checkpoint(checkpoint_label)
        if node.mission:
            catalog.missions = trial
        else:
            catalog.battles = trial
        self._edited(status)
        self.ws.select_mission(self.node_id)
        return True

    def _set_stage(self, trial, node):
        index = _number(self.stage_var.get(), 'Stage')
        if roster.stage_stem(index) is None:
            raise copy.Problem('Choose a stage from the list.')
        trial.set_stage(node.definition_id, index)
        trial.set_environment(node.definition_id, self.environment_var.get())

    def _set_battle(self, trial, node):
        trial.set_battle_parameters(
            node.definition_id, rule=_number(self.rule_var.get(), 'Rule'),
            opponents=_number(self.opponents_var.get(), 'Fighters'),
            time_value=_number(self.time_var.get(), 'Time limit'))
        if not node.mission and trial.get(node.definition_id).rule == 3:
            trial.set_tutorial_slot(node.definition_id, _tutorial_slot(self.tutorial_slot_var.get()))

    def update_battle(self):
        """Stage and battle settings in one step."""
        def mutate(trial, node):
            self._set_stage(trial, node)
            self._set_battle(trial, node)
            self._set_extras(trial, node)

        self._edit_shared_definition(mutate, error_title='Battle', checkpoint_label='change battle settings',
                                     status='Battle settings changed. Apply to keep them.')

    def update_stage(self):
        self._edit_shared_definition(self._set_stage, error_title='Stage', checkpoint_label='change battle stage',
                                     status='Stage changed. Apply to keep it.')

    def update_battle_parameters(self):
        self._edit_shared_definition(self._set_battle, error_title='Battle', checkpoint_label='change battle settings',
                                     status='Battle settings changed. Apply to keep them.')


    def update_goal_code(self):
        if self.catalog is None or self.node_id is None or self.slot is None:
            return
        try:
            code = self._goal_id()
            check = GalaxyGraph.parse(self.catalog.graph.build())
            check.set_goal_code(self.node_id, self.slot, code)
            if check.build() == self.catalog.graph.build():
                return
        except (ValueError, IndexError) as exc:
            messagebox.showerror('Goal', copy.problem(exc, 'This goal cannot be used.'))
            return
        goals = self.catalog.goals
        g = goals.get(code) if goals else None
        if g is None and not messagebox.askyesno(
                'Goal', 'This goal has no text in the game. Use it anyway?'):
            return
        self.checkpoint('change goal')
        self.catalog.graph = check
        self.refresh()
        self._edited(f'Goal {self.slot + 1} changed. Apply to keep it.')

    def _goal_id(self) -> int:
        """Goal id from the picker text ('7: Make 1 ring-out KO!') or a plain number."""
        code = _number(self.goal_code_var.get(), 'Goal')
        goals = self.catalog.goals
        problem = goals.validate(code) if goals else None
        if problem:
            raise copy.Problem('Choose a goal from the list.')
        return code

    def add_goal(self):
        if self.catalog is None or self.node_id is None:
            return
        try:
            code = self._goal_id()
            koma_id = _number(self.koma_var.get(), 'Koma')
            trial = GalaxyGraph.parse(self.catalog.graph.build())
            slot = trial.append_goal(self.node_id, code, koma_id=koma_id,
                                     card_count=self.catalog.card_count)
        except (ValueError, IndexError) as exc:
            messagebox.showerror('Add goal', copy.problem(exc, 'A mission can have at most six goals.'))
            return
        goals = self.catalog.goals
        text = copy.goal(goals, code).split(': ', 1)[1]
        if not messagebox.askyesno('Add goal', f'Add goal {slot + 1}: {text}\nTest the mission in the game afterwards.'):
            return
        self.checkpoint('add goal')
        self.catalog.graph = trial
        self.slot = slot
        self.refresh()
        self._edited(f'Goal {slot + 1} added. Apply to keep it.')

    def remove_goal(self):
        if self.catalog is None or self.node_id is None:
            return
        trial = GalaxyGraph.parse(self.catalog.graph.build())
        try:
            slot = trial.remove_last_goal(self.node_id)
        except ValueError:
            messagebox.showerror('Remove goal', 'This mission has no goal to remove.')
            return
        if not messagebox.askyesno('Remove goal', f'Remove goal {slot + 1} from this mission?'):
            return
        self.checkpoint('remove last goal')
        self.catalog.graph = trial
        self.slot = max(0, slot - 1) if slot else None
        self.refresh()
        self._edited('Last goal removed. Apply to keep it.')

    # ------------------------------------------------------------ add and remove (needs a new save file)
    def duplicate_node(self):
        """Duplicate the selected J-Galaxy node and its definition atomically."""
        c = self.catalog
        if c is None or self.node_id is None:
            return
        node = c.graph.get(self.node_id)
        old_definition = c.definition(node)
        try:
            trial_graph = GalaxyGraph.parse(c.graph.build())
            trial_missions = DefinitionTable.parse(c.missions.build())
            trial_battles = DefinitionTable.parse(c.battles.build())
            trial_table = trial_missions if node.mission else trial_battles
            # Validate CP932 byte length before adding the cloned definition.
            name = (old_definition.name if not old_definition.name.startswith('⟦raw CP932:')
                    else 'Mission')[:48] + ' Copy'
            new_definition = trial_table.clone_definition(node.definition_id, name)
            new_node = trial_graph.append_clone_node(
                self.node_id, definition_id=new_definition,
                missions=trial_missions, battles=trial_battles)
            errors = trial_graph.validate_references(trial_missions, trial_battles, c.card_count)
            if errors:
                raise ValueError('; '.join(errors[:5]))
        except (ValueError, IndexError):
            messagebox.showerror('Duplicate mission', 'This mission cannot be duplicated: a list of the game is full.')
            return
        if not messagebox.askyesno('Duplicate mission', f'Add "{name}" as a new mission?\n{NEW_SAVE}'):
            return
        self.checkpoint('duplicate mission')
        c.graph, c.missions, c.battles = trial_graph, trial_missions, trial_battles
        self._edited(f'{name} added. Apply to keep it.')
        self.ws.select_mission(new_node)

    def delete_node(self):
        c = self.catalog
        if c is None or self.node_id is None:
            return
        doomed = self.node_id
        trial = GalaxyGraph.parse(c.graph.build())
        try:
            trial.remove_node(doomed)
            errors = trial.validate_references(c.missions, c.battles, c.card_count)
            if errors:
                raise ValueError('; '.join(errors[:5]))
        except (ValueError, IndexError):
            messagebox.showerror('Delete mission', 'This mission cannot be deleted: other entries need it.')
            return
        if not messagebox.askyesno('Delete mission', f'Delete "{self.definition(doomed).name}"?\n{NEW_SAVE}'):
            return
        self.checkpoint('delete mission')
        c.graph = trial
        self.node_id = None
        self.slot = None
        self._edited('Mission deleted. Apply to keep the change.')
        self.ws.select_mission(min(doomed, trial.node_count - 1))

    def delete_unused_definition(self):
        c = self.catalog
        if c is None:
            return
        mission = self.node_kind_var.get() == 'Mission'
        try:
            definition_id = _number(self.prune_definition_var.get(), 'Unused settings')
            trial_graph = GalaxyGraph.parse(c.graph.build())
            trial_missions = DefinitionTable.parse(c.missions.build())
            trial_battles = DefinitionTable.parse(c.battles.build())
            table = trial_missions if mission else trial_battles
            trial_graph.remove_definition_references(mission=mission, index=definition_id)
            table.remove_definition(definition_id)
            errors = trial_graph.validate_references(trial_missions, trial_battles, c.card_count)
            if errors:
                raise ValueError('; '.join(errors[:5]))
        except (ValueError, IndexError) as exc:
            messagebox.showerror('Delete unused settings', copy.problem(exc, 'These settings are still in use.'))
            return
        if not messagebox.askyesno('Delete unused settings',
                f'Delete "{(c.missions if mission else c.battles).get(definition_id).name}"?\n{NEW_SAVE}'):
            return
        self.checkpoint('delete unused settings')
        c.graph, c.missions, c.battles = trial_graph, trial_missions, trial_battles
        self.node_id = None
        self.slot = None
        self._edited('Unused settings deleted. Apply to keep the change.')
        self.ws.select_mission(0)

    # ------------------------------------------------------------ undo / apply
    def snapshot(self):
        return self._blobs() if self.catalog is not None else None

    def restore(self, snap):
        g, m, b = snap
        self.catalog.graph = GalaxyGraph.parse(g)
        self.catalog.missions = DefinitionTable.parse(m)
        self.catalog.battles = DefinitionTable.parse(b)
        self.refresh()
        self.ws.mission_changed()

    @property
    def dirty(self):
        return self.catalog is not None and self._blobs() != self._original

    def apply(self) -> list[str] | None:
        """Write changed progression files; returns their names, or None on a validation error."""
        if not self.dirty:
            return []
        blobs = self._blobs()
        try:
            graph = GalaxyGraph.parse(blobs[0])
            DefinitionTable.parse(blobs[1]).validate_name_edits(self._original[1])
            DefinitionTable.parse(blobs[2]).validate_name_edits(self._original[2])
            problems = graph.validate_references(DefinitionTable.parse(blobs[1]), DefinitionTable.parse(blobs[2]),
                                                 self.catalog.card_count)
            if problems:
                raise ValueError('; '.join(problems[:8]))
            # Never introduce new broken navigation edges during an edit.
            # Pre-existing quirks in an original ROM are diagnostic only.
            baseline = set(GalaxyGraph.parse(self._original[0]).validate_navigation())
            introduced = [p for p in graph.validate_navigation() if p not in baseline]
            if introduced:
                raise ValueError('New broken J-Galaxy menu links: ' + '; '.join(introduced[:8]))
        except (ValueError, IndexError) as exc:
            messagebox.showerror('Missions', f'The missions could not be saved.\n{reason(exc, "A value cannot be stored.")}')
            return None
        changed = []
        for path, current, previous in zip((prog.GRAPH, prog.MISSIONS, prog.BATTLES), blobs, self._original):
            if current != previous:
                self.app.root_data.write(path, current)
                changed.append(path.rsplit('|', 1)[-1])
        self._original = blobs
        return changed

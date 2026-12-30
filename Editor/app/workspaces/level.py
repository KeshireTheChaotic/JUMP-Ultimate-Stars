"""Level workspace: worlds and missions on the left, the stage in the middle.

The child lists of the original J-Galaxy menu drive the left tree. The Inspector
edits the mission (battle settings, goals, rewards) and shows the stage; the bottom
dock holds the background layers, the stage objects, the tutorials and the tiles.
"""

from __future__ import annotations

import tkinter as tk
from pathlib import Path
from tkinter import filedialog, messagebox, ttk

from PIL import Image, ImageTk, ImageChops

from jus_formats import altm as altmmod
from jus_formats import battleai, dstx, stagephysics, stagecamera
from jus_package import scenes, tilemap, stagepreview, stageoverlay, stagesprites

from .. import names, stage_copy, theme as T
from ..widgets.number_form import ask_numbers
from ..widgets.layers import LayerList
from .base import SuiteWorkspace
from .missions import DOC as MISSION_DOC, MissionPanel
from .mapobjects import MapObjectsPanel
from .tutorials import TutorialPanel
from app.problems import reason

AI_ALL_LINKS = 'All movements'
AI_SPEEDS = dict(zip(('Fast', 'Normal', 'Slow'), battleai.AIMV_PROFILES))
AI_LINK_COLOURS = ('#7FDBFF', '#2ECC40', '#FFDC00', '#FF851B', '#F012BE', '#B10DC9', '#39CCCC')


class LevelWorkspace(SuiteWorkspace):
    key = 'level'
    title = 'Level'
    browser_title = 'Worlds and missions'

    def __init__(self, app, host, browser_host, k):
        self.stage: scenes.StageSet | None = None
        self.layers: list[scenes.Layer] = []
        self.visible: dict[str, bool] = {}
        self.images: dict[str, Image.Image | None] = {}
        self.sel_layer: scenes.Layer | None = None
        self.sel_tile: tuple[int, int] | None = None
        self.show_bounds = tk.BooleanVar(value=True)
        self.tool = tk.StringVar(value='select')
        self.brush = 0
        self.bank = tk.IntVar(value=0)
        self.flip_h = tk.BooleanVar(value=False)
        self.flip_v = tk.BooleanVar(value=False)
        self._stroke = False
        self._original_maps: dict[str, bytes] = {}
        self._camera_bytes: bytes | None = None
        self._camera_original: bytes | None = None
        self._dsig_cache = {}
        self._sets: list[scenes.StageSet] = []
        self._probs = []
        self._by_stage: dict[str, list[int]] = {}
        self.focus = 'level'           # edit history target
        self.stage_tick = tk.IntVar(value=0)
        self.preview_objects = tk.BooleanVar(value=True)
        self.preview_items = tk.BooleanVar(value=True)
        self.preview_pressure = tk.StringVar(value='')  # 0@12-90, 1@200
        self.preview_hits = tk.StringVar(value='')      # 2@60, 2@290
        self.preview_wall_hits = tk.StringVar(value='')  # 0@120:20
        self.preview_collisions = tk.BooleanVar(value=True)
        self.preview_paths = tk.BooleanVar(value=True)
        self.preview_markers = tk.BooleanVar(value=True)
        self.camera_x = tk.StringVar(value='0')
        self.camera_y = tk.StringVar(value='0')
        self.preview_palette = tk.BooleanVar(value=False)
        self.show_sprites = {'floor': True, 'gimmick': True}   # Layers dock toggles
        self.show_ai_nav = tk.BooleanVar(value=False)           # overlay: how the CPU gets around (off by default)
        self.ai_nav_link = tk.StringVar(value=AI_ALL_LINKS)
        self.ai_nav_speed = tk.StringVar(value='Normal')
        self._ai_nav = None                                     # battleai.NavGraph, read when the overlay is on
        self._stage_sprites = None                              # jus_package.stagesprites.StageSprites
        self._stage_mob = None
        self._stage_geo = None
        self._stage_frame = None
        self._stage_frame_cache = {}
        self._stage_playing = False
        self._stage_play_job = None
        super().__init__(app, host, browser_host, k)

    # ------------------------------------------------------------ layout
    def build(self, host):
        ws = self.standard_layout(host, layers=False, bottom_ratio=0.66, inspector_tabs=True)
        h = self.view_panel.header
        for key, title, tip in (('select', 'Select', 'Select an object or a tile'),
                                ('pencil', 'Paint', 'Paint with the chosen tile'),
                                ('picker', 'Picker', 'Pick a tile from the stage')):
            b = ttk.Radiobutton(h, text=title, value=key, variable=self.tool, style='ToolToggle.TRadiobutton')
            b.pack(side='left')
            T.Tooltip(b, tip)
        T.separator(h)
        self.stage_play_button = ttk.Button(h, text='Play', style='Tool.TButton', command=self._toggle_stage_play)
        self.stage_play_button.pack(side='left')
        T.Tooltip(self.stage_play_button, 'Preview the moving parts of the stage')
        ttk.Label(h, text='Frame', style='Toolbar.TLabel').pack(side='left')
        self.stage_spin = ttk.Spinbox(h, from_=0, to=36000, width=6,
                                      textvariable=self.stage_tick, command=self._preview_changed)
        self.stage_spin.pack(side='left')
        self.stage_spin.bind('<Return>', self._preview_changed)
        self.stage_spin.bind('<FocusOut>', self._preview_changed)
        ttk.Button(h, text='Fit', style='Tool.TButton', command=self.frame_view).pack(side='right')
        ai = ttk.Checkbutton(h, text='AI', variable=self.show_ai_nav, style='Toolbar.TCheckbutton',
                             command=self.ai_nav_changed)
        ai.pack(side='right')
        T.Tooltip(ai, 'Show the routes the computer player takes from one platform to another.')
        show = ttk.Menubutton(h, text='Show ▾', style='Tool.TButton')
        menu = tk.Menu(show, tearoff=False)
        for caption, var in (('Moving parts', self.preview_objects), ('Object markers', self.preview_markers),
                             ('Collision areas', self.preview_collisions), ('Paths of platforms', self.preview_paths),
                             ('Items', self.preview_items), ('Colour changes', self.preview_palette),
                             ('Layer outlines', self.show_bounds)):
            menu.add_checkbutton(label=caption, variable=var, command=self._preview_changed)
        menu.add_separator()
        menu.add_command(label='Fit all objects', command=self.frame_all_objects)
        menu.add_command(label='Camera position…', command=self._ask_camera_position)
        show.configure(menu=menu)
        show.pack(side='right')
        # Choices for the AI overlay, shown only while it is on.
        bar = self.ai_nav_bar = ttk.Frame(self.view_panel.body)
        ttk.Label(bar, text='AI routes:').pack(side='left', padx=(8, 4), pady=3)
        ttk.Combobox(bar, textvariable=self.ai_nav_link, state='readonly', width=21,
                     values=(AI_ALL_LINKS,) + battleai.LINK_TYPES).pack(side='left')
        ttk.Label(bar, text='Character speed:').pack(side='left', padx=(12, 4))
        ttk.Combobox(bar, textvariable=self.ai_nav_speed, state='readonly', width=8,
                     values=tuple(AI_SPEEDS)).pack(side='left')
        for box in bar.winfo_children():
            if isinstance(box, ttk.Combobox):
                box.bind('<<ComboboxSelected>>', self.ai_nav_changed)
        self.view = self.make_viewport(on_draw=self._draw, on_press=self._press,
                                       on_drag=self._drag, on_release=self._release,
                                       origin_frac=(0.05, 0.08), zoom=1)
        self.view.show_grid.set(False)
        self.view.canvas.bind('<Motion>', self._hover, add='+')
        self.layer_list = LayerList(self.bottom.add('layers', 'Layers'),
                                    on_select=self._select_layer, on_toggle=self._toggle)
        self.layer_list.pack(fill='both', expand=True, padx=4, pady=4)
        self.missions = MissionPanel(self, self.right_mission_page)
        self.map_objects = MapObjectsPanel(self, self.bottom.add('objects', 'Objects'))
        tiles = self.bottom.add('tiles', 'Tiles')
        opts = ttk.Frame(tiles)
        opts.pack(side='bottom', fill='x', padx=6, pady=3)
        ttk.Label(opts, text='Colours').pack(side='left')
        ttk.Combobox(opts, textvariable=self.bank, values=list(range(16)), width=3,
                     state='readonly').pack(side='left', padx=6)
        ttk.Checkbutton(opts, text='Mirror horizontally', variable=self.flip_h).pack(side='left', padx=4)
        ttk.Checkbutton(opts, text='Mirror vertically', variable=self.flip_v).pack(side='left', padx=4)
        ttk.Label(opts, text='Click a tile, then paint in the stage.', style='Muted.TLabel').pack(side='left', padx=8)
        self.tile_canvas = tk.Canvas(tiles, bg=T.CANVAS_BG, highlightthickness=0, height=int(120 * self.k))
        tsb = ttk.Scrollbar(tiles, orient='horizontal', command=self.tile_canvas.xview)
        tsv = ttk.Scrollbar(tiles, orient='vertical', command=self.tile_canvas.yview)
        self.tile_canvas.configure(xscrollcommand=tsb.set, yscrollcommand=tsv.set)
        tsb.pack(side='bottom', fill='x', padx=4)
        tsv.pack(side='right', fill='y')
        self.tile_canvas.pack(fill='both', expand=True, padx=4, pady=(4, 0))
        self.tile_canvas.bind('<Button-1>', self._choose_tile)
        self.tutorials = TutorialPanel(self, self.bottom.add('tutorial', 'Tutorials'))
        self.problems = self.problems_page()
        t = self.bottom.tools
        T.tool_button(t, 'Export layer…', self.export_layer, 'Save the selected background layer as a PNG picture')
        T.tool_button(t, 'Export stage…', self.export_composite, 'Save all visible layers as one PNG picture')
        self.bottom.on_change = self._tab_changed
        self.wrap_bars(self.bottom.header)
        return ws


    def _tab_changed(self, name):
        self.focus = 'objects' if name == 'objects' else ('tutorial' if name == 'tutorial' else 'level')
        self.app._update_undo_label()

    def build_browser(self, parent):
        self.tree = self.browser_tree(parent)
        self.tree.bind('<<TreeviewSelect>>', self._browse)
        self.filter_var.trace_add('write', lambda *_: self.populate())

    # ------------------------------------------------------------ browser
    def on_root(self):
        self._stop_stage_play()
        self._sets = []
        if self.app.root_data:
            try:
                self._sets = scenes.stage_sets(self.app.root_data)
            except (OSError, ValueError, KeyError) as exc:
                self.app.status.set(f'The stages could not be read. {reason(exc)}')
        self.missions.on_root()
        self.tutorials.on_root()
        self._by_stage = self.missions.nodes_by_stage()
        self.stage = None
        self.map_objects.load(None, None)
        self.populate()
        if self.missions.catalog is not None and self.missions.catalog.graph.node_count:
            self.select_mission(0)
            if self.tree.exists('n:0'):
                self.tree.selection_set('n:0')
                self.tree.see('n:0')
        self.refresh_inspector()

    def populate(self):
        """Reproduce original runtime traversal: space -> cluster -> world -> mission.

        ARM9 ov00 0x02153CFC enumerates three explicit byte-ID child lists;
        node.planet_id and planet.location_id are separate consistency checks.
        """
        t = self.tree
        selected = tuple(t.selection())
        t.delete(*t.get_children())
        flt = self.filter_var.get().strip().casefold()
        c = self.missions.catalog
        if c is None:
            return
        graph = c.graph
        active = self.missions.node_id
        linked_locs, linked_planets, linked_nodes = set(), set(), set()

        def matching_node(n, lineage):
            return not flt or any(flt in x.casefold() for x in
                                  (*lineage, self.missions.node_label(n), self._stage_name(self.missions.stage_of(n)),
                                   self.missions.stage_of(n) or ''))

        def add_node(parent, n):
            if t.exists(f'n:{n}'):
                return
            t.insert(parent, 'end', f'n:{n}', text=self.missions.definition(n).name)
            linked_nodes.add(n)

        def add_planet(parent, p, lineage):
            if t.exists(f'p:{p}'):
                return
            label = graph.planet_name(p) or f'World {p}'
            lineage = (*lineage, label)
            nodes = graph.planet_nodes(p)
            matches = [n for n in nodes if matching_node(n, lineage)]
            if flt and not matches and not any(flt in x.casefold() for x in lineage):
                return
            t.insert(parent, 'end', f'p:{p}', text=label, open=bool(flt) or
                     (active is not None and active in nodes))
            linked_planets.add(p)
            for n in matches:
                add_node(f'p:{p}', n)

        def add_cluster(parent, l, lineage):
            if t.exists(f'l:{l}'):
                return
            label = graph.location_name(l) or f'Galaxy {l}'
            lineage = (*lineage, label)
            planets = graph.location_planets(l)
            include = not flt or any(flt in x.casefold() for x in lineage) or any(
                any(matching_node(n, (*lineage, graph.planet_name(p))) for n in graph.planet_nodes(p))
                for p in planets)
            if not include:
                return
            t.insert(parent, 'end', f'l:{l}', text=label, open=bool(flt) or
                     (active is not None and any(active in graph.planet_nodes(p) for p in planets)))
            linked_locs.add(l)
            for p in planets:
                add_planet(f'l:{l}', p, lineage)

        for g in range(graph.galaxy_count):
            name = graph.galaxy_name(g) or f'J-Space {g}'
            locations = graph.galaxy_locations(g)
            t.insert('', 'end', f'g:{g}', text=name,
                     open=bool(flt) or (active is not None and any(
                         active in graph.planet_nodes(p) for l in locations
                         for p in graph.location_planets(l))))
            for l in locations:
                add_cluster(f'g:{g}', l, (name,))

        # Keep invalid/unlinked references visible rather than assigning them
        # to invented parents or hiding missions from the editor.
        all_locs = {l for g in range(graph.galaxy_count) for l in graph.galaxy_locations(g)}
        all_planets = {p for l in range(graph.location_count) for p in graph.location_planets(l)}
        all_nodes = {n for p in range(graph.planet_count) for n in graph.planet_nodes(p)}
        if (len(all_locs) < graph.location_count or len(all_planets) < graph.planet_count or
                len(all_nodes) < graph.node_count):
            t.insert('', 'end', 'orphan', text='Not in any world', open=True)
            for l in range(graph.location_count):
                if l not in all_locs:
                    add_cluster('orphan', l, ('Unlinked',))
            for p in range(graph.planet_count):
                if p not in all_planets and not t.exists(f'p:{p}'):
                    add_planet('orphan', p, ('Unlinked',))
            for n in range(graph.node_count):
                if n not in all_nodes and not t.exists(f'n:{n}') and matching_node(n, ('Unlinked',)):
                    add_node('orphan', n)
        for iid in selected:
            if t.exists(iid):
                t.selection_set(iid)
                t.see(iid)
                break
        if not selected and active is not None and t.exists(f'n:{active}'):
            t.selection_set(f'n:{active}')
            t.see(f'n:{active}')

    def _browse(self, _e=None):
        sel = self.tree.selection()
        if not sel:
            return
        iid = sel[0]
        if iid.startswith('n:'):
            self.select_mission(int(iid[2:]))
            return
        self.missions.select_node(None)
        self.tutorials.select_node(None)
        self.right_tabs.select(1)
        self.refresh_inspector()
        if iid.startswith('g:'):
            i = int(iid[2:])
            g = self.missions.catalog.graph
            self.inspector.section(g.galaxy_name(i) or 'J-Space')
            self.inspector.value('Galaxies', ', '.join(map(g.location_name, g.galaxy_locations(i))))
        elif iid.startswith('l:'):
            i = int(iid[2:])
            g = self.missions.catalog.graph
            self.inspector.section(g.location_name(i) or 'Galaxy')
            self.inspector.value('Worlds', ', '.join(map(g.planet_name, g.location_planets(i))))
        elif iid.startswith('p:'):
            i = int(iid[2:])
            g = self.missions.catalog.graph
            self.inspector.section(g.planet_name(i) or 'World')
            self.inspector.value('Missions', ', '.join(self.missions.definition(n).name for n in g.planet_nodes(i)))

    def select_mission(self, node_id):
        """Show a J-Galaxy node in the Mission tab and load the stage its battle uses."""
        self._stop_stage_play()
        self.missions.select_node(node_id)
        self.tutorials.select_node(node_id)
        self.right_tabs.select(0)
        stem = self.missions.stage_of(node_id)
        if stem and (not self.stage or self.stage.stem != stem):
            if any(s.stem == stem for s in self._sets):
                self.load(stem)
        self._preview_changed()
        self.refresh_inspector()

    def mission_changed(self):
        """A mission edit or undo changed titles; keep the browser labels current."""
        self.populate()
        self.tutorials.select_node(self.missions.node_id)
        self.refresh_inspector()

    def load(self, stem):
        if self.stage and self.stage.stem != stem and (self.maps_dirty or self.map_objects.model.dirty or self.camera_dirty):
            if not messagebox.askyesno('Level', 'The changes to this stage are not applied yet. Discard them?'):
                return
        self.stage = next((s for s in self._sets if s.stem == stem), None)
        self._stroke = False
        self._original_maps = {}
        self.preview_pressure.set('')
        self.preview_hits.set('')
        self.preview_wall_hits.set('')
        self._camera_bytes = self._camera_original = None
        self._dsig_cache = {}
        self._stage_mob, self._stage_geo, self._stage_frame = None, None, None
        self._stage_frame_cache = {}
        self.layers, self.images, self.sel_layer, self.sel_tile = [], {}, None, None
        probs = []
        for role in ('layers', 'floor'):
            if self.stage and role in self.stage.members:
                try:
                    self.layers += scenes.find_layers(self.app.root_data, self.stage.members[role])
                except (ValueError, KeyError) as exc:
                    probs.append((f'The backgrounds could not be read. {reason(exc)}', 'bad'))
        if self.stage and self.stage.members.get('cam'):
            try:
                cam_raw = self.app.root_data.read(self.stage.members['cam'])
                stagecamera.parse(cam_raw)
                self._camera_bytes = self._camera_original = cam_raw
            except (OSError, ValueError, IndexError, KeyError) as exc:
                probs.append((f'The camera of the stage selection could not be read. {reason(exc)}', 'warn'))
        if self.stage:
            for role, parse, dest in (('mob', stagephysics.parse_mob, '_stage_mob'),
                                      ('bin', stagephysics.parse_stage_bin, '_stage_geo')):
                path = self.stage.members.get(role)
                if path:
                    try:
                        setattr(self, dest, parse(self.app.root_data.read(path)))
                    except (ValueError, IndexError, KeyError, OSError) as exc:
                        probs.append((f'The stage objects could not be read. {reason(exc)}', 'warn'))
        self._stage_sprites = None
        if self.stage:
            # Floor and gimmick objects, loaded as BattleMapMoveFloorCreate /
            # BattleMapGimmick_Create do (see jus_package/stagesprites.py).
            self._stage_sprites = stagesprites.StageSprites(self.app.root_data, self.stage.members,
                                                           self.stage.stem)
            probs += [(p, 'warn') for p in self._stage_sprites.problems]
        self.map_objects.load(self._stage_mob.raw if self._stage_mob else None,
                              self._stage_geo.raw if self._stage_geo else None)
        self._load_ai_nav()
        for l in self.layers:
            self._original_maps[l.atm_path] = self.app.root_data.read(l.atm_path)
            img, p = scenes.render_layer(self.app.root_data, l)
            self.images[l.name] = img
            probs += [(f'{self._layer_name(l)}: {x}', 'warn') for x in ([] if l.borrowed else l.problems) + p]
            # Runtime BG creation (ARM9 02083FCC) skips records with enabled==0.
            # Expose them in Map layers, but hide them by default. _sud is the
            # alternative for BG slot 0 and should not cover the normal layer.
            slot = stageoverlay.bg_slot(self.stage.stem, l.name) if self.stage else None
            active = (self._stage_geo is None or slot is None or
                      (slot < len(self._stage_geo.layers) and bool(self._stage_geo.layers[slot].enabled)))
            self.visible.setdefault(l.name, l.borrowed is None and active)
        if self._stage_geo:
            for layer in self.layers:
                if stageoverlay.bg_slot(self.stage.stem, layer.name) is None:
                    probs.append((f'{layer.name}: the game does not show this layer in the stage.', 'warn'))
        shown = [l for l in self.layers if self.visible.get(l.name)]
        self.sel_layer = (shown or self.layers or [None])[-1]
        if self.sel_layer and self.sel_layer.map.entries:
            self._set_brush(self.sel_layer.map.entries[0])
        self._probs = probs
        self._preview_changed(redraw=False)
        self.refresh(frame=True)
        self.app.status.set(f'{self._stage_name(stem)} opened.')

    # ------------------------------------------------------------ view
    def _stage_name(self, stem) -> str:
        return names.stage(self.app.root_data, stem)

    def _layer_name(self, layer) -> str:
        """The .bin record of a layer gives its number; bg_xx_sud replaces the first one."""
        slot = stageoverlay.bg_slot(self.stage.stem, layer.name) if self.stage else None
        if slot is None:
            return f'Not used ({layer.name})'
        return f'Background {slot + 1}' + (' (other version)' if layer.name.endswith('_sud') else '')

    @staticmethod
    def _tile_text(value) -> str:
        mirrored = [text for on, text in ((altmmod.entry_hflip(value), 'horizontally'),
                                          (altmmod.entry_vflip(value), 'vertically')) if on]
        return (f'{altmmod.entry_tile(value)}, colours {altmmod.entry_bank(value)}' +
                (f', mirrored {" and ".join(mirrored)}' if mirrored else ''))

    def _layer_rows(self):
        rows = [{'id': 'bg', 'name': 'Backgrounds', 'kind': 'group'}]
        for l in stageoverlay.bg_draw_order(self.layers, self._stage_geo,
                                           self.stage.stem if self.stage else ''):
            rows.append({'id': 'L:' + l.name, 'parent': 'bg', 'name': self._layer_name(l), 'kind': 'Picture',
                         'visible': self.visible.get(l.name, True),
                         'status': f'{l.size[0]} × {l.size[1]} pixels'})
        rows.append({'id': 'so', 'name': 'Objects', 'kind': 'group'})
        sp = self._stage_sprites
        mob = self.map_objects.model.m
        for key, name, sheet, count in (
                ('floor', 'Moving platforms', sp.floor if sp else None, len(mob.floors) if mob else 0),
                ('gimmick', 'Switches and hazards', sp.gimmick if sp else None,
                 sum(g.type_id in stagesprites.GIMMICK_OBJECT_TYPES for g in mob.gimmicks) if mob else 0)):
            rows.append({'id': 'S:' + key, 'parent': 'so', 'name': name, 'kind': 'Sprites',
                         'visible': self.show_sprites[key], 'available': sheet is not None,
                         'status': str(count) if sheet is not None else 'None'})
        return rows


    def refresh(self, frame=False):
        self.layer_list.set_layers(self._layer_rows())
        self.view_panel.set_title(self._stage_name(self.stage.stem) if self.stage else 'Stage')
        self.problems.set_lines(self._probs or [('No problems.', 'good')])
        self._fill_tiles()
        self._preview_changed(redraw=False)
        self.refresh_inspector()
        if frame:
            self.frame_view()
        else:
            self.view.redraw()

    def frame_view(self):
        vis = [l for l in self.layers if self.visible.get(l.name, True)]
        if vis:
            rects = [(self._layer_position(l)[0], self._layer_position(l)[1],
                      self._layer_position(l)[0] + l.size[0],
                      self._layer_position(l)[1] + l.size[1]) for l in vis]
            self.view.frame_rect((min(r[0] for r in rects), min(r[1] for r in rects),
                                  max(r[2] for r in rects), max(r[3] for r in rects)))

    def frame_all_objects(self):
        """Fit visible backgrounds and authored objects/paths/collision boxes."""
        bounds = [(x, y, x+l.size[0], y+l.size[1])
                  for l in self.layers if self.visible.get(l.name, True)
                  for x, y in (self._layer_position(l),)]
        model = self.map_objects.model
        if self.preview_collisions.get() and model.g is not None:
            bounds += [self._collider_bounds(c) for c in model.g.collision_boxes]
        if self.preview_paths.get():
            for segment in stageoverlay.authored_paths(model.m):
                for x, y in (segment.start, segment.end):
                    bounds.append((x, y, x, y))
        if self.preview_markers.get():
            for marker in stageoverlay.authored_markers(model.m, model.g):
                bounds.append((marker.x, marker.y, marker.x, marker.y))
        if bounds:
            self.view.frame_rect((min(b[0] for b in bounds), min(b[1] for b in bounds),
                                  max(b[2] for b in bounds), max(b[3] for b in bounds)))

    def focus_map_object(self, kind, index):
        """Scroll an off-screen selected object into view without changing zoom."""
        model = self.map_objects.model
        marker = stageoverlay.marker_for_selection(model.m, model.g, kind, index)
        if marker is None:
            return
        view = self.view
        width, height = view.canvas.winfo_width(), view.canvas.winfo_height()
        if width < 30 or height < 30:
            return
        sx, sy = view.to_screen(marker.x, marker.y)
        if 25 < sx < width-25 and 25 < sy < height-25:
            return
        view.pan[0] += width * .5 - sx
        view.pan[1] += height * .5 - sy
        view.redraw()

    def _layer_position(self, layer):
        """Return the world-pixel origin supplied by the stage BG record.

        The original loader (ARM9 02083FCC) passes this position directly to
        the layer renderer; 24.8 object coordinates already share this space.
        In particular, subtracting the BG origin from objects (or adding 192)
        would shift colliders and spawn markers incorrectly.
        """
        slot = stageoverlay.bg_slot(self.stage.stem, layer.name) if self.stage else None
        if self._stage_geo is None or slot is None or slot >= len(self._stage_geo.layers):
            return 0.0, 0.0
        record = self._stage_geo.layers[slot]
        x, y = float(record.x), float(record.y)
        for anim in record.anims:
            if anim.kind == 3:
                try:
                    baseline = stagepreview.parallax_at(anim, 0, 0)
                    result = stagepreview.parallax_at(
                        anim, float(self.camera_x.get()), float(self.camera_y.get()))
                    x += result[0] - baseline[0]
                    y += result[1] - baseline[1]
                except (ValueError, tk.TclError):
                    pass
        return x, y

    def _stop_stage_play(self):
        self._stage_playing = False
        job = self._stage_play_job
        self._stage_play_job = None
        if job is not None:
            try:
                self.app.after_cancel(job)
            except tk.TclError:
                pass
        if hasattr(self, 'stage_play_button'):
            self.stage_play_button.configure(text='Play')

    def _toggle_stage_play(self):
        if self._stage_playing:
            self._stop_stage_play()
            return
        if not self._stage_mob:
            self.app.status.set('This stage has no moving parts.')
            return
        self._stage_playing = True
        self.stage_play_button.configure(text='Pause')
        self._advance_stage()

    def _advance_stage(self):
        if not self._stage_playing or self.app.workspace != 'level':
            self._stop_stage_play()
            return
        try:
            self.stage_tick.set(max(0, int(self.stage_tick.get())) + 1)
            self._preview_changed()
        except tk.TclError:
            self._stop_stage_play()
            return
        # Preview samples at 30 ticks/s to keep large tile maps responsive;
        # actual in-game physics still advances in 60-Hz tick units.
        self._stage_play_job = self.app.after(33, self._advance_stage)

    def _preview_changed(self, _event=None, *, redraw=True):
        try:
            tick = max(0, int(self.stage_tick.get()))
        except (ValueError, tk.TclError):
            tick = 0
        c = self.missions.catalog
        n = self.missions.node_id
        enabled = bool(c and n is not None and (self.missions.definition(n).data[0x7C] & 0x02))
        self._stage_frame = None
        if self._stage_mob is not None:
            try:
                floor_timeline = stagepreview.parse_occupancy(self.preview_pressure.get())
                hits = stagepreview.parse_hits(self.preview_hits.get())
                wall_hits = stagepreview.parse_wall_hits(self.preview_wall_hits.get())
                camera = (float(self.camera_x.get()), float(self.camera_y.get()))
                self._stage_frame = stagepreview.project(
                    self._stage_mob, self._stage_geo, tick, environment=enabled,
                    items_enabled=self.preview_items.get(),
                    occupied_history=floor_timeline, hit_history=hits, camera=camera,
                    wall_damage_history=wall_hits)
            except (ValueError, IndexError, tk.TclError) as exc:
                self.app.status.set(f'The stage cannot be shown. {reason(exc)}')
        if redraw and hasattr(self, 'view'):
            self.view.redraw()

    def preview_hit(self, kind, index):
        """Preview only: stand on a platform, or hit a switch or wall, from the current frame on."""
        frame = self._stage_frame.tick if self._stage_frame else 0
        var, token = {'floor': (self.preview_pressure, f'{index}@{frame}'),
                      'wallhp': (self.preview_wall_hits, None)}.get(kind, (self.preview_hits, f'{index}@{frame}'))
        if token is None:                                   # a third of the wall's health per hit
            wall = next((w for w in self._stage_geo.walls if w.index == index), None)
            if wall is None or wall.health <= 0:
                return
            token = f'{index}@{frame}:{max(1, -(-wall.health // 3))}'
        var.set(', '.join(filter(None, (var.get(), token))))
        self._preview_changed()
        self.app.status.set('Preview: press Play to see what happens.')

    def clear_preview_hits(self):
        for var in (self.preview_pressure, self.preview_hits, self.preview_wall_hits):
            var.set('')
        self._preview_changed()

    def _ask_camera_position(self):
        """Backgrounds that follow the camera more slowly move with this position."""
        values = ask_numbers(self.app, 'Camera position', [
            (axis, int(float(var.get() or 0)), -32768, 32767) for axis, var in (('X', self.camera_x), ('Y', self.camera_y))],
            'Shows where the backgrounds are when the camera has moved in a battle. The stage does not change.')
        if values:
            self.camera_x.set(str(values[0]))
            self.camera_y.set(str(values[1]))
            self._preview_changed()


    def _preview_bg_image(self, layer, img):
        """Project palette animations by re-rendering DSIG banks, then scroll.

        Both transformations are read-only. Source DSIG/ALTM bytes are untouched.
        """
        if not self._stage_geo or not self._stage_frame:
            return img
        idx = stageoverlay.bg_slot(self.stage.stem, layer.name) if self.stage else None
        if idx is None or idx >= len(self._stage_geo.layers):
            return img
        bg = self._stage_geo.layers[idx]
        palette_anims = [a for a in bg.anims if a.kind in (0, 1)]
        scroll_anims = [a for a in bg.anims if a.kind == 2]
        cells = (list(stagepreview.layer_cells(bg.anims, self._stage_frame.tick))
                 if self.preview_objects.get() and layer.image_path else [])
        if not (scroll_anims or cells or (self.preview_palette.get() and palette_anims)):
            return img
        key = (layer.name, self._stage_frame.tick, id(img), bool(self.preview_palette.get()), bool(cells))
        if key in self._stage_frame_cache:
            return self._stage_frame_cache[key]
        result = img.copy()
        palettes = None
        if self.preview_palette.get() and palette_anims and layer.image_path:
            try:
                dsig = tilemap.embedded_dsig(self.app.root_data.read(layer.image_path))
                if dsig is not None:
                    dsig.palettes = [list(bank) for bank in
                                     stagepreview.palette_at(palette_anims, dsig.palettes,
                                                             self._stage_frame.tick)]
                    palettes = dsig.palettes
                    result, _ = tilemap.render(layer.map, dsig)
            except (ValueError, KeyError, OSError, IndexError) as exc:
                self.app.status.set(f'The colour changes of {self._layer_name(layer)} cannot be shown. {reason(exc)}')
        if cells:
            # the game writes the cell's tiles over the layer's own map entries
            try:
                layout = dstx.parse_layout(self.app.root_data.read(layer.image_path))
                for cell, tx, ty in cells:
                    if cell < len(layout.panel_maps):
                        result.paste(tilemap.render_cell(layout, cell, palettes), (tx * 8, ty * 8))
            except (ValueError, KeyError, OSError, IndexError) as exc:
                self.app.status.set(f'The moving parts of {self._layer_name(layer)} cannot be shown. {reason(exc)}')
        for anim in scroll_anims:
            row = max(0, min(result.height, anim.fields()['row'] * 8))
            if row >= result.height:
                continue
            sx, sy = stagepreview._scroll(anim, self._stage_frame.tick)
            strip = result.crop((0, row, result.width, result.height))
            shifted = ImageChops.offset(strip, int(round(sx)), int(round(sy)))
            result.paste(shifted, (0, row))
        if len(self._stage_frame_cache) > 16:
            self._stage_frame_cache.clear()
        self._stage_frame_cache[key] = result
        return result

    def _draw(self, vp):
        if not self.stage:
            vp.hud.configure(text='Choose a mission on the left.')
            return
        # Paint actual BG slots in draw-link priority order (high first).
        # Pixel (0,0) of an ALTM image is located at the corresponding .bin
        # BG record x/y; objects and collision rectangles use world pixels.
        for l in stageoverlay.bg_draw_order(self.layers, self._stage_geo, self.stage.stem):
            img = self.images.get(l.name)
            if img is None or not self.visible.get(l.name, True):
                continue
            ox, oy = self._layer_position(l)
            vp.add_image(self._preview_bg_image(l, img), ox, oy)
            if self.show_bounds.get():
                sel = l is self.sel_layer
                vp.rect(ox, oy, ox + l.size[0], oy + l.size[1],
                        outline=T.ACCENT if sel else T.LINE,
                        dash=() if sel else (3, 3))
        if self.sel_layer is not None and self.sel_tile is not None:
            tx, ty = self.sel_tile
            ox, oy = self._layer_position(self.sel_layer)
            vp.rect(ox + tx*8, oy + ty*8, ox + tx*8+8, oy + ty*8+8,
                    outline=T.WARN, width=2)

        # Always display the *authored* object geometry.  Runtime simulation
        # can show only 4 chosen items; the editor must show all candidates.
        model = self.map_objects.model
        mob, geo = model.m, model.g
        selected = self.map_objects.selected
        f = self._stage_frame
        near = vp.zoom >= 2                     # names of all objects would cover a small picture
        self._draw_stage_sprites(vp, mob, f)
        phases = {wall.index: wall.damage_phase for wall in f.walls} if f else {}
        if geo is not None and self.preview_collisions.get():
            for coll in geo.collision_boxes:
                x0, y0, x1, y1 = self._collider_bounds(coll)
                if x1 - x0 < 0.01 or y1 - y0 < 0.01:
                    continue
                active = selected == ('collider', coll.index)
                platform = coll.type_id == 12            # +0x16 is a moving platform, not a wall
                phase = 0 if platform else phases.get(coll.wall_index, 0)
                info = stagephysics.COLLIDER_TYPES.get(coll.type_id)
                # colour by traced behaviour: breakable, solid, one-way, no collision
                colour = (T.WARN if active else '#E75D5D' if phase == 3 else
                          '#F0A764' if coll.type_id == 2 else
                          '#7FD28C' if info and info[4] else
                          '#8A8F98' if info and not any(info[1:4]) else '#AC98D0')
                vp.rect(x0, y0, x1, y1, outline=colour, width=2 if active else 1,
                        dash=() if active else (2, 3))
                if active or near:
                    vp.text(x0, y0, stage_copy.title(model, 'collider', coll.index), anchor='sw', fill=colour)
        if self.show_ai_nav.get():
            self._draw_ai_nav(vp, geo)

        if mob is not None and self.preview_paths.get():
            # Same dotted (2,3) trajectory style as Animation Workspace.
            # Every waypoint is drawn from raw .mob command coordinates;
            # current platform positions are sampled separately below.
            for step in stageoverlay.authored_paths(mob):
                active = selected in (('floor', step.floor),
                                      ('path', (step.floor << 8) | step.step))
                colour = T.WARN if active else '#72BBF7'
                x0, y0 = vp.to_screen(*step.start)
                x1, y1 = vp.to_screen(*step.end)
                if step.kind == 'move':
                    vp.canvas.create_line(x0, y0, x1, y1, fill=colour,
                                          width=2 if active else 1, dash=(2, 3))
                    r = 4 if active else 3
                    vp.canvas.create_oval(x1-r, y1-r, x1+r, y1+r, outline=colour, width=2 if active else 1)
                    if active or near:
                        vp.text(step.end[0]+6, step.end[1]-4, f'Step {step.step + 1}', anchor='sw', fill=colour)
                elif step.kind == 'wait':
                    vp.canvas.create_oval(x0-4, y0-4, x0+4, y0+4, outline=colour, dash=(2, 2))
                    if active or near:
                        vp.text(step.start[0]+6, step.start[1]+5,
                                f'Step {step.step + 1}: wait {step.count + 1} frames', anchor='nw', fill=colour)

        if self.preview_markers.get():
            colours = {'item': '#9FEAB0', 'symbol': '#F0C96A', 'grip': '#7CDADE',
                       'trigger': '#E8A35D', 'gimmick': '#E8A35D',
                       'floor': '#72BBF7', 'emitter': '#F6AEDE', 'start': '#C3F198'}
            for m in stageoverlay.authored_markers(mob, geo):
                identity = m.parent or (m.kind, m.index)
                active = selected == identity
                colour = T.WARN if active else colours.get(m.kind, '#DDD')
                sx, sy = vp.to_screen(m.x, m.y)
                radius = 6 if active else 4
                vp.canvas.create_oval(sx-radius, sy-radius, sx+radius, sy+radius,
                                      outline=colour, width=2 if active else 1)
                vp.canvas.create_line(sx-2, sy, sx+2, sy, fill=colour)
                vp.canvas.create_line(sx, sy-2, sx, sy+2, fill=colour)
                # A platform is named at its current position below.
                if m.kind != 'floor' and (active or near):
                    text = (f'Player {m.index + 1}' if m.kind == 'start' else f'Point {m.index + 1}' if m.kind == 'emitter'
                            else stage_copy.title(model, m.kind, m.index))
                    vp.text(m.x+6, m.y-5, text, anchor='sw', fill=colour)

        if mob is not None and self.preview_objects.get() and f:
            for floor in f.floors:
                source = mob.floors[floor.index]
                hw = max(4, min(256, source.half_width))
                colour = '#72BBF7' if floor.solid else '#E68B89'
                if selected == ('floor', floor.index):
                    colour = T.WARN
                vp.rect(floor.x-hw, floor.y-3, floor.x+hw, floor.y+3,
                        outline=colour, width=2)
                if near or selected == ('floor', floor.index):
                    vp.text(floor.x, floor.y-9, stage_copy.title(model, 'floor', floor.index), anchor='s', fill=colour)
            # Distinguish projected hazards from persistent authored spawn points.
            for event in f.spawns:
                if event.kind in ('hazard', 'trigger-hazard'):
                    sx, sy = vp.to_screen(event.x, event.y)
                    vp.canvas.create_oval(sx-5, sy-5, sx+5, sy+5,
                                          outline='#FF8B92', dash=(2, 2), width=2)
        mission = self.missions.definition(self.missions.node_id) if self.missions.node_id is not None else None
        vp.hud.configure(text=self._stage_name(self.stage.stem) + (f' · {mission.name}' if mission else '') +
                         ('' if mission is None or mission.data[0x7C] & 0x02 else ' · hazards and switches are off'))

    def _collider_bounds(self, coll):
        frame = self._stage_frame if self.preview_objects.get() else None
        return stageoverlay.collider_bounds(coll, self.map_objects.model.m, frame)

    def ai_nav_changed(self, _event=None):
        """The AI overlay was switched or one of its choices changed."""
        if self.show_ai_nav.get():
            self.ai_nav_bar.pack(fill='x', before=self.view)
        else:
            self.ai_nav_bar.pack_forget()
        self._load_ai_nav()
        self.view.redraw()

    def _load_ai_nav(self):
        self._ai_nav = None
        if not self.stage or not self.show_ai_nav.get():
            return
        path = battleai.AIMV_PATH.format(stem=self.stage.stem, profile=AI_SPEEDS[self.ai_nav_speed.get()])
        try:
            if self.app.root_data.exists(path):
                self._ai_nav = battleai.parse_aimv(self.app.root_data.read(path))
        except (ValueError, KeyError, OSError) as exc:
            self.app.status.set(f'The AI routes could not be read. {reason(exc)}')

    def _draw_ai_nav(self, vp, geo):
        """AI overlay: AIMV links between the top centres of the stage's colliders."""
        def note(line, text, colour):
            vp.canvas.create_text(8, 24 + line * int(15 * self.k), text=text, anchor='nw', fill=colour,
                                  font=T.MONO_SMALL, tags=('ai_nav',))

        g = self._ai_nav
        if g is None or geo is None:
            note(0, 'No AI routes for this stage', T.MUTED)
            return
        boxes = geo.collision_boxes
        nodes = [n for n in g.nodes if n.used]
        # The routes are a separate file that stage edits do not rebuild.
        if any(not 0 <= n.collider < len(boxes) or boxes[n.collider].type_id != n.collider_type for n in nodes):
            note(0, 'These AI routes were made for other collision areas', T.WARN)
            return
        choice = self.ai_nav_link.get()
        rows = [k for k, name in enumerate(battleai.LINK_TYPES) if choice in (AI_ALL_LINKS, name)]

        def anchor(i):
            x0, y0, x1, _ = self._collider_bounds(boxes[i])
            return vp.to_screen((x0 + x1) / 2, y0)

        moving = False
        for line, row in enumerate(rows):
            edges = [(a, b) for a, b in g.edges(row) if 0 <= b < len(boxes)]
            for a, b in edges:
                platform = 12 in (boxes[a].type_id, boxes[b].type_id)
                moving |= platform
                vp.canvas.create_line(*anchor(a), *anchor(b), fill=AI_LINK_COLOURS[row], arrow='last',
                                      arrowshape=(7, 8, 3), width=1, dash=(1, 3) if platform else (4, 2),
                                      tags=('ai_nav',))
            note(line, f'{battleai.LINK_TYPES[row]}: {len(edges)}', AI_LINK_COLOURS[row])
        if moving:
            note(len(rows), 'Dotted: moving platform, the game updates these routes as it moves', T.MUTED)

    def _draw_stage_sprites(self, vp, mob, f):
        """Floor and gimmick sprites at their world positions (above the BG layers).

        Floors use the simulated position of the current stage tick when the
        runtime preview is on (BattleMapMoveFloorInit places the node at the
        record x/y; path motion moves it), else the authored start.  A blink
        floor that is off shows motion base+1 (0x02086178); a crumbled floor
        is not drawn.  Gimmicks stay at their 24.8 record position.
        """
        sp = self._stage_sprites
        if sp is None or mob is None:
            return
        tick = f.tick if f else 0
        if self.show_sprites['floor'] and sp.floor is not None:
            runtime = {fl.index: fl for fl in f.floors} if (f and self.preview_objects.get()) else {}
            for i, rec in enumerate(mob.floors):
                state = runtime.get(i)
                x, y = (state.x, state.y) if state else (rec.x, rec.y)
                variant = 0
                if state is not None and not state.solid:
                    if rec.motion_kind != 1:
                        continue
                    variant = 1
                frame = sp.floor_frame(rec, tick, variant)
                if frame is not None:
                    vp.add_image(frame.image, x + frame.left, y + frame.top)
        if self.show_sprites['gimmick'] and sp.gimmick is not None:
            for rec in mob.gimmicks:
                frame = sp.gimmick_frame(rec, tick)
                if frame is not None:
                    gx, gy = rec.pixel_xy
                    vp.add_image(frame.image, gx + frame.left, gy + frame.top)

    def _hit_map_object(self, wx, wy):
        """Hit-test editable stage points and collider rectangles in world px."""
        model = self.map_objects.model
        radius = max(3.0, 9.0 / self.view.zoom)
        near = []
        if self.preview_markers.get() or self.preview_paths.get():
            for marker in stageoverlay.authored_markers(model.m, model.g):
                if not self.preview_markers.get() or marker.kind == 'start':
                    continue
                dx, dy = marker.x - wx, marker.y - wy
                if dx * dx + dy * dy <= radius * radius:
                    near.append((dx * dx + dy * dy, marker.parent or (marker.kind, marker.index)))
            if self.preview_paths.get():
                for step in stageoverlay.authored_paths(model.m):
                    dx, dy = step.end[0] - wx, step.end[1] - wy
                    if dx * dx + dy * dy <= radius * radius:
                        near.append((dx * dx + dy * dy + 1,
                                     ('path', (step.floor << 8) | step.step)))
        if near:
            return min(near, key=lambda item: item[0])[1]
        if model.g and self.preview_collisions.get():
            matches = []
            for c in model.g.collision_boxes:
                l, t, r, b = self._collider_bounds(c)
                if l <= wx <= r and t <= wy <= b:
                    matches.append(((r-l) * (b-t), ('collider', c.index)))
            if matches:
                return min(matches, key=lambda item: item[0])[1]
        return None

    def select_map_object(self, kind, index):
        """Show its editable record in the bottom dock and highlight it."""
        iid = f'{kind}:{index}'
        if not self.map_objects.tree.exists(iid):
            return
        self.bottom.show('objects')
        self.map_objects.tree.selection_set(iid)
        self.map_objects.tree.see(iid)
        self.map_objects._selected()
        self.view.redraw()

    def _tile_at(self, wx, wy):
        l = self.sel_layer
        if l is None:
            return None
        ox, oy = self._layer_position(l)
        tx, ty = int((wx-ox) // 8), int((wy-oy) // 8)
        if 0 <= tx < l.map.width and 0 <= ty < l.map.height:
            return tx, ty
        return None

    def _hover(self, e):
        if not self.sel_layer:
            return
        wx, wy = self.view.to_world(e.x, e.y)
        t = self._tile_at(wx, wy)
        if t:
            v = self.sel_layer.map.get(*t)
            self.view.hud.configure(text=f'{self._layer_name(self.sel_layer)} · position {int(wx)}, {int(wy)} · '
                                         f'tile {self._tile_text(v)}')

    def _press(self, wx, wy, e):
        if self.tool.get() == 'select':
            hit = self._hit_map_object(wx, wy)
            if hit is not None:
                self.select_map_object(*hit)
                return
        self.sel_tile = self._tile_at(wx, wy)
        if self.sel_tile and self.tool.get() == 'picker':
            self._set_brush(self.sel_layer.map.get(*self.sel_tile))
            self.tool.set('pencil')
        elif self.sel_tile and self.tool.get() == 'pencil' and self.sel_layer.image_path:
            self.checkpoint('paint stage tiles')
            self._stroke = True
            self._paint(*self.sel_tile)
        self.refresh_inspector()
        self.view.redraw()

    def _drag(self, wx, wy, _e):
        if self._stroke:
            at = self._tile_at(wx, wy)
            if at:
                self.sel_tile = at
                self._paint(*at)

    def _release(self, wx, wy, _e):
        if self._stroke:
            self._stroke = False
            self.refresh_inspector()
            self.app.update_dirty()

    def _set_brush(self, value):
        self.brush = altmmod.entry_tile(value)
        self.bank.set(altmmod.entry_bank(value))
        self.flip_h.set(altmmod.entry_hflip(value))
        self.flip_v.set(altmmod.entry_vflip(value))
        self._draw_tile_marker()

    def _brush_value(self):
        return (self.brush | ((self.bank.get() & 15) << 12) |
                (0x400 if self.flip_h.get() else 0) | (0x800 if self.flip_v.get() else 0))

    def _choose_tile(self, e):
        if not self.sel_layer or not self.sel_layer.image_path:
            return
        x = self.tile_canvas.canvasx(e.x) - 4
        y = self.tile_canvas.canvasy(e.y) - 4
        if x < 0 or y < 0:
            return
        tile = int(x // 16) + int(y // 16) * 64
        if 0 <= tile < getattr(self, '_tile_count', 0):
            self.brush = tile
            self._draw_tile_marker()
            self.tool.set('pencil')
            self.refresh_inspector()

    def _draw_tile_marker(self):
        if not hasattr(self, 'tile_canvas'):
            return
        self.tile_canvas.delete('brush')
        if 0 <= self.brush < getattr(self, '_tile_count', 0):
            x = 4 + (self.brush % 64) * 16
            y = 4 + (self.brush // 64) * 16
            self.tile_canvas.create_rectangle(x, y, x + 16, y + 16, width=2,
                                              outline=T.ACCENT, tags='brush')

    def _paint(self, tx, ty):
        l = self.sel_layer
        if not l or not l.image_path or self.brush >= getattr(self, '_tile_count', 0):
            return
        value = self._brush_value()
        if l.map.get(tx, ty) == value:
            return
        l.map.set(tx, ty, value)
        # Decode only the edited 8×8 cell during a brush drag; a full 512×512
        # render on every pointer event makes painting impractically slow.
        dsig = self._dsig_cache.get(l.image_path)
        if dsig is None:
            dsig = tilemap.embedded_dsig(self.app.root_data.read(l.image_path))
            self._dsig_cache[l.image_path] = dsig
        if dsig is not None and self.images.get(l.name) is not None:
            cell = altmmod.AltmFile(width=1, height=1, entries=[value])
            pixel, problems = tilemap.render(cell, dsig)
            self.images[l.name].paste(pixel, (tx * 8, ty * 8))
        else:
            self.images[l.name], problems = scenes.render_layer(self.app.root_data, l)
        self._probs = [p for p in self._probs if not p[0].startswith(self._layer_name(l) + ':')]
        self._probs.extend((self._layer_name(l) + ': ' + p, 'warn') for p in problems)
        self.view.redraw()
        self.app.update_dirty()

    def _select_layer(self, row):
        if not row:
            return
        iid = str(row['id'])
        if iid.startswith('L:'):
            self.sel_layer = next((l for l in self.layers if l.name == iid[2:]), None)
            self._fill_tiles()
            if self.sel_layer and self.sel_layer.map.entries:
                self._set_brush(self.sel_layer.map.entries[0])
        self.refresh_inspector()
        self.view.redraw()

    def _toggle(self, row):
        iid = str(row['id'])
        if iid.startswith('L:'):
            self.visible[iid[2:]] = row['visible']
            self.view.redraw()
        elif iid.startswith('S:'):
            self.show_sprites[iid[2:]] = row['visible']
            self.view.redraw()

    # ------------------------------------------------------------ docks
    def _fill_tiles(self):
        c = self.tile_canvas
        c.delete('all')
        self._tile_photo = None
        self._tile_count = 0
        l = self.sel_layer
        if not l or not l.image_path:
            c.create_text(10, 20, anchor='w', text='Choose a background in the Layers tab.', fill=T.MUTED, font=T.UI_FONT)
            return
        try:
            dsig = tilemap.embedded_dsig(self.app.root_data.read(l.image_path))
            if dsig is None:
                raise ValueError('This layer has no tiles.')
            n = min(tilemap.tile_count(dsig), 1024)  # text-BG entry has a 10-bit tile index
            self._tile_count = n
            # sheet: 64 tiles per row, using palette bank of the most common entry
            banks = [altmmod.entry_bank(v) for v in l.map.entries]
            bank = max(set(banks), key=banks.count)
            cols = 64
            rows = (n + cols - 1) // cols
            sheet = altmmod.AltmFile(width=cols, height=rows,
                                     entries=[(bank << 12) | min(i, n - 1) for i in range(cols * rows)])
            img, _ = tilemap.render(sheet, dsig, opaque_zero=True)
            z = 2
            img = img.resize((img.width * z, img.height * z), Image.NEAREST)
            self._tile_photo = ImageTk.PhotoImage(img)
            c.create_image(4, 4, image=self._tile_photo, anchor='nw')
            used = l.map.used_tiles()
            c.create_text(img.width + 12, 8, anchor='nw', fill=T.MUTED, font=T.MONO_SMALL,
                          text=f'{self._layer_name(l)}\n{n} tiles, {len(used)} used\nColours {bank}')
            c.configure(scrollregion=(0, 0, img.width + 220, img.height + 8))
            self._draw_tile_marker()
        except (ValueError, KeyError) as exc:
            c.create_text(10, 20, anchor='w', text=reason(exc, 'The tiles cannot be shown.'), fill=T.BAD, font=T.UI_FONT)


    # ------------------------------------------------------------ inspector
    def refresh_inspector(self):
        ins = self.inspector
        ins.clear()
        if not self.stage:
            ins.section('Stage')
            ins.text('Choose a mission on the left to edit its stage, goals and rewards.')
            return
        # Stage number: definition +0x75 -> stage table 0x02092D08 {name, s16, s16}.
        ins.section(self._stage_name(self.stage.stem))
        used = self._by_stage.get(self.stage.stem, [])
        titles = list(dict.fromkeys(self.missions.definition(i).name for i in used))
        ins.value('Missions here', ', '.join(titles[:8]) + (f' and {len(titles) - 8} more' if len(titles) > 8 else '')
                  if titles else 'None')
        l = self.sel_layer
        if l is not None:
            changed = l.map.build() != self._original_maps.get(l.atm_path)
            ins.section(self._layer_name(l))
            ins.value('Size', f'{l.map.width} × {l.map.height} tiles')
            ins.value('Different tiles', str(len(l.map.used_tiles())))
            if changed:
                ins.value('Changed', 'Not applied yet', colour=T.WARN)
            if self.sel_tile:
                ins.section(f'Tile at {self.sel_tile[0]}, {self.sel_tile[1]}')
                ins.value('Shows', f'Tile {self._tile_text(l.map.get(*self.sel_tile))}')
            ins.section('Painting')
            ins.value('Brush', f'Tile {self._tile_text(self._brush_value())}')
            ins.text('Choose a tile in the Tiles tab or with the Picker, then paint in the stage.')
        if self._camera_bytes is not None:
            cam = stagecamera.parse(self._camera_bytes)
            ins.section('Camera of the stage selection')
            ins.text('In the stage selection, the camera travels between these points. Battles do not use them.')
            ins.value('Speed', self._camera_speeds().get(cam.mode, 'Unknown'))
            for i, (x, y) in enumerate(cam.vertices):
                ins.value(f'Point {i + 1}', f'{-x}, {-y}')
            if self.camera_dirty:
                ins.value('Changed', 'Not applied yet', colour=T.WARN)
            ins.buttons(('Change camera…', self._edit_camera))

    # ------------------------------------------------------------ undo / apply
    @staticmethod
    def _camera_speeds() -> dict[int, str]:
        return {i: f'{speed / 4096:g} pixels per frame' for i, speed in enumerate(stagecamera.SPEEDS)}

    def _edit_camera(self):
        """Speed, limits and points of the camera (screen centre in stage pixels)."""
        if self._camera_bytes is None or not self.stage:
            return
        cam = stagecamera.parse(self._camera_bytes)
        low, high = -32767, 32767
        speeds = {text: i for i, text in self._camera_speeds().items()}
        fields = [('Speed', cam.mode, 0, 255, speeds)]
        for caption, value in zip(('Left limit', 'Top limit', 'Right limit', 'Bottom limit'),
                                  (*cam.header_pairs[1], *cam.header_pairs[2])):
            fields.append((caption, value, low, high))
        for i, (x, y) in enumerate(cam.vertices):
            fields += [(f'Point {i + 1}, X', -x, low, high), (f'Point {i + 1}, Y', -y, low, high)]
        values = ask_numbers(self.app, 'Camera of the stage selection', fields,
                             'Positions are the middle of the screen, in pixels of the stage.')
        if values is None:
            return
        points = values[5:]
        blob = stagecamera.StageCamera(
            (cam.header_pairs[0], tuple(values[1:3]), tuple(values[3:5])), values[0],
            tuple((-x, -y) for x, y in zip(points[::2], points[1::2])), cam.reserved).build()
        if blob == self._camera_bytes:
            return
        self.focus = 'camera'
        self.app.history.push(self.doc(), 'change selection camera', self._camera_bytes)
        self.app._update_undo_label()
        self._camera_bytes = blob
        self.refresh_inspector()
        self.app.update_dirty()
        self.app.status.set('Camera changed. Apply to keep it.')


    @property
    def camera_dirty(self):
        return self._camera_bytes is not None and self._camera_bytes != self._camera_original

    def doc(self):
        if self.focus == 'tutorial':
            return 'level-tutorial' if self.tutorials.scripts else None
        if self.focus == 'mission':
            return MISSION_DOC if self.missions.catalog is not None else None
        if self.focus == 'objects':
            return f'level-objects:{self.stage.stem}' if self.stage else None
        if self.focus == 'camera':
            return f'level-camera:{self.stage.stem}' if self.stage else None
        return 'level:' + self.stage.stem if self.stage else None

    def snapshot(self):
        if self.focus == 'camera':
            return self._camera_bytes
        if self.focus == 'tutorial':
            return self.tutorials.snapshot()
        if self.focus == 'mission':
            return self.missions.snapshot()
        if self.focus == 'objects':
            return self.map_objects.model.snapshot() if self.stage else None
        if not self.stage:
            return None
        return ({l.atm_path: l.map.build() for l in self.layers},
                self.sel_layer.name if self.sel_layer else None, self.sel_tile)

    def checkpoint(self, label):
        self.focus = 'level'
        super().checkpoint(label)

    def restore(self, snap):
        if self.focus == 'camera':
            stagecamera.parse(snap)
            self._camera_bytes = snap
            self.refresh_inspector()
            return
        if self.focus == 'tutorial':
            self.tutorials.restore(snap)
            return
        if self.focus == 'mission':
            self.missions.restore(snap)
            return
        if self.focus == 'objects':
            self.map_objects.model.restore(snap)
            self.map_objects.refresh()
            self._stage_mob, self._stage_geo = self.map_objects.model.m, self.map_objects.model.g
            self._preview_changed()
            self.refresh_inspector()
            return
        blobs, selected, tile = snap
        for l in self.layers:
            if l.atm_path in blobs:
                l.map = altmmod.parse(blobs[l.atm_path])
                self.images[l.name], _ = scenes.render_layer(self.app.root_data, l)
        self.sel_layer = next((l for l in self.layers if l.name == selected), None)
        self.sel_tile = tile
        self.refresh()

    def checkpoint_objects(self, label):
        self.focus = 'objects'
        snap = self.snapshot()
        if snap is not None:
            self.app.history.push(self.doc(), label, snap)
            self.app._update_undo_label()

    def objects_changed(self, status):
        self.focus = 'objects'
        self._stage_mob, self._stage_geo = self.map_objects.model.m, self.map_objects.model.g
        self._preview_changed()
        self.refresh_inspector()
        self.app.update_dirty()
        self.app.status.set(status)

    @property
    def maps_dirty(self):
        return any(l.map.build() != self._original_maps.get(l.atm_path) for l in self.layers)

    @property
    def dirty(self):
        return (self.maps_dirty or self.camera_dirty or self.missions.dirty or self.map_objects.model.dirty
                or self.tutorials.dirty)

    def apply(self):
        if not self.dirty:
            self.app.status.set('There is nothing to apply.')
            return
        done = []
        if self.tutorials.dirty:
            changed_tutorials = self.tutorials.apply()
            if changed_tutorials is None:
                return
            done.append('tutorials')
        if self.missions.dirty:
            changed = self.missions.apply()
            if changed is None:
                return
            done.append('missions')
        if self.camera_dirty and self.stage and self._camera_bytes is not None:
            path = self.stage.members.get('cam')
            if path is None:
                messagebox.showerror('Selection camera', 'This stage has no camera data.', parent=self.app)
                return
            try:
                stagecamera.parse(self._camera_bytes)
            except ValueError as exc:
                messagebox.showerror('Selection camera', f'The camera could not be saved.\n{reason(exc, "A value cannot be stored.")}', parent=self.app)
                return
            self.app.root_data.write(path, self._camera_bytes)
            self._camera_original = self._camera_bytes
            done.append('selection camera')
        if self.map_objects.model.dirty:
            changed_objects = self._apply_objects()
            if changed_objects is None:
                return
            done.append('stage objects')
        if self.maps_dirty:
            n = self._apply_maps()
            if n is None:
                return
            done.append('backgrounds')
        self.app.update_dirty()
        self.app.status.set('Applied: ' + ', '.join(done) + '. Save (Ctrl+S) writes the files.')

    def _apply_objects(self):
        model = self.map_objects.model
        updates = []
        for kind, path_key, old, blob, parser in (
            ('mob', 'mob', model.original[0], model.mob, stagephysics.parse_mob),
            ('bin', 'bin', model.original[1], model.geo, stagephysics.parse_stage_bin),
        ):
            if blob is None or blob == old:
                continue
            path = self.stage.members.get(path_key) if self.stage else None
            if not path:
                messagebox.showerror('Stage objects', 'This stage has no file for its objects.')
                return None
            try:
                parser(blob)
            except (ValueError, IndexError, OSError) as exc:
                messagebox.showerror('Stage objects', f'The objects could not be saved.\n{reason(exc, "A value cannot be stored.")}')
                return None
            updates.append((path, blob))
        for path, blob in updates:
            self.app.root_data.write(path, blob)
        model.original = model.snapshot()
        return len(updates)

    def _apply_maps(self):
        updates = []
        try:
            for l in self.layers:
                blob = l.map.build()
                if blob == self._original_maps.get(l.atm_path):
                    continue
                check = altmmod.parse(blob)
                if (check.entries != l.map.entries or check.width != l.map.width or
                        check.height != l.map.height):
                    raise ValueError(f'{self._layer_name(l)} would change when it is read again.')
                updates.append((l, blob))
        except (ValueError, IndexError) as exc:
            messagebox.showerror('Background', f'The background could not be saved.\n{reason(exc, "A value cannot be stored.")}')
            return None
        for l, blob in updates:
            self.app.root_data.write(l.atm_path, blob)
            self._original_maps[l.atm_path] = blob
            l.map = altmmod.parse(blob)
        self.refresh()
        return len(updates)

    # ------------------------------------------------------------ export
    def export_layer(self):
        l = self.sel_layer
        if not l or self.images.get(l.name) is None:
            return
        out = filedialog.asksaveasfilename(defaultextension='.png', initialfile=f'{l.name}.png',
                                           filetypes=[('PNG', '*.png')])
        if out:
            self.images[l.name].save(out)
            self.app.status.set(f'Exported {Path(out).name}.')

    def export_composite(self):
        """Composite visible layers using the *same* stage-space positions.

        PNG pixel (0,0) is the minimum world coordinate of all visible BGs; ALTM images are not all stacked
        at their local origin as in the old exporter.
        """
        vis = [l for l in stageoverlay.bg_draw_order(
            self.layers, self._stage_geo, self.stage.stem)
               if self.visible.get(l.name, True) and self.images.get(l.name)]
        if not vis:
            return
        bounds = [(self._layer_position(l)[0], self._layer_position(l)[1],
                   self._layer_position(l)[0] + l.size[0],
                   self._layer_position(l)[1] + l.size[1]) for l in vis]
        from math import floor, ceil
        minx = floor(min(box[0] for box in bounds))
        miny = floor(min(box[1] for box in bounds))
        maxx = ceil(max(box[2] for box in bounds))
        maxy = ceil(max(box[3] for box in bounds))
        out = filedialog.asksaveasfilename(defaultextension='.png', initialfile=f'{self.stage.stem}.png',
                                           filetypes=[('PNG', '*.png')])
        if not out:
            return
        img = Image.new('RGBA', (maxx - minx, maxy - miny), (0, 0, 0, 0))
        for l in vis:
            x, y = self._layer_position(l)
            img.alpha_composite(self.images[l.name], (round(x - minx), round(y - miny)))
        img.save(out)
        self.app.status.set(f'Exported {Path(out).name}.')

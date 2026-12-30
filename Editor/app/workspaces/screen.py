"""Screen workspace: the menus of the game, their backgrounds and their sprites.

Scenes mode (shown as "Menus") puts a screen together from its backgrounds and
sprites at the places the game's code gives them; a sprite opens in the Sprite
workspace. Which physical screen shows it is still inferred where noted.

Screens mode retains the ALTM/DSIG background preview (slot, screen and scroll
are not persisted). Elements mode retains exact source sprite-frame and
DSTX 0x05/0x06 tile-panel inspection without invented placements.
"""
from __future__ import annotations

import re
import tkinter as tk
from tkinter import ttk, messagebox

from PIL import Image, ImageTk

from jus_package import scenes, screencomposition, screenvariants, screenextras, sourceassets, sourceauthority
from jus_formats import infotext, aft
from jus_package.project import join, split

from .. import names, screen_copy, theme as T
from ..inspectors.archive_member import kind_of, size_text
from ..widgets.layers import LayerList
from ..widgets.number_form import ask_numbers
from .base import SuiteWorkspace

SW, SH, GAP = 256, 192, 28
ORIGIN = {'Top': (0, 0), 'Bottom': (0, SH + GAP)}
MIRROR = {'No': 0, 'Left to right': 1, 'Top to bottom': 2, 'Both': 3}


class ScreenWorkspace(SuiteWorkspace):
    key = 'screen'
    title = 'Screen'
    browser_title = 'Screens'

    def __init__(self, app, host, browser_host, k):
        self.archive: str | None = None
        self.layers: list[scenes.Layer] = []
        self.images: dict[str, Image.Image | None] = {}
        self.cfg: dict[str, dict] = {}          # name -> {screen, sx, sy, visible}
        self.order: list[str] = []
        self.sel: str | None = None
        self.selected_resource: int | None = None
        self.sprite_info = None
        self.sprite_dtx = None
        self.sprite_source = None
        self.sprite_image = None
        self.sprite_error: str | None = None
        self.sprite_frame = tk.StringVar(value='0')
        self.layout_panel_index = tk.StringVar(value='0')
        self.selected_layout = None
        self.layout_cell = (0, 0)               # chosen tile of the shown panel
        self._pending_layouts: dict[str, bytes] = {}
        self.layout_image = None
        self.layout_render_info = None
        self.show_outside = tk.BooleanVar(value=False)
        self.mode = tk.StringVar(value='Scenes')
        self.show_selection = tk.BooleanVar(value=False)
        self.motion_tick = tk.StringVar(value='0')
        self.scene_id: int | None = None
        self._scene_manifest = None
        self._scene_by_id: dict[int, dict] = {}
        self._scene_edges: dict[int, list] = {}
        self._scene_widgets = []
        self._scene_extras = []
        self.selected_widget_id: int | str | None = None
        self.scene_variant = tk.StringVar(value='')
        self.scene_series = tk.StringVar(value='')
        self._variant_options: dict[str, str] = {}
        self._series_options: dict[str, str] = {}
        self._selected_explanation: str | None = None
        self._explanation_display = tk.StringVar(value='')
        self._text_vars: list[tk.StringVar] = []
        self._aft_font = None
        self._aft_caption_font = None
        self._aft_source = None
        self._element_paths = None
        self._atlas_photos = []
        super().__init__(app, host, browser_host, k)

    # ------------------------------------------------------------ layout
    def build(self, host):
        ws = self.standard_layout(host, layers=True, bottom_ratio=0.7)
        h = self.view_panel.header
        for choice, text in screen_copy.MODES.items():
            button = ttk.Radiobutton(h, text=text, value=choice, variable=self.mode, style='ToolToggle.TRadiobutton',
                                     command=self._mode_changed)
            button.pack(side='left', padx=1)
            T.Tooltip(button, screen_copy.MODE_TIPS[choice])
        T.separator(h)
        self.version_box = self._captioned(h, 'Version')
        self.variant_combo = ttk.Combobox(self.version_box, textvariable=self.scene_variant, state='disabled', width=22)
        self.variant_combo.pack(side='left', padx=2)
        self.variant_combo.bind('<<ComboboxSelected>>', self._scene_variant_changed)
        self.series_box = self._captioned(h, 'Series')
        self.series_combo = ttk.Combobox(self.series_box, textvariable=self.scene_series, state='disabled', width=20)
        self.series_combo.pack(side='left', padx=2)
        self.series_combo.bind('<<ComboboxSelected>>', self._scene_variant_changed)
        self.time_box = self._captioned(h, 'Frame')
        tick = ttk.Spinbox(self.time_box, from_=0, to=600, width=5, textvariable=self.motion_tick,
                           command=self._motion_tick_changed)
        tick.pack(side='left', padx=2)
        tick.bind('<Return>', self._motion_tick_changed)
        ttk.Button(h, text='Fit', style='Tool.TButton', command=self.frame_view).pack(side='right')
        show = ttk.Menubutton(h, text='Show ▾', style='Tool.TButton')
        menu = tk.Menu(show, tearoff=False)
        menu.add_checkbutton(label='Outline of the selection', variable=self.show_selection,
                             command=lambda: self.view.redraw())
        menu.add_checkbutton(label='Backgrounds beyond the screen', variable=self.show_outside,
                             command=lambda: self.view.redraw())
        show.configure(menu=menu)
        show.pack(side='right')
        self.view = self.make_viewport(on_draw=self._draw, on_press=self._scene_press,
                                       origin_frac=(0.3, 0.06), zoom=2)
        self.view.canvas.bind('<Double-Button-1>', self._scene_double_click)
        self.view.canvas.bind('<Button-3>', self._background_view_context, add='+')
        self.view.show_grid.set(False)
        self.layer_list = LayerList(self.layers_panel.body, on_select=self._select_layer,
                                    on_toggle=self._toggle, on_context=self._background_context)
        self.layer_list.pack(fill='both', expand=True, padx=4, pady=4)
        page = self.bottom.add('resources', 'Files')
        rf, self.res_tree = T.tree(page, ('name', 'kind', 'size'), (320, 200, 100), height=6,
                                   headings=('File', 'Kind', 'Size'))
        rf.pack(fill='both', expand=True, padx=4, pady=4)
        self.res_tree.bind('<Double-1>', self._open_resource)
        self.res_tree.bind('<<TreeviewSelect>>', self._select_resource)
        self._build_frames_page(self.bottom.add('atlas', 'Frames'))
        self.problems = self.problems_page()
        self.wrap_bars()
        return ws

    @staticmethod
    def _captioned(bar, caption):
        box = ttk.Frame(bar, style='Header.TFrame')
        box.pack(side='left')
        ttk.Label(box, text=caption, style='Toolbar.TLabel').pack(side='left')
        return box

    def _show_controls(self):
        """Only the controls that do something for the shown screen or file."""
        menus = self.mode.get() == 'Scenes'
        for box, on in ((self.version_box, menus and len(self._variant_options) > 1),
                        (self.series_box, menus and bool(self._series_options)),
                        (self.time_box, menus and bool(self._scene_widgets or self._scene_extras))):
            self._bars[0].show(box, on)

    def _build_frames_page(self, page):
        """Every frame of the chosen sprite file, or the panels of a tile file."""
        bar = ttk.Frame(page)
        bar.pack(fill='x', padx=6, pady=4)
        ttk.Label(bar, text='Frame', style='Muted.TLabel').pack(side='left')
        self.frame_spin = ttk.Spinbox(bar, from_=0, to=0, width=5, state='disabled',
                                      textvariable=self.sprite_frame, command=self._frame_changed)
        self.frame_spin.pack(side='left', padx=(4, 14))
        ttk.Label(bar, text='Panel', style='Muted.TLabel').pack(side='left')
        self.panel_spin = ttk.Spinbox(bar, from_=0, to=0, width=5, state='disabled',
                                      textvariable=self.layout_panel_index, command=self._layout_panel_changed)
        self.panel_spin.pack(side='left', padx=4)
        for box, changed in ((self.frame_spin, self._frame_changed), (self.panel_spin, self._layout_panel_changed)):
            box.bind('<Return>', changed)
            box.bind('<FocusOut>', changed)
        self.atlas_canvas = tk.Canvas(page, bg=T.CANVAS_BG, highlightthickness=0)
        self.atlas_scroll = ttk.Scrollbar(page, orient='vertical', command=self.atlas_canvas.yview)
        self.atlas_canvas.configure(yscrollcommand=self.atlas_scroll.set)
        self.atlas_scroll.pack(side='right', fill='y')
        self.atlas_canvas.pack(side='left', fill='both', expand=True)
        self.atlas_canvas.bind('<Button-1>', self._atlas_click)

    def build_browser(self, parent):
        self.tree = self.browser_tree(parent)
        self.tree.bind('<<TreeviewSelect>>', self._browse)
        self.tree.bind('<<TreeviewOpen>>', self._expand)
        self.filter_var.trace_add('write', lambda *_: self.populate())

    # ------------------------------------------------------------ browser
    def on_root(self):
        self._pending_layouts = {}
        root = self.app.root_data
        # Screens mode: archives with backgrounds; data-only and sprite-only archives are excluded
        self._archives = scenes.screen_archives(root) if root else []
        self._kind = {p: scenes.classify_archive(root, p) for p in self._archives} if root else {}
        self._element_roots = scenes.screen_archives(root, ('screen', 'elements')) if root else []
        self._nested_catalog = None
        self._element_paths = None
        self._scene_manifest = screencomposition.load_manifest()
        self._scene_by_id = {int(v['id']): v for v in self._scene_manifest['scenes']}
        self._scene_edges = {}
        for edge in self._scene_manifest['edges']:
            self._scene_edges.setdefault(int(edge['from']), []).append(edge)
        self.populate()
        if self.mode.get() == 'Scenes' and self.app.root_data:
            self.load_scene(3)
            if self.tree.exists('scene:3'):
                self.tree.selection_set('scene:3')
                self.tree.see('scene:3')

    def _motion_tick_changed(self, _event=None):
        try:
            tick = int(self.motion_tick.get())
            if not 0 <= tick <= 600:
                raise ValueError
        except ValueError:
            self.app.status.set('Time: enter a frame from 0 to 600.')
            return
        self._refresh_scene_widgets()

    def _mode_changed(self):
        self.motion_tick.set('0')
        self.scene_variant.set('')
        self.scene_series.set('')
        self.variant_combo.configure(values=(),state='disabled')
        self.series_combo.configure(values=(),state='disabled')
        self.archive = None
        self.layers, self.images, self.cfg, self.order, self.sel = [], {}, {}, [], None
        self._clear_sprite()
        self.scene_id = None
        self._scene_widgets = []
        self.selected_widget_id = None
        self.populate()
        if self.mode.get() == 'Scenes' and self.app.root_data:
            self.load_scene(3)
            self.tree.selection_set('scene:3')
        if hasattr(self, 'view'):
            self.view.redraw()

    def _element_archives(self):
        if self._element_paths is not None:
            return self._element_paths
        paths = list(getattr(self, '_element_roots', ()))
        try:
            paths += scenes.nested_screen_archives(self.app.root_data, paths) if self.app.root_data else []
            self._element_paths = []
            for p in paths:
                try:
                    arc = self.app.root_data.archive(p)
                    if any(e.ext == '.dtx' for e in arc.entries):
                        self._element_paths.append(p)
                except (ValueError, KeyError, OSError):
                    continue
        except (ValueError, KeyError, OSError):
            self._element_paths = paths
        return self._element_paths

    def populate(self):
        t = self.tree
        t.delete(*t.get_children())
        flt = self.filter_var.get().strip().lower()
        groups = {}
        if self.mode.get() == 'Scenes':
            self._populate_scene_graph(flt)
            return
        if self.mode.get() == 'Elements':
            paths = self._element_archives()
        else:
            paths = list(getattr(self, '_archives', ()))
            if flt:
                if self._nested_catalog is None and self.app.root_data:
                    self._nested_catalog = scenes.nested_screen_archives(self.app.root_data, paths)
                paths += self._nested_catalog or []
        for path in paths:
            if flt and flt not in path.lower():
                continue
            folder = path.split('/')[0]
            if self.mode.get() == 'Screens' and getattr(self, '_kind', {}).get(path.split('|')[0]) == 'library':
                folder = 'Picture libraries'
            if folder not in groups:
                groups[folder] = t.insert('', 'end', 'f:' + folder, text=folder, open=bool(flt))
            label = path.split('|')[-1].split('/')[-1]
            if flt and '|' in path:
                label = path.split('|')[0].split('/')[-1] + ' › ' + label
            iid = t.insert(groups[folder], 'end', path, text=label)
            if self.mode.get() == 'Screens' and not flt:
                t.insert(iid, 'end', path + '|…', text='…')

    def _expand(self, _e=None):
        iid = self.tree.focus()
        kids = self.tree.get_children(iid)
        if len(kids) == 1 and kids[0].endswith('|…'):
            self.tree.delete(kids[0])
            try:
                arc = self.app.root_data.archive(iid)
                for e in arc.entries:
                    if e.ext == '.aar':
                        sub = join(iid, e.name)
                        self.tree.insert(iid, 'end', sub, text=e.name.split('/')[-1])
                        self.tree.insert(sub, 'end', sub + '|…', text='…')
            except (ValueError, KeyError, OSError):
                self.app.status.set(f'{names.stem(iid)} cannot be opened.')

    def _browse(self, _e=None):
        sel = self.tree.selection()
        if not sel:
            return
        selected = sel[0]
        if self.mode.get() == 'Scenes':
            if selected.startswith('scene:'):
                self.load_scene(int(selected.split(':', 1)[1]))
            elif selected.startswith('edge:'):
                try:
                    _tag, _source, index = selected.split(':')
                    edge = self._scene_edges[int(_source)][int(index)]
                    if edge.get('to') is not None:
                        self.load_scene(int(edge['to']))
                except (ValueError, KeyError, IndexError):
                    pass
            return
        if not selected.startswith('f:') and not selected.endswith('|…'):
            if selected != self.archive:
                self.load(selected)

    def _populate_scene_graph(self, flt=''):
        """One row per screen; below it the screens it can lead to."""
        t = self.tree
        for sid in sorted(self._scene_by_id):
            targets = {}
            for ix, edge in enumerate(self._scene_edges.get(sid, [])):
                if edge.get('to') is not None:
                    targets.setdefault(int(edge['to']), ix)
            label = screen_copy.scene(sid)
            if flt and flt not in label.lower():
                continue
            iid = f'scene:{sid}'
            t.insert('', 'end', iid, text=label, open=sid == self.scene_id)
            for target, ix in targets.items():
                t.insert(iid, 'end', f'edge:{sid}:{ix}', text=f'→ {screen_copy.scene(target)}')

    def _configure_scene_variants(self, scene):
        variants = screenvariants.variants_for_scene(int(scene['id']))
        self._variant_options = {screen_copy.version(v['label'], len(variants)): v['id'] for v in variants}
        options = list(self._variant_options)
        if self.scene_variant.get() not in options:
            self.scene_variant.set(options[0] if options else '')
        self.variant_combo.configure(values=options,
                                     state='readonly' if len(options) > 1 else 'disabled')
        sid = int(scene['id'])
        current_id = self._variant_options.get(self.scene_variant.get())
        self._series_options = {}
        if sid in (3, 7, 21, 34) or (sid == 32 and current_id == 'comics'):
            try:
                codes = screenvariants.series_codes(self.app.root_data, 'comic' if sid == 32 else 'info')
            except (ValueError, OSError, KeyError):
                codes = []
            self._series_options = {names.series(self.app.root_data, code) or 'No series': code for code in codes}
            choices = [screen_copy.CHOSEN_BY_GAME, *self._series_options]
            self.series_combo.configure(values=choices, state='readonly')
            if self.scene_series.get() not in choices:
                self.scene_series.set(choices[0])
        else:
            self.series_combo.configure(values=(), state='disabled')
            self.scene_series.set('')

    def _series_code(self) -> str | None:
        """Short name of the chosen series; None when the game chooses."""
        return self._series_options.get(self.scene_series.get())

    def _series_label(self, code: str) -> str:
        return next((label for label, value in self._series_options.items() if value == code),
                    screen_copy.CHOSEN_BY_GAME)

    def _title(self) -> str:
        if self.mode.get() == 'Scenes' and self.scene_id is not None:
            return screen_copy.SCENES.get(self.scene_id, 'Screen')
        return names.stem(self.archive) if self.archive else 'Screen'

    def _layer_title(self, name: str) -> str:
        """'MAIN BG3 | top_bg00.atm' -> 'top_bg00'."""
        return name.split(' | ', 1)[-1].removesuffix('.atm')

    def _scene_variant_changed(self, _event=None):
        if self.mode.get() == 'Scenes' and self.scene_id is not None:
            self.load_scene(self.scene_id, preserve_selection=True)

    def _native_aft_font(self):
        """Load the original AFT/DSIG pixels, not an installed substitute font."""
        root = self.app.root_data
        if root is None:
            raise ValueError('No game data is open.')
        if self._aft_source is not root or self._aft_font is None:
            self._aft_font = aft.parse(root.read('font/jskfont.aft'))
            self._aft_caption_font = None
            self._aft_source = root
        return self._aft_font

    def _scene_text_id(self):
        if self.mode.get() != 'Scenes' or self.scene_id is None:
            return None
        mappings = dict(screenvariants.SCENE_TEXT_IDS.get(self.scene_id, ()))
        if self.scene_id in (3, 21):
            if isinstance(self.selected_widget_id,str) and self.selected_widget_id.startswith('label:'):
                return mappings.get(int(self.selected_widget_id.split(':',1)[1]))
            return mappings.get(self.selected_widget_id)
        return mappings.get(self._selected_explanation)

    def _scene_text_selected(self, _event=None):
        choices = getattr(self, '_explanation_options', {})
        self._selected_explanation = choices.get(self._explanation_display.get())
        self.refresh_inspector()
        self.view.redraw()

    def _apply_scene_explanation(self, message_id: int):
        root = self.app.root_data
        if root is None or not self._text_vars:
            return
        lines = tuple(screen_copy.stored(v.get()) for v in self._text_vars)
        try:
            infotext.stage_shared_explanation(root, message_id, lines)
        except (ValueError, KeyError, UnicodeError, IndexError):
            messagebox.showerror('Help text', screen_copy.TEXT_PROBLEM, parent=self.app)
            return
        self.app.update_dirty()
        self.app.status.set('Help text changed. Use Save to keep it.')
        self.refresh_inspector()
        self.view.redraw()

    def _load_source_only_scene_layers(self, scene):
        """Backgrounds of a screen that has no archive of its own.

        Only backgrounds that the screen's own create function loads are shown.
        """
        root=self.app.root_data
        self.archive=None
        self.layers,self.images,self.cfg,self.order,self.sel=[],{},{},[],None
        self._clear_sprite()
        self._probs=[]
        try:
            choice=self._variant_options.get(self.scene_variant.get())
            traced=screenvariants.scene_layers(root,scene,choice)
            for layer,cfg in traced:
                img,problems=scenes.render_layer(
                    root,layer,palette_override_paths=cfg.get('palette_overrides',()))
                self.layers.append(layer)
                self.images[layer.name]=img
                self.cfg[layer.name]=dict(cfg,visible=cfg['visible'] and img is not None)
                self.order.append(layer.name)
                self._probs.extend((f'{self._layer_title(layer.name)}: {issue}','warn')
                                   for issue in layer.problems+problems)
            self.order.sort(key=lambda name:self.cfg[name].get('preview_order',0))
            self.sel=self.order[0] if self.order else None
            if not traced:
                self._probs.append((screen_copy.NO_BACKGROUND, 'muted'))
        except (ValueError,KeyError,IndexError,OSError):
            self._probs.append(('The backgrounds of this screen cannot be read.','bad'))
        self._refresh_scene_widgets(redraw=False)
        self.refresh(frame=True)

    def load_scene(self, scene_id: int, preserve_selection: bool = False):
        scene = self._scene_by_id.get(scene_id)
        if scene is None:
            return
        same_scene = self.scene_id == scene_id
        if not same_scene:
            # Start the title in its settled, recognizable authored state.
            self.motion_tick.set('30' if scene_id == 2 else '0')
        if not preserve_selection or not same_scene:
            self.scene_variant.set('')
            self.scene_series.set('')
            self._selected_explanation = None
        old_widget = self.selected_widget_id if preserve_selection and same_scene else None
        self.scene_id = scene_id
        self._configure_scene_variants(scene)
        if scene_id==3 and self._variant_options.get(self.scene_variant.get())=='captured':
            if self._series_code() is None:
                self.scene_series.set(self._series_label('jp'))  # original 0-series BG name, while info text table is jump.bin
        self.selected_widget_id = old_widget if old_widget is not None else (
            0 if scene_id in (3, 21) else None)
        if scene_id in (7, 34, 29) and self._selected_explanation is None:
            self._selected_explanation = (
                'rule-0' if scene_id==7 else 'option-24' if scene_id==34 else 'jpower-koma-list')
        self._scene_widgets = []
        self._scene_extras = []
        archive = scene.get('archive')
        if archive and self.app.root_data and self.app.root_data.exists(archive):
            self.load(archive)
        else:
            self._load_source_only_scene_layers(scene)
        self.app.status.set(f'{screen_copy.SCENES.get(scene_id, "Screen")} opened.')

    def _refresh_scene_widgets(self, redraw=True):
        self._scene_widgets = []
        self._scene_extras = []
        if self.mode.get() == 'Scenes' and self.scene_id is not None and self.app.root_data:
            scene = self._scene_by_id.get(self.scene_id, {})
            variant = self._variant_options.get(self.scene_variant.get())
            effective = screenextras.scene_widgets_override(scene,variant)
            try:
                tick = max(0, min(600, int(self.motion_tick.get())))
            except ValueError:
                tick = 0
            self._scene_widgets, failures = screencomposition.visible_widgets(
                self.app.root_data,effective,tick)
            self._scene_extras, extra_failures = screenextras.visible_extras(
                self.app.root_data,scene,variant,tick=tick)
            failures.extend(extra_failures)
            if failures:
                self._probs = list(getattr(self, '_probs', [])) + [(m, 'warn') for m in failures]
        if redraw and hasattr(self, 'view'):
            self.refresh()

    def on_show(self):
        super().on_show()
        if self.mode.get() == 'Scenes' and self.scene_id is not None:
            # Original archive may have been edited with the main Sprite workspace.
            self._refresh_scene_widgets()

    def _scene_selected(self):
        return next((w for w in self._scene_widgets + self._scene_extras
                     if w.spec['id'] == self.selected_widget_id),None)

    def _scene_press(self, wx, wy, _event=None):
        if self.mode.get() == 'Elements' and self.layout_image is not None:
            self._pick_tile(wx, wy)
        if self.mode.get() != 'Scenes':
            return
        target = None
        for item in reversed(self._scene_widgets + self._scene_extras):
            ox, oy = ORIGIN[item.screen]
            if item.contains_pixel(wx - ox, wy - oy):
                target = item
                break
        self.selected_widget_id = target.spec['id'] if target else None
        self.refresh_inspector()
        self.view.redraw()

    def _scene_double_click(self, _event=None):
        if self.mode.get() == 'Scenes':
            self._edit_selected_widget()

    def _edit_selected_widget(self):
        widget = self._scene_selected()
        if widget is None:
            self.app.status.set('Choose a sprite in the picture or in the layer list first.')
            return
        self._open_sprite(widget.dtx_path, widget.frame)

    def _open_sprite(self, dtx_path, frame):
        """Show a sprite file in the Sprite workspace."""
        editor = self.app
        if (editor.sprite_dirty or editor.almt_dirty) and not editor.confirm_discard():
            return
        editor.select_container(join(*split(dtx_path)[:-1]))
        choice = next((label for label, path in editor._sprite_paths.items()
                       if path == dtx_path), None)
        if choice is None:
            editor.status.set(f'{names.stem(dtx_path)} cannot be edited as a sprite.')
            return
        editor.sprite_combo.set(choice)
        editor.load_sprite(choice, force=True)
        editor.show_workspace('sprite')
        editor.select_frame(frame)
        editor.status.set(f'{names.stem(dtx_path)} opened, frame {frame}.')


    def _scene_source_paths(self):
        root=self.app.root_data
        if root is None:
            return []
        selected=self._scene_selected()
        current=next((l for l in self.layers if l.name == self.sel),None)
        first=[]
        if selected:
            first.extend(sourceassets.edit_paths_for_widget(selected,root))
        if current:
            first.extend(sourceassets.edit_paths_for_layer(current,self.cfg[current.name]))
        if self.selected_resource is not None and self.archive:
            try:
                member=root.archive(self.archive).entries[self.selected_resource]
                first.append(join(self.archive,member.name))
            except (KeyError,IndexError,ValueError,OSError):
                pass
        sid=self.scene_id
        if sid is not None:
            first.extend(sourceauthority.code_asset_paths(root,sid))
            if sid in (3,7,21,34):
                first.append(infotext.INFO_CANONICAL)
            if sid==3 and self._variant_options.get(self.scene_variant.get())=='captured':
                # These source archives are linked by original CharaData/roster
                # code. Only character *selection* comes from the savestate.
                for char in screenextras.load_metadata()['snapshot']['characters']:
                    for container in (char['resource_archive'],char['source_texture_archive']):
                        if root.exists(container):
                            first.extend(sourceassets.archive_member_paths(
                                root,container,depth=0,limit=300))
        if self.archive and root.exists(self.archive):
            first.extend(sourceassets.archive_member_paths(root,self.archive))
        if sid is not None:
            scene=self._scene_by_id.get(sid,{})
            alt_archive=scene.get('archive')
            if alt_archive and alt_archive != self.archive and root.exists(alt_archive):
                first.extend(sourceassets.archive_member_paths(root,alt_archive))
        return list(dict.fromkeys(p for p in first if root.exists(p)))

    def _edit_source_assets(self):
        root=self.app.root_data
        if root is None:
            return
        paths=self._scene_source_paths()
        if not paths:
            self.app.status.set('This screen has no files of its own.')
            return
        from ..widgets.source_asset_editor import SourceAssetEditor
        SourceAssetEditor(self.app,root,paths,on_staged=self._asset_staged)

    def _edit_info_text(self):
        root=self.app.root_data
        if root is None:
            return
        from ..widgets.source_asset_editor import InfoRecordEditor
        message=self._scene_text_id()
        InfoRecordEditor(self.app,root,on_staged=self._asset_staged,
                         record=message if message is not None else 0)

    def _asset_staged(self,path):
        self.app.update_dirty()
        if self.mode.get()=='Scenes' and self.scene_id is not None:
            self.load_scene(self.scene_id,preserve_selection=True)
        elif self.archive:
            self.load(self.archive)
        self.app.status.set(f'{split(path)[-1].rsplit("/", 1)[-1]} changed. Use Save to keep it.')

    def load(self, path):
        self.archive = path
        self.layers, self.images, self.cfg, self.order, self.sel = [], {}, {}, [], None
        self.selected_resource = None
        self._clear_sprite()
        probs = []
        traced = None
        if self.mode.get() == 'Scenes' and self.scene_id is not None:
            variants = screenvariants.variants_for_scene(self.scene_id)
            if variants:
                try:
                    self._configure_scene_variants(self._scene_by_id[self.scene_id])
                    traced = screenvariants.scene_layers(
                        self.app.root_data, self._scene_by_id[self.scene_id],
                        self._variant_options.get(self.scene_variant.get()), self._series_code())
                    self.layers = [layer for layer, _cfg in traced]
                except (ValueError, KeyError, OSError):
                    self.layers, traced = [], []
                    probs.append(('The backgrounds of this screen cannot be read.', 'bad'))
        if traced is None:
            if self.mode.get() == 'Scenes':
                # The game's code shows no fixed background here; the files
                # stay reachable, but nothing is guessed from their names.
                self.layers=[]
                traced=[]
                probs.append((screen_copy.NO_BACKGROUND, 'muted'))
            elif self.mode.get() == 'Elements':
                self.layers=[]
                traced=[]
            else:
                try:
                    self.layers=scenes.find_layers(self.app.root_data,path)
                except (ValueError,KeyError,OSError):
                    probs.append((f'{names.stem(path)} cannot be read.','bad'))
        if self.mode.get() == 'Elements':
            self.layers = []
            traced = []
        evidence_cfg = {l.name: c for l, c in traced} if traced is not None else {}
        for l in self.layers:
            cfg = dict(evidence_cfg.get(l.name) or
                       {'screen': 'Hidden' if self.mode.get() == 'Scenes' else scenes.default_screen(l.name),
                        'sx': 0,'sy': 0,'visible': self.mode.get() != 'Scenes'})
            img, p = scenes.render_layer(self.app.root_data,l,
                                         palette_override_paths=cfg.get('palette_overrides',()))
            self.images[l.name] = img
            cfg['visible'] = cfg['visible'] and img is not None
            self.cfg[l.name] = cfg
            self.order.append(l.name)
            probs += [(f'{self._layer_title(l.name)}: {x}', 'warn') for x in l.problems + p]
        if traced is not None:
            # ARM9 FUN_02042D14 initializes BGxCNT priority bits;
            # priority 0 is frontmost. Runtime callbacks can override it.
            self.order.sort(key=lambda n: self.cfg[n].get('preview_order',
                                     -self.cfg[n].get('bg_slot',-1)))
        self.sel = self.order[0] if self.order else None
        # Nested UI-object archives normally have DSTX + ALMT but no ALTM.
        # Automatically preview the first drawable sprite instead of leaving
        # the viewport blank when the archive loads successfully.
        if self.mode.get() == 'Elements':
            try:
                arc = self.app.root_data.archive(path)
                first = next((i for i, e in enumerate(arc.entries)
                              if e.ext == '.dtx' and e.payload()[:4] == b'DSTX'
                              and e.payload()[5] & 0x7f == 3), None)
                if first is None:
                    # Archives containing only panel maps should open their
                    # actual tile grid rather than a fabricated sprite preview.
                    first = next((i for i, e in enumerate(arc.entries)
                                  if e.ext == '.dtx' and e.payload()[:4] == b'DSTX'
                                  and e.payload()[5] in (5, 6)), None)
                if first is not None:
                    self.selected_resource = first
                    self._load_sprite(first)
                    self._load_layout(first)
            except (ValueError, KeyError, OSError, IndexError):
                probs.append(('The first sprite cannot be shown.', 'warn'))
        self._fill_resources(probs)
        if self.selected_resource is not None and self.res_tree.exists(str(self.selected_resource)):
            self.res_tree.selection_set(str(self.selected_resource))
        self._probs = probs
        if self.mode.get() == 'Scenes':
            self._refresh_scene_widgets(redraw=False)
        self.refresh(frame=True)
        self.app.status.set(f'{names.stem(path)} opened.')

    def _fill_resources(self, probs):
        t = self.res_tree
        t.delete(*t.get_children())
        try:
            arc = self.app.root_data.archive(self.archive)
        except (ValueError, KeyError, OSError):
            return
        for i, e in enumerate(arc.entries):
            ext = e.ext
            label = kind_of(e.name)
            if ext == '.dtx':
                kind = scenes.dtx_kind(e.payload())
                if 'tile panels (maps decoded' in kind:
                    label = f'Tile panels ({kind.split(": ", 1)[1].split()[0]})'
                elif 'koma' in kind:
                    label = 'Koma pictures'
                elif 'sprite pieces' not in kind:
                    label = 'Data'                 # layouts this editor cannot draw
            t.insert('', 'end', str(i), values=(e.name.split('/')[-1], label, size_text(len(e.data))))

    def _select_resource(self, _e=None):
        chosen = self.res_tree.selection()
        try:
            self.selected_resource = int(chosen[0]) if chosen else None
        except (ValueError, TypeError):
            self.selected_resource = None
        self._load_sprite(self.selected_resource)
        self._load_layout(self.selected_resource)
        self.refresh_inspector()
        self._show_resource()

    def _open_resource(self, _e=None):
        sel = self.res_tree.selection()
        if not sel:
            return
        arc = self.app.root_data.archive(self.archive)
        item = arc.entries[int(sel[0])]
        if item.ext == '.aar':
            self.load(join(self.archive, item.name))
        elif item.ext == '.dtx':
            self.selected_resource = int(sel[0])
            self._load_sprite(self.selected_resource)
            self._load_layout(self.selected_resource)
            self.refresh_inspector()
            self._show_resource()

    def _show_resource(self):
        """Bring a newly chosen sprite or panel into view."""
        if self.mode.get() == 'Elements':
            self.frame_view()
        else:
            self.view.redraw()

    def _load_layout(self, index):
        self.selected_layout = None
        self.layout_image = None
        self.layout_render_info = None
        self.layout_panel_index.set('0')
        self.layout_cell = (0, 0)
        if hasattr(self, 'panel_spin'):
            self.panel_spin.configure(to=0, state='disabled')
        if index is None or not self.archive:
            return
        try:
            from jus_formats.dstx import parse_layout
            entry = self.app.root_data.archive(self.archive).entries[index]
            path = join(self.archive, entry.name)
            blob = self._pending_layouts.get(path, entry.payload())
            if entry.ext != '.dtx' or blob[:4] != b'DSTX' or blob[5] not in (5, 6):
                return
            self.selected_layout = parse_layout(blob)
            n = len(self.selected_layout.panel_maps)
            self.panel_spin.configure(to=max(0, n-1), state='normal' if n else 'disabled')
            self._render_layout_panel()
        except (ValueError, IndexError, KeyError, OSError):
            self.sprite_error = 'These tile panels cannot be read.'

    def _render_layout_panel(self):
        self.layout_image = None
        self.layout_render_info = None
        if self.selected_layout is None:
            return
        try:
            idx = int(self.layout_panel_index.get())
            self.layout_image, self.layout_render_info = scenes.render_screen_tile_panel(
                self.selected_layout, idx)
            self.sprite_error = None
        except (ValueError, IndexError, OSError):
            self.sprite_error = 'This panel cannot be shown.'

    def _layout_source_path(self):
        if self.selected_resource is None or not self.archive or self.selected_layout is None:
            return None
        entry = self.app.root_data.archive(self.archive).entries[self.selected_resource]
        return join(self.archive, entry.name)

    def _pick_tile(self, wx, wy):
        """Choose the tile of the shown panel under the pointer (the panel is drawn centred)."""
        try:
            panel = self.selected_layout.panel_maps[int(self.layout_panel_index.get())]
        except (AttributeError, ValueError, IndexError):
            return
        x = int(wx - ORIGIN['Top'][0] - (SW // 2 - self.layout_image.width // 2)) // 8
        y = int(wy - ORIGIN['Top'][1] - (SH // 2 - self.layout_image.height // 2)) // 8
        if 0 <= x < panel.tiles_w and 0 <= y < panel.tiles_h:
            self.layout_cell = (x, y)
            self.refresh_inspector()
            self.view.redraw()

    def _edit_layout_cell(self):
        """Change the chosen tile of the shown panel."""
        layout = self.selected_layout
        path = self._layout_source_path()
        if layout is None or path is None:
            return
        x, y = self.layout_cell
        try:
            pi = int(self.layout_panel_index.get())
            panel = layout.panel_maps[pi]
            value = panel.row(y)[x]
        except (ValueError, IndexError):
            return
        note = f'Column {x + 1}, row {y + 1} of panel {pi}.'
        if panel.cell_bytes == 2:
            # The entry has the layout of a text background: 10 bits tile, 2 bits mirror, 4 bits colours.
            answer = ask_numbers(self.app, 'Change tile', (
                ('Tile', value & 0x3FF, 0, 0x3FF), ('Colours', value >> 12, 0, 15),
                ('Mirrored', value >> 10 & 3, 0, 3, MIRROR)), note)
            result = answer and (answer[0] | answer[2] << 10 | answer[1] << 12)
        else:
            answer = ask_numbers(self.app, 'Change tile', (('Tile', value, 0, 255),), note)
            result = answer and answer[0]
        if answer is None:
            return
        try:
            changed = layout.replace_cell(pi, x, y, result)
        except (ValueError, IndexError):
            messagebox.showerror('Change tile', 'This tile cannot be used here.', parent=self.app)
            return
        if changed.raw == layout.raw:
            return
        self.checkpoint('change tile')
        self._pending_layouts[path] = changed.raw
        self.selected_layout = changed
        self._render_layout_panel()
        self.refresh_inspector()
        self.view.redraw()
        self.app.update_dirty()
        self.app.status.set('Tile changed.')

    def doc(self):
        path = self._layout_source_path()
        return 'screen-layout:' + path if path else None

    def snapshot(self):
        return self.selected_layout.build() if self.doc() else None

    def restore(self, snap):
        from jus_formats.dstx import parse_layout
        path = self._layout_source_path()
        if path is None:
            return
        result = parse_layout(snap)
        if snap == self.app.root_data.read(path):
            self._pending_layouts.pop(path, None)
        else:
            self._pending_layouts[path] = result.build()
        self.selected_layout = result
        self._render_layout_panel()
        self.refresh_inspector()
        self.view.redraw()

    @property
    def dirty(self):
        return bool(self._pending_layouts)

    def apply(self):
        from jus_formats.dstx import parse_layout
        if not self._pending_layouts:
            self.app.status.set('Screen: nothing to apply.')
            return
        updates = dict(self._pending_layouts)
        try:
            for path, blob in updates.items():
                result = parse_layout(blob)
                if result.build() != blob:
                    raise ValueError(f'{path}: modified layout round-trip mismatch')
        except (ValueError, IndexError):
            messagebox.showerror('Apply', 'A changed tile panel is not valid. Nothing was applied.', parent=self.app)
            return
        for path, blob in updates.items():
            self.app.root_data.write(path, blob)
        self._pending_layouts.clear()
        if self.selected_layout is not None:
            self._load_layout(self.selected_resource)
        self.refresh_inspector()
        self.view.redraw()
        self.app.update_dirty()
        self.app.status.set('Tile panels applied. Use Save to keep them.')

    def _layout_panel_changed(self, _event=None):
        self.layout_cell = (0, 0)
        self._render_layout_panel()
        self.refresh_inspector()
        if hasattr(self, 'view'):
            self.view.redraw()

    # --------------------------------------------------------- sprite preview
    def _clear_sprite(self):
        self.sprite_info = None
        self.sprite_dtx = None
        self.sprite_source = None
        self.sprite_image = None
        self.sprite_error = None
        self.sprite_frame.set('0')
        self.selected_layout = None
        self.layout_image = None
        self.layout_render_info = None
        self.layout_panel_index.set('0')
        if hasattr(self, 'panel_spin'):
            self.panel_spin.configure(to=0, state='disabled')
        self._atlas_photos = []
        if hasattr(self, 'atlas_canvas'):
            self.atlas_canvas.delete('all')
        if hasattr(self, 'frame_spin'):
            self.frame_spin.configure(to=0, state='disabled')

    def _load_sprite(self, index):
        self._clear_sprite()
        if index is None or not self.archive:
            return
        try:
            arc = self.app.root_data.archive(self.archive)
            member = arc.entries[index]
            if member.ext in ('.amt', '.dig'):
                # ALMT/DSIG are companions to a sprite, not stand-alone
                # drawables.  Show the linked DSTX resource for inspection;
                # this is frame browsing, not ALMT time-driven playback.
                stem = member.name.rsplit('.', 1)[0].lower().rstrip('_')
                paired = next((e for e in arc.entries if e.ext == '.dtx' and
                               e.name.rsplit('.', 1)[0].lower().rstrip('_') == stem), None)
                if paired is None:
                    paired = next((e for e in arc.entries if e.ext == '.dtx' and
                                   e.resource_id == member.resource_id), None)
                if paired is None:
                    return
                member = paired
            if member.ext != '.dtx' or member.payload()[:4] != b'DSTX' or \
                    (member.payload()[5] & 0x7F) != 3:
                return
            self.sprite_info, self.sprite_dtx, self.sprite_source = scenes.screen_sprite(
                self.app.root_data, self.archive, member.name)
            self.frame_spin.configure(to=max(0, self.sprite_info.frame_count - 1),
                                      state='normal' if self.sprite_info.frame_count else 'disabled')
            if self.sprite_info.frame_count:
                self.sprite_image = scenes.render_screen_sprite(self.sprite_dtx, self.sprite_source, 0)
            if hasattr(self, 'atlas_canvas'):
                self._draw_atlas()
        except (ValueError, KeyError, IndexError, OSError):
            self.sprite_error = 'This sprite cannot be shown.'

    def _frame_changed(self, _e=None):
        if self.sprite_dtx is None or self.sprite_source is None:
            return
        try:
            frame = int(self.sprite_frame.get())
            self.sprite_image = scenes.render_screen_sprite(self.sprite_dtx, self.sprite_source, frame)
            self.sprite_error = None
        except (ValueError, IndexError):
            self.sprite_error = 'This frame cannot be shown.'
            self.sprite_image = None
        self._atlas_highlight()
        self.refresh_inspector()
        self.view.redraw()

    def _draw_atlas(self):
        c = self.atlas_canvas
        c.delete('all')
        self._atlas_photos = []
        if self.sprite_dtx is None or self.sprite_source is None:
            return
        # DSTX stores cell frames. This atlas is not an ALMT motion timeline.
        size, cols = 86, 9
        for i in range(min(self.sprite_info.frame_count, 256)):
            try:
                frame, left, top = scenes.render_screen_sprite(self.sprite_dtx, self.sprite_source, i)
                frame.thumbnail((66, 62))
                photo = ImageTk.PhotoImage(frame, master=c)
                self._atlas_photos.append(photo)
                x, y = (i % cols) * size, (i // cols) * size
                c.create_rectangle(x+2, y+2, x+size-3, y+size-3, outline=T.LINE, tags=('cell',))
                c.create_image(x+size//2, y+32, image=photo, tags=('cell',))
                c.create_text(x+size//2, y+73, text=str(i), fill=T.FG, tags=('cell',))
            except (ValueError, IndexError, OSError):
                continue
        c.configure(scrollregion=(0, 0, cols*size, ((min(self.sprite_info.frame_count,256)+cols-1)//cols)*size))
        self._atlas_highlight()

    def _atlas_highlight(self):
        if not hasattr(self, 'atlas_canvas'):
            return
        c = self.atlas_canvas
        c.delete('current_cell')
        try:
            i = int(self.sprite_frame.get())
        except ValueError:
            return
        size, cols = 86, 9
        x, y = (i%cols)*size, (i//cols)*size
        c.create_rectangle(x+1,y+1,x+size-2,y+size-2, outline=T.ACCENT, width=2, tags='current_cell')

    def _atlas_click(self, event):
        if self.sprite_info is None:
            return
        size, cols = 86, 9
        x = self.atlas_canvas.canvasx(event.x)
        y = self.atlas_canvas.canvasy(event.y)
        index = int(y//size)*cols + int(x//size)
        if 0 <= index < self.sprite_info.frame_count:
            self.sprite_frame.set(str(index))
            self._frame_changed()

    # ------------------------------------------------------------ view
    def _rows(self):
        title = 'Pictures (choose one to see it)' if self._library() else 'Backgrounds'
        rows = [{'id': 'g', 'name': title, 'kind': 'group'}]
        for n in self.order:
            c, img = self.cfg[n], self.images.get(n)
            size = f'{img.width} × {img.height}' if img is not None else 'No picture'
            rows.append({'id': n, 'parent': 'g', 'name': self._layer_title(n),
                         'kind': c['screen'],
                         'visible': self._shown(n), 'available': img is not None,
                         'status': size + (', moving' if c.get('animated') else '')})
        if self.mode.get() != 'Scenes':
            return rows
        sprites = self._scene_widgets + self._scene_extras
        if sprites:
            rows.append({'id': 'widgets', 'name': 'Sprites', 'kind': 'group'})
            for w in sprites:
                target = w.spec.get('destination')
                rows.append({'id': f'widget:{w.spec["id"]}', 'parent': 'widgets',
                             'name': screen_copy.sprite(w.spec['name']),
                             'kind': w.screen, 'visible': True, 'available': True,
                             'status': f'Opens {screen_copy.SCENES[target]}' if target in screen_copy.SCENES else ''})
        if self.scene_id in (7, 34):
            rows.append({'id': 'explanations', 'name': 'Help texts', 'kind': 'group'})
            for key, message in screenvariants.SCENE_TEXT_IDS.get(self.scene_id, ()):
                rows.append({'id': f'text:{key}', 'parent': 'explanations', 'name': self._message_title(message),
                             'kind': 'Text', 'visible': True, 'available': True, 'status': ''})
        return rows

    def _message_title(self, number: int) -> str:
        try:
            return screen_copy.words(infotext.read_shared_explanation(self.app.root_data, number)[0]) or f'Text {number}'
        except (ValueError, KeyError, IndexError, OSError):
            return f'Text {number}'

    def refresh(self, frame=False):
        self.layer_list.set_layers(self._rows())
        if self.sel:
            self.layer_list.tree.selection_set(self.sel)
        self.view_panel.set_title(self._title())
        self._show_controls()
        self.problems.set_lines(self._probs or [('No problems.', 'good')])
        self.refresh_inspector()
        if frame:
            self.frame_view()
        else:
            self.view.redraw()

    def frame_view(self):
        if self.mode.get() != 'Elements':
            self.view.frame_rect((-8, -14, SW + 8, 2 * SH + GAP + 8))
            return
        width, height = 96, 64
        if self.layout_image is not None:
            width, height = self.layout_image.size
        elif self.sprite_image is not None:
            picture, left, top = self.sprite_image
            width = 2 * max(-left, picture.width + left, 24)
            height = 2 * max(-top, picture.height + top, 24)
        self.view.frame_rect((SW // 2 - width // 2 - 12, SH // 2 - height // 2 - 12,
                              SW // 2 + width // 2 + 12, SH // 2 + height // 2 + 12))

    def _crop(self, img, sx, sy):
        """256×192 window at scroll (sx, sy), wrapping like a DS text BG."""
        out = Image.new('RGBA', (SW, SH), (0, 0, 0, 0))
        w, h = img.size
        y = -(sy % h)
        while y < SH:
            x = -(sx % w)
            while x < SW:
                out.alpha_composite(img, (max(0, x), max(0, y)), (max(0, -x), max(0, -y)))
                x += w
            y += h
        return out

    def _library(self) -> bool:
        return getattr(self, '_kind', {}).get(self.archive) == 'library' and self.mode.get() == 'Screens'

    @staticmethod
    def _picture(name: str) -> str:
        """Library layers drawn together: a portrait's head (…aa) and body (…ab)."""
        return name[:-1] if re.search(r'_\d\d[a-z]{2}$', name) and name[-2] == 'a' else name

    def _shown(self, n) -> bool:
        c = self.cfg[n]
        if self.images.get(n) is None or c['screen'] == 'Hidden':
            return False
        if self._library():          # a picture collection: one picture at a time
            return bool(self.sel) and self._picture(n) == self._picture(self.sel)
        return c['visible']

    def _draw(self, vp):
        single = self.mode.get() == 'Elements'          # one sprite or panel, without the two screens
        for name, (ox, oy) in ORIGIN.items() if not single else ():
            vp.rect(ox, oy, ox + SW, oy + SH, fill='#000000', outline='')
        if self.show_outside.get():
            for n in self.order:
                c, img = self.cfg[n], self.images.get(n)
                if not self._shown(n):
                    continue
                ox, oy = ORIGIN[c['screen']]
                faded = img.copy()
                faded.putalpha(faded.getchannel('A').point(lambda v: v // 4))
                vp.add_image(faded, ox - c['sx'], oy - c['sy'])
                vp.rect(ox - c['sx'], oy - c['sy'], ox - c['sx'] + img.width, oy - c['sy'] + img.height,
                        outline=T.LINE, dash=(3, 3))
        # library pictures: body (…ab) behind, head (…aa) in front
        names = sorted(self.order, key=lambda n: n[-1] == 'a') if self._library() else self.order
        for n in names:
            c, img = self.cfg[n], self.images.get(n)
            if not self._shown(n):
                continue
            ox, oy = ORIGIN[c['screen']]
            vp.add_image(self._crop(img, c['sx'], c['sy']), ox, oy)
        if self.layout_image is not None and self.mode.get() == 'Elements':
            # Genuine source tile pixels, centered only as an inspection image.
            # This is NOT a gameplay screenshot or traced screen position.
            img = self.layout_image
            x = SW // 2 - img.width // 2
            y = SH // 2 - img.height // 2
            vp.add_image(img, ORIGIN['Top'][0] + x, ORIGIN['Top'][1] + y)
            cx, cy = self.layout_cell
            vp.rect(x + cx * 8, y + cy * 8, x + cx * 8 + 8, y + cy * 8 + 8, outline=T.ACCENT, width=2)
        if self.sprite_image is not None and self.mode.get() == 'Elements':
            # Sprite-space origin is centered as a resource preview, *not*
            # presented as a traced menu screen position or runtime layer.
            frame_image, left, top = self.sprite_image
            vp.add_image(frame_image, SW // 2 + left, SH // 2 + top)
        if self.mode.get() == 'Scenes' and (self._scene_widgets or self._scene_extras):
            for name, (ox, oy) in ORIGIN.items():
                pixels = screencomposition.sprite_layer(
                    self._scene_widgets + self._scene_extras,name)
                vp.add_image(pixels,ox,oy)
            chosen = self._scene_selected()
            if chosen and self.show_selection.get():
                ox, oy = ORIGIN[chosen.screen]
                x0, y0 = max(0, chosen.image_x), max(0, chosen.image_y)
                x1, y1 = min(SW, chosen.image_x + chosen.image.width), min(SH, chosen.image_y + chosen.image.height)
                if x0 < x1 and y0 < y1:
                    vp.rect(ox+x0, oy+y0, ox+x1, oy+y1, outline=T.ACCENT, width=2)
        if self.mode.get() == 'Scenes' and self.scene_id==3:
            variant = self._variant_options.get(self.scene_variant.get())
            caption = screenextras.captured_deck_caption(variant)
            if caption:
                try:
                    if self._aft_source is not self.app.root_data:
                        self._native_aft_font()
                    if self._aft_caption_font is None:
                        self._aft_caption_font = aft.parse(
                            self.app.root_data.read('font/js8font.aft'))
                    bitmap = self._aft_caption_font.line(
                        caption,bank=0,clip_width=256,line_height=8)
                    vp.add_image(bitmap,*(
                        ORIGIN['Bottom'][0],ORIGIN['Bottom'][1]+184))
                except (ValueError,IndexError,KeyError,OSError):
                    pass
        if self.mode.get() == 'Scenes' and self._scene_text_id() is not None:
            try:
                message = infotext.read_shared_explanation(self.app.root_data,
                                                           self._scene_text_id())
                scene = self._scene_by_id.get(self.scene_id, {})
                swap = (scene.get('display_routing') or {}).get('swap_bit15_at_entry')
                if self.scene_id == 7 and (self._variant_options.get(self.scene_variant.get()) or '').endswith('swapped'):
                    swap = 1
                if swap not in (0, 1):
                    swap = 0  # unknown default is never presented as hardware verified
                lcd = screencomposition.screen_for_engine('sub', swap)
                ox, oy = ORIGIN[lcd]
                native_font = self._native_aft_font()
                for index, line in enumerate(message):
                    if line:
                        # CommonInfo::Create param_15=1 places source 224x16
                        # ALTextDS nodes at x=16, y=128+16*i on the sub LCD.
                        # Preserve the game's original CP932 and blank-| glyph,
                        # and rasterize the real AFT/DSIG cell pixels.
                        pixels = native_font.line(line,bank=0,clip_width=224,line_height=16)
                        vp.add_image(pixels,ox+16,oy+128+16*index)
            except (ValueError,KeyError,IndexError,OSError):
                pass
        for name, (ox, oy) in ORIGIN.items() if not single else ():
            hot = (self.mode.get() != 'Scenes' or self.show_selection.get()) and self.sel and self.cfg.get(self.sel, {}).get('screen') == name
            vp.rect(ox, oy, ox + SW, oy + SH, outline=T.ACCENT if hot else T.MUTED, width=2 if hot else 1)
            vp.text(ox, oy - 2, screen_copy.PLACES[name], anchor='sw', fill=T.MUTED, font=T.MONO_SMALL)
        vp.hud.configure(text=(
            ('Moving backgrounds stand still here.' if any(c.get('animated') for c in self.cfg.values()) else '')
            if self.mode.get() == 'Scenes' else
            f'Panel {self.layout_panel_index.get()} · click a tile to choose it' if self.layout_image is not None else
            f'Frame {self.sprite_frame.get()}' if self.sprite_image is not None else
            'Choose a sprite in the Files tab.' if single else
            'Screen, scroll and order are only for viewing and are not saved.')
            if self.archive or self.mode.get() == 'Scenes' else 'Choose a file on the left.')

    def _select_layer(self, row):
        if row and str(row.get('id', '')).startswith('text:'):
            self._selected_explanation = str(row['id']).split(':', 1)[1]
            self.selected_widget_id = None
            self.refresh_inspector()
            self.view.redraw()
            return
        if row and str(row.get('id', '')).startswith('widget:'):
            identifier = str(row['id']).split(':',1)[1]
            self.selected_widget_id = int(identifier) if identifier.isdigit() else identifier
            self.refresh_inspector()
            self.view.redraw()
            return
        if row and row.get('kind') not in ('group', 'overlay'):
            changed = self.sel != str(row['id'])
            self.sel = str(row['id'])
            if self._library():
                if changed:          # the eye column follows the shown picture
                    self.refresh()   # (re-selects the row; unchanged sel ends the loop)
                return
            self.refresh_inspector()
            self.view.redraw()

    def _background_context(self, row, event):
        from .screen_bg_actions import show_background_menu
        return show_background_menu(self, row, event)

    def _background_view_context(self, event):
        from .screen_bg_actions import show_view_background_menu
        return show_view_background_menu(self, event)

    def _toggle(self, row):
        n = str(row['id'])
        if n in self.cfg:
            self.cfg[n]['visible'] = row['visible']
            if row['visible'] and self.cfg[n]['screen'] == 'Hidden':
                self.cfg[n]['screen'] = scenes.default_screen(n)
            self.view.redraw()

    # ------------------------------------------------------------ inspector
    def refresh_inspector(self):
        ins = self.inspector
        ins.clear()
        if self.mode.get() == 'Scenes':
            if self.scene_id is None:
                return
            self._inspect_scene(ins)
            self._inspect_message(ins)
        elif not self.archive:
            ins.section('Screen')
            ins.text('Choose a file on the left to see it and to change its pictures.')
            return
        else:
            ins.section(names.stem(self.archive))
            if self.layers:
                ins.value('Backgrounds', str(len(self.layers)))
            ins.buttons(('Files…', self._edit_source_assets))
            self._inspect_resource(ins)
        layer = next((l for l in self.layers if l.name == self.sel), None)
        if layer is not None:
            self._inspect_layer(ins, layer)

    def _inspect_scene(self, ins):
        scene = self._scene_by_id.get(self.scene_id, {})
        ins.section(screen_copy.SCENES.get(self.scene_id, 'Screen'))
        if not self.layers:
            ins.text(screen_copy.NO_BACKGROUND)
        ins.text('The game decides where things appear and what opens next. '
                 'Pictures, colours and texts can be changed.')
        if self.scene_id == 3:
            ins.text('The characters on this screen come from the player\'s deck and are not shown here.')
        ins.buttons(('Files…', self._edit_source_assets), ('Help texts…', self._edit_info_text))
        routing = scene.get('display_routing') or {}
        ins.evidence('Screens', 'Direct' if routing.get('swap_bit15_at_entry') in (0, 1) else 'Unknown',
                     routing.get('source', ''))
        ins.evidence('Artwork collection', 'Direct' if scene.get('archive_evidence', '').startswith('direct')
                     else 'Inferred', scene.get('archive_evidence', ''))
        chosen = self._scene_selected()
        if chosen is None:
            return
        spec = chosen.spec
        ins.section(screen_copy.sprite(spec['name']))
        ins.value('Screen', screen_copy.PLACES.get(chosen.screen, chosen.screen))
        ins.value('Position', f'{chosen.origin_x}, {chosen.origin_y}')
        ins.value('File', names.stem(chosen.dtx_path))
        ins.value('Frame', str(chosen.frame))
        if spec.get('destination') in screen_copy.SCENES:
            ins.value('Opens', screen_copy.SCENES[spec['destination']])
        ins.evidence('Position', 'Direct', spec['layout_evidence'] + '; ' + spec['source'])
        ins.evidence('Screen', 'Direct' if spec.get('engine') in ('main', 'sub') else 'Inferred', spec['screen_evidence'])
        ins.buttons(('Edit sprite…', self._edit_selected_widget))

    def _inspect_message(self, ins):
        """The help text shown for the chosen button or rule, with its three lines."""
        message = self._scene_text_id()
        if self.scene_id in (7, 34):
            ins.section('Help texts')
            self._explanation_options = {}
            for key, number in screenvariants.SCENE_TEXT_IDS.get(self.scene_id, ()):
                self._explanation_options[f'{number}: {self._message_title(number)}'] = key
            current = self._selected_explanation or ('rule-0' if self.scene_id == 7 else 'option-24')
            shown = next((text for text, key in self._explanation_options.items() if key == current), None)
            self._explanation_display.set(shown or next(iter(self._explanation_options), ''))
            ins.combo('Text for', self._explanation_display, tuple(self._explanation_options),
                      on_change=self._scene_text_selected)
        elif message is not None:
            ins.section('Help text')
        if message is None or not self.app.root_data:
            return
        try:
            lines = infotext.read_shared_explanation(self.app.root_data, message)
        except (ValueError, IndexError, KeyError, OSError):
            ins.text('This text cannot be read.')
            return
        self._text_vars = [tk.StringVar(value=screen_copy.words(line)) for line in lines]
        for number, var in enumerate(self._text_vars, 1):
            ins.entry(f'Line {number}', var)
        ins.evidence('Text', 'Direct', screenvariants.SCENE_TEXT_SOURCE.get(self.scene_id, ''))
        ins.evidence('Place of the lines', 'Direct', 'CommonInfo::Create 021BCF1C: x 16, y 128 + 16 per line, 224 x 16')
        ins.buttons(('Change text', lambda: self._apply_scene_explanation(message)))

    def _inspect_resource(self, ins):
        if self.sprite_error:
            ins.text(self.sprite_error)
        if self.sprite_info is not None:
            path = self.sprite_info.dtx_path
            ins.section(names.stem(path))
            ins.value('Frame', f'{self.sprite_frame.get()} of 0–{self.sprite_info.frame_count - 1}')
            if self.sprite_image is not None:
                picture = self.sprite_image[0]
                ins.value('Size', f'{picture.width} × {picture.height} pixels')
            ins.buttons(('Edit sprite…', self._edit_shown_sprite))
        if self.selected_resource is None:
            return
        try:
            item = self.app.root_data.archive(self.archive).entries[self.selected_resource]
        except (ValueError, KeyError, IndexError):
            return
        if item.ext == '.ncl':
            from jus_formats import ncl
            ins.section(names.stem(item.name))
            try:
                palette = ncl.parse(item.payload())
            except (ValueError, IndexError):
                ins.text('These colours cannot be read.')
                return
            ins.value('Colours', f'{len(palette.banks)} groups of {palette.bank_size}')
        if self.selected_layout is not None:
            self._inspect_panel(ins, item)

    def _edit_shown_sprite(self):
        try:
            frame = int(self.sprite_frame.get())
        except ValueError:
            frame = 0
        self._open_sprite(self.sprite_info.dtx_path, frame)

    def _inspect_panel(self, ins, item):
        layout = self.selected_layout
        ins.section(names.stem(item.name))
        ins.value('Panels', str(len(layout.panel_maps)))
        try:
            index = int(self.layout_panel_index.get())
            grid = layout.panel_maps[index]
            x, y = self.layout_cell
            value = grid.row(y)[x]
        except (ValueError, IndexError):
            ins.text('Choose a panel in the Frames tab.')
            return
        ins.section(f'Panel {index}')
        ins.value('Size', f'{grid.tiles_w} × {grid.tiles_h} tiles')
        ins.value('Chosen tile', f'Column {x + 1}, row {y + 1}')
        if grid.cell_bytes == 2:
            mirror = next(text for text, number in MIRROR.items() if number == value >> 10 & 3)
            ins.value('Tile', str(value & 0x3FF))
            ins.value('Colours', str(value >> 12))
            ins.value('Mirrored', mirror)
        else:
            ins.value('Tile', str(value))
        ins.evidence('Panels', 'Direct', 'ARM9 020433EC / 02043C7C')
        ins.buttons(('Change tile…', self._edit_layout_cell))

    def _inspect_layer(self, ins, layer):
        from .screen_bg_actions import export_background, import_background
        c = self.cfg[layer.name]
        ins.section(self._layer_title(layer.name))
        self._v = {'screen': tk.StringVar(value=c['screen']), 'sx': tk.StringVar(value=str(c['sx'])),
                   'sy': tk.StringVar(value=str(c['sy']))}
        width, height = layer.map.pixel_size
        ins.value('Size', f'{width} × {height} pixels')
        ins.value('Picture', names.stem(layer.image_path) if layer.image_path else 'None')
        if c.get('native_bg'):
            ins.value('Screen', screen_copy.PLACES.get(c['screen'], c['screen']))
            if c.get('animated'):
                ins.text('This background moves in the game. Its movement cannot be changed here.')
            ins.evidence('Place', 'Direct', f'{c["source"]}; {c["order_evidence"]}')
        else:
            ins.combo('Screen', self._v['screen'], ('Top', 'Bottom', 'Hidden'), on_change=self._apply_cfg, width=10)
            ins.spin('Scroll right', self._v['sx'], 0, 4096, on_change=self._apply_cfg)
            ins.spin('Scroll down', self._v['sy'], 0, 4096, on_change=self._apply_cfg)
        if layer.image_path:
            ins.buttons(('Export PNG…', lambda: export_background(self, layer.atm_path)),
                        ('Import PNG…', lambda: import_background(self, layer.atm_path)))
        if not c.get('native_bg'):
            ins.buttons(('Forward', lambda: self._move(1)), ('Back', lambda: self._move(-1)))

    def _apply_cfg(self):
        if not self.sel:
            return
        c = self.cfg[self.sel]
        if c.get('native_bg'):
            self.app.status.set('The game sets the place of this background.')
            return
        try:
            c['sx'], c['sy'] = int(self._v['sx'].get()), int(self._v['sy'].get())
        except ValueError:
            return
        c['screen'] = self._v['screen'].get()
        c['visible'] = c['screen'] != 'Hidden'
        self.layer_list.set_layers(self._rows())
        self.view.redraw()

    def _move(self, d):
        if self.sel not in self.order:
            return
        if self.cfg.get(self.sel,{}).get('native_bg'):
            self.app.status.set('The game sets the order of these backgrounds.')
            return
        i = self.order.index(self.sel)
        j = max(0, min(len(self.order) - 1, i + d))
        self.order[i], self.order[j] = self.order[j], self.order[i]
        self.refresh()
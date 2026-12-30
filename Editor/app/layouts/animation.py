"""Audited Tk workspace layout extraction: _build_animation (R08)."""
import tkinter as tk
from tkinter import ttk
from app import theme as T
from app.widgets import DopeSheet, Inspector, Viewport
from app.renderers import node_drag

def build_animation(editor, host, k, speeds):
    ws = ttk.PanedWindow(host, orient='vertical')
    upper = ttk.PanedWindow(ws, orient='horizontal')
    ws.add(upper, weight=3)
    editor._upper = upper
    # moves (clips) panel
    clips = T.Panel(upper, 'Animations')
    editor._animation_clips = clips
    upper.add(clips, weight=0)
    tb = ttk.Frame(clips.body)
    tb.pack(fill='x', padx=6, pady=(6, 2))
    editor.almt_combo = ttk.Combobox(tb, state='readonly')
    editor.almt_combo.pack(fill='x')
    editor.almt_combo.bind('<<ComboboxSelected>>', lambda e: editor._switch_almt(editor.almt_combo.get()))
    T.Tooltip(editor.almt_combo, 'Choose the animation set to edit.')
    editor.move_filter = tk.StringVar()
    editor.move_filter.trace_add('write', lambda *_: editor.populate_moves(keep=True))
    fe = ttk.Entry(clips.body, textvariable=editor.move_filter)
    fe.pack(fill='x', padx=6, pady=2)
    T.Tooltip(fe, 'Search by number, button or name.')
    mf, editor.moves_tree = T.tree(clips.body, ('#', 'id', 'len', 'loop', 'control'), (34, 44, 56, 44, 255), height=20)
    editor.moves_tree['displaycolumns'] = ('id', 'len', 'loop', 'control')
    for column, caption in (('id', 'No.'), ('len', 'Length'), ('loop', 'Loop'), ('control', 'Button or name')):
        editor.moves_tree.heading(column, text=caption)
    mf.pack(fill='both', expand=True, padx=(6, 0), pady=2)
    editor.moves_tree.bind('<<TreeviewSelect>>', editor.on_move_select)
    mb = ttk.Frame(clips.body)
    mb.pack(fill='x', padx=6, pady=(2, 6))
    T.tool_button(mb, 'Duplicate', editor.duplicate_move, 'Copy the selected animation (Ctrl+D)')
    T.tool_button(mb, 'Delete', editor.delete_move, 'Delete the selected animation')
    T.tool_button(mb, 'Apply', editor.apply_almt, 'Apply animation changes before saving.')
    # viewport
    vp = T.Panel(upper, 'Preview')
    upper.add(vp, weight=1)
    # Unity-style "Gizmos" dropdown keeps the header uncluttered at any width.
    giz = ttk.Menubutton(vp.header, text='Show ▾', style='Tool.TButton')
    gm = tk.Menu(giz, tearoff=False)
    for text, var in (('Created effects', editor.show_spawns),
                      ('Projectile animations', editor.show_shot_sources),
                      ('Repeated projectile pieces (estimated)', editor.show_shot_repeat_model),
                      ('Effect origin markers', editor.show_effect_marks),
                      ('Following effects', editor.show_effects),
                      ('Collision boxes', editor.show_collision),
                      ('Onion skin', editor.show_onion)):
        gm.add_checkbutton(label=text, variable=var, command=editor.redraw_view)
    gm.add_checkbutton(label='AI attack areas', variable=editor.show_ai_profile,
                       command=editor.ai_overlay_changed)
    gm.add_separator()
    gm.add_checkbutton(label='Movement path', variable=editor.show_motion,
                       command=editor.redraw_view)
    gm.add_checkbutton(label='Move the character along the path', variable=editor.root_motion,
                       command=editor.redraw_view)
    gm.add_checkbutton(label='Face left', variable=editor.facing_left,
                       command=editor._motion_changed)
    gm.add_checkbutton(label='Assume floor at start height', variable=editor.motion_floor,
                       command=editor._motion_changed)
    gm.add_separator()
    gm.add_checkbutton(label='Show only the selected effect',
                       variable=editor.isolate_selected_spawn, command=editor.redraw_view)
    gm.add_checkbutton(label='Show when effects are removed', variable=editor.effect_teardown,
                       command=editor.refresh_animation)
    gm.add_checkbutton(label='Follow parent position only',
                       variable=editor.parent_link_preview, command=editor.redraw_view)
    gm.add_command(label='Draw effects:', state='disabled')
    for v in ('Front', 'Behind'):
        gm.add_radiobutton(label=f'   Effects {v.lower()} character', value=v, variable=editor.effect_layer,
                           command=editor.redraw_view)
    gm.add_separator()
    gm.add_command(label='Following-effect preview:', state='disabled')
    for mode in ('Follow (traced)', 'Target only'):
        gm.add_radiobutton(label='   ' + {'Follow (traced)': 'Follow target (estimated)',
                                           'Target only': 'Show target position'}.get(mode, mode),
                           value=mode, variable=editor.pursuer_motion_preview,
                           command=editor.redraw_view)
    gm.add_command(label='Assume the effect starts at:', state='disabled')
    for seed in ('First target', 'Origin (0,0)'):
        gm.add_radiobutton(label='   ' + {'First target': 'First target position',
                                         'Origin (0,0)': 'Center (0,0)'}.get(seed, seed), value=seed,
                           variable=editor.pursuer_start_seed, command=editor.redraw_view)
    gm.add_command(label='Effect version (chosen during play):', state='disabled')
    for v in ('A', 'B'):
        gm.add_radiobutton(label='   ' + {'A': 'First', 'B': 'Second'}[v], value=v, variable=editor.pursuer_choice, command=editor.redraw_view)
    giz['menu'] = gm
    giz.pack(side='right', padx=4)
    T.Tooltip(giz, 'Show or hide effect previews, hitboxes, and animation guides.')
    cb = ttk.Checkbutton(vp.header, text='Effects', variable=editor.show_spawns, style='Toolbar.TCheckbutton',
                         command=editor.redraw_view)
    cb.pack(side='right', padx=4)
    T.Tooltip(cb, 'Show effects created during the animation.')
    ttk.Button(vp.header, text='Fit', style='Tool.TButton', command=editor.frame_view).pack(side='right', padx=6)
    ai = ttk.Checkbutton(vp.header, text='AI', variable=editor.show_ai_profile, style='Toolbar.TCheckbutton',
                         command=editor.ai_overlay_changed)
    ai.pack(side='right', padx=4)
    T.Tooltip(ai, 'Show the areas the computer player expects this attack to hit.')
    editor.view = Viewport(vp.body, on_draw=editor._draw_animation, zoom=3,
                           on_press=lambda x, y, e: node_drag.press(editor, x, y, e),
                           on_drag=lambda x, y, e: node_drag.drag(editor, x, y, e),
                           on_release=lambda x, y, e: node_drag.release(editor, x, y, e))
    T.Tooltip(editor.view.canvas, 'Drag a hitbox corner to resize it, or drag inside to move it. '
              'Drag the character or an effect handle to change its position on this frame. '
              'Middle-drag or Space+drag to move the view.')
    editor.view.pack(fill='both', expand=True)
    # inspector
    ins = T.Panel(upper, 'Inspector')
    upper.add(ins, weight=0)
    ins.configure(width=int(330 * k))
    editor.inspector = Inspector(ins.body)
    editor.inspector.pack(fill='both', expand=True)
    # timeline dock
    tl = T.Panel(ws, 'Timeline')
    ws.add(tl, weight=2)
    bar = tl.header
    T.separator(bar)
    T.tool_button(bar, '⏮', lambda: editor.set_tick(0), 'First frame (Home)', width=3)
    T.tool_button(bar, '◀|', lambda: editor.jump_key(-1), 'Previous key (Shift+←)', width=3)
    T.tool_button(bar, '◀', lambda: editor.set_tick(editor.tick - 1), 'Previous frame (←)', width=3)
    editor.play_btn = T.tool_button(bar, '▶', editor.toggle_play, 'Play or pause (Space)', width=7)
    T.tool_button(bar, '▶', lambda: editor.set_tick(editor.tick + 1), 'Next frame (→)', width=3)
    T.tool_button(bar, '|▶', lambda: editor.jump_key(1), 'Next key (Shift+→)', width=3)
    T.tool_button(bar, '⏭', lambda: editor.set_tick(editor.move.duration if editor.move else 0), 'Last frame (End)',
                  width=3)
    editor.tick_var = tk.StringVar(value='0')
    sp = ttk.Spinbox(bar, from_=0, to=9999, width=5, textvariable=editor.tick_var, font=T.MONO,
                     command=lambda: editor.set_tick(editor._int(editor.tick_var.get(), editor.tick)))
    sp.pack(side='left', padx=(8, 2))
    sp.bind('<Return>', lambda e: editor.set_tick(editor._int(editor.tick_var.get(), editor.tick)))
    editor.dur_label = ttk.Label(bar, text='/ 0', style='Toolbar.TLabel', font=T.MONO)
    editor.dur_label.pack(side='left')
    ttk.Checkbutton(bar, text='Loop', variable=editor.loop, style='Toolbar.TCheckbutton').pack(side='left', padx=6)
    ttk.Checkbutton(bar, text='Sound', variable=editor.sound_enabled, command=editor._sound_changed,
                    style='Toolbar.TCheckbutton').pack(side='left', padx=4)
    sc = ttk.Combobox(bar, values=speeds, textvariable=editor.speed, width=5, state='readonly')
    sc.pack(side='left')
    T.Tooltip(sc, 'Playback speed. 1× is the speed of the game, 60 frames per second.')
    T.separator(bar)
    T.tool_button(bar, '◆ Key', editor.add_key_at_playhead, 'Add a key for the selected property at the current frame (K)')
    T.tool_button(bar, '− Key', editor.delete_selected_key, 'Remove the selected key (Delete)')
    T.tool_button(bar, '⚑ Event', editor.add_note_event, 'Add an event at the current frame (E)')
    T.tool_button(bar, '＋ Property', editor.add_track, 'Add a property to a part of the animation')
    fit = ttk.Button(bar, text='Fit', style='Tool.TButton', command=editor.fit_timeline)
    fit.pack(side='right', padx=(2, 8))
    T.Tooltip(fit, 'Show the whole animation (Ctrl+wheel zooms, Shift+wheel scrolls)')
    editor._bars = [T.Flow(vp.header), T.Flow(bar)]
    editor.timeline = DopeSheet(tl.body, on_scrub=editor.set_tick, on_select=editor._timeline_select,
                              on_move_key=editor._timeline_move_key, on_context=editor._timeline_context,
                              on_activate=editor._timeline_activate, on_toggle_group=editor._toggle_group)
    editor.timeline.pack(fill='both', expand=True)
    return ws

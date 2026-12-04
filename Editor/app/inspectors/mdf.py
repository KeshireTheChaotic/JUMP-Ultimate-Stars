"""Read-only MDF command inspection and native-linked tilemap preview."""
from __future__ import annotations

import tkinter as tk
from tkinter import ttk, messagebox
from PIL import Image, ImageTk
from jus_formats import mdf, mdfinspect, mdfclock, altm, dsig
from jus_package.tilemap import render

ARCHIVE = 'demo/demo.aar'

def open_inspector(editor):
    root = editor.root_data
    if root is None:
        messagebox.showinfo('Demo inspector', 'Open a data root first.', parent=editor)
        return
    try:
        archive = root.archive(ARCHIVE)
        names = sorted(e.name for e in archive.entries if e.ext == '.mdf')
    except Exception as exc:
        messagebox.showerror('Demo inspector', str(exc), parent=editor)
        return
    if not names:
        messagebox.showinfo('Demo inspector', 'No MDF members found.', parent=editor)
        return
    window = tk.Toplevel(editor)
    window.title('MDF demonstration inspector — read-only')
    window.geometry('1160x740')
    header = ttk.Frame(window)
    header.pack(fill='x', padx=8, pady=6)
    selection = tk.StringVar(value=names[0])
    picker = ttk.Combobox(header, textvariable=selection, values=names, state='readonly', width=40)
    picker.pack(side='left')
    status = tk.StringVar()
    ttk.Label(header, textvariable=status).pack(side='left', padx=10)
    def show_timeline():
        from .mdf_timeline import open_timeline
        try:
            script=mdf.parse(root.read(ARCHIVE+'|'+selection.get()))
            open_timeline(window,script,lambda name:root.read(ARCHIVE+'|'+name))
        except Exception as exc:
            messagebox.showerror('MDF timeline',str(exc),parent=window)
    ttk.Button(header,text='Dual-track timeline',command=show_timeline).pack(side='right')

    ttk.Label(window, text='Dispatch ticks are relative to first interpreter update. Bn+offset marks an unresolved callback barrier.').pack(anchor='w', padx=8)
    panes = ttk.Panedwindow(window, orient='horizontal')
    panes.pack(fill='both', expand=True, padx=8, pady=8)
    left = ttk.Frame(panes)
    right = ttk.Frame(panes)
    panes.add(left, weight=3)
    panes.add(right, weight=2)
    columns = ('track', 'index', 'tick', 'opcode', 'meaning')
    table = ttk.Treeview(left, columns=columns, show='headings', selectmode='browse')
    for key, title, width in zip(columns, ('Track','Command','Dispatch tick','Opcode','Meaning'), (50,75,90,60,210)):
        table.heading(key, text=title)
        table.column(key, width=width, stretch=key=='meaning')
    scroll = ttk.Scrollbar(left, orient='vertical', command=table.yview)
    table.configure(yscrollcommand=scroll.set)
    table.pack(side='left', fill='both', expand=True)
    scroll.pack(side='right', fill='y')
    details = tk.Text(right, height=16, wrap='word', state='disabled')
    details.pack(fill='x')
    preview = ttk.Label(right, text='Select a tilemap load command for resource preview.', anchor='center')
    preview.pack(fill='both', expand=True)
    preview.image = None
    from jus_package.mdfvisual import AnimationPreview
    reader=lambda name:root.read(ARCHIVE+'|'+name)
    animation_preview=AnimationPreview(reader)
    animations={}
    anim_tick=tk.IntVar(value=0)
    anim_label=tk.StringVar(value='')
    anim_controls=ttk.Frame(right)
    anim_controls.pack(fill='x',padx=4,pady=4)
    ttk.Label(anim_controls,textvariable=anim_label).pack(side='top')
    active_animation=None

    def draw_animation(value=None):
        if active_animation is None:return
        t=max(0,min(active_animation.duration,int(float(value)) if value is not None else anim_tick.get()))
        try:
            im,x,y,frame=animation_preview.frame(active_animation,t)
            im.thumbnail((460,350),Image.Resampling.NEAREST)
            preview.image=ImageTk.PhotoImage(im,master=window)
            preview.configure(image=preview.image,text='')
            anim_label.set(f'Authored tick {t}/{active_animation.duration} | BoundsIndex {frame} | source origin {x}, {y}')
        except Exception as exc:
            preview.configure(image='',text=f'Animation preview unavailable: {exc}')

    anim_scale=ttk.Scale(anim_controls,from_=0,to=1,variable=anim_tick,command=draw_animation,state='disabled')
    anim_scale.pack(fill='x')
    events = {}
    clocks = {}
    def show_text(s):
        details.configure(state='normal')
        details.delete('1.0','end')
        details.insert('1.0',s)
        details.configure(state='disabled')
    def load(_=None):
        nonlocal active_animation
        active_animation=None
        animations.clear()
        anim_label.set('')
        anim_scale.configure(state='disabled')
        table.delete(*table.get_children())
        events.clear()
        clocks.clear()
        preview.configure(image='', text='Select a tilemap load command.')
        preview.image = None
        try:
            script=mdf.parse(root.read(ARCHIVE+'|'+selection.get()))
            animations.update({f'{a.track}:{a.index}':a for a in mdfinspect.animation_events(script,reader)})
            clocks.update({f'{t.track}:{t.index}':t for t in mdfclock.schedule(script)})
            for ev in mdfinspect.events(script):
                key=f'{ev.track}:{ev.index}'
                events[key]=ev
                table.insert('', 'end', iid=key, values=(ev.track,ev.index,clocks[key].label,
                    f'{ev.command.opcode:02X}',mdf.OPCODE_NAMES.get(ev.command.opcode,'unknown')))
            missing=mdfinspect.validate_links(script,(e.name for e in archive.entries))
            status.set(f'{len(script.tracks)} tracks | {len(events)} commands | {len(missing)} missing links')
            show_text(f'{selection.get()}\n{len(script.texture_names)} textures; {len(script.references)} trailer references\nSelect an instruction.')
        except Exception as exc:
            status.set('Decode failed')
            show_text(str(exc))
    def select(_=None):
        nonlocal active_animation
        keys=table.selection()
        if not keys or keys[0] not in events:return
        ev=events[keys[0]]
        c=ev.command
        clock=clocks[keys[0]]
        lines=[f'Track {ev.track}, instruction {ev.index}', f'Opcode 0x{c.opcode:02X}: {mdf.OPCODE_NAMES.get(c.opcode,"unknown")}',
               f'Dispatch tick: {clock.label}', f'Next dispatch gap: {clock.timing.delay} ({clock.timing.reason})',f'Wait cursor: {ev.wait_cursor}',f'Blocking: {ev.blocking}',f'Resource: {ev.resource}',f'Texture: {ev.texture}',
               '', 'Operands:']
        lines.extend(f'{k}: {v.hex(" ") if isinstance(v,bytes) else v}' for k,v in c.operands().items())
        lines.extend(['','Raw: '+c.build().hex(' ')])
        active_animation=None
        anim_scale.configure(state='disabled')
        anim_label.set('')
        preview.configure(image='',text='No source image for this command.')
        preview.image=None
        if ev.resource and ev.texture:
            try:
                im,warnings=render(altm.parse(root.read(ARCHIVE+'|'+ev.resource)),dsig.parse(root.read(ARCHIVE+'|'+ev.texture)))
                im.thumbnail((460,350),Image.Resampling.NEAREST)
                preview.image=ImageTk.PhotoImage(im,master=window)
                preview.configure(image=preview.image,text='')
                if warnings:lines.extend(['','Renderer warnings:']+warnings)
            except Exception as exc:
                preview.configure(text=f'Preview unavailable: {exc}')
        if keys[0] in animations:
            active_animation=animations[keys[0]]
            anim_tick.set(0)
            anim_scale.configure(to=max(1,active_animation.duration),state='normal')
            lines.extend(['','Authored animation:',
                          f'{active_animation.resource} / {active_animation.animation}',
                          f'Move {active_animation.move_id:#08x} | {active_animation.duration} frames at {active_animation.fps} FPS',
                          'Slider samples authored ALMT ticks, not native dispatch time.'])
            draw_animation(0)
        show_text('\n'.join(lines))
    picker.bind('<<ComboboxSelected>>',load)
    table.bind('<<TreeviewSelect>>',select)
    load()
    return window


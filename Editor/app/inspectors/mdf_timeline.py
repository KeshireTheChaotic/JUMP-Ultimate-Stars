"""Read-only synchronized MDF dispatch timeline.

This displays command/resource state, not a reconstructed framebuffer.
An unresolved animation callback is an explicit barrier on its own track.
"""
import tkinter as tk
from tkinter import ttk
from jus_formats import mdf, mdfclock, mdfinspect, mdfplacement

def open_timeline(parent, script, read_member):
    win=tk.Toplevel(parent)
    win.title('MDF dual-track dispatch timeline')
    win.geometry('1050x590')
    schedule=tuple(mdfclock.schedule(script))
    known=sorted({e.frame for e in schedule if e.frame is not None}) or [0]
    event_list=tuple(mdfinspect.events(script))
    events={(e.track,e.index):e for e in event_list}
    waits={(e.track,e.index):e for e in mdfinspect.animation_waits(script,read_member)}
    tick=tk.IntVar(value=0)
    info=tk.StringVar()
    header=ttk.Frame(win);header.pack(fill='x',padx=8,pady=8)
    ttk.Label(header,textvariable=info).pack(side='left')
    ttk.Label(win,text='Dispatch snapshots, not rendered game frames. A callback barrier stops absolute scheduling on that track.').pack(anchor='w',padx=8)
    controls=ttk.Frame(win);controls.pack(fill='x',padx=8,pady=4)
    panes=ttk.Panedwindow(win,orient='horizontal');panes.pack(fill='both',expand=True,padx=8,pady=8)
    views=[]
    for ti in range(len(script.tracks)):
        pane=ttk.Frame(panes);panes.add(pane,weight=1)
        summary=tk.StringVar()
        ttk.Label(pane,textvariable=summary).pack(anchor='w')
        text=tk.Text(pane,wrap='word',state='disabled',width=55)
        text.pack(fill='both',expand=True)
        views.append((summary,text))
    def draw(value=None):
        n=int(float(value)) if value is not None else tick.get()
        n=max(0,min(known[-1],n))
        tick.set(n);info.set(f'Interpreter tick {n} / {known[-1]} (last known dispatch)')
        placements=tuple(mdfplacement.placements(script,n,schedule,event_list))
        for cur,(summary,text) in zip(mdfclock.cursors(script,n,schedule),views):
            # Track resource loads/removals only; visibility/interpolation
            # is not inferred from the presence of a loaded resource.
            slots={}
            for e in cur.commands:
                event=events[e.track,e.index];c=event.command
                if c.opcode==0:
                    slots[c.payload[0]]=event.resource
                elif c.opcode==3:
                    slots.pop(c.payload[0],None)
            suffix=' | callback barrier' if cur.barrier is not None else ''
            summary.set(f'Track {cur.track} | last command {cur.last_index}{suffix}')
            lines=['Loaded slots (not visibility):']+[f'  {i:02}: {name}' for i,name in sorted(slots.items())]
            lines+=['','Authored position / target (not framebuffer placement):']
            for v in placements[cur.track].slots:
                lines.append(f'  {v.slot:02}: position={v.position} target={v.target} layer={v.layer} scale target={v.scale_target} initial={v.scale_initial}')
                if v.position_fixed is not None:
                    lines.append(f'      projected XY=({v.position_fixed[0]/4096:.3f}, {v.position_fixed[1]/4096:.3f}) | {v.interpolation_reason}')
                if v.scale_percent is not None:
                    lines.append(f'      projected scale={v.scale_percent}% | stored={v.scale_stored}%')
                if v.extent:
                    lines.append(f'      extent={v.extent} origin argument={v.origin_argument} priority={v.priority}')
            lines+=['','Recent dispatches:']
            for e in cur.commands[-10:]:
                c=events[e.track,e.index].command
                lines.append(f'  {e.frame:5} #{e.index:3}  {mdf.OPCODE_NAMES.get(c.opcode,"unknown")}')
            if cur.barrier is not None:
                w=waits.get((cur.track,cur.barrier))
                lines+=['','Absolute scheduling stops at the callback.']
                if w:lines.append(f'{w.resource}: move {w.move_id:#08x}, authored duration {w.duration} frames at {w.fps} fps.')
            text.configure(state='normal');text.delete('1.0','end');text.insert('1.0','\n'.join(lines));text.configure(state='disabled')
    def step(direction):
        from bisect import bisect_left,bisect_right
        i=bisect_left(known,tick.get())-1 if direction<0 else bisect_right(known,tick.get())
        draw(known[max(0,min(len(known)-1,i))])
    ttk.Button(controls,text='Previous dispatch',command=lambda:step(-1)).pack(side='left')
    ttk.Button(controls,text='Next dispatch',command=lambda:step(1)).pack(side='right')
    scale=ttk.Scale(controls,from_=0,to=max(1,known[-1]),variable=tick,command=draw)
    scale.pack(side='left',fill='x',expand=True,padx=8)
    draw()
    return win


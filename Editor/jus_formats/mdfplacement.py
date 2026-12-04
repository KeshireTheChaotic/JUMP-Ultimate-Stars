"""Read-only authored placement projection for MDF inspection.

Source-derived numeric interpolation only when the initial state and update window are known. No guessed hardware scroll/affine transforms.
Source: ov02 0215818C (background extent and origin arguments);
0215898C (position); 02158BC4 and 02158D38 (target);
0215906C (remove); 02159DB4 (scale percentage).
"""
from dataclasses import dataclass, replace
from . import mdfclock, mdfinspect, mdftransform

@dataclass(frozen=True)
class Placement:
    slot: int
    resource: str
    texture: str | None
    layer: int | None
    priority: int | None
    extent: tuple[int,int] | None
    origin_argument: tuple[int,int] | None
    position: tuple[int,int] | None = None
    target: tuple[int,int] | None = None
    settled_at: int | None = None
    scale_target: int | None = None
    position_fixed: tuple[int,int] | None = None
    motion_start: tuple[int,int] | None = None
    motion_tick: int | None = None
    motion_duration: int | None = None
    motion_blocking: bool = False
    interpolation_reason: str = 'no explicit coordinate'
    scale_initial: int | None = None
    scale_percent: int | None = None
    scale_stored: int | None = None
    scale_motion: tuple[int,int,int,bool] | None = None  # start, tick, duration, blocking

@dataclass(frozen=True)
class TrackPlacement:
    track: int
    slots: tuple[Placement,...]
    barrier: int | None

def placements(script,tick,scheduled=None,events=None):
    """Dispatch-derived positions/targets, not a claim of visibility.
    Sample numeric transitions only when their dispatch state is known.
    """
    scheduled=tuple(mdfclock.schedule(script)) if scheduled is None else tuple(scheduled)
    lookup={(e.track,e.index):e for e in (mdfinspect.events(script) if events is None else events)}
    for cur in mdfclock.cursors(script,tick,scheduled):
        slots={}
        def settle(now):
            # State before dispatch at tick now, after all earlier updates.
            for k,v in list(slots.items()):
                if v.settled_at is not None and v.settled_at<=now:
                    slots[k]=replace(v,position=v.target,position_fixed=tuple(x<<12 for x in v.target),
                                     target=None,settled_at=None,motion_start=None,motion_tick=None,
                                     motion_duration=None,interpolation_reason='completed transition')
                    v=slots[k]
                if v.scale_motion is not None:
                    start,at,n,blocking=v.scale_motion
                    if at+max(0,n-(0 if blocking else 1))<=now:
                        slots[k]=replace(slots[k],scale_percent=v.scale_target,
                                         scale_stored=v.scale_target if blocking else v.scale_stored,
                                         scale_motion=None)
        for e in cur.commands:
            settle(e.frame)
            ev=lookup[e.track,e.index];c=ev.command;f=c.operands()
            k=f.get('slot')
            if c.opcode==0 and ev.resource and k is not None:
                extent=(f['width_raw'],f['height_raw']) if ev.texture else None
                origin=(extent[0]>>1,(extent[1]>>1)+f['origin_y_offset']) if extent else None
                slots[k]=Placement(k,ev.resource,ev.texture,f.get('layer_index'),f.get('priority_raw'),extent,origin)
            elif c.opcode==3:
                slots.pop(k,None)
            elif k in slots and c.opcode==1:
                # The explicit position command writes both coordinates.
                # If a prior transition may still update this slot, do not
                # assert a stable coordinate.
                v=slots[k]
                pos=(f['x'],f['y']) if v.target is None else None
                # 0215898C resets a BG to 100%, then pre-applies the
                # next opcode-4 target if present (even before dispatch).
                scale=v.scale_initial
                if k<4:
                    scale=100
                    commands=script.tracks[e.track].commands
                    if e.index+1<len(commands) and commands[e.index+1].opcode==4:
                        scale=commands[e.index+1].operands().get('word_08')
                slots[k]=replace(v,position=pos,position_fixed=tuple(x<<12 for x in pos) if pos else None,
                                 scale_initial=scale,
                                 scale_percent=scale if k<4 and v.scale_motion is None else None,
                                 scale_stored=scale if k<4 and v.scale_motion is None else None,
                                 scale_motion=None,
                                 interpolation_reason='explicit position' if pos else 'overlapping position write',
                                 settled_at=v.settled_at if pos else None,
                                 motion_start=None,motion_tick=None,motion_duration=None)
            elif k in slots and c.opcode==2:
                n=f['duration_raw'];v=slots[k]
                # 02158BC4: async motion copies canonical position; blocking
                # motion updates canonical position directly. Both consume a
                # step on the dispatch tick (async at end of tick).
                known=n>0 and v.target is None and v.position_fixed is not None and not f['flags']&1
                end=e.frame+n if known else None
                slots[k]=replace(v,position=None,position_fixed=None,target=(f['x'],f['y']),settled_at=end,
                                 motion_start=v.position_fixed if known else None,
                                 motion_tick=e.frame if known else None,motion_duration=n if known else None,
                                 motion_blocking=bool(f['flags']&2),
                                 interpolation_reason='source-derived motion' if known else 'unresolved initial/overlapping motion')
            elif k in slots and c.opcode==4:
                v=slots[k];n=f['word_06'];target=f['word_08'];blocking=bool(f['flags']&1)
                if v.scale_motion is not None or v.scale_stored is None or n<0 or (not blocking and n<2):
                    slots[k]=replace(v,scale_target=target,scale_percent=None,scale_stored=None,scale_motion=None)
                else:
                    start=v.scale_stored
                    first=mdftransform.scale_after(start,target,n,1)
                    slots[k]=replace(v,scale_target=target,scale_percent=first,scale_stored=first,
                                     scale_motion=(start,e.frame,n,blocking) if n>1 else None)
        # Cap at the last known active interpreter tick. Finished tracks
        # no longer update asynchronous transforms (02157988).
        local=tuple(e for e in scheduled if e.track==cur.track)
        limit=tick
        if cur.barrier is not None:
            limit=min(limit,cur.commands[-1].frame)
        elif local and local[-1].frame is not None and local[-1].timing.delay is not None:
            end=local[-1].frame+max(0,local[-1].timing.delay-1)
            limit=min(limit,end)
        settle(limit)
        for k,v in list(slots.items()):
            if v.motion_start is not None and v.motion_tick is not None:
                updates=min(v.motion_duration,max(0,limit-v.motion_tick+1))
                result=mdftransform.position_after(mdftransform.Position(*v.motion_start),v.target,v.motion_duration,updates)
                v=replace(v,position_fixed=(result.x,result.y))
            if v.scale_motion is not None:
                start,at,n,blocking=v.scale_motion
                updates=min(n,max(0,limit-at+1+(0 if blocking else 1)))
                value=mdftransform.scale_after(start,v.scale_target,n,updates)
                v=replace(v,scale_percent=value,scale_stored=value if blocking else v.scale_stored)
            slots[k]=v
        yield TrackPlacement(cur.track,tuple(slots[k] for k in sorted(slots)),cur.barrier)

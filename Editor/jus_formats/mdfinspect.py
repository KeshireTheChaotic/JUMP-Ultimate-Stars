"""MDF structural inspection: resource links and authored wait totals.

No game execution, simulated frame interpolation, or proprietary callbacks.
A wait-only cursor is NOT an absolute native timeline.
"""
from dataclasses import dataclass
from . import mdf

@dataclass(frozen=True)
class Event:
    track: int
    index: int
    wait_cursor: int
    command: mdf.Command
    resource: str | None
    texture: str | None
    blocking: str

def _path(name):
    return 'demo/'+name

def events(script):
    for ti,track in enumerate(script.tracks):
        cursor=0
        for i,c in enumerate(track.commands):
            p=c.payload
            fields=c.operands()
            resource=texture=None
            blocking='not established'
            if c.opcode==0 and c.resource_name:
                resource=_path(c.resource_name)
                if 'texture_index' in fields:
                    ix=fields['texture_index']
                    if not 0<=ix<len(script.texture_names):
                        raise ValueError(f'track {ti} command {i}: texture index out of range')
                    texture=_path(script.texture_names[ix].decode('ascii','surrogateescape'))
            if c.opcode==6 and 'frames' in fields:
                blocking='explicit wait'
            elif c.opcode==2 and 'flags' in fields:
                blocking='position callback' if fields['flags']&2 else 'async transition'
            elif c.opcode==4 and 'flags' in fields:
                blocking='parameter callback' if fields['flags']&1 else 'async transition'
            elif c.opcode==5 and 'blocking' in fields:
                blocking='effect callback' if fields['blocking'] else 'async effect'
            elif c.opcode==10 and 'flags' in fields:
                blocking='animation completion callback' if fields['flags']&1 else 'nonblocking'
            elif c.opcode in (3,12,13,15):
                blocking='nonblocking'
            yield Event(ti,i,cursor,c,resource,texture,blocking)
            if c.opcode==6 and 'frames' in fields:
                cursor+=fields['frames']

def validate_links(script, member_names):
    names=set(member_names)
    missing=[]
    for e in events(script):
        for name in (e.resource,e.texture):
            if name and name not in names:missing.append((e.track,e.index,name))
    for r in script.references:
        name=_path(r.name)
        if name not in names:missing.append((-1,-1,name))
    for raw in script.texture_names:
        name=_path(raw.decode('ascii','surrogateescape'))
        if name not in names:missing.append((-1,-1,name))
    return missing


@dataclass(frozen=True)
class AnimationEvent:
    track: int
    index: int
    slot: int
    resource: str
    animation: str
    move_id: int
    duration: int
    fps: int
    flags: int
    blocking: bool
    bounds_keys: tuple[tuple[int, int], ...]

    def bounds_at(self, authored_tick):
        """Inspect authored ALMT key time; not a native runtime clock."""
        if not 0 <= authored_tick <= self.duration:
            raise ValueError('authored tick outside move')
        values=[value for tick,value in self.bounds_keys if tick<=authored_tick]
        if not values:raise ValueError('no authored BoundsIndex at tick')
        return values[-1]


def animation_events(script, read_member):
    """Resolve all load and variant commands to actual ALMT move records.
    Source: ov02 0215818C and 02159854 (base ID + byte offset).
    No animation runtime or graphics dependencies.
    """
    from . import alar, almt
    cache={}
    for ti,track in enumerate(script.tracks):
        slots={}
        for i,c in enumerate(track.commands):
            fields=c.operands()
            if c.opcode==3 and 'slot' in fields:
                slots.pop(fields['slot'],None)
            if c.opcode==0 and 'animation_base' in fields and c.resource_name:
                slot=fields['slot']
                name=c.resource_name; base=fields['animation_base']
                slots[slot]=(name,base)
                variant=fields['animation_offset']; blocking=False
            elif c.opcode==10 and 'variant' in fields:
                slot=fields['slot']; name,base=slots[slot]
                variant=fields['variant'];blocking=bool(fields['flags']&1)
            else:continue
            path=_path(name)
            move_id=base+variant
            if path not in cache:
                a=alar.open_nested(read_member(path))
                cache[path]=[(e.name,m) for e in a.entries if e.ext=='.amt'
                             for m in almt.parse(e.payload()).moves]
            matches=[(n,m) for n,m in cache[path] if m.id==move_id]
            if len(matches)!=1:
                raise ValueError(f'{path}: expected one move {move_id:#x}, got {len(matches)}')
            n,m=matches[0]
            tracks=[node.track('BoundsIndex') for node in m.nodes if node is not None
                    and node.track('BoundsIndex') is not None]
            if len(tracks)!=1:raise ValueError(f'{path}: expected one BoundsIndex track')
            t=tracks[0]
            if t.opaque:raise ValueError(f'{path}: opaque BoundsIndex')
            keys=tuple((k.tick,int(k.value)) for k in t.keys) if t.keyed else ((0,int(t.value)),)
            yield AnimationEvent(ti,i,slot,path,n,move_id,m.duration,m.fps,m.flags,blocking,keys)


@dataclass(frozen=True)
class AnimationWait:
    track: int
    index: int
    resource: str
    move_id: int
    duration: int
    fps: int
    flags: int


def animation_waits(script, read_member):
    """Resolve blockers without substituting authored duration for runtime timing."""
    for e in animation_events(script,read_member):
        if e.blocking:
            yield AnimationWait(e.track,e.index,e.resource,e.move_id,e.duration,e.fps,e.flags)

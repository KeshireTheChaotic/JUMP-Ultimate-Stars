"""MDF dispatch timing, relative to first interpreter tick (not scene creation).

Source: ov02 02157988/02157A84/02157A94. Nonblocking commands
chain in one tick; callback completion advances the pointer but the next
command starts on the following tick. Unknown callback durations stay
symbolic. This is a schedule inspector, not an emulator or game player.
"""
from dataclasses import dataclass
from struct import unpack_from
from . import mdf

@dataclass(frozen=True)
class Timing:
    delay: int | None
    reason: str

def timing(command):
    c=command
    p=c.payload
    if c.size not in mdf.OBSERVED_SIZES.get(c.opcode,()):
        return Timing(None,'untraced command/size')
    op=c.opcode
    if op in (0,3,12,13,15):
        return Timing(0,'immediate')
    if op==1:
        return Timing(None,'chained position command') if p[1]&1 else Timing(0,'immediate')
    if op==2:
        if not p[1]&2:return Timing(0,'async position')
        n=unpack_from('<h',p,6)[0]
        # 02158BC4 calls 02158D38 immediately; 02158E64 decrements once.
        return Timing(n,'position callback') if n>=2 else Timing(None,'unverified short position duration')
    if op==4:
        if not p[1]&1:return Timing(0,'async parameter')
        n=unpack_from('<h',p,2)[0]
        # 021591B8 / 02159DB4: first decrement is in dispatch; only positive
        # remaining counts install 021592EC. Zero is seen in original corpus.
        return Timing(n if n>1 else 0,'parameter callback' if n>1 else 'no callback') if n>=0 else Timing(None,'negative parameter duration')
    if op==5:
        if not p[3]&32:return Timing(0,'async effect')
        if p[2]>=7:
            # 02159358 installs callback without decrement; 021594C4
            # decrements the signed counter on subsequent ticks.
            n=unpack_from('<h',p)[0]
            return Timing(n+1,'shake callback') if n>0 else Timing(None,'unverified shake duration')
        # 02073E90 initializes the counter; 0207387C advances by four
        # until counter >> shift reaches 16, then returns done NEXT call.
        # In the absence of an outstanding async effect the next dispatch
        # is another tick later. schedule() accounts for overlapping updates.
        shift=p[0]
        return Timing((4<<shift)+2,'screen fade callback') if shift<=11 else Timing(None,'unverified fade shift')
    if op==6:
        n=unpack_from('<h',p)[0]
        # 021595B0 initializes n-1; 021595E0 decrements until zero.
        return Timing(n,'explicit wait') if n>=2 else Timing(None,'unverified short wait')
    if op==10:
        return Timing(None,'animation completion requires animation state') if p[2]&1 else Timing(0,'immediate')
    return Timing(None,'untraced opcode')

@dataclass(frozen=True)
class Scheduled:
    track: int
    index: int
    epoch: int
    offset: int
    timing: Timing

    @property
    def frame(self):
        return self.offset if self.epoch==0 else None

    @property
    def label(self):
        return str(self.offset) if not self.epoch else f'B{self.epoch}+{self.offset}'

def schedule(script):
    """Track-local interpreter dispatch clock. Known callback counters are
    advanced in native order; unknown callbacks introduce symbolic epochs.
    No original runtime code or graphics state is required.

    Delay on Scheduled.timing is the actual local dispatch gap when known.
    Unknown animation completion preserves the barrier, including any
    outstanding asynchronous effect state whose progress is no longer known.
    """
    for ti,t in enumerate(script.tracks):
        epoch=offset=0
        fade_counter=0
        fade_done=True
        fade_shift=0
        fade_async=False
        shake_remaining=0
        shake_async=False
        uncertain=False

        def fade_step():
            nonlocal fade_counter,fade_done
            if fade_done:return True
            fade_counter+=4
            if (fade_counter >> fade_shift)>=16:fade_done=True
            return False

        def shake_step():
            nonlocal shake_remaining
            shake_remaining-=1
            return shake_remaining<=0

        def async_step():
            nonlocal fade_async,shake_async
            if fade_async and fade_step():fade_async=False
            if shake_async and shake_step():shake_async=False

        for i,c in enumerate(t.commands):
            rule=timing(c)
            p=c.payload
            # Effect dispatch initializes shared per-track effect state.
            # Prior asynchronous flag survives (02159358, 02157988).
            if c.opcode==5 and c.size in mdf.OBSERVED_SIZES[5]:
                if p[2]<7:
                    fade_counter=0;fade_done=False;fade_shift=p[0]
                    if not p[3]&32:fade_async=True
                    if fade_shift>11:uncertain=True
                else:
                    shake_remaining=unpack_from('<h',p)[0]
                    if not p[3]&32:shake_async=True
            delay=rule.delay
            if delay is not None and delay>0 and c.opcode==5 and p[3]&32:
                if uncertain:
                    delay=None
                    rule=Timing(None,'prior callback obscures shared effect state')
                else:
                    # Initial dispatch tick runs async updates only. The
                    # blocking callback begins next tick. Subsequent ticks
                    # run callback then async updates, including completion.
                    async_step()
                    count=1
                    while True:
                        done=fade_step() if p[2]<7 else shake_step()
                        async_step()
                        count+=1
                        if done:break
                        if count>65538:raise ValueError('effect clock did not terminate')
                    delay=count
                    rule=Timing(delay,rule.reason)
            elif delay is not None and delay>0:
                for _ in range(delay):async_step()
            yield Scheduled(ti,i,epoch,offset,rule)
            if delay is None:
                epoch+=1
                offset=0
                # Elapsed ticks during unknown callback are not established.
                uncertain=fade_async or shake_async
                # A future independently initialized effect can be analyzed
                # only if the other flag state has remained determinate.
            else:offset+=delay

def known_events(script):
    """Merge exact prefix events by tick, then native track order."""
    return sorted((e for e in schedule(script) if e.frame is not None),
                  key=lambda e:(e.frame,e.track,e.index))


@dataclass(frozen=True)
class TrackCursor:
    track: int
    last_index: int | None
    barrier: int | None
    commands: tuple[Scheduled, ...]

def cursors(script, tick, scheduled=None):
    """Read-only two-track dispatch snapshot. A barrier means later state
    cannot be located on the same absolute timeline. No visual prediction.
    """
    if tick<0:raise ValueError('tick must be nonnegative')
    seq=tuple(schedule(script)) if scheduled is None else tuple(scheduled)
    for ti in range(len(script.tracks)):
        reached=tuple(e for e in seq if e.track==ti and e.frame is not None and e.frame<=tick)
        barrier=next((e.index for e in reached if e.timing.delay is None),None)
        yield TrackCursor(ti,reached[-1].index if reached else None,barrier,reached)

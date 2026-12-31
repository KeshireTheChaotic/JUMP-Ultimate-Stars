"""Plain words for projectiles (chr/shot records).

The first byte of a record selects one of 26 constructors (ov06 0x02172864) and
updates (0x0217278C). Every setting below is one that the behaviour really reads:
0x0216ACC8 (start), 0x0216AF04 (time and end), 0x0216E5A0 (what follows the end),
0x0216F100 / 0x0216F398 (flying), 0x0216DF50 / 0x0216E1C0 (ground), 0x02170044
(patrol), 0x0216B2C8 (attached), 0x0216EF7C (appears at an opponent), 0x0216FB10
(own events), 0x0216D88C / 0x0216DA3C / 0x0216DD38 / 0x0216DC70 (homing),
0x0216D1CC (boomerang), 0x02170500 / 0x0217061C (steered), 0x0216B514 and its
updates (rows of pieces), 0x02170900 (spray).
"""
from __future__ import annotations

from jus_formats import chrbin

BEHAVIOURS = {
    0x00: 'Flies in one direction', 0x01: 'Row of repeated pieces', 0x02: 'Row with a fixed number of pieces',
    0x03: 'Row of repeated pieces (2)', 0x04: 'Row of repeated pieces (3)',
    0x05: 'Snake steered with the D-pad', 0x06: 'Homes in on the nearest opponent',
    0x07: 'Runs along the ground', 0x08: 'Goes back and forth around its start',
    0x09: 'Attached to a character', 0x0A: 'Homes in, own picture for each direction',
    0x0B: 'Appears at the nearest opponent, can wait first', 0x0C: 'Flies out in a curve and comes back',
    0x0D: 'Separate object with its own events', 0x0E: 'Runs along the ground with a trail',
    0x0F: 'Appears at every opponent and flies', 0x10: 'Homes in, the picture turns along',
    0x11: 'Steered with the D-pad', 0x12: 'Homes in, then flies back to its start',
    0x13: 'Moved left and right with the D-pad', 0x14: 'Flies out in a wide curve and comes back',
    0x15: 'Flies in one direction, the picture turns along',
    0x16: 'Flies, creates another projectile on each player it hits',
    0x17: 'Row of two alternating pieces', 0x18: 'Spray of short-lived pieces', 0x19: 'Trail that stays where it is laid',
}

_FLYING = (0x00, 0x0B, 0x0F, 0x15, 0x16)
_CURVED = (0x0C, 0x14)
_ROWS = (0x01, 0x02, 0x03, 0x04, 0x05, 0x0E, 0x17, 0x19)
#: One object that runs the shared end 0x0216E5A0; the rows and the spray do not.
_SINGLE = tuple(h for h in range(26) if h not in (*_ROWS, 0x18))
_NO_DIRECTION = (0x09, 0x0D)
#: Time is not counted (shot +0x26 bit 2): these last until the attack removes them.
_UNTIMED = (0x01, 0x03, 0x04, 0x0C, 0x0D, 0x11, 0x13, 0x14, 0x17, 0x19)

SHADOW, SHIFT_X, SHIFT_Y, SOUND = 0x0002, 0x4000, 0x80000, 0x10000
AFTER_END, AFTER_HIT, AFTER_BLOCK, AFTER_LANDING = 0x0040, 0x0080, 0x40000, 0x100000
HIT_ANIMATION, STAGE_ANIMATIONS, END_ANIMATION = 0x0100, 0x0020, 0x0001
#: option bit -> (wording, behaviours that read it)
OPTIONS = (
    (0x0004, 'Falls', _FLYING),
    (0x0800, 'Bounces off walls once', (*_FLYING, 0x07)),
    (0x1000, 'Ends at a wall', (*_FLYING, 0x07)),
    (0x1000, 'Pieces end at the stage', _ROWS),
    (0x0008, 'Stops at floor edges', (0x07,)),
    (0x0400, 'Starts on the floor its owner stands on', (0x07, 0x0D)),
    (0x8000, 'Starts on the floor below', (0x07,)),
    (0x0200, 'Moves along with its owner', _FLYING),
    (0x0200, 'Moves along with its target', (0x09,)),
    (0x0200, 'Keeps its distance on a conveyor belt', (0x0D,)),
    (0x200000, 'Moves along with its owner', (0x0D,)),
    (0x0010, 'Always faces the same way', tuple(h for h in _SINGLE if h != 0x0A)),
    (0x20000, 'Ends when its owner is gone or hit', (*_FLYING, 0x07)),
    (0x400000, 'Ends when it lets go of what it holds', _FLYING),
    (0x2000, 'Shrinks away at the end', _SINGLE),
    (END_ANIMATION, 'Plays the ending animation', _SINGLE),
    (STAGE_ANIMATIONS, 'Has its own endings at walls and on the floor', _FLYING),
    (HIT_ANIMATION, 'Changes its animation when it hits', (*_FLYING, *_CURVED, 0x0E)),
    (SHADOW, 'Has a shadow', (*_FLYING, 0x07)),
    (SHIFT_X, 'Starts at a random place sideways', range(26)),
    (SHIFT_Y, 'Starts at a random height', range(26)),
    (SOUND, 'Plays a sound', range(26)),
    (AFTER_END, 'Fires another one when it ends', _SINGLE),
    (AFTER_HIT, 'Ends when it hits and fires another one', (0x07,)),
    (AFTER_HIT, 'Fires another one when it ends after a hit', tuple(h for h in _SINGLE if h != 0x07)),
    (AFTER_BLOCK, 'Fires another one when it ends after a block', _SINGLE),
    (AFTER_LANDING, 'Fires another one when it ends on the floor', _SINGLE),
)


def behaviour(handler: int) -> str:
    return BEHAVIOURS.get(handler, f'Other behaviour {handler}')


def behaviours() -> dict[str, int]:
    return {text: number for number, text in BEHAVIOURS.items()}


def options(handler: int) -> list[tuple[int, str]]:
    return [(bit, text) for bit, text, handlers in OPTIONS if handler in handlers]


def has_direction(handler: int) -> bool:
    return handler in BEHAVIOURS and handler not in _NO_DIRECTION


def has_speed(handler: int) -> bool:
    return has_direction(handler)


def directions(handler: int) -> dict[str, int] | None:
    """0x0216DF50 only tells forward from backward (angle + 64 below 128 is forward)."""
    return {'Forward': 0, 'Backward': 128} if handler == 0x07 else None


def direction(handler: int, value: int) -> str:
    return 'Forward' if value + 0x40 < 0x80 else 'Backward'


def time_caption(handler: int) -> tuple[str, str] | None:
    """(caption, help) of the time setting, or None when the behaviour does not count it."""
    if handler in _UNTIMED:
        return None
    if handler == 0x05:
        return 'Goes on after its end (frames)', 'How long it still moves when the attack ends it. 0 means 30 frames.'
    if handler == 0x0E:
        return 'Runs for (frames)', '0 means 30 frames. It then stays until the attack removes it.'
    if handler == 0x12:
        return 'Lasts (frames)', '0 means 30 frames. The first half it homes in, the second half it flies back.'
    if handler == 0x18:
        return 'Sprays for (frames)', '0 means 30 frames. One new piece every 3 frames.'
    return 'Lasts (frames)', '0 means 30 frames. It can end earlier.'


def extra_number(handler: int) -> tuple[str, str] | None:
    """(caption, help) of the number at +0x1E, for the behaviours that read it as a plain number."""
    return {
        0x08: ('Distance to each side (pixels)', 'It turns around this far from its start.'),
        0x0B: ('Waits first (frames)', ''),
        0x0C: ('Turns back after (pixels)', 'Distance from its start.'),
        0x14: ('Turns back after (pixels)', 'Distance from its start.'),
    }.get(handler)


def shared_uses(handler: int, flags: int) -> dict[str, bool]:
    """What the number at +0x1D stands for with these options; the game has only one number for all of them."""
    offered = 0
    for bit, _text in options(handler):
        offered |= bit
    flags &= offered
    return {
        'next': bool(flags & (AFTER_HIT | AFTER_BLOCK | AFTER_LANDING)),
        'sound': bool(flags & SOUND),
        'shift': bool(flags & (SHIFT_X | SHIFT_Y)),
        # only 0x0216F398 reads it as a range; 0x0216E1C0 shows the shadow on the floor
        'shadow': bool(flags & SHADOW) and handler in _FLYING,
    }


def animations(handler: int, flags: int = 0) -> list[tuple[int, str]]:
    """(place in the record, caption) of the animations a behaviour shows with these options."""
    if handler in (0x01, 0x03, 0x04, 0x19):
        return [(12, 'Front piece'), (16, 'Repeated piece'), (20, 'Piece that stays at the start')]
    if handler == 0x02:
        return [(12, 'Front piece'), (16, 'Repeated piece'), (24, 'Last piece'), (20, 'Piece that stays at the start')]
    if handler == 0x05:
        return [(12, 'Front piece'), (16, 'Trail piece'), (24, 'Last piece'), (20, 'Piece that stays at the start')]
    if handler == 0x0A:
        return [(12, 'Flying straight up or down'), (16, 'Slanting up'), (20, 'Flying level'), (24, 'Slanting down')]
    if handler == 0x17:
        return [(12, 'Front piece'), (16, 'Repeated piece'), (24, 'Other repeated piece'),
                (20, 'Piece that stays at the start')]
    if handler == 0x18:
        return [(12, 'Piece'), (16, 'Other piece')]
    out = [(12, 'Animation')]
    if handler == 0x0E:
        out += [(16, 'Trail piece'), (20, 'Piece that stays at the start')]
        if flags & HIT_ANIMATION:
            out.append((24, 'Animation after a hit'))
        return out
    at_stage = bool(flags & STAGE_ANIMATIONS) and handler in _FLYING
    if at_stage:
        out += [(16, 'Ending at a wall'), (20, 'Ending on the floor')]
    else:
        if flags & SHADOW and handler in (*_FLYING, 0x07):
            out.append((16, 'Shadow'))
        if flags & END_ANIMATION:
            out.append((20, 'Ending animation'))
    if handler == 0x0B:
        out.append((24, 'Animation after waiting or a hit' if flags & HIT_ANIMATION else 'Animation after waiting'))
    elif flags & HIT_ANIMATION and handler in (*_FLYING, *_CURVED):
        out.append((24, 'Animation after a hit'))
    return out


def summary(record: chrbin.ShotRecord) -> str:
    parts = [behaviour(record.handler_id)]
    if time_caption(record.handler_id) and record.handler_id != 0x05:
        parts.append(f'{record.effective_lifetime} frames')
    if has_speed(record.handler_id) and record.work_param:
        parts.append(f'speed {record.work_param}')
    return ', '.join(parts)

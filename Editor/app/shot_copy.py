"""Plain words for projectiles (chr/shot records).

The first byte of a record selects one of 26 constructors (ov06 0x02172864) and
updates (0x0217278C); jus_package.dynamicgeometry and jus_formats.chrbin_semantics
cite the functions behind every wording here. A setting without a traced meaning
is not shown and stays as it is.
"""
from __future__ import annotations

from jus_formats import chrbin

BEHAVIOURS = {
    0x00: 'Flies in one direction', 0x01: 'Beam made of repeated pieces', 0x02: 'Beam, second kind',
    0x03: 'Beam, third kind', 0x04: 'Beam, fourth kind', 0x05: 'Steered with the D-pad',
    0x06: 'Aims at the nearest opponent', 0x07: 'Placed on the stage, follows the ground',
    0x08: 'Placed on the stage', 0x09: 'Attached to a character', 0x0A: 'Aims at the nearest opponent (2)',
    0x0B: 'Flies at the nearest opponent, can wait first', 0x0C: 'Flies in a curve',
    0x0D: 'Separate object with its own events', 0x0E: 'Stays with its owner',
    0x0F: 'Flies in one direction, several targets', 0x10: 'Aims at the nearest opponent (3)',
    0x11: 'Placed at an angle', 0x12: 'Aims at the nearest opponent (4)', 0x13: 'Placed at its owner',
    0x14: 'Flies in a curve (2)', 0x15: 'Flies in one direction (2)',
    0x16: 'Flies, creates a projectile on contact', 0x17: 'Beam, fifth kind', 0x18: 'Scattered at random',
    0x19: 'Beam, sixth kind',
}

_FLYING = (0x00, 0x0B, 0x0F, 0x15, 0x16)
_DIRECTION = (0, 1, 2, 3, 4, 5, 6, 0x0A, 0x0B, 0x0C, 0x0E, 0x0F, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17,
              0x18, 0x19)
_SPEED = tuple(h for h in _DIRECTION if h not in (0x11, 0x13))

SHIFT_X, SHIFT_Y, SOUND = 0x4000, 0x80000, 0x10000
#: option bit -> (wording, behaviours it is traced for)
OPTIONS = (
    (0x2000, 'Fades out at the end', range(26)),
    (0x0001, 'Plays the ending animation', _FLYING),
    (0x0002, 'Shows the extra animation too', _FLYING),
    (0x0020, 'Uses the second and ending animation on impact', _FLYING),
    (0x0010, 'Always faces the same way', _FLYING),
    (0x0200, 'Moves along with its owner', _FLYING),
    (0x0200, 'Moves along with its target', (0x09,)),
    (0x200000, 'Moves along with its owner', (0x0D,)),
    (0x0800, 'Bounces off walls once', (*_FLYING, 0x07)),
    (0x1000, 'Ends when it touches the stage', (*_FLYING, 0x07)),
    (0x0080, 'Ends after it hits', (0x07,)),
    (0x20000, 'Ends when its owner is gone or hit', (*_FLYING, 0x07)),
    (0x400000, 'Ends when it lets go of what it holds', _FLYING),
    (SHIFT_X, 'Starts shifted sideways', range(26)),
    (SHIFT_Y, 'Starts shifted up or down', range(26)),
    (SOUND, 'Plays a sound', range(26)),
)


def behaviour(handler: int) -> str:
    return BEHAVIOURS.get(handler, f'Other behaviour {handler}')


def behaviours() -> dict[str, int]:
    return {text: number for number, text in BEHAVIOURS.items()}


def options(handler: int) -> list[tuple[int, str]]:
    return [(bit, text) for bit, text, handlers in OPTIONS if handler in handlers]


def has_direction(handler: int) -> bool:
    return handler in _DIRECTION


def has_speed(handler: int) -> bool:
    return handler in _SPEED


def animations(handler: int) -> list[tuple[int, str]]:
    """(place in the record, caption) of the animations a behaviour uses."""
    if handler in (1, 2, 3, 4):
        return [(12, 'Front piece'), (16, 'Repeated piece'), (20, 'Piece that stays at the start')]
    if handler == 5:
        return [(12, 'First piece'), (16, 'Trail piece'), (24, 'Last piece')]
    if handler == 0x0B:
        return [(12, 'Animation'), (16, 'Second animation'), (20, 'Ending animation'), (24, 'Animation after waiting')]
    if handler in _FLYING:
        return [(12, 'Animation'), (16, 'Second animation'), (20, 'Ending animation'), (24, 'Extra animation')]
    return [(12, 'Animation'), (16, 'Second animation'), (20, 'Third animation'), (24, 'Fourth animation')]


def summary(record: chrbin.ShotRecord) -> str:
    parts = [behaviour(record.handler_id)]
    if record.handler_id not in (1, 5):          # 0x0216AF04 skips the timer for these two
        parts.append(f'{record.effective_lifetime} frames')
    if has_speed(record.handler_id) and record.work_param:
        parts.append(f'speed {record.work_param}')
    return ', '.join(parts)

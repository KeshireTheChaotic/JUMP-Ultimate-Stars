"""Plain names for the animations of a battle character, by their number.

Sources: jus_formats.battleinput (ov06 0215A720 / 0215A8C0 / 0215A8F8),
jus_formats.animroles (0215D2E4 …, 0215AF34 with the table 021713E8),
jus_formats.padtrace and, for ledges and getting up, 0215E5C0 / 0215E724 /
0215E854 / 0215BD18 / 0215BC44 / 0215CC54.
"""
from __future__ import annotations

from jus_formats import animroles, battleinput, padtrace

BUTTONS = {
    0x1E: 'B', 0x1F: 'Y', 0x20: 'Forward + B', 0x21: 'Forward + Y', 0x22: 'Up + B', 0x23: 'Up + Y',
    0x24: 'Down + B', 0x25: 'Down + Y', 0x26: 'B in the air', 0x27: 'Y in the air',
    0x18: 'Select (Ultimate Action)', 0x28: 'Automatic follow-up',
    **{0x29 + 2 * (n - 4): f'X, special A ({n} koma)' for n in range(4, 9)},
    **{0x2A + 2 * (n - 4): f'Up + X, special B ({n} koma)' for n in range(4, 9)},
}
assert set(BUTTONS) == set(battleinput.MOVE_CONTROLS)

ROLES = {
    0x00: 'Standing', 0x01: 'Walking', 0x02: 'Dashing', 0x03: 'Crouching and guarding', 0x04: 'Jumping',
    0x05: 'In the air 1', 0x06: 'In the air 2', 0x07: 'Hit recovery', 0x08: 'Jump start, landing or hit recovery',
    0x14: 'Hanging on a ledge', 0x15: 'Climbing up a ledge', 0x16: 'Rolling, or leaving a ledge',
    0x17: 'Getting up, or coming in after a change',
    0x33: 'Grabbed 1', 0x34: 'Grabbed 2', 0x35: 'Grabbed 3', 0x36: 'Grabbed 4',
}


def button(move_id: int) -> str:
    return BUTTONS.get(move_id & 0xFF, '')


def role(move_id: int) -> str:
    """What an animation without a button is for; '' when that is not known."""
    number = move_id & 0xFF
    if number in ROLES:
        return ROLES[number]
    return f'Hit reaction {number}' if animroles.battle_animation_role(move_id).category == 'reaction' else ''


def when(move_id: int) -> str:
    """The situation in which the button starts the animation."""
    trace = battleinput.source_trace(move_id)
    if trace is None:
        return ''
    mode, _predicate, guard, _function = trace
    if (move_id & 0xFF) == 0x28:
        return 'Starts by itself after another move'
    text = {'ground': 'Standing', 'air': 'In the air', 'crouch': 'Crouching', 'ground/crouch': 'Standing or crouching'}
    needs = ', with enough special gauge' if 'meter' in guard else ''
    return text.get(mode, 'Standing') + needs


def movement(offset: int) -> str | None:
    return ROLES[offset] if offset in padtrace.ENGINE_MOVEMENT_ACTIONS else None

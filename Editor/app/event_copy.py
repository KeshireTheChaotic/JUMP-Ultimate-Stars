"""Plain words for timed events, and which control each of their settings needs.

Sources (ov06 unless noted): jump handlers 0x02172084 with their conditions
0x02172040, movement 0x02172020, FUN_02157A44 / 0x0215807C (character actions of
battle and support characters), button masks 0x02171098, statuses 0x02171168
with bin/state.bin, items 0x0217214C with chr/col/item.bin.
Stored numbers never change here. Every event in the shipped animations
(1,861 event tracks) is one of the commands below.
"""
from __future__ import annotations

from dataclasses import dataclass
import re

from jus_formats import eventops, notetrack

CATEGORIES = {0: 'Jump', 1: 'Movement', 2: 'Screen', 3: 'Action', 4: 'Sound'}

#: 0x02171098: four pairs {pressed, held} -> B, Y, X, Select.
BUTTONS = {'B': 0, 'Y': 1, 'X': 2, 'Select': 3}

NAMES = {
    0x0000: 'Jump if a button was pressed',
    0x0001: 'Jump by how long a button is held',
    0x0002: 'Jump a number of times',
    0x0003: 'Jump when on the ground',
    0x0004: 'Jump when in the air',
    0x0005: 'Jump when the attack hits',
    0x0006: 'Jump',
    0x0007: 'Jump near the edge of a floor',
    0x0008: 'Jump when the attack hits (two labels)',
    0x0009: 'Jump when the attack beats another attack',
    0x000A: 'Jump when touching a wall',
    0x000B: 'Jump when the support has finished',
    0x000C: 'Jump while a grab is active',
    0x000D: 'Jump when facing left',
    0x000E: 'Jump by the Koma in the deck',
    0x000F: 'Jump when the projectile has hit',
    0x0010: 'Jump half of the time (random)',
    0x0011: 'Jump when hit',
    0x0012: 'Jump by button presses (two labels)',
    0x0013: 'Remember a label',
    0x0014: 'Jump to the remembered label',
    0x0015: 'Jump when the support has arrived',
    0x0016: 'Jump on a button or on landing',
    0x0017: 'Jump by direction held',
    0x0018: 'Jump by the current status',
    0x0019: 'Jump when the support attack hits (two labels)',
    0x001A: 'Jump after a hit by a projectile or item',
    0x001B: 'Jump while the projectile holds someone',
    0x001C: 'Jump when touching the ceiling',
    0x001D: 'Jump by one kind of Koma in the deck',
    0x0100: 'Stop moving',
    0x0101: 'Turn gravity off or on',
    0x0102: 'Stop at the edge of the floor',
    0x0103: 'Push the character',
    0x0104: 'Keep pushing the character',
    0x0105: 'Turn around at walls',
    0x0106: 'Fall through floors',
    0x0107: 'Turn around at floor edges',
    0x0200: 'Shake the screen',
    0x0201: 'Hide or show the character',
    0x0300: 'Character action',
    0x0301: 'End the animation here',
    0x0302: 'Pass through other characters',
    0x0400: 'Play a battle sound',
    0x0401: 'Play a character sound',
    0x0402: 'Play a special move sound',
}

HELP = {
    0x0000: 'Jumps when the button was pressed often enough in the last frames.',
    0x0001: 'The label depends on how long the button is held.',
    0x0002: 'Jumps back this many times, then playback carries on once. Useful for repeats.',
    0x0007: 'Jumps when the character moves towards an edge that is closer than this distance.',
    0x0008: 'The first label is for targets with a special mark. Only some support characters are known to have it.',
    0x000B: 'Only support characters can meet this condition.',
    0x000E: 'Checks the second pair first. Counts every Koma in the deck except two kinds.',
    0x0011: 'It only applies during some events; which ones is not known.',
    0x0015: 'Only support characters can meet this condition.',
    0x0017: 'Up to eight labels, one for each direction. Forward is where the character faces.',
    0x0019: 'The first label is used when the attack hit the player who called the support.',
    0x001A: 'Counts hits on opponents by projectiles, items, item boxes and bombs. '
            'Hits with the type of a special attack do not count.',
    0x001D: 'Checks the second pair first. Counts one kind of Koma in the deck.',
    0x0100: 'Stops the character at this frame.',
    0x0101: 'Gravity comes back by itself when the animation changes.',
    0x0102: 'The character cannot walk off a floor until the animation changes.',
    0x0103: 'One push. Forward is where the character faces.',
    0x0104: 'The same push, repeated for a number of frames.',
    0x0105: 'The character stops and turns around when it touches a wall.',
    0x0106: 'Until the animation changes.',
    0x0107: 'The character stops and turns around close to the edge of a floor.',
    0x0200: 'Shakes the camera.',
    0x0201: 'The character is shown again when the animation changes.',
    0x0301: 'The animation stays on this frame and counts as finished. Later events do not run.',
    0x0302: 'Other characters no longer block the way.',
}

_LABEL, _BUTTON, _NUMBER, _HIDDEN = 'label', 'button', 'number', 'hidden'
_TIMES = ('Repeats (-1 = always)', _NUMBER)
_TO = ('Jump to', _LABEL)
_UNUSED = ('', _HIDDEN)

#: Caption and control for each stored setting, in order.
SETTINGS = {
    0x0000: (_TO, _TIMES, ('Button', _BUTTON), ('Within frames', _NUMBER), ('Presses needed', _NUMBER)),
    0x0001: (('Button', _BUTTON), ('Go on while still held', 'switch'), ('Released early', _LABEL),
             ('Held long, 1', _LABEL), ('Longer than frames, 1', _NUMBER),
             ('Held long, 2', _LABEL), ('Longer than frames, 2', _NUMBER),
             ('Held long, 3', _LABEL), ('Longer than frames, 3', _NUMBER)),
    0x0002: (_TO, _TIMES),
    0x0007: (_TO, ('Distance (pixels)', _NUMBER)),
    0x0008: (_TO, ('Otherwise jump to', _LABEL)),
    0x000E: (('Koma, at least', _NUMBER), _TO, ('Or at least', _NUMBER), ('Jump to instead', _LABEL)),
    0x0012: (('If not pressed enough', _LABEL), ('If pressed enough', _LABEL), ('Button', _BUTTON),
             ('Within frames', _NUMBER), ('Presses needed', _NUMBER)),
    0x0013: (('Label', _LABEL), _UNUSED),
    0x0014: (_UNUSED, _UNUSED),
    0x0016: (_TO, ('Button', _BUTTON)),
    0x0017: (('No direction', _LABEL), ('Forward', _LABEL), ('Forward and up', _LABEL), ('Up', _LABEL),
             ('Back and up', _LABEL), ('Back', _LABEL), ('Back and down', _LABEL), ('Down', _LABEL),
             ('Forward and down', _LABEL), _UNUSED),
    0x0018: (_TO, ('Status', 'status45')),
    0x0019: (_TO, ('Otherwise jump to', _LABEL)),
    0x001D: (('Koma, at least', _NUMBER), _TO, ('Or at least', _NUMBER), ('Jump to instead', _LABEL)),
    0x0100: (_UNUSED,),
    0x0101: (('Gravity', 'off_on'),),
    0x0102: (('Stop at edges', 'switch'),),
    0x0103: (('Forward speed', _NUMBER), ('Upward speed', _NUMBER)),
    0x0104: (('Forward speed', _NUMBER), ('Upward speed', _NUMBER), ('Frames', _NUMBER), _UNUSED),
    0x0105: (('Turn around', 'zero_on'),),
    0x0106: (('Fall through', 'switch'),),
    0x0107: (('Turn around', 'zero_on'),),
    0x0200: (('Frames', _NUMBER), ('Sideways strength', _NUMBER), ('Up and down strength', _NUMBER), _UNUSED),
    0x0201: (('Character', 'shown'),),
    0x0301: (_UNUSED,),
    0x0302: (('Pass through', 'switch'),),
    0x0400: (('Sound number', _NUMBER),),
    0x0401: (('Sound number', _NUMBER),),
    0x0402: (('Sound number', _NUMBER),),
}

#: Character actions: name, then the captions of the settings it reads.
ACTIONS = {
    0x00: ('Choose a target on the touch screen (support only)', ('Frames',)),
    0x01: ('Allow a follow-up attack on the ground', ()),
    0x02: ('Fire a projectile or separate attack', ('Projectile', 'Forward (pixels)', 'Down (pixels)')),
    0x03: ('Remove the projectiles', ()),
    0x04: ('Remove all effects', ()),
    0x05: ('Remove the oldest effect', ()),
    0x06: ('Turn around', ()),
    0x07: ('Become invincible and blink', ('Frames',)),
    0x08: ('Freeze the other players', ('Frames',)),
    0x09: ('Dodge the next hit', ('Effect (-1 = none)',)),
    0x0A: ('Give a status', ('Status',)),
    0x0B: ('Drop an item', ('Item', 'Forward (pixels)', 'Down (pixels)')),
    0x0C: ('Add points', ('Points',)),
    0x0D: ('Choose the following effects', ('Effect, version A', 'Effect, version B')),
    0x0E: ('Send the following effect to a point', ('Forward (pixels)', 'Down (pixels)', 'Jump there at once')),
    0x0F: ('Give a status in one situation (support only)', ('Status',)),
    0x10: ('Show a picture over the screen (support only)', ('Effect',)),
    0x11: ('Fill the gauge of the other players while attacking', ('Only when 0', 'Amount')),
    0x12: ('Switch to the next battle Koma', ('Invincible frames',)),
    0x13: ('Revive the Koma on the bench', ()),
    0x14: ('Hit the other players with the items on the stage', ('Strength',)),
    0x15: ('Allow a follow-up attack in the air', ()),
    0x16: ('Allow walking during the attack', ('Frames', 'Allowed when 0', 'Needs the D-pad when 0')),
    0x17: ('Change the HP of the current Koma', ('Amount',)),
    0x18: ('Change the special gauge', ('Amount',)),
    0x19: ('Hold the projectile above the character', ()),
    0x1A: ('Let go of the held projectile', ()),
    0x1B: ('Move next to the target (support only)', ('Forward (pixels)', 'Down (pixels)')),
    0x1C: ('Fall through floors at the target (support only)', ()),
    0x1D: ('Forget the attack pressed ahead', ()),
    0x1E: ('Set the HP of every battle Koma (support only)', ('0 = 1 HP', 'Percent')),
    0x1F: ('Fill the gauge from the damage taken (support only)', ()),
    0x20: ('Change the HP of the Koma on the bench', ('Amount',)),
    0x21: ('Jump the animation of the projectile', ('Label',)),
}

#: Status id -> effect, from its handler and the length and amount in bin/state.bin (60 frames = 1 second).
STATUSES = {
    0x01: 'Koma on the bench: +10 HP', 0x02: 'Koma on the bench: +20 HP', 0x03: 'Koma on the bench: +40 HP',
    0x04: 'HP recovers slowly', 0x05: 'Special gauge fills slowly', 0x06: 'Bad status removed',
    0x07: 'Attack +25%', 0x08: 'Walking speed +25%', 0x09: 'Invincible', 0x0A: 'Critical hits possible',
    0x0B: 'Half damage taken', 0x0C: 'Other players frozen', 0x0D: 'Endless special gauge',
    0x0E: 'Attack up for the Koma in the deck', 0x0F: 'Attack up for one kind of Koma',
    0x10: 'No type advantages', 0x11: 'Invisible to the other players', 0x18: 'Koma switching limited',
    0x21: 'Special gauge drains', 0x23: 'Critical hits and half damage', 0x24: 'Attack and speed +25%, then tired',
    0x25: '+50 HP', 0x26: '+30 HP', 0x27: 'Special gauge +60', 0x28: 'Special gauge +30',
    0x29: 'Special gauge +15',
}

#: Item kind -> what picking it up does (chr/col/item.bin through item01.amt).
ITEMS = {
    0x08: '+5 HP, look 1', 0x0A: '+5 HP, look 2', 0x0C: '+5 HP, look 3', 0x0E: '+5 HP, look 4',
    0x10: '+5 HP, look 5', 0x12: '+5 HP, look 6', 0x14: '+30 HP', 0x16: '+30 HP, bench +10 HP',
    0x18: 'Special gauge +5', 0x1A: 'Special gauge +10', 0x1C: 'Special gauge +20', 0x1E: 'Special gauge +100',
    0x20: 'Attack +25%', 0x22: 'Critical hits', 0x24: 'Walking speed +25%', 0x26: 'Invincible',
    0x28: 'Invisible', 0x2A: 'Endless special gauge', 0x2C: 'Slow walking', 0x2E: 'Poison',
    0x30: 'Left and right swapped', 0x32: 'Walks without stopping', 0x34: 'Paralyses the opponents',
    0x36: 'Slows the opponents', 0x38: 'Black screen for the opponents', 0x3D: 'Bomb',
}


@dataclass(frozen=True)
class Setting:
    """One stored number of an event. ``choices`` maps wording to the stored number."""
    index: int
    caption: str
    low: int
    high: int
    choices: dict | None = None
    hidden: bool = False


_RANGES = {'b': (-128, 127), 'B': (0, 255), 'h': (-32768, 32767), 'H': (0, 65535),
           'i': (-2**31, 2**31 - 1), 'I': (0, 2**32 - 1)}


def category(opcode: int) -> str:
    return CATEGORIES.get(opcode >> 8, 'Other')


def name(opcode: int) -> str:
    return NAMES.get(opcode, 'Unknown event')


def help_text(opcode: int) -> str:
    return HELP.get(opcode, '')


def event_choices() -> dict[str, int]:
    """'Movement: Stop moving' -> command, in the order of the categories."""
    return {f'{category(op)}: {name(op)}': op for op in sorted(notetrack.OPCODES)}


def event_choice(opcode: int) -> str:
    return f'{category(opcode)}: {name(opcode)}'


def action_name(sub: int) -> str:
    return ACTIONS[sub][0] if sub in ACTIONS else f'Unused action {sub}'


def marker(value: int) -> str:
    """A jump label, or an automatic jump to one."""
    jump = eventops.marker_event(value)
    if jump is not None:
        return f'Automatic jump to {marker(jump)}'
    return f'Automatic label {(value & 0xF) + 1}' if 0xFF00 <= value <= 0xFF0F else f'Label {value}'


def _numbered(table, names) -> dict[str, int]:
    """Choices for an index into one of the game's lists; equal effects stay apart."""
    out: dict[str, int] = {}
    for i, ident in enumerate(table):
        text = names.get(ident, 'Other')
        out[text if text not in out else f'{text} (again)'] = i
    return out


def _label_choices(labels, low, high) -> dict[str, int]:
    out = {'None': -1} if low < 0 else {}
    out.update({marker(v): v for v in labels if low <= v <= high and v != -1})
    return out


def _choices(kind, labels, low, high) -> dict[str, int] | None:
    if kind == _LABEL:
        return _label_choices(labels, low, high)
    return {
        _BUTTON: dict(BUTTONS),
        'switch': {'Yes': 1, 'No': 0},
        'zero_on': {'Yes': 0, 'No': 1},
        'off_on': {'Off': 1, 'On': 0},
        'shown': {'Shown': 1, 'Hidden': 0},
        # 0x021710E0 = {0x24, 0, 0, 0}: compared with the current status
        'status45': {STATUSES[0x24]: 0, 'No status': 1},
    }.get(kind)


def _with_current(choices, value, kind):
    """Keep a stored number that has no wording of its own."""
    if choices is None or value in choices.values():
        return choices
    if kind in ('switch', 'off_on', 'shown', 'zero_on'):
        text = {'switch': 'Yes', 'off_on': 'Off', 'shown': 'Shown', 'zero_on': 'No'}[kind]
        return {**{k: v for k, v in choices.items() if k != text}, text: value}
    if kind == _LABEL:
        return {**choices, f'{marker(value) if value >= 0 else value} (not in this animation)': value}
    return {**choices, f'Number {value}': value}


def settings(opcode: int, values, labels=()) -> list[Setting]:
    """The controls for a command's stored numbers; one entry per number."""
    kinds = eventops.argument_types(opcode)
    if opcode == 0x0300:
        return _action_settings(values, labels)
    table = SETTINGS.get(opcode) or ((_TO, _UNUSED) if opcode >> 8 == 0 else ())
    out = []
    for i, (code, value) in enumerate(zip(kinds, values)):
        caption, kind = table[i] if i < len(table) else (f'Setting {i + 1}', _NUMBER)
        low, high = _RANGES[code]
        choices = _choices(kind, labels, low, high)
        if opcode == 0x0017 and i and kind == _LABEL:      # 0x02155BA0: 0 = this direction has no label
            choices = {'None': 0, **{k: v for k, v in choices.items() if v}}
        out.append(Setting(i, caption, low, high, _with_current(choices, value, kind), kind == _HIDDEN))
    return out


def _action_settings(values, labels):
    sub = values[0] if values else 0
    captions = ACTIONS.get(sub, ('', ()))[1]
    actions = {action_name(n): n for n in ACTIONS}
    out = [Setting(0, 'Action', -32768, 32767, _with_current(actions, sub, 'action'))]
    for i, value in enumerate(values[1:], start=1):
        caption = captions[i - 1] if i <= len(captions) else ''
        choices, kind = None, _NUMBER
        if caption == 'Status':
            choices, kind = _numbered(eventops.STATUS_SELECTOR, STATUSES), 'status'
        elif caption == 'Item':
            choices, kind = _numbered(eventops.ITEM_SELECTOR, ITEMS), 'item'
        elif caption == 'Label':
            choices, kind = _label_choices(labels, -128, 127), _LABEL
        out.append(Setting(i, caption or f'Extra setting {i}', -32768, 32767,
                           _with_current(choices, value, kind), not caption and not value))
    return out


def describe(command, labels=()) -> str:
    """One line for lists, tooltips and the Inspector."""
    values = command.values()
    text = name(command.opcode)
    if values is None:
        return text
    if command.opcode == 0x0300 and values:
        text = action_name(values[0])
        fields = settings(command.opcode, values, labels)[1:]
    else:
        fields = settings(command.opcode, values, labels)
    if command.opcode >> 8 == 4:
        return f'{text} {values[0]}' if values else text
    parts = []
    for field in fields:
        value = values[field.index]
        if field.hidden:
            continue
        if field.choices is None:
            parts.append(f'{field.caption.lower()} {value}')
            continue
        shown = next((k for k, v in field.choices.items() if v == value), str(value))
        if shown == 'None' and field.caption != 'Jump to':
            continue
        shown = re.sub(r' \(not in this animation\)$', '', shown)
        parts.append(shown if field.caption in ('Jump to', 'Status', 'Item') else f'{field.caption.lower()}: {shown}')
    return f'{text}: {", ".join(parts)}' if parts else text


def new_values(opcode: int) -> list[int]:
    """Numbers for a freshly added command: no jump target yet, otherwise 0."""
    values = [0] * len(eventops.argument_types(opcode))
    for field in settings(opcode, values):
        if field.low < 0 and field.choices and 'None' in field.choices:
            values[field.index] = -1
    return values


def marker_labels(move) -> list[int]:
    """The jump labels an animation has."""
    found = set()
    for node in (move.nodes if move else ()):
        for track in (node.tracks if node else ()):
            if track.field == 'Marker' and not track.opaque:
                values = [k.value for k in track.keys] if track.keyed else [track.value]
                found.update(v for v in values if isinstance(v, int) and eventops.marker_event(v) is None)
    return sorted(found)

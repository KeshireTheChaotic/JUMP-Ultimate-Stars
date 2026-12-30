"""The steps of a tutorial script as plain forms.

What each step does was read in the game: the command table main 0209DECC
(0206BF34 ... 0206C0E8), the battle actions ov06 02151664 with their conditions
02171C38, and the actions of the deck tutorial ov05 0216163C. The practice
actions are named after the task the game's own text gives the player.
"""
from __future__ import annotations

from dataclasses import dataclass

#: Buttons of the input word the scripts write (main 0203A610).
BUTTONS = {'A': 0x10, 'B': 0x20, 'X': 0x40, 'Y': 0x80, 'L': 0x100, 'R': 0x200, 'Up': 1, 'Down': 2, 'Left': 8,
           'Right': 4, 'Start': 0x8000, 'Select': 0x4000}
PLAYERS = {'Player': 0, 'Opponent': 1}

STEPS = {
    'Show text': 9, 'Wait': 10, 'Action': 11, 'Press buttons': 0, 'Hold buttons': 1, 'Release buttons': 2,
    'Tap the touch screen': 3, 'Touch and hold': 4, 'Lift the pen': 5, 'Slide the pen to': 6,
    'Touch and slide': 7, 'Length of a slide': 8, 'Pause after every step': 12,
}
END = 13
_NAMES = {number: name for name, number in STEPS.items()} | {END: 'End'}

BATTLE_ACTIONS = {
    'Wait for the A button': 1, 'Hide the text': 0, 'Show the arrow on the top screen': 2,
    'Hide the arrow on the top screen': 3, 'Show the arrow on the touch screen': 4,
    'Hide the arrow on the touch screen': 5, 'Fade the top screen': 6, 'Wait for the fade': 7,
    'Put both characters back': 8, 'Let the player play': 9, 'Practice: move around': 10,
    'Practice: knock out the opponent': 11, 'Practice: knock out with basic attacks': 17,
    'Practice: knock out with a special attack': 18, 'Practice: knock out the practice dummies': 22,
    'Practice: guard': 12, 'Practice: Guard Break': 19, 'Practice: Force Back': 20,
    'Practice: Character Change Attack': 24, 'Practice: change the character': 13,
    'Practice: call a support character': 14, 'Practice: change characters in a row': 16,
    'Practice: attribute attack': 21, 'Practice: throw an item box': 23, 'Practice 15 (not used by the game)': 15,
}
DECK_ACTIONS = {
    'Wait for the A button': 0, 'Show the arrow': 1, 'Hide the arrow': 2, 'Arrow position X': 3,
    'Arrow position Y': 4, 'Turn the arrow upside down': 5,
}
_PLACES = {f'Place {n + 1}': n for n in range(4)}
_BATTLE_VALUES = {2: ('Place', _PLACES), 4: ('Place', _PLACES), 6: ('Direction', {'To black': 0, 'Back from black': 1}),
                  10: ('Frames', None)}
_DECK_VALUES = {3: ('Position', None), 4: ('Position', None), 5: ('Upside down', {'No': 0, 'Yes': 1})}


@dataclass
class Field:
    caption: str
    value: object                       # int, set of button names or text
    choices: dict | None = None         # wording -> number
    buttons: bool = False
    text: bool = False


def _signed(value: int) -> int:
    value &= 0xFFFF
    return value - 0x10000 if value & 0x8000 else value


def _pair(low: int, high: int) -> int:
    return (low & 0xFFFF) | (high & 0xFFFF) << 16


def actions(deck: bool) -> dict:
    return DECK_ACTIONS if deck else BATTLE_ACTIONS


def step_name(opcode: int) -> str:
    return _NAMES.get(opcode, 'Unknown step')


def action_name(number: int, deck: bool) -> str:
    return next((name for name, n in actions(deck).items() if n == number), f'Action {number}')


def fields(opcode: int, arg1: int, arg2: int, deck: bool, text: str = '') -> list[Field]:
    """Form of a step with its current values."""
    if opcode in (0, 1, 2):
        out = [Field('Buttons', {name for name, bit in BUTTONS.items() if arg1 & bit}, buttons=True)]
        return out + ([] if deck else [Field('Who', arg2, PLAYERS)])
    if opcode in (3, 4, 6):
        return [Field('X', _signed(arg1)), Field('Y', _signed(arg1 >> 16))]
    if opcode == 7:
        return [Field('From X', _signed(arg1)), Field('From Y', _signed(arg1 >> 16)),
                Field('To X', _signed(arg2)), Field('To Y', _signed(arg2 >> 16))]
    if opcode in (8, 10, 12):
        return [Field('Frames', arg1 & 0xFFFF)]
    if opcode == 9:
        return [Field('Text', text, text=True)]
    if opcode == 11:
        number = _signed(arg1)
        out = [Field('Action', number, actions(deck))]
        extra = (_DECK_VALUES if deck else _BATTLE_VALUES).get(number)
        return out + ([Field(extra[0], _signed(arg1 >> 16), extra[1])] if extra else [])
    return []


def encode(opcode: int, values: list, deck: bool, old: tuple[int, int] = (0, 0)) -> tuple[int, int]:
    """Stored form of the values, in the order of ``fields``. Bits without a field keep their old value."""
    arg1, arg2 = old
    if opcode in (0, 1, 2):
        known = sum(BUTTONS.values())
        arg1 = (arg1 & ~known) | sum(BUTTONS[name] for name in values[0])
        return arg1, arg2 if deck else values[1]
    if opcode in (3, 4, 6):
        return _pair(*values), arg2
    if opcode == 7:
        return _pair(*values[:2]), _pair(*values[2:])
    if opcode in (8, 10, 12):
        return (arg1 & ~0xFFFF) | (values[0] & 0xFFFF), arg2
    if opcode == 11:
        keep = _signed(arg1 >> 16) if _signed(arg1) == values[0] else 0
        return _pair(values[0], values[1] if len(values) > 1 else keep), arg2
    return arg1, arg2


def summary(opcode: int, arg1: int, arg2: int, deck: bool, text: str = '') -> str:
    """One line for the list of steps."""
    if opcode == 9:
        return ' '.join(text.split())
    if opcode == 11:
        parts = fields(opcode, arg1, arg2, deck)
        name = action_name(_signed(arg1), deck)
        return name + ''.join(f' ({_shown(f)})' for f in parts[1:])
    if opcode in (8, 10, 12):
        return f'{arg1 & 0xFFFF} frames'
    return ', '.join(_shown(f) if f.buttons or f.caption == 'Who' else f'{f.caption} {_shown(f)}'
                     for f in fields(opcode, arg1, arg2, deck))


def _shown(entry: Field) -> str:
    if entry.buttons:
        return ' + '.join(name for name in BUTTONS if name in entry.value) or 'none'
    if entry.choices:
        return next((name for name, n in entry.choices.items() if n == entry.value), str(entry.value))
    return str(entry.value)


def script_name(path: str) -> str:
    """'battle/tutorial0.bin' -> 'Tutorial 1'"""
    stem = path.rsplit('/', 1)[-1].removesuffix('.bin')
    return f'Tutorial {int(stem[8:]) + 1}' if stem[8:].isdigit() else 'Deck tutorial'

"""Plain view of the game's own lists (bin/*.bin and a few archive files).

jus_formats.gametables keeps the numbers the research has not explained; this
view leaves them out and names the rest.
"""
from __future__ import annotations

import re
import struct

from app import upgrade_copy
from jus_formats import gametables

TITLES = {
    'bin/piece.bin': 'Series encyclopedia', 'bin/demo.bin': 'Demo scenes', 'bin/bgm.bin': 'Music list',
    'bin/location.bin': 'Places', 'bin/pname.bin': 'Profile names', 'bin/commwin.bin': 'Window messages',
    'bin/secret.bin': 'Secrets', 'bin/jpower.bin': 'J-Power upgrades', 'jquiz/jquiz.bin': 'J-Quiz questions',
    'ending/StaffRoll.bin': 'Staff roll', 'ending/TitleOrder.bin': 'Order of the series in the ending',
}
#: Shown in the Project panel.
LISTS = gametables.LOOSE_TABLES
NOTES = {'bin/jpower.bin': 'Change the costs in the Koma workspace, under Upgrades.'}
#: ov12 021BB6DC / 021BB7F4: how a message window is answered
WINDOWS = {1: 'Two buttons', 2: 'Three buttons', 5: 'Stays until the game closes it', 6: 'Stays until the game closes it'}
#: ov12 021BAD90: 12 pixels a character and 16 for the frame, on a screen of 256
WIDEST_WINDOW = 20
#: ov00 0215F4E4
ROLL_LINES = {2: 'The page ends', 3: 'The staff roll ends'}

_CAPTIONS = {'image': 'Picture', 'answer': 'Answer', 'series': 'Series', 'tier': 'Difficulty', 'number': 'Number',
             'colours': 'Colours', 'first colour': 'First colour', 'lines': 'Lines', 'width': 'Width in characters',
             'window': 'Closing'}
_HIDDEN = {'kind', 'parameters'}


def title(path: str, table=None) -> str:
    return TITLES.get(path) or ('Colour animation' if table is not None else path)


def caption(field: str) -> str | None:
    """Wording for a field, or None when the field is only a bare number."""
    if field in _HIDDEN or field.startswith(('+', 'group ')):
        return None
    numbered = re.fullmatch(r'(text|line|question|wrong) (\d+)', field)
    if numbered:
        kind, number = numbered[1], int(numbered[2])
        word = {'text': 'Text', 'line': 'Line', 'question': 'Question line', 'wrong': 'Wrong answer'}[kind]
        return word if kind == 'line' else f'{word} {number + (kind == "text")}'
    return _CAPTIONS.get(field, field[:1].upper() + field[1:])


def fields(record) -> list[tuple[str, str]]:
    out = []
    for key, value in record.fields:
        if key == 'window':
            value = WINDOWS.get(int(value), 'With A or a touch')
        if name := caption(key):
            out.append((name, value.replace('|', ' ')))
    return out


def readable(root, path: str, table):
    """The table with entries that name what they unlock, for the two lists that hold only numbers."""
    records = {'bin/jpower.bin': upgrade_copy.upgrade_list, 'bin/secret.bin': upgrade_copy.secret_list}.get(path)
    if records is not None:
        table.records = records(root, root.read(path))
    elif path == 'ending/StaffRoll.bin':
        for r in table.records:
            if text := ROLL_LINES.get(int(r.fields[0][1])):
                r.label = f'{r.label.partition(": ")[0]}: {text}'
    return table


def settings(root, path: str, index: int):
    """(caption, offset, layout, lowest, highest, choices or None) of an entry's numbers that can be changed."""
    if path == 'bin/secret.bin':
        return upgrade_copy.secret_settings(root, root.read(path), index)
    if path == 'bin/commwin.bin':
        return [('Width in characters', 0x24 * index + 1, '<B', 1, WIDEST_WINDOW, None)]
    return []


def change(blob: bytes, entry_settings, values) -> bytes:
    out = bytearray(blob)
    for (_caption, offset, layout, *_rest), value in zip(entry_settings, values):
        struct.pack_into(layout, out, offset, value)
    return bytes(out)


def label(record) -> str:
    """'3: One Piece'; numbers without a meaning are left out."""
    number, _, text = record.label.partition(': ')
    text = re.sub(r'^(unlock bit|header|series|kind) .*$', '', text)
    text = text.replace('ping-pong blend', 'back and forth').replace('rotate', 'cycle')
    text = text.replace('|', ' ')
    return f'{number}: {text}' if text and text != '—' else number

"""Plain view of the game's own lists (bin/*.bin and a few archive files), read only.

jus_formats.gametables keeps the numbers the research has not explained; this
view leaves them out and names the rest.
"""
from __future__ import annotations

import re

from jus_formats import gametables

TITLES = {
    'bin/piece.bin': 'Series encyclopedia', 'bin/demo.bin': 'Demo scenes', 'bin/bgm.bin': 'Music list',
    'bin/location.bin': 'Places', 'bin/pname.bin': 'Profile names', 'bin/commwin.bin': 'Window messages',
    'bin/secret.bin': 'Secrets', 'jquiz/jquiz.bin': 'J-Quiz questions',
    'ending/StaffRoll.bin': 'Staff roll', 'ending/TitleOrder.bin': 'Order of the series in the ending',
}
#: Shown in the Project panel. J-Power and the secrets are left out: only bare numbers are known.
LISTS = tuple(p for p in gametables.LOOSE_TABLES if p not in ('bin/jpower.bin', 'bin/secret.bin'))

_CAPTIONS = {'image': 'Picture', 'answer': 'Answer', 'series': 'Series', 'tier': 'Difficulty', 'number': 'Number',
             'colours': 'Colours', 'first colour': 'First colour'}
_HIDDEN = {'kind', 'parameters', 'header bytes'}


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
    return [(name, value.replace('|', ' ')) for key, value in record.fields if (name := caption(key))]


def label(record) -> str:
    """'3: One Piece'; numbers without a meaning are left out."""
    number, _, text = record.label.partition(': ')
    text = re.sub(r'^(unlock bit|header|series|kind) .*$', '', text)
    text = text.replace('ping-pong blend', 'back and forth').replace('rotate', 'cycle')
    text = text.replace('|', ' ')
    return f'{number}: {text}' if text and text != '—' else number

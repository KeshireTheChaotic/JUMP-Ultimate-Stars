"""Plain words for hitboxes and what they do to the character they touch.

Sources: main 0207D440 (a hitbox type below 0x100 is one of 14 shared records at
0x0209FC2C with the flags 0x0209FB84, otherwise a row of the character's own
table), 0207FBD0 (priority), 02080F14 (damage, gauge, status), ov06 0215AF34
(reaction), ov06 0215859C / 02158ED0 with the handlers 0x02171168 (statuses).
"""
from __future__ import annotations

from app import event_copy
from jus_formats import collisionwork
from jus_package import movecombat

#: Shared hitbox types, by the flags the game gives them.
SHARED = {
    0: 'Body (can be hit)', 1: 'Shared attack, 10 damage', 4: 'Item pick-up', 6: 'Floor',
    7: 'Ledge to hold on to', 8: 'Ledge to hold on to (2)', 9: 'Looks for ledges to hold on to',
    12: 'Pushes others away',
}
SHARED_COUNT = 14

#: Every status a hit or item can give; the harmful ones end the other way round (negative numbers).
STATUSES = {
    **event_copy.STATUSES,
    0x12: 'Paralysed', 0x13: 'Poisoned: HP drains', 0x14: 'Left and right swapped',
    0x15: 'Walks without stopping', 0x16: 'Slow walking', 0x17: 'Knocked out when time runs out',
    0x18: 'Cannot switch Koma', 0x19: 'Cannot call supports', 0x1A: 'Cannot attack',
    0x1B: 'Cannot guard', 0x1C: 'Screen turns white', 0x1D: 'Screen turns black',
    0x1E: 'Walks without stopping, HP drains', 0x1F: 'Keeps falling asleep', 0x20: 'Frozen in place',
    0x22: 'Cannot move or jump',
}
HARMFUL = range(0x12, 0x23)

#: Reaction of the character that is hit: pose and movement of the 16 original routes.
REACTIONS = (
    'Pushed back, pose 1', 'Pushed back, pose 2', 'Pushed back, pose 3',
    'Pushed back, keeps turning', 'Goes down', 'Knocked down, can recover', 'Knocked down, twice as long',
    'Pushed back, pose 4', 'Stunned in the same pose', 'Grabbed, pose 1', 'Grabbed, pose 2',
    'Grabbed, pose 3', 'Grabbed, pose 4', 'Other hit 1', 'Other hit 2', 'Other hit 3',
)


def reactions() -> dict[str, int]:
    return {text: i for i, text in enumerate(REACTIONS)}


def priorities() -> dict[str, int]:
    """0 marks a box that is hit; 1-7: the attack with the higher number wins."""
    return {'Does not attack': 0, **{f'Attack, strength {n}': n for n in range(1, 8)}}


def statuses() -> dict[str, int]:
    """Harmful statuses are stored as negative numbers, helpful ones as positive."""
    return {'None': 0, **{name: -i if i in HARMFUL else i for i, name in sorted(STATUSES.items())}}


def status(value: int) -> str:
    name = STATUSES.get(abs(value), f'Status {abs(value)}')
    return 'None' if not value else name if (value < 0) == (abs(value) in HARMFUL) else f'{name} (other kind)'


def with_current(choices: dict[str, int], value: int, text: str | None = None) -> tuple[dict[str, int], str]:
    """The choices plus the stored value when it has no entry, and the entry to show."""
    current = next((k for k, v in choices.items() if v == value), None)
    if current is None:
        current = text or f'Number {value}'
        choices = {**choices, current: value}
    return choices, current


def summary(record) -> str:
    """'12 damage, pushed back, pose 1, poisoned'."""
    v = record.field_values()
    parts = [f'{v["base_damage"]} damage' if v['base_damage'] >= 0 else f'heals {-v["base_damage"]}']
    if v['class']:
        parts.append(REACTIONS[v['reaction']].lower() if v['reaction'] < 16 else 'other reaction')
    if v['status']:
        parts.append(status(v['status']).lower())
    return ', '.join(parts)


def hit_name(work_id: int) -> str:
    if work_id >= collisionwork.AUTHORED_WORK_BASE:
        return f'Hit {work_id - collisionwork.AUTHORED_WORK_BASE + 1}'
    return SHARED.get(work_id, f'Other shared box {work_id}')


def hit_choices(root, form) -> dict[str, int]:
    """Everything a hitbox of this character can do."""
    out = {hit_name(i): i for i in range(SHARED_COUNT)}
    table = movecombat.col_table(root, form)[1] if form and root is not None else None
    for i in range(table.count if table is not None else 0):
        ident = collisionwork.AUTHORED_WORK_BASE + i
        out[f'{hit_name(ident)}: {summary(table.col_record(i))}'] = ident
    return out

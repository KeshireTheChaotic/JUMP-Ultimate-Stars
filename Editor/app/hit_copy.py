"""Plain words for hitboxes and what they do to the character they touch.

Sources: main 0207D440 (a hitbox type below 0x100 is one of 14 shared records at
0x0209FC2C with the flags 0x0209FB84, otherwise a row of the character's own
table), 0207FBD0 (priority), 02080F14 (damage, gauge, status), ov06 0215AF34
(reaction), ov06 0215859C / 02158ED0 with the handlers 0x02171168 (statuses),
ov06 02153CE8 (hit picture and sound word) with the values its start-up code
0x021716C0 puts at 0x02171E0C (colours) and 0x02171E1C (sizes).
"""
from __future__ import annotations

from app import event_copy
from jus_formats import chrbin, collisionwork
from jus_package import movecombat
from jus_package.project import join

#: Shared hitbox types, by the flags the game gives them.
SHARED = {
    0: 'Body (can be hit)', 1: 'Shared attack, 10 damage', 2: 'Guard', 4: 'Item pick-up', 6: 'Floor',
    7: 'Ledge to hold on to', 8: 'Ledge to hold on to (2)', 9: 'Looks for ledges to hold on to',
    11: 'Trampoline', 12: 'Pushes others away',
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


_BOTH, _BODY, _ATTACK = (True, False), (False,), (True,)
#: option bit (+0x08) -> (wording, for attacks and/or bodies, help). The bits become the flags of the
#: hitbox through 0x0209FD44 / 0x0209FDC4 / 0x0209FE44; the function that reads each flag is named.
OPTIONS = (
    (0x000004, 'Cannot be hit', _BODY, 'Attacks pass through.'),                              # 0207B7F0
    (0x000008, 'Other characters pass through', _BODY, ''),                                   # 0207FBD0
    (0x000001, 'Breaks a guard', _ATTACK, ''),                                                # 020808C0
    (0x000020, 'Works only once', _ATTACK, 'The hitbox is gone after its first hit. This also ends a projectile.'),
    (0x000004, 'Does not clash with other attacks', _ATTACK, ''),                             # 0207FBD0
    (0x000002, 'Catches attacks that are not stronger', _ATTACK,                              # 0207FBD0
     'It does no damage itself. Projectiles are not caught.'),
    (0x000200, 'Pushes away from where the attacker stands', _ATTACK,                         # 02080F14
     'Otherwise it pushes the way the attacker faces.'),
    (0x000400, 'Has the type of the X special', _ATTACK,                                      # 020823E4
     'Power, Knowledge or Laughter of that special attack instead of the character.'),
    (0x000800, 'Has the type of the Up + X special', _ATTACK,
     'Power, Knowledge or Laughter of that special attack instead of the character.'),
    (0x002000, 'Only hits characters on the ground', _ATTACK, ''),                            # 02080F14
    (0x200000, 'Does not hit items, boxes and bombs', _ATTACK, ''),                           # 020809C8
    (0x001000, 'Grabs one character', _ATTACK, 'It cannot grab while it already holds one.'),    # 02081AB0
    (0x004000, 'Grabs every character it hits', _ATTACK, ''),
    (0x080000, 'Nothing can hit the grabbed character', _ATTACK, ''),                         # 0207BF50
    (0x100000, 'Only hits the character it holds', _ATTACK, 'While it holds nobody, it hits everyone.'),   # 0207D440
    (0x008000, 'Gives the lost HP to the attacker', _ATTACK, ''),                             # 02080F14
    (0x010000, 'Gives the lost gauge to the attacker', _ATTACK, ''),
    (0x400000, 'Breaks a stage wall at once', _ATTACK, ''),                                   # 0207E664
    (0x040000, 'Works on the attacker itself', _ATTACK, ''),                                  # 0207D440
    (0x000040, 'Projectile ends on the ground', _BOTH, ''),                                   # ov06 0216F398
    (0x000080, 'Projectile ends on thin floors too', _BOTH, 'Floors a character can jump up through.'),
)

#: Hit pictures 0-15: the animation for a normal hit (ov06 0x02171E6C). 0x02092E68 sorts them for the
#: abilities that change damage: 0 and 1 are strikes, 2-11 blades, the rest neither.
PICTURES = (*range(0x210000, 0x21000C), 0x23000E, 0x23000F, 0x220010, 0x230014)
WORDS = range(0x240000, 0x240023)       # sound words above the hit, efc/comm_g.aar
OWN_PICTURE = 0x40                      # from here on: row of the character's own table (chr/effect)
WORD_SIZES = {'Full size': 0, '60%': 1, '80%': 2, 'Full size (2)': 3}
WORD_COLOURS = {'Red': 0, 'Blue': 1, 'Green': 2, 'Yellow': 3, 'White': 4, 'Orange': 5, 'Pink': 6}
FLASHES = {'None': 0, 'Flash 1': 1, 'Flash 2': 2, 'Flash 3': 3}        # main 0x0209FEE4


def options(attack: bool) -> list[tuple[int, str, str]]:
    return [(bit, text, tip) for bit, text, kinds, tip in OPTIONS if attack in kinds]


def _own(own) -> dict[str, int]:
    return {f'Own picture {i + 1}': OWN_PICTURE + i for i in range(len(own))}


def pictures(own=()) -> dict[str, int]:
    names = [f'Strike {n}' for n in (1, 2)] + [f'Blade {n}' for n in range(1, 11)] + [f'Other {n}' for n in range(1, 5)]
    return {'None': -1, **{text: i for i, text in enumerate(names)}, **_own(own)}


def words(own=()) -> dict[str, int]:
    return {'None': -1, **{f'Word {i + 1}': i for i in range(len(WORDS))}, **_own(own)}


def picture_animation(value: int, own=(), word: bool = False) -> int:
    """Animation id behind a stored picture or sound word; 0 for none."""
    if value >= OWN_PICTURE:
        return own[value - OWN_PICTURE] if value - OWN_PICTURE < len(own) else 0
    table = WORDS if word else PICTURES
    return table[value] if 0 <= value < len(table) else 0


def own_pictures(root, form) -> tuple[int, ...]:
    """Animation ids of the character's own hit pictures (chr/effect, 8 bytes a row)."""
    member = f'chr/effect/{form}.bin'
    path = join('chr/ChrBin.aar', member)
    if root is None or not form or not root.exists(path):
        return ()
    table = chrbin.parse(root.read(path), member)
    return tuple(table.effect_record(i).animation_id for i in range(table.count)) if table.stride == 8 else ()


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

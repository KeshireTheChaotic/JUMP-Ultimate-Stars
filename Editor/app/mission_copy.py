"""Plain names for battle rules, goals and times of J-Galaxy missions.

A mission or battle record keeps its rule at +0x76, a row of bin/rulemess.bin
(main 0207538C; ov01 RuleData 021643A4). That file holds the text the player
sees and whether the time (+0x7A) is in seconds. The names below only shorten
that text. +0x79 is the number of computer players.

Rule n starts as battle rule n + 9 (ov06 0x02170D9C); what the numbers at +0x70
and +0x78 do is read in the starts of those rules (0x0215071C, 0x021507D8,
0x02150ACC, 0x02150B60, 0x02150CE4) and in BattleMapLoadItem 0x021644C4.
"""
from __future__ import annotations

import struct

from jus_formats import battleai, bintables, gametables
from jus_package.project import join

RULES = (
    'Points', 'Last one standing', 'J-Symbols', 'Tutorial', 'Collect all items', 'Keep the target item',
    'Destroy all walls', 'KO the target character', 'KO with the given attack', 'Make all opponents the same',
    'Protect your friends', 'Do not get hit', 'Treasure boxes', 'Points against your own deck',
    'Points with changed status', 'Catch the opponent', 'Last one standing (2)', 'Collect all items (2)',
    'Points (2)', 'Last one standing (3)', 'J-Symbols (2)', 'KO the target character (2)',
)
RULE_TABLE = 'bin/rulemess.bin'


#: rule -> (caption, help) of the number at +0x70. Times are in frames, 60 a second.
_RULE_NUMBER = {
    4: ('Items to collect', '0 means 1.'), 17: ('Items to collect', '0 means 1.'),
    5: ('Hold the item for (frames)', '60 frames are one second. 0 means 863 frames.'),
    10: ('Protect for (frames)', '60 frames are one second. 0 means 3 minutes.'),
    11: ('Avoid hits for (frames)', '60 frames are one second. 0 means 3 minutes.'),
    14: ('Points of the opponents', 'Points the opponents start with.'),
}
#: rules that place J-Symbols or target items; +0x78 picks their look (item/symbolNN.aar)
_LOOK_RULES = (2, 4, 5, 17, 20)
LOOKS = 11
#: 0x0217329C: behaviours of a computer player that can be switched off (bits 9, 15 and 16 are not read)
SWITCHED_OFF = (
    (10, 'Moving around'), (11, 'Jumping'), (12, 'Dashing'), (13, 'Guarding and countering'),
    (14, 'Rolling after a knockdown'), (0, 'Attacks with B'), (1, 'Attacks with Y'), (2, 'B in the air'),
    (3, 'Y in the air'), (5, 'Down + B'), (6, 'Down + Y'), (7, 'Follow-up attacks'),
    (8, 'Changing characters to attack'), (4, 'Special attacks'), (17, 'Ultimate Action'),
    (18, 'Calling support characters'), (19, 'Changing characters'), (20, 'Collecting items'),
    (21, 'Using objects of the stage'),
)
TEAMS = {'With the player': 0, 'Team 2': 1, 'Team 3': 2, 'Team 4': 3}
OWN_DECK = -1


def rule_number(number: int) -> tuple[str, str] | None:
    return _RULE_NUMBER.get(number)


def rule_item(number: int) -> tuple[str, dict[str, int]] | None:
    """(caption, choices) of the item a rule uses; None when the rule has none."""
    if number in _LOOK_RULES:
        return 'Look of the item', {f'Look {i + 1}': i for i in range(LOOKS)}
    if number == 12:                             # 0x021644C4: item kind 2 n + 8 in every box
        from app.event_copy import ITEMS
        return 'Item in the boxes', {text: (kind - 8) // 2 for kind, text in ITEMS.items() if kind % 2 == 0}
    return None


def decks(root, folder: str) -> dict[str, int]:
    """Names of the built-in decks of one folder of deck/Deck.aar."""
    out = {}
    try:
        for entry in root.archive('deck/Deck.aar').entries:
            head, _, name = entry.name.rpartition('/')
            if head == f'deck/{folder}' and name[:3].isdigit():
                title = bintables.parse_deck(entry.payload()).name or 'Deck'
                out[f'{int(name[:3])}: {title}'] = int(name[:3])
    except (AttributeError, OSError, KeyError, ValueError):
        return {}
    return out


def personalities(root) -> dict[str, int]:
    """'12: <profile title>, strength 5'. The game takes the row of ai_param.bin from the same number as the
    profile title (player record +0x34); +0x2E is the strength a computer player starts with, at most 7."""
    try:
        params = battleai.parse_ai_param(root.read(join('chr/ChrBin.aar', 'chr/ai/ai_param.bin')))
    except (AttributeError, OSError, KeyError, ValueError):
        return {}
    try:
        titles = [r.label.partition(': ')[2] for r in gametables.view('bin/pname.bin', root.read('bin/pname.bin')).records]
    except (AttributeError, OSError, KeyError, ValueError):
        titles = []
    return {f'{i}: {titles[i] if i < len(titles) else "Personality"}, strength {min(params.difficulty(i), 7)}': i
            for i in range(params.count)}


def rule(number: int) -> str:
    return f'{number}: {RULES[number]}' if 0 <= number < len(RULES) else f'{number}: Unknown rule'


def rule_text(root, number: int) -> str:
    """What the game tells the player about this rule."""
    try:
        lines = bintables.grouped_text(root.read(RULE_TABLE), 4, (0, 1, 2))[number]
    except (AttributeError, OSError, KeyError, ValueError, IndexError):
        return ''
    return ' '.join(line.replace('|', ' ').strip() for line in lines if line)


def in_seconds(root, number: int) -> bool | None:
    """None when the game's list cannot be read."""
    try:
        return struct.unpack_from('<I', root.read(RULE_TABLE), number * 16 + 12)[0] == 1
    except (AttributeError, OSError, KeyError, struct.error):
        return None


def time_text(root, rule_number: int, value: int) -> str:
    """Length of the battle: value * 60 frames, or (value + 1) * 144 - 1 for the other rules (main 0207538C)."""
    seconds = in_seconds(root, rule_number)
    if seconds is None:
        return ''
    total = value if seconds else ((value + 1) * 144 - 1) / 60
    return f'= {int(total) // 60}:{int(total) % 60:02d} minutes'


def goal(goals, number: int) -> str:
    """'7: Make 1 ring-out KO!'"""
    if number in (-1, 0xFFFF):
        return '-1: No goal text'
    entry = goals.get(number) if goals else None
    return f'{number}: {entry.display}' if entry else f'{number}: Not in the game data'


def goal_check(entry) -> str:
    """What the game counts for a goal; '' when only its text is known (jus_formats.clearlist)."""
    if entry is None or entry.predicate is None:
        return ''
    text = {0x01: 'a count of at least {0}', 0x08: 'the stage clock at {0} seconds or less',
            0x11: 'the best score of the opponents below {0}', 0x12: 'an own score of at least {0}',
            0x1D: 'a battle of at most {0} seconds', 0x1E: 'a battle of at least {0} seconds'}.get(entry.predicate)
    return f'The game checks {text.format(entry.value)}.' if text else ''


class Problem(ValueError):
    """A problem worded for the user."""


def leading(text: str, caption: str = '') -> int:
    """Number in front of a choice such as '12: Wall Breaker', or a plain number."""
    try:
        return int(str(text).split(':')[0].strip())
    except ValueError:
        raise Problem(f'{caption}: enter a whole number.' if caption else 'Enter a whole number.') from None


def problem(exc: Exception, otherwise: str) -> str:
    """Text for an error box; the checks of the file formats are worded for developers."""
    return str(exc) if isinstance(exc, Problem) else otherwise

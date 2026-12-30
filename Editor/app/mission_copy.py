"""Plain names for battle rules, goals and times of J-Galaxy missions.

A mission or battle record keeps its rule at +0x76, a row of bin/rulemess.bin
(main 0207538C; ov01 RuleData 021643A4). That file holds the text the player
sees and whether the time (+0x7A) is in seconds. The names below only shorten
that text. +0x79 is the number of computer players.
"""
from __future__ import annotations

import struct

from jus_formats import bintables

RULES = (
    'Points', 'Last one standing', 'J-Symbols', 'Tutorial', 'Collect all items', 'Keep the target item',
    'Destroy all walls', 'KO the target character', 'KO with the given attack', 'Make all opponents the same',
    'Protect your friends', 'Do not get hit', 'Treasure boxes', 'Points against your own deck',
    'Points with changed status', 'Catch the opponent', 'Last one standing (2)', 'Collect all items (2)',
    'Points (2)', 'Last one standing (3)', 'J-Symbols (2)', 'KO the target character (2)',
)
RULE_TABLE = 'bin/rulemess.bin'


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

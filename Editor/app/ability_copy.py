"""Plain details of the passive Koma abilities, by their number in bin/ability.bin.

The game's own description is shown first; this adds amounts the description
leaves out. Source: the handlers listed with their addresses in
jus_package.passivekoma (main 02077768, 020823E4, ...). Abilities with nothing
to add are left out.
"""
from __future__ import annotations

DETAILS = {
    1: 'Two more jumps in the air.',
    9: 'Damage is 25% lower.',
    10: 'Damage is 25% lower.',
    11: 'Strikes do 25% more damage to this character.',
    12: 'Blades do 25% more damage to this character. The description in the game says the opposite.',
    13: 'Damage is 25% lower.',
    14: 'Attacks do 20% more damage while health is at 25% or less.',
    20: 'Shock lasts twice as long.',
    21: 'Special attacks do 25% more damage to this character.',
    22: 'The guard withstands twice as much.',
    23: 'Strong hits knock the character back half as far.',
    24: 'Strong hits knock the character back one and a half times as far.',
    39: 'Starts with the third hit in a row.',
    41: 'Counts the hits this character takes, from the third hit in a row.',
    43: 'Low means 25% or less.',
    48: 'The next special attack has to follow within 432 frames, about 7 seconds.',
    49: 'Together with the Effort and Victory Koma it makes a Super Tag possible.',
    50: 'Together with the Friendship and Victory Koma it makes a Super Tag possible.',
    51: 'Together with the Friendship and Effort Koma it makes a Super Tag possible.',
}


def description(ability) -> str:
    """The game's own text, or '' where the game only has it in Japanese."""
    text = ' '.join(line.replace('|', ' ').strip() for line in ability.description_lines if line)
    return text if text.isascii() else ''


def detail(ability) -> str:
    return DETAILS.get(ability.id, '')

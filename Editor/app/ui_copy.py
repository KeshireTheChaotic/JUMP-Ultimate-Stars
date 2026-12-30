"""Plain wording for everything the Editor shows.

The window never shows addresses, file-format names, stored field names or
hexadecimal numbers. Code that needs them keeps them; this module turns them
into words. Never change stored field names, values or identifiers here.
"""
from __future__ import annotations

import re

SECTION_TITLES = {
    'Original move text': 'Move details',
    'D-pad movement / stance': 'Movement and stance',
    'Unnamed base action': 'Other animation',
    'Other state transition': 'Other movement behavior',
    'Authored dynamic geometry (GenerateID)': 'Effect movement',
    'Original dynamic geometry': 'How the projectile moves',
    'Koma references': 'Available on these Koma',
    'Shot source': 'Projectiles',
    'Koma evolution / purchase': 'Koma upgrades and costs',
    'Moves (BIN / ALMT)': 'Moves and abilities',
    'Card (bin/koma.bin)': 'Koma properties',
    'Source-backed loose backgrounds': 'Background artwork',
    'Sprite frame preview — read-only': 'Sprite preview',
    'Mode-selection explanations': 'Menu help messages',
}

LABELS = {
    'fps': 'Playback rate',
    'Move ID': 'Animation',
    'ID': 'Number',
}

#: Stored animation property -> what it does.
FIELD_NAMES = {
    'BoundsIndex': 'Sprite frame',
    'TextureID': 'Image',
    '2DPos': 'Position',
    'Position': 'Position (3D)',
    'Scale': 'Size',
    '2DRot': 'Rotation',
    'Color': 'Color tint',
    'Alpha': 'Opacity',
    'DrawPrio': 'Draw order',
    'GenerateID': 'Spawn effect',
    'ParentLink': 'Follow parent',
    'Disp': 'Visible',
    'HFlip': 'Mirror horizontally',
    'VFlip': 'Mirror vertically',
    'ZWriteEnable': 'Hide what is behind',
    'ZTestEnable': 'Can be hidden by others',
    'LifeType': 'Effect lifetime',
    'PatternNo': 'Image frame',
    'BlendMode': 'Blending',
    'Marker': 'Jump label',
    'EffectFlags': 'Effect options',
    '2DScale': 'Size (2D)',
    '2DColor': 'Color (2D)',
    'NoteTrack': 'Events',
}

#: One sentence of help for a property, or nothing when the name says it all.
FIELD_HELP = {
    'BoundsIndex': 'Which frame of the image is shown.',
    'TextureID': 'The sprite image this part uses.',
    'GenerateID': 'The effect that appears when playback reaches this frame.',
    'Marker': 'A label that events can jump to. An automatic jump goes to its label right away.',
    'ParentLink': 'When on, the effect moves together with the character.',
    '2DPos': 'Distance from the character\'s origin, in pixels.',
    'DrawPrio': 'Effects with a higher number are further back.',
    'Alpha': '1 is solid and 0 is invisible.',
    'NoteTrack': 'Things that happen at a certain frame: movement, sounds, jumps and actions.',
}


def field_label(field: str) -> str:
    for prefix, caption in (('CollisionRect', 'Hitbox area'),
                            ('CollisionEnable', 'Hitbox on'),
                            ('CollisionType', 'Hitbox effect')):
        if field.startswith(prefix) and field[len(prefix):].isdigit():
            return f'{caption} {int(field[len(prefix):]) + 1}'
    return FIELD_NAMES.get(field, field)


def field_help(field: str) -> str | None:
    if field.startswith('CollisionType'):
        return 'What happens to a character hit by this box.'
    if field.startswith('CollisionRect'):
        return 'Edges of the box in pixels, measured from the character\'s origin.'
    return FIELD_HELP.get(field)


def part_name(node: str) -> str:
    """'SP01' -> 'Sprite 1', 'GN02' -> 'Effect 2'.

    In all 1,083 character and effect animation files every SP node carries
    the image properties and every GN node carries the spawned effect.
    """
    m = re.fullmatch(r'(SP|GN)(\d+)', node or '')
    if not m:
        return node
    return f"{'Sprite' if m.group(1) == 'SP' else 'Effect'} {int(m.group(2))}"


def track_label(text: str) -> str:
    """Timeline caption for a stored property or part name; other captions pass through."""
    named = part_name(text)
    return named if named != text else field_label(text)


def label(text: str) -> str:
    """Translate captions only; stored names and values stay as they are."""
    if not isinstance(text, str):
        return text
    for table in (LABELS, SECTION_TITLES, FIELD_NAMES):
        if text in table:
            return table[text]
    return text


#: Wording that must never reach the window (also used by the wording test).
TECHNICAL = re.compile(
    r'FUN_[0-9A-Fa-f]{6,}|DAT_[0-9A-Fa-f]{6,}|\b0x[0-9A-Fa-f]+|\+0x|\bov\d\d\b|\bARM[79]\b|'
    r'\b(?:ALMT|ALTM|ALAR\d?|ALOD|ALFT|DSIG|DSTX|DSCP|NCCL|AIPM|AIMV|SSAR|SDAT|CP932|Shift-JIS|UTF-16\w*|'
    r'RGB555|NoteTrack|GenerateID|ParentLink|DrawPrio|EffectFlags|BoundsIndex|TextureID|Collision(?:Rect|Type|Enable)\d*|'
    r'chara_action|POWCNT\w*|BGxCNT|OAM|VRAM|MDF|InfoDeck|CommonInfo|[1-8]bpp|hex|opcode|struct|bitmask|'
    r'handler|callback|vtable|provenance|payload|bytes?|raw|chr/col|chr/shot)\b')


def is_technical(text: str) -> bool:
    return bool(TECHNICAL.search(text or ''))

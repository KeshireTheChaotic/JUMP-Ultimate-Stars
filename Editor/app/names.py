"""Readable names for animations, effects and images.

An animation id holds its owner in the upper part and its number in the lowest
byte. In the 534 character files and the 4 shared effect files every file has
one owner and no number occurs twice, so "file #number" names exactly one
animation. An image is named after its own file.
"""
from __future__ import annotations

from jus_formats import bintables, roster
from jus_package.project import split


def number(rid: int) -> int:
    """Number of an animation inside its file."""
    return rid & 0xFF


def stem(path: str | None) -> str:
    """'chr/ChrArc.aar|chr/bb_b_01.aar|bb_b_01_e00_.dtx' -> 'bb_b_01_e00'."""
    if not path:
        return ''
    name = split(path)[-1].rsplit('/', 1)[-1]
    return name.rsplit('.', 1)[0].rstrip('_')


def animation(editor, rid: int | None, path: str | None = None) -> str:
    """'bb_b_01_e0 #56'; says so when the animation is not in the game data."""
    if not rid:
        return 'None'
    if path is None:
        entry = (getattr(editor, '_effect_moves', None) or {}).get(rid)
        path = entry[2] if entry else None
    return f'{stem(path)} #{number(rid)}' if path else f'#{number(rid)} (not found)'


def image(editor, rid: int | None) -> str:
    """Name of the image file with this id."""
    if not rid:
        return 'None'
    index = getattr(editor, 'index', None)
    ref = index.sprite_ref(rid) if index is not None and hasattr(index, 'sprite_ref') else None
    return stem(ref.dstx_path) if ref else f'#{number(rid)} (not found)'


def series(root, prefix: str) -> str:
    """'db' -> 'Dragon Ball', from the game's own list of titles; '' when it has none.

    bin/title.bin holds the titles of the series ids 1..42 in order.
    """
    titles = getattr(root, '_series_titles', None)
    if titles is None:
        try:
            titles = [s.replace('|', ' ') for s in bintables.text_table(root.read('bin/title.bin'))]
        except (AttributeError, OSError, KeyError, ValueError):
            titles = []
        try:
            root._series_titles = titles
        except AttributeError:
            pass
    known = roster.KOMA_SERIES_PREFIXES
    index = known.index(prefix) - 1 if prefix in known else -1
    return titles[index] if prefix and 0 <= index < len(titles) else ''


def stage(root, stem: str | None) -> str:
    """'bg_db' -> 'Dragon Ball'; stages without a series keep their short name."""
    if not stem:
        return ''
    short = stem.removeprefix('bg_')
    old = short.startswith('old_')
    short = short.removeprefix('old_')
    return (series(root, short) or f'Stage {short}') + (' (old)' if old else '')


def koma(root, index: int) -> str:
    """'Sena', the name of a Koma in the game's own list; 'Koma 12' when it has none."""
    titles = getattr(root, '_koma_titles', None)
    if titles is None:
        try:
            titles = [' '.join(s.replace('|', ' ').split()) for s in bintables.koma_names(root)]
        except (AttributeError, OSError, KeyError, ValueError):
            titles = []
        try:
            root._koma_titles = titles
        except AttributeError:
            pass
    return (titles[index] if 0 <= index < len(titles) else '') or f'Koma {index}'

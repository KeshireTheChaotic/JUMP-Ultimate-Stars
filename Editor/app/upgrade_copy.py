"""Plain wording for the J-Power upgrades (bin/jpower.bin) and the secrets (bin/secret.bin).

ov05: 021646F4 stores what an upgrade unlocks and picks the message that names its kind
(bin/commwin.bin 0, 2..11), 02164234 tests the same bits, 0216458C holds the conditions.
Kind 2 sets the bit that upgrades with the same number at +1 wait for (02164434, 021649CC),
so it opens a branch in the upgrades of another Koma. Save progress bit 0x20 (kind 7) is set
when the J-Quiz is left (main 0206F2A4).
Secrets: entries 0..5 belong to the figures drawn in the opening (ov00 0214E6D0), 6..10 to a
number of battles (ov00 topmenu, main 02075A0C); a galaxy's bit shows the sixth goal of its
missions in the goal list (ov01 0214E6E8).
"""
from __future__ import annotations

import struct

from app import names
from jus_formats import bintables, gametables, jpower
from jus_formats.progression import GalaxyGraph
from jus_package.project import join

KINDS = {1: 'Koma', 2: 'Branch', 3: 'Planet', 4: 'Stage', 5: 'Helper', 6: 'Deck', 7: 'J-Quiz', 8: 'Demo scene',
         9: 'Music', 10: 'Series encyclopedia', 11: 'Hidden goals'}
GRAPH = join('jgalaxy/jgalaxy.aar', 'jgalaxy/jgalaxy.bin')
FIGURES = 6


def _clean(text: str) -> str:
    return ' '.join(text.replace('|', ' ').split())


def _listed(root, path: str, index: int, group: int = 1) -> str:
    """Entry of a plain text list (bin/stage.bin has a second number per entry)."""
    blob = root.read(path)
    rows = bintables.text_table(blob) if group == 1 else [r[0] for r in bintables.grouped_text(blob, group, (0,))]
    return rows[index]


def _record(root, path: str, index: int) -> str:
    return gametables.view(path, root.read(path)).records[index].label.partition(': ')[2]


def galaxy(root, index: int) -> str:
    try:
        name = GalaxyGraph.parse(root.read(GRAPH)).galaxy_name(index)
    except (AttributeError, OSError, KeyError, ValueError, IndexError):
        name = ''
    return _clean(name) if name.strip().isprintable() and name.strip() else f'Galaxy {index + 1}'


def _planet(root, bit: int) -> str:
    """ov05 021646F4 kind 3: the planet with unlock kind 2 (+0x43) and this number at +0x30."""
    blob = root.read(GRAPH)
    count, start = struct.unpack_from('<H', blob, 2)[0], struct.unpack_from('<I', blob, 0xC)[0]
    for p in range(start, start + count * 0x48, 0x48):
        if blob[p + 0x43] == 2 and struct.unpack_from('<h', blob, p + 0x30)[0] == bit:
            return blob[p:blob.index(b'\0', p)].decode('cp932', 'replace')
    return ''


def target(root, catalog, cell) -> str:
    """'Stage: Namek', what the upgrade unlocks."""
    n, kind = cell.target_id, cell.kind
    try:
        if kind == 1:
            name = f'{names.koma(root, n)} (#{n})'
        elif kind == 2:
            owner = catalog.branch_target(n)
            name = f'an upgrade of {names.koma(root, owner)} (#{owner})' if owner is not None else ''
        elif kind == 3:
            name = _planet(root, n)
        elif kind == 4:
            name = _listed(root, 'bin/stage.bin', n, 2)
        elif kind == 5:
            name = _listed(root, 'bin/infoname.bin', n + 1)
        elif kind == 6:
            name = bintables.parse_deck(root.read(join('deck/Deck.aar', f'deck/smpl/{n:03d}.bin'))).name
        elif kind == 7:
            name = f'harder questions about {_listed(root, "bin/title.bin", n)}'
        elif kind in (8, 9, 10):
            name = _record(root, {8: 'bin/demo.bin', 9: 'bin/bgm.bin', 10: 'bin/piece.bin'}[kind], n)
        elif kind == 11:
            name = galaxy(root, n)
        else:
            name = ''
    except (AttributeError, OSError, KeyError, ValueError, IndexError, struct.error):
        name = ''
    return f'{KINDS.get(kind, "Other")}: {_clean(name) or n + 1}'


def conditions(root, catalog, cell) -> list[str]:
    """What the player must have done before the upgrade can be bought."""
    out = []
    earlier = catalog.before(cell)
    if earlier is not None:
        out.append(f'Buy “{target(root, catalog, earlier)}” first')
    if cell.gate_raw:
        source = catalog.branch_source(cell.gate_raw)
        out.append('Buy the branch' + (f' in the upgrades of {names.koma(root, source)} (#{source})'
                                       if source is not None else ' that opens it'))
    if cell.kind == 2 and (owner := catalog.branch_target(cell.target_id)) is not None:
        out.append(f'Own {names.koma(root, owner)} (#{owner})')
    elif cell.kind in (7, 8, 9):
        out.append({7: 'Play the J-Quiz once', 8: 'See the demo scene once', 9: 'Hear the music once'}[cell.kind])
    return out


def costs(cell) -> str:
    """'30 of kind 1, 20 of kind 2'."""
    return ', '.join(f'{price} of kind {i}' for i, price in enumerate(cell.prices, 1) if price) or 'Free'


def upgrade_list(root, blob: bytes) -> list[gametables.Record]:
    catalog = jpower.parse(blob)
    out = []
    for row in catalog.rows:
        cells = [c for c in row.cells if c.kind]
        fields = []
        for c in cells:
            needs = conditions(root, catalog, c)
            fields.append((target(root, catalog, c), '. '.join([f'Costs {costs(c)}' if any(c.prices) else 'Free', *needs])))
        out.append(gametables.Record(f'{row.index}: {names.koma(root, row.root_card)} (#{row.root_card})', fields))
    return out


def secret_list(root, blob: bytes) -> list[gametables.Record]:
    out = []
    for i in range(len(blob) // 8):
        kind, battles, ident, _unread = struct.unpack_from('<hHHH', blob, 8 * i)
        if i < FIGURES:
            title, fields = f'Figure {i + 1} drawn in the opening', []
            fields.append(('Unlocks', f'{names.koma(root, ident)} (#{ident})' if kind == 0 else 'Nothing'))
        else:
            title = f'After {battles} battles' if battles else 'From the start'
            fields = [('Shows', f'The sixth goal of the missions in {galaxy(root, ident)}' if kind == 1 else 'Nothing')]
        out.append(gametables.Record(f'{i}: {title}', fields))
    return out


def secret_settings(root, blob: bytes, index: int):
    """(caption, offset, layout, lowest, highest, choices or None) of the numbers that can be changed."""
    kind = struct.unpack_from('<h', blob, 8 * index)[0]
    if index < FIGURES:
        count = len(bintables.koma_names(root))
        komas = {f'{names.koma(root, i)} (#{i})': i for i in range(count)}
        return [('Koma', 8 * index + 4, '<H', 0, count - 1, komas)] if kind == 0 else []
    if kind != 1:
        return []
    galaxies = {galaxy(root, i): i for i in range(GalaxyGraph.parse(root.read(GRAPH)).galaxy_count)}
    return [('Battles needed', 8 * index + 2, '<H', 0, 9999, None),
            ('Galaxy', 8 * index + 4, '<H', 0, len(galaxies) - 1, galaxies)]

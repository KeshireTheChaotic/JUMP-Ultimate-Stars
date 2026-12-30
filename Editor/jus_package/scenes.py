"""Stage and screen resource discovery (no GUI dependencies).

Stages (``stage/stage.aar``) group per stem ``bg_xx``:
``bg_xx.aar`` (background layers), ``bg_xx_gimmick.aar`` (optional),
``bg_xx.bin`` / ``.mob`` (stage geometry, physics and spawns; see
:mod:`jus_formats.stagephysics`) and ``.cam`` (camera, not decoded).

Screens are the menu/scene archives (title, topmenu, deckmake, …) holding
ALTM layers, DSIG tile sheets, DSTX 0x05/0x06 layouts and nested archives.

Background layers are ALTM maps paired with a same-stem ``.dig`` DSIG or a
DSTX with an embedded DSIG (see :mod:`jus_package.tilemap`).
"""
from __future__ import annotations

import re
from dataclasses import dataclass, field

from jus_formats import altm as altmmod, dsig as dsigmod, dstx as dstxmod, sprite as spritemod

from .project import DataRoot, join, split
from . import tilemap, images

STAGE_ARCHIVE = 'stage/stage.aar'
#: top-level archives that belong to other workspaces
NOT_SCREENS = ('chr/', 'efc/', 'koma/', 'stage/', 'demo/')

# file-type decoder status shown in the browsers / resource tables
STATUS = {
    '.atm': ('ALTM tile map', 'Inferred'),
    '.dig': ('DSIG image', 'Direct'),
    '.dtx': ('DSTX table', 'Direct'),
    '.amt': ('ALMT animation', 'Direct'),
    '.aod': ('ALOD object list', 'Direct'),
    '.aar': ('nested archive', 'Direct'),
    '.bin': ('binary table (typed views in the Archive inspector)', 'Inferred'),
    '.cam': ('stage camera: 16-byte header + 4/5 signed point pairs (runtime consumer unknown)', 'Direct'),
    '.mob': ('stage physics & spawns', 'Direct'),
    '.ncl': ('NCCL / PALT RGB555 palette', 'Direct'),
}

# Map and tile sheet names passed together by the original ARM9 loaders.
# The keys include their outer archives so similarly named assets elsewhere
# cannot inherit a binding.
BACKGROUND_SOURCES = {
    'Commu/commu_pack.aar|Commu/friend_list03.atm':
        ('Commu/friend_list02.dtx', 'ov07 0x02151A22-0x02151A2E, tables 0x021698F8/0x02169900'),
    'Commu/commu_pack.aar|Commu/leader01.atm':
        ('Commu/leader00.dtx', 'ov07 0x0215656C, pointers 0x02169DF4/0x02169DEC'),
    'Commu/commu_pack.aar|Commu/leader_wireless01.atm':
        ('Commu/leader_wireless00.dtx', 'ov07 0x0215A2BC, pointers 0x0216A1F4/0x0216A1EC'),
    'Commu/commu_pack.aar|Commu/member_data.atm':
        ('Commu/member.dig', 'ov07 0x02157B7C, pointers 0x02169F70/0x02169F68'),
    'Commu/commu_pack.aar|Commu/member_wireless.atm':
        ('Commu/member.dig', 'ov07 0x02157B7C, pointers 0x02169F64/0x02169F68'),
    'JArena/JArena.aar|JArena/congra10.atm':
        ('JArena/congra00.dig', 'ov03 0x0215A214-0x0215A2A8, table entries 0x0215E950/0x0215E918'),
    'database/database.aar|database/home_list.atm':
        ('database/home_bg.dig', 'ov05 0x0216C038'),
    'deckcheck/deckcheck.aar|deckcheck/win_a.atm':
        ('deckcheck/win.dig', 'ov02 0x0215A038, mode 1'),
    'deckcheck/deckcheck.aar|deckcheck/win_g.atm':
        ('deckcheck/win.dig', 'ov02 0x0215A038, default mode'),
    'ending/ending.aar|ending/bg_00.atm':
        ('ending/bg.dig', 'ov00 0x0215B084'),
    'ending/ending.aar|ending/bg_01.atm':
        ('ending/bg.dig', 'ov00 0x0215B084'),
    'ending/ending.aar|ending/bg_staff_00.atm':
        ('ending/bg_staff.dig', 'ov00 0x0215E2BC'),
    'ending/ending.aar|ending/bg_staff_01.atm':
        ('ending/bg_staff.dig', 'ov00 0x0215E2BC'),
    'ending/ending.aar|ending/staff_back01.atm':
        ('ending/staff_back00.dig', 'ov00 0x0215EDBC, table 0x021619AC row 1'),
    'ending/ending.aar|ending/staff_back03.atm':
        ('ending/staff_back02.dig', 'ov00 0x0215EDBC, table 0x021619AC row 3'),
    'jgalaxy/jgalaxy.aar|jgalaxy/victory01.atm':
        ('jgalaxy/victory00.dig', 'ov01 0x0214E6E8, alternate victory branch'),
    'vscall/vscall.aar|vscall/vs00_a.atm':
        ('vscall/vs00.dig', 'ov03 0x0215B7D4, main BG1'),
    'vscall/vscall.aar|vscall/vs00_b.atm':
        ('vscall/vs00.dig', 'ov03 0x0215B7D4, sub BG1'),
}


def dtx_kind(blob: bytes) -> str:
    if blob[:4] != b'DSTX' or len(blob) < 6:
        return 'not DSTX'
    flags = blob[5]
    if flags & 0x7F == 0x03:
        return f'sprite pieces v{blob[4]}'
    if flags == 0x04:
        return 'koma panels'
    if flags in (0x05, 0x06):
        from jus_formats.dstx import parse_layout
        try:
            layout = parse_layout(blob)
            return f'v1 layout {flags:#04x}: {len(layout.panel_maps)} tile panels (maps decoded; placement unknown)'
        except ValueError as exc:
            return f'layout {flags:#04x} malformed: {exc}'
    return f'layout flags 0x{flags:02X} (needs a dedicated parser)'


@dataclass
class Layer:
    name: str                       # ALTM stem
    atm_path: str
    image_path: str | None
    map: altmmod.AltmFile
    problems: list[str] = field(default_factory=list)
    borrowed: str | None = None     # layer whose tiles were borrowed (no same-stem image)
    source: str | None = None       # original loader evidence for an explicit binding

    @property
    def size(self) -> tuple[int, int]:
        return self.map.pixel_size


def find_layers(root: DataRoot, archive: str) -> list[Layer]:
    """ALTM layers of one archive with their paired tile images."""
    arc = root.archive(archive)
    by_stem: dict[str, list] = {}
    for e in arc.entries:
        stem, ext = e.name.rsplit('/', 1)[-1].rsplit('.', 1) if '.' in e.name else (e.name, '')
        by_stem.setdefault(stem, []).append(('.' + ext, e))
    out = []
    for stem, items in sorted(by_stem.items()):
        atm = next((e for ext, e in items if ext == '.atm'), None)
        if atm is None:
            continue
        atm_path = join(archive, atm.name)
        img = next((e for ext, e in items if ext == '.dig'), None) or \
            next((e for ext, e in items if ext == '.dtx'), None)
        probs = []
        source = None
        binding = BACKGROUND_SOURCES.get(atm_path)
        if binding:
            image_name, source = binding
            try:
                img = arc.get(image_name)
            except KeyError:
                img = None
                probs.append(f'original loader image missing: {image_name} ({source})')
        elif img is None and re.search(r'_\d\d[a-z]{2}$', stem):
            # Common/chr portraits: bb_b_01aa / _01va use bb_b_01a.dig, _01ab uses
            # bb_b_01b.dig (drop the second-to-last letter).  Inferred: the tile
            # and palette counts fit for all 231 maps; the loader is not traced.
            img = next((e for ext, e in by_stem.get(stem[:-2] + stem[-1], ()) if ext == '.dig'), None)
            if img is not None:
                probs.append(f'tiles from {img.name.rsplit("/", 1)[-1]} (portrait naming rule; inferred)')
        try:
            m = altmmod.parse(atm.payload())
        except ValueError as exc:
            probs.append(f'{atm.name}: {exc}')
            continue
        if img is None and binding is None:
            probs.append('no same-stem tile image (pair unknown)')
        out.append(Layer(stem, atm_path, join(archive, img.name) if img else None, m, probs, source=source))
    # ARM9 BattleMapBG_Create 02083FCC loads resource 0x400003 (the sudden-
    # death substitute for BG slot 0) with slot 0's tiles 0x400100, which in
    # every stage archive is bg_xx_02.dtx (bg_xx_02.atm is 0x400000; the
    # suffixes run opposite to the slot numbers).
    for l in out:
        if l.image_path is None and l.source is None:
            twin = None
            exact = re.fullmatch(r'(bg_[a-z0-9_]+)_sud', l.name, re.I)
            if exact:
                twin = next((o for o in out if o.name == exact.group(1) + '_02'
                             and o.image_path), None)
            if twin is not None:
                l.image_path = twin.image_path
                l.borrowed = twin.name
                l.problems = [f'Uses the picture of {twin.name}.']        # ARM9 02083FCC
            else:
                twin = next((o for o in out if o.image_path and (o.map.width, o.map.height) ==
                             (l.map.width, l.map.height)), None)
                if twin is not None:
                    l.image_path = twin.image_path
                    l.borrowed = twin.name
                    l.problems = [f'Has no picture of its own, so the one of {twin.name} is shown.']   # same map size only
    return out


def render_layer(root: DataRoot, layer: Layer, image_path: str | None = None,
                 palette_override_paths: tuple[str, ...] | list[str] = ()):
    """Render ALTM/DSIG pixels with optional source-backed NCCL palette banks.

    NCCL palettes are shared at DS graphics-engine level. The preview applies
    only populated NCCL banks to all matching DSIG banks of that engine; no
    pixel or palette source is modified. Hardware load timing remains unknown.
    """
    path = image_path or layer.image_path
    if not path:
        return None, ['no tile image']
    try:
        from jus_formats.binary import is_dscp, dscp_unwrap
        source = root.read(path)
        if is_dscp(source):
            source = dscp_unwrap(source)
        dsig = tilemap.embedded_dsig(source)
        if dsig is None:
            return None, [f'{split(path)[-1]}: no embedded DSIG']
        if palette_override_paths:
            import copy
            from jus_formats import ncl
            colors = [list(bank) for bank in dsig.palettes]
            for palette_path in palette_override_paths:
                pal = ncl.parse(root.read(palette_path))
                if pal.bank_size != 16:
                    raise ValueError(f'{palette_path}: not a 16-color BG palette')
                for bank_index, bank in enumerate(pal.banks):
                    if bank_index < len(colors) and any(bank):
                        colors[bank_index] = list(bank)
            dsig = copy.copy(dsig)
            dsig.palettes = colors
        return tilemap.render(layer.map, dsig)
    except (ValueError, KeyError) as exc:
        return None, [str(exc)]


@dataclass
class StageSet:
    stem: str                       # e.g. 'bg_bb'
    members: dict[str, str]         # role -> resource path ('layers', 'gimmick', 'bin', 'cam', 'mob')


def stage_sets(root: DataRoot) -> list[StageSet]:
    if not (root.root / STAGE_ARCHIVE).is_file():
        return []
    arc = root.archive(STAGE_ARCHIVE)
    sets: dict[str, dict[str, str]] = {}
    shared: list[str] = []
    for e in arc.entries:
        base = e.name.rsplit('/', 1)[-1]
        m = re.match(r'(bg_[a-z0-9_]+?)(_gimmick|_floor)?\.(aar|bin|cam|mob)$', base, re.I)
        if not m:
            shared.append(join(STAGE_ARCHIVE, e.name))
            continue
        stem, suffix, ext = m.group(1), (m.group(2) or '').lower(), m.group(3).lower()
        role = suffix[1:] if suffix else ('layers' if ext == 'aar' else ext)
        sets.setdefault(stem, {})[role] = join(STAGE_ARCHIVE, e.name)
    out = [StageSet(k, v) for k, v in sorted(sets.items())]
    for path in shared:          # e.g. SuddenDeath.bin: not tied to one stage
        out.append(StageSet(split(path)[-1].split('/')[-1], {'shared': path}))
    return out


def classify_archive(root: DataRoot, path: str) -> str:
    """What a menu-folder archive holds, from its members (not its name).

    * ``screen``   ALTM backgrounds plus other scene content (nested archives,
                   sprites, palette scripts), e.g. title/title.aar;
    * ``library``  only ALTM + DSIG picture pairs, many of them (portrait /
                   comic collections such as Common/chr/chr.aar);
    * ``elements`` sprites (DSTX) or nested sprite archives but no backgrounds
                   (battle HUD parts, Common/button.aar, battle/ChrWin.aar);
    * ``data``     no image resources at all (bin/InfoDeck.aar, deck/Deck.aar).
    """
    try:
        arc = root.archive(path)
    except (ValueError, KeyError, OSError):
        return 'data'
    exts = [e.ext for e in arc.entries]
    atm, dtx, nested = exts.count('.atm'), exts.count('.dtx'), exts.count('.aar')
    if atm:
        others = len(exts) - atm - exts.count('.dig')
        return 'library' if not others and atm > 8 else 'screen'
    if dtx:
        return 'elements'
    if nested:
        for e in arc.entries:
            if e.ext == '.aar' and classify_archive(root, join(path, e.name)) != 'data':
                return 'elements'
    return 'data'


def screen_archives(root: DataRoot, kinds: tuple[str, ...] = ('screen', 'library')) -> list[str]:
    """Top-level menu/scene archives of the given kinds (see classify_archive)."""
    out = []
    for f in sorted(root.root.rglob('*.aar')):
        rel = f.relative_to(root.root).as_posix()
        if rel.lower().startswith(NOT_SCREENS):
            continue
        if classify_archive(root, rel) in kinds:
            out.append(rel)
    return out



@dataclass(frozen=True)
class ScreenSprite:
    """Resolved sprite-frame source from one screen or nested screen archive.

    This describes *resource* content only.  ALMT runtime placement, DS
    screen selection and update timing have not been verified.
    """
    dtx_path: str
    image_path: str                     # external .dig path, or dtx_path if embedded
    frame_count: int
    dsig_mode: int
    embedded: bool


def screen_sprite(root: DataRoot, archive: str, dtx_name: str):
    """Return (ScreenSprite, DSTX, SpriteSource) for a screen sprite resource.

    Prefer the original 24-bit resource id for external DSIG pairing rather
    than basename guesses.  A same-stem fallback is available for exceptional
    archives without matching resource ids.  Nothing here rebuilds archives.
    """
    arc = root.archive(archive)
    e = arc.get(dtx_name)
    if e.ext != '.dtx':
        raise ValueError(f'{dtx_name}: not a DSTX sprite resource')
    dtx = dstxmod.parse(e.payload())
    if dtx.embedded:
        g = dsigmod.parse(dtx.embedded)
        image_path = join(archive, e.name)
        embedded = True
    else:
        cands = [item for item in arc.entries if item.ext == '.dig']
        hit = next((x for x in cands if x.resource_id == e.resource_id), None)
        if hit is None:
            stem = e.name.rsplit('.', 1)[0].lower().rstrip('_')
            hit = next((x for x in cands if x.name.rsplit('.', 1)[0].lower().rstrip('_') == stem), None)
        if hit is None:
            raise ValueError(f'{dtx_name}: no embedded or paired DSIG image')
        image_path = join(archive, hit.name)
        g = dsigmod.parse(hit.payload())
        embedded = False
    return (ScreenSprite(join(archive, e.name), image_path, len(dtx.frames), g.mode, embedded),
            dtx, spritemod.SpriteSource(g))


def render_screen_tile_panel(layout: dstxmod.LayoutTable, panel_index: int):
    """Render source DSIG/panel pixels, not a simulated hardware screen.

    Returns (RGBA PIL Image, RenderedTilePanel) for the selected original
    panel-local tilemap; no guessed menu X/Y or BG ordering.
    """
    from PIL import Image
    from jus_formats.tilepanel import render_layout_panel
    panel = render_layout_panel(layout, panel_index)
    return Image.frombytes('RGBA', (panel.width, panel.height), panel.rgba), panel


def render_screen_sprite(dtx: dstxmod.DstxFile, source: spritemod.SpriteSource, frame: int):
    """Return (RGBA PIL image, left, top) for the selected sprite frame."""
    if not 0 <= frame < len(dtx.frames):
        raise IndexError(f'Frame {frame} outside 0..{len(dtx.frames) - 1}')
    indexed = spritemod.compose(dtx.frames[frame], source)
    if indexed.width * indexed.height > 4_000_000:
        raise ValueError('Sprite frame too large to preview safely')
    return images.to_rgba(indexed, source.dsig.palettes), indexed.left, indexed.top


def nested_screen_archives(root: DataRoot, top_paths: list[str]) -> list[str]:
    """Enumerate nested ALAR members as navigable resource paths.

    Uses member names rather than fabricated paths on disk; DSCP wrappers
    are handled by DataRoot.archive.  Guard against malformed input loops.
    """
    found = []
    seen = set(top_paths)
    pending = [(p, 0) for p in top_paths]
    while pending:
        path, depth = pending.pop()
        if depth >= 12:
            continue
        try:
            entries = root.archive(path).entries
        except (ValueError, OSError, KeyError):
            continue
        for member in entries:
            if member.ext != '.aar':
                continue
            child = join(path, member.name)
            if child in seen:
                continue
            seen.add(child)
            found.append(child)
            pending.append((child, depth + 1))
    return sorted(found)

def default_screen(name: str) -> str:
    """Heuristic only: which DS screen a layer probably targets (user can change it)."""
    n = name.lower()
    if re.search(r'(under|bottom|btm|down|_sub|_u\d|_d\d)', n):
        return 'Bottom'
    return 'Top'

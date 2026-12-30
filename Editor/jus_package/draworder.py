"""Draw order and opacity of effects spawned by GenerateID (battle), and DrawPrio storage.

DrawPrio is authored in signed 20.12 units. The drawable setter
FUN_02014DC4 stores a 16-bit priority at draw-link +0x06 after
arithmetic right shift by 4. FUN_0201CCA0 maintains the sorted list;
FUN_02031EAC visits it from high-priority links toward low-priority
links and invokes the virtual +0x1C draw callback.

Battle layers: effects are drawn on the 3D layer (BG0, priority 1), battle
characters as OBJ sprites with priority 2 (DrawPrio 0xA2000, 0203F5C8), so every
effect is in front of the character.  Within the 3D layer the larger stored
priority is further back and, on a tie, the newest effect is in front.
Keep Front/Behind as an explicit viewport override.

What a spawned effect starts with (0206CA8C) and how its generator node changes
it afterwards (Alpha track, 020239DC) is computed by :func:`effect_look`.
Not covered: Alpha tracks on the effect's own SP01 node (31 shipped tracks).
For OBJ characters such a track has no effect (0203F5C8 reads no alpha); for
the 3D effect sprites its path has not been traced.
"""
from __future__ import annotations

from dataclasses import dataclass

DEFAULT_DRAW_PRIO = 0xC4000      # DAT_02093BC6 << 12: every new drawable, GN nodes included
COMMON_EFFECT_PRIO = 0x80000     # CommonEffect_Init 0206C244: the common effects (efc/comm_*)
OPAQUE = 0x1000                  # Alpha track value 1.0 (20.12)
FLAG_SCREEN = 0x0008             # EffectFlags: screen position, DrawPrio - 0x33000


def renderer_priority(drawprio_raw: int) -> int:
    """Stored unsigned 16-bit draw-link priority for a signed 20.12 input.

    Exact storage conversion used in FUN_02014DC4, including truncation
    to 16 bits; this does *not* assign a visual z-order.
    """
    return (int(drawprio_raw) >> 4) & 0xFFFF


def set_translucent(prio: int, was: bool, now: bool) -> tuple[int, bool]:
    """FUN_02015008: a drawable near the default priority moves 0x8000 forward while see-through."""
    if was == now:
        return prio, was
    if now and 0xC1000 <= prio <= 0xC7000:
        prio -= 0x8000
    elif not now and 0xB9000 <= prio <= 0xBF000:
        prio += 0x8000
    return prio, now


def polygon_alpha(alpha: int) -> int:
    """0 (not drawn) .. 31 (opaque) for an Alpha value: stored as 8 bits (02019A74), then * 31 >> 12."""
    stored = int(alpha * 255.0) >> 12
    return max(0, min(31, ((stored << 18) // 0x3FC0 * 31) >> 12))


def opacity(alpha: int) -> float:
    """Share of the effect's colour in the blended pixel: (a + 1) / 32, 0 when it is not drawn."""
    a = polygon_alpha(alpha)
    return 0.0 if a == 0 else (a + 1) / 32


@dataclass(frozen=True)
class EffectLook:
    draw_prio: int               # 20.12 value in use, after the see-through shift
    alpha: int                   # 20.12, OPAQUE = 1.0

    @property
    def opacity(self) -> float:
        return opacity(self.alpha)


def _signed(value: int) -> int:
    value &= 0xFFFFFFFF
    return value - (1 << 32) if value & 0x80000000 else value


def effect_look(node, born: int, tick: int, *, flags: int = 0, common: bool = False) -> EffectLook:
    """Draw priority and Alpha at owner tick ``tick`` of an effect ``node`` spawned at tick ``born``.

    Follows the original evaluation: constant tracks once at the start, then every
    keyed track once per tick in file order (0201E1E4; before its first key a track
    gives its first value), with the spawn at the GenerateID track's place.
    """
    tracks = [t for t in node.tracks if t.field in ('DrawPrio', 'Alpha', 'GenerateID') and not t.opaque]
    prio, alpha, see_through = DEFAULT_DRAW_PRIO, OPAQUE, False
    look = None                                      # [prio, alpha, see-through] of the effect

    def apply(track, value):
        nonlocal prio, alpha, see_through
        if track.field == 'DrawPrio':
            prio = _signed(value)
            return
        alpha = value
        prio, see_through = set_translucent(prio, see_through, alpha != OPAQUE)
        if look is not None:
            look[0], look[2] = set_translucent(look[0], look[2], alpha != OPAQUE)
            look[1] = alpha

    for t in tracks:
        if not t.keyed and t.field != 'GenerateID':
            apply(t, t.value)
    for now in range(tick + 1):
        for t in tracks:
            if not t.keyed or not t.keys:
                continue
            if t.field == 'GenerateID':
                if now == born:
                    start = COMMON_EFFECT_PRIO if common else DEFAULT_DRAW_PRIO
                    if flags & FLAG_SCREEN:
                        start = prio - 0x33000
                    elif prio != COMMON_EFFECT_PRIO:
                        start = prio
                    start, clear = set_translucent(start, False, alpha != OPAQUE)
                    look = [start, alpha, clear]
                continue
            value = t.keys[0].value
            for key in t.keys:
                if key.tick > now:
                    break
                value = key.value
            apply(t, value)
    if look is None:
        raise ValueError(f'the node does not spawn an effect at tick {born}')
    return EffectLook(look[0], look[1])


def back_to_front(instances):
    """Effects in the order the game draws them (see the module text)."""
    return [item for _, item in sorted(enumerate(instances),
                                       key=lambda e: (-renderer_priority(e[1].look_prio), e[1].born, e[0]))]


def submission_note(drawprio_raw: int | None) -> str:
    """Diagnostic showing what the verified priority traversal consumes."""
    if drawprio_raw is None:
        return 'not authored (runtime/default priority not recovered)'
    return f'0x{renderer_priority(drawprio_raw):04X} (high-priority links visited first)'

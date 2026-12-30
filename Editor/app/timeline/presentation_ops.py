"""Original-source UI coordination extracted from EditorApp — R08 Phase 10.
Source/engine unknowns remain unknown; do not infer native runtime physics.
"""
from __future__ import annotations

from app import event_copy, hit_copy, names
from jus_formats import almt
from jus_package import motion,sounds

#: Properties that are only on or off.
TOGGLES = ('ParentLink', 'Disp', 'HFlip', 'VFlip', 'ZWriteEnable', 'ZTestEnable')


def _refresh_notetrack_effects(editor):
    editor._motion = motion.simulate(editor.move, editor.almt.node_names, editor._motion_params()) if editor.move else None
    form = editor.sound_form.get()
    card_index = (editor._sound_koma_card if form.endswith('-cell') else None)
    editor._cues = (editor._sounds.cues(editor.move, editor.almt.node_names, editor.container,
                                    form=int(form.split('-')[0]) if form.endswith('-cell') else None,
                                    card_index=card_index)
                  if editor.move and editor._sounds else [])
    if editor._audio:
        editor._audio.prepare(editor._cues)


def _motion_changed(editor):
    if editor.move:
        editor._refresh_notetrack_effects()
        editor.refresh_inspector()
        editor.redraw_view()


def _physics_tooltip(editor, tick):
    mo = editor._motion
    lines = [f'Frame {tick}']
    for t, node, c in mo.commands:
        if t == tick:
            lines.append(event_copy.describe(c))
    f = mo.at(tick)
    if f:
        lines.append(f'Moved {f.px[0]:.1f}, {f.px[1]:.1f} pixels')
        lines.append(f'Speed {f.vx / 256:.2f}, {f.vy / 256:.2f} pixels per frame')
    return '\n'.join(lines)


def _sound_tooltip(editor, tick):
    from app.inspectors.events import cue_text
    lines = [f'Frame {tick}']
    for c, played in sounds.dedupe_same_frame(editor._cues):
        if c.tick == tick:
            lines.append(cue_text(c) + ('' if played or c.ssar is None else ' (played only once)'))
    return '\n'.join(lines)


def _event_tooltip(editor, tick, payload):
    if not payload:
        return ''
    _, _, cmd = payload
    return f'Frame {tick}\n{editor.command_text(cmd)}'


def _fmt(editor, field, v, *, hx):
    if isinstance(v, list):
        return ', '.join(_fmt_short(editor, field, [x], hx=hx) for x in v)
    if v is None:
        return 'Nothing'
    if field == 'Marker':
        return event_copy.marker(v)
    if field == 'TextureID':
        return names.image(editor, v)
    if field == 'GenerateID':
        return names.animation(editor, v)
    if field == 'EffectFlags':
        from app.inspectors.events import effect_options
        return effect_options(v)
    if field.startswith('CollisionType'):
        return hit_copy.hit_name(v)
    if field in TOGGLES or field.startswith('CollisionEnable'):
        return 'On' if v else 'Off'
    if field == 'BoundsIndex' and v == 0xFFFF:
        return 'Nothing shown'
    return _fmt_short(editor, field, v, hx=hx)


def _fmt_short(editor, field, v, *, hx):
    if isinstance(v, list):
        return ', '.join(_fmt_short(editor, field, x, hx=hx) for x in v)
    if field in almt.FIXED_20_12:
        return f'{(v - 0x100000000 if v & 0x80000000 else v) / 4096:g}'
    if field in ('TextureID', 'GenerateID', 'EffectFlags', 'Marker') or field in TOGGLES or \
            field.startswith(('CollisionType', 'CollisionEnable')) or field == 'BoundsIndex' and v == 0xFFFF:
        return _fmt(editor, field, v, hx=hx)
    return str(v)

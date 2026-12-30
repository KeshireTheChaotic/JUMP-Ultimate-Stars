"""Inspector panels for created effects, movement, sounds and timed events."""
from __future__ import annotations
import re
import struct
from app import event_copy, names, theme as T
from app.ui_copy import field_label, part_name
from app.problems import reason
from jus_formats import almt,eventops,notetrack
from jus_package import motion,sounds,spawns

#: Effect options (EffectFlags): bit -> wording.
EFFECT_OPTIONS = {
    spawns.FLAG_KEEP_X_UNMIRRORED: 'Same side when facing left',
    spawns.FLAG_NO_FACING_INHERIT: 'Ignore the facing',
    spawns.FLAG_SCREEN_REFERENCE: 'Stay fixed on the screen',
    spawns.FLAG_RECONCILE_FACING: 'Turn with the character',
}


def effect_options(flags: int) -> str:
    return ', '.join(text for bit, text in EFFECT_OPTIONS.items() if flags & bit) or 'None'


def removal(kill) -> str:
    return ('all effects are removed' if kill.action == 4 else 'the oldest effect is removed') + \
        f' at frame {kill.tick}'


def _inspect_spawn(editor, ins, row, hex_id):
    sp = row['spawn']
    entry = editor._effect_moves.get(sp.effect_id)
    ins.section('Created effect', note='To change it, select “Spawn effect” of the part in the timeline.')
    ins.value('Effect', names.animation(editor, sp.effect_id, entry[2] if entry else None), colour=T.EFFECT)
    ins.value('Created by', part_name(sp.node))
    ins.value('Appears at frame', str(sp.tick))
    if entry is None:
        ins.value('Animation', 'Not found in the game data.', colour=T.BAD)
        return
    child, _names, path = entry
    loops = bool(child.flags & almt.MOVE_FLAG_LOOP)
    ins.value('Length', f'{child.duration} frames{", repeats" if loops else ""}')
    ins.evidence('Effect lifetime rules', 'Direct',
                 'Owner-controlled lifetime: -1 (FUN_0206CA8C -> +0xDC / 0x02025278)')
    lifetime = spawns.nominal_lifetime(sp, child, editor.tick)
    kill = getattr(editor, '_teardowns', {}).get(sp.key)
    if kill is not None:
        ins.value('Ends', removal(kill).capitalize())
    elif lifetime.scheduled_end is not None:
        ins.value('Ends', f'At frame {lifetime.scheduled_end}')
    else:
        ins.value('Ends', 'It repeats until another animation removes it.')
    ins.evidence('Effect start and end rules', 'Direct',
                 'Loop wrap event 6 at 02027B14; one-shot 0201BDEC -> 02028868; '
                 'chara_action(4/5) via 0206C650/0206C760 -> 02049460 -> 02027560')
    live = [i for i in editor.spawn_projection().instances if i.spawn == sp]
    if live:
        inst = live[0]
        ins.section(f'At frame {editor.tick}')
        ins.value('Effect frame', str(inst.sub_tick))
        frame_state = spawns.state_at(inst.move, inst.sub_tick)
        for child_state in frame_state.values():
            if 'TextureID' in child_state and 'BoundsIndex' in child_state:
                tex_id = int(child_state['TextureID'])
                ins.value('Picture', f"{names.image(editor, tex_id)}, frame {child_state['BoundsIndex']}")
                break
        ins.value('Position', f'{inst.anchor[0]}, {inst.anchor[1]}')
        ins.value('Follows the character', 'Yes' if inst.parent_link else 'No')
        ins.value('Options', effect_options(inst.flags))
        ins.value('Draw order', f'{inst.look_prio / 4096:g} (higher is further back)')
        ins.value('Opacity', 'Not drawn' if inst.opacity == 0 else f'{inst.opacity:.0%}')
        moving = sorted({
            field_label(tr.field) for node in child.nodes if node
            for tr in node.tracks if tr.keyed and len(tr.keys) > 1
        })
        ins.value('Changes over time', ', '.join(moving) or 'Nothing')
        ins.evidence('Effect positioning rules', 'Direct',
                 'FUN_0206CA8C/02022060 create linked effects; '
                 'FUN_0202AA28 evaluates inherited transformations.')
        ins.evidence('Effect order and opacity', 'Direct',
                     'FUN_0206CA8C start values; FUN_020239DC / FUN_02015008 generator Alpha; '
                     'effects are on the 3D layer, in front of the battle character. '
                     'Alpha tracks inside the effect itself are not previewed.')
        if inst.flags & spawns.FLAG_SCREEN_REFERENCE and not inst.parent_link:
            ins.text('The preview does not move the camera, so the effect may appear elsewhere in the game.')
    else:
        ins.text(f'Not visible at frame {editor.tick}.')
    ins.buttons(('Open this effect', lambda: editor.open_effect_move(sp.effect_id, path), 'Accent.TButton'))
    ins.text('Effects left over from earlier animations are not shown.')


def _inspect_physics(editor, ins):
    mo = editor._motion
    f = mo.at(editor.tick) if mo else None
    ins.section('Movement', note='Calculated from the movement events. Change those events to change the path.')
    if f:
        ins.value('Distance from start', f'{f.px[0]:.1f}, {f.px[1]:.1f} pixels')
        ins.value('Speed', f'{f.vx / 256:.2f}, {f.vy / 256:.2f} pixels per frame')
        ins.value('Gravity', 'On' if f.gravity else 'Off', colour=None if f.gravity else T.WARN)
        if f.counter:
            ins.value('Still pushed for', f'{f.counter} frames')
        if f.grounded:
            ins.value('Floor', 'Standing on the assumed floor', colour=T.MUTED)
    here = [(n, c) for t, n, c in mo.commands if t == editor.tick]
    if here:
        ins.section(f'Events at frame {editor.tick}')
        for n, c in here:
            ins.value(part_name(n), event_copy.describe(c))
    ins.section('Preview')
    ins.check('Facing left', editor.facing_left, 'Pushes go the other way when the character faces left.',
              on_change=editor._motion_changed)
    ins.check('Assume floor', editor.motion_floor, 'Stop falling at the height where the animation starts.',
              on_change=editor._motion_changed)
    ins.check('Move the character', editor.root_motion, 'Move the character along the calculated path.',
              on_change=editor.redraw_view)
    ins.check('Show path', editor.show_motion, on_change=editor.redraw_view)
    ins.evidence('Step', 'Direct', 'main FUN_02082E10 integrator; ov06 FUN_02155688 dispatcher; '
                                   'units 256 per pixel, +y down (BattleMapMoveFloorInit 0x02085D74)')
    ins.evidence('Defaults', 'Direct', 'gravity 0x29, friction 0x20/8 (FUN_02082C34), max 0x20 '
                                       '(Battle_MoveManCreate 0x02082A38); per-state overrides not traced')
    ins.evidence('Floor/walls', 'Unknown', 'collision response not modelled')
    for n in mo.notes:
        ins.evidence('Preview', 'Limited', n)
    ins.text('Walls, slopes and hits are not part of this preview, so the game can look different.')


def cue_text(cue) -> str:
    """A sound's name, or why nothing is heard."""
    if cue.ssar is not None:
        return cue.name or f'Sound {cue.seq}'
    return 'Depends on the deployed Koma' if cue.evidence == 'Unknown' else 'No sound'


def _inspect_sound(editor, ins):
    ins.section('Sounds', note='The preview plays the original sounds; the mix can differ slightly from the game.')
    t = editor.tick
    cur = [(c, p) for c, p in sounds.dedupe_same_frame(editor._cues) if c.tick == t]
    for c, played in cur:
        ins.value(f'Frame {t}', cue_text(c) + ('' if played or c.ssar is None else '\nPlayed only once'),
                  colour=T.GOOD if c.ssar is not None else T.MUTED)
        if editor._audio and c.ssar is not None:
            state = editor._audio.status(c)
            if state.startswith('Unavailable'):
                ins.value('Problem', 'This sound cannot be played here.', colour=T.WARN)
    if cur:
        ins.buttons(('▶ Play this frame', editor._audition_tick, 'Accent.TButton'))
    ins.check('Sound on', editor.sound_enabled, on_change=editor._sound_changed)
    forms = editor._sounds.forms(editor.container) if editor._sounds else []
    if editor._sound_koma_card is not None and editor.roster_browser.index is not None:
        c = editor.roster_browser.index.cards.cards[editor._sound_koma_card]
        if c.raw[6] == 1 or c.raw[6] == 0 and editor.sound_form.get() == f'{c.size}-cell':
            ins.value('Koma', f'{editor.roster_browser.index.card_label(c)} ({c.size} cells)')
    if forms and not re.search(r'_[bs]_\d{2}_\d+\.aar', editor.container or ''):
        ins.section('Koma size', note='Special moves sound different for each Koma size. '
                                      'This only changes what you hear here.')
        values = ['Auto'] + [f'{k}-cell' for k in forms]
        if editor.sound_form.get() not in values:
            editor.sound_form.set('Auto')
        ins.combo('Listen as', editor.sound_form, values, on_change=editor._motion_changed, width=10)
    ins.section(f'All sounds ({len(editor._cues)})')
    for c in editor._cues[:40]:
        ins.value(f'Frame {c.tick}', cue_text(c), colour=T.GOOD if c.ssar is not None else T.MUTED)
    ins.evidence('0x0400', 'Direct', 'SSAR 0x7A SEQ_BATTLE (ov06 0x021569CC); FUN_0207342C(ssar, seq)')
    ins.evidence('0x0401/0x0402', 'Cross-checked', '+0xA4/+0xA6 from the deck koma form record (main '
                 '0x02077C0C battle, 0x02077CB8 support); slots name SEQ_<CHAR>[_size] on all 429 entries')
    ins.evidence('Deck choice', 'Unknown', 'base-archive 0x0402 when the character has koma of several sizes; '
                                           'support 0x0401 (own vs owner record not traced)')
    ins.evidence('Same-frame repeats', 'Direct', 'FUN_0207342C skips a repeated (ssar, seq)')


def _inspect_notes(editor, ins, tr):
    try:
        nt = notetrack.parse(tr.encoded())
    except ValueError:
        ins.text('These events could not be read. They are kept as they are.')
        return
    total = sum(len(k.commands) for k in nt.keys)
    t = editor.sel_key if editor.sel_key is not None else editor.tick
    here = [c for k in nt.keys if k.tick == t for c in k.commands]
    ins.value('Events', f'{total} in this animation, {len(here)} at frame {t}')
    ins.buttons(('⚑ Add event', editor.add_note_event, 'Accent.TButton'),
                ('All events…', editor.edit_note_events),
                *((('Delete these', editor.delete_selected_key),) if here else ()))


# ------------------------------------------------------------ inline event editing
def render_note_event_editors(editor, ins, tr):
    """The settings of every event at the selected frame (after _inspect_notes)."""
    try:
        nt = notetrack.parse(tr.encoded())
    except ValueError:
        return
    t = editor.sel_key if editor.sel_key is not None else editor.tick
    here = [loc for loc in eventops.list_events(nt) if loc.tick == t]
    labels = event_copy.marker_labels(getattr(editor, 'move', None))
    for n, loc in enumerate(here):
        _event_editor(editor, ins, tr, loc, n, labels)


def _commit(editor, track, data, label):
    """Validate and store edited events as one undoable step."""
    for ev in eventops.list_events(data):
        eventops.validate_event(data, ev, editor.move.duration)
    raw = data.build()
    notetrack.parse(raw)
    if raw == track.encoded():
        return
    snap = editor._almt_snapshot()
    track.raw = raw
    track.opaque = True
    track.keyed = True
    track.touch()
    editor._track_done(label, snap)


def _event_editor(editor, ins, track, loc, n, labels):
    import tkinter as tk
    from tkinter import messagebox
    cmd = loc.command
    values = cmd.values()
    ins.section(f'{event_copy.category(cmd.opcode)} event {n + 1}', note=event_copy.help_text(cmd.opcode))
    if values is None or cmd.opcode not in notetrack.OPCODES:
        ins.text('The Editor cannot show what this event does. Its contents are kept.')
        return
    opcodes = event_copy.event_choices()
    op_var = tk.StringVar(master=ins, value=event_copy.event_choice(cmd.opcode))

    def store(new, label):
        data = notetrack.parse(track.encoded())
        eventops.change_event(data, loc.key_index, loc.command_index, loc.tick, new)
        _commit(editor, track, data, label)

    def change_opcode():
        op = opcodes[op_var.get()]
        if op != cmd.opcode:
            store(notetrack.Command.from_values(op, event_copy.new_values(op)),
                  f'change event to {event_copy.name(op)}')

    ins.combo('Event', op_var, list(opcodes), on_change=change_opcode, width=30)
    if cmd.opcode >> 8 == 4:
        ins.value('Sound', editor.command_text(cmd).split(': ', 1)[-1])
    readers = []
    for field in event_copy.settings(cmd.opcode, values, labels):
        value = values[field.index]
        if field.hidden:
            readers.append(lambda value=value: value)
        elif field.choices:
            var = tk.StringVar(master=ins, value=next(k for k, v in field.choices.items() if v == value))
            readers.append(lambda var=var, choices=field.choices: choices[var.get()])

            def change_action(var=var, choices=field.choices):
                if choices[var.get()] != values[0]:
                    store(notetrack.Command.from_values(cmd.opcode, [choices[var.get()]] + [0] * (len(values) - 1)),
                          f'change action to {var.get()}')
            ins.combo(field.caption, var, list(field.choices), width=30,
                      on_change=change_action if cmd.opcode == 0x0300 and field.index == 0 else None)
        else:
            var = tk.StringVar(master=ins, value=str(value))
            ins.spin(field.caption, var, field.low, field.high)
            readers.append(lambda var=var: int(var.get()))

    def apply():
        try:
            new_values = [read() for read in readers]
        except ValueError:
            messagebox.showerror('Event', 'Enter whole numbers.', parent=ins.winfo_toplevel())
            return
        if new_values == values:
            return
        try:
            typed = notetrack.Command.from_values(cmd.opcode, new_values)
            need = struct.calcsize('<' + cmd.info.args)
            # keep the original reserved/padding bytes after the typed arguments
            store(notetrack.Command(cmd.opcode, typed.args[:need] + cmd.args[need:]),
                  f'edit event: {event_copy.name(cmd.opcode)}')
        except (ValueError, OverflowError) as exc:
            messagebox.showerror('Event', reason(exc, 'These values cannot be stored.'), parent=ins.winfo_toplevel())

    ins.buttons(('Apply', apply, 'Accent.TButton'))

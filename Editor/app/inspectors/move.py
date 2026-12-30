"""Inspector for the selected animation, effect row or animation property."""
import tkinter as tk
from app import hit_copy, move_copy, names, theme as T, ui_copy
from jus_formats import almt,animroles,battleinput,padtrace,roster
from jus_formats.chrbin_semantics import REACTION_RESOURCE_PAIRS, native_reaction_route
from app.inspectors.combat import render_move_contacts
from jus_package import effectlinks

def render_move_inspector(editor, hex_id, focus_value=False):
    ins = editor.inspector
    ins.clear()
    if not editor.move:
        ins.section('Animation')
        ins.text('Choose an animation from the list on the left.' if editor.almt else
                 'This file has pictures but no animations. Open the Sprite editor instead.')
        return
    m = editor.move
    base = editor._battle_base_table()
    # What is selected in the timeline comes first, the animation itself below it.
    if editor.sel_virtual is not None:
        _render_effect_row(editor, ins)
    elif editor._track() is not None:
        _render_property(editor, ins, focus_value)
    _render_animation(editor, ins, m, base)


def _render_animation(editor, ins, m, base):
    ins.section(f'Animation #{names.number(m.id)}', note=names.stem(editor.almt_path) or None)
    editor._mv = {'id': tk.StringVar(value=str(names.number(m.id))), 'duration': tk.StringVar(value=str(m.duration)),
                'loop': tk.BooleanVar(value=bool(m.flags & almt.MOVE_FLAG_LOOP))}
    ins.spin('Number', editor._mv['id'], 0, 255, 'The game finds the animation by this number, so change it with care.',
             on_change=editor.apply_move_props)
    ins.spin('Length', editor._mv['duration'], 0, 65535, 'In frames. The game plays 60 frames per second.',
             on_change=editor.apply_move_props)
    ins.check('Loop', editor._mv['loop'], 'Play the animation again when it reaches the end.',
              on_change=editor.apply_move_props)
    form, member = editor._move_source_form()
    if form:
        _render_move_text(editor, ins, m, form, member)
    if base:
        _render_use(ins, m)
    if editor.show_ai_profile.get():
        from app.inspectors.ai import render_ai_profile
        render_ai_profile(editor, ins)
    if base:
        render_move_contacts(editor, ins, form, m)
    if editor.sel_virtual is None and editor._track() is None:
        ins.section('Timeline')
        ins.text('Select a property or key in the timeline to change it here. Drag a key to move it to another frame.')


def _render_move_text(editor, ins, m, form, member):
    """Name and Koma from the game's text; read only."""
    svc = editor._move_xref()
    if svc is None:
        if editor._move_xrefs_error:
            ins.value('Move name', 'Not available. Check that the game folder is complete.', colour=T.WARN)
        return
    # The animations are already open and may have unapplied edits, so their own
    # numbers are used instead of reading the archive again on every refresh.
    source_ids = frozenset(clip.id for clip in editor.almt.moves)
    source = svc.text_for_move(form, m.id, almt_member=member, source_ids=source_ids)
    source_cards = svc.cards_for_move(form, m.id, almt_member=member, source_ids=source_ids)
    if source:
        ins.section('Move')
        ins.value('Name', source.display_title or 'None')
        if source.type_label:
            ins.value('Kind', source.type_label)
        ins.value('Description', source.display_description or 'None')
        ins.evidence('Text', 'Direct', f'text source {source.source}, entry {source.record}, title slot '
                     f'{source.title_slot}, description slots {source.description_slots}; '
                     'battle special overlay5 0214E0A4/0214E11C; '
                     'support original overlay5 0214E370/0214E3D4')
    if source_cards:
        ins.section('Koma with this move')
        labels = [f'{c.index}: {names.koma(editor.root_data, c.index)} ({c.size} koma)' for c in source_cards]
        editor._source_card_choice = tk.StringVar(value=labels[0])
        editor._source_card_lookup = dict(zip(labels, (c.index for c in source_cards)))
        ins.combo('Koma', editor._source_card_choice, labels, width=22)
        ins.buttons(('Open Koma',
                     lambda: editor.open_koma_card(
                         editor._source_card_lookup[editor._source_card_choice.get()])))


def _render_use(ins, m):
    """When the game plays the animation."""
    offset = m.id & 0xFF
    trace = battleinput.source_trace(m.id)
    if offset in battleinput.MOVE_CONTROLS:
        ins.section('How to use this move')
        ins.value('Buttons', move_copy.button(m.id))
        ins.value('When', move_copy.when(m.id))
        if trace:
            mode, predicate, guard, function = trace
            ins.evidence('In-game action mapping', 'Direct',
                         f'Actor+0x6C: {predicate}; {guard}; ov06 {function}; '
                         f'input selector {battleinput.MOVE_CONTROLS[offset][1]}, ALMT offset 0x{offset:02X}')
        if offset == 0x18:
            ins.evidence('Select button mapping', 'Inferred',
                         'KEYINPUT 0x0004 -> HwPad 0x4000 (main 0203A610); '
                         'actor+0x6C bit 0x1000 -> selector 11 -> ALMT 0x18. '
                         'No directly verified conversion between these steps.')
        return
    role = animroles.battle_animation_role(m.id)
    ins.section('When this animation plays')
    ins.value('Used for', move_copy.role(m.id) or 'Not known', colour=None if move_copy.role(m.id) else T.MUTED)
    if role.category in ('movement', 'reaction'):
        ins.evidence('Role', 'Direct', f'{role.title}: {role.source}')
    routes = [(route, 'primary' if pair[0] == offset else 'alternate')
              for route, pair in enumerate(REACTION_RESOURCE_PAIRS) if offset in pair]
    for row_id, choice in routes:
        route = native_reaction_route(row_id)
        ins.value('Hit reaction', hit_copy.REACTIONS[row_id] + ('' if choice == 'primary' else ' (other version)'))
        ins.evidence(f'Reaction {row_id + 1} details', 'Direct',
                     f'{route.interpretation}; callback 0x{route.callback_address:08X}')
    if routes:
        ins.evidence('Reaction selection', 'Direct',
                     'ov06 0215AF34, original 16-row ALMT reaction table '
                     '0x021713E8 and callback table 0x021721A0')
    movement = padtrace.ENGINE_MOVEMENT_ACTIONS.get(offset)
    if movement:
        ins.evidence('Other movement behavior', 'Direct', movement[1] + '; original ov06 state callbacks')
    sites = battleinput.ENGINE_LITERAL_MOVE_DISPATCH.get(offset, ())
    if sites:
        ins.evidence('Used by game events', 'Direct',
                     'Automatic animation calls: ' + ', '.join('ov06 ' + addr for addr in sites))


def _render_effect_row(editor, ins):
    row = editor.sel_virtual
    if row.get('spawn') is not None:
        editor._inspect_spawn(ins, row)
    elif row.get('derived') == 'physics' and editor._motion:
        editor._inspect_physics(ins)
    elif row.get('derived') == 'sound':
        editor._inspect_sound(ins)
    elif row.get('derived') == 'shot':
        editor._inspect_shot_source(ins)
    else:
        ins.section('Following effect', note='To change it, edit the events of the animation.')
        ev = effectlinks.active_event(editor._pursuer_events, editor.tick)
        if row.get('info'):
            ins.value('Animation', names.animation(editor, row['info'][0], row['info'][1]))
        if ev:
            for caption, rid in (('First version', ev.move_a), ('Second version', ev.move_b)):
                ins.value(caption, names.animation(editor, rid) if rid is not None else 'Not known')
        ins.text('The effect follows its target. The preview guesses where the effect and the target are.')
        ins.evidence('Effect following behavior', 'Direct',
                     'NoteTrack chara_action 13/14; overlay 6 FUN_021618E4; '
                     'quarter-distance with up to four pixels per axis per update.')


def _render_property(editor, ins, focus_value):
    tr = editor._track()
    ni, _ti = editor.sel_track
    ins.section(f'{ui_copy.part_name(editor.almt.node_names[ni])}: {ui_copy.field_label(tr.field)}',
                note=ui_copy.field_help(tr.field))
    if tr.field == 'NoteTrack' and tr.opaque:
        editor._inspect_notes(ins, tr)
        from app.inspectors.events import render_note_event_editors
        render_note_event_editors(editor, ins, tr)
        return
    if tr.opaque:
        ins.text('The Editor cannot change this property. It is kept as it is.')
        return
    from app.inspectors.track_controls import render_track_controls
    render_track_controls(editor, ins, tr, focus_value=focus_value)

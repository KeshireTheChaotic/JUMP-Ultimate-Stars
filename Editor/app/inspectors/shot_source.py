"""Inspector for the projectiles an animation creates."""
from app import names, shot_copy, theme as T
from jus_package import dynamicgeometry,shotprojection,steeredtrail,timelineprojection
from jus_package.project import join

def render_shot_source_inspector(editor, ins, hex_id):
    """Inspector for a selected projectile in the timeline."""
    events = editor._shot_events_current()
    if not events:
        ins.section('Projectiles')
        ins.text('This animation does not create a projectile.')
        return
    form, _ = editor._move_source_form()
    for ev in timelineprojection.shot_events_for_inspector(events, editor.tick):
        rec = ev.record
        ins.section(f'Projectile {ev.record_index + 1}')
        if form:
            from app.widgets.shot_editor import ShotEditor
            path = join('chr/ChrBin.aar', f'chr/shot/{form}.bin')
            ins.buttons(('Edit projectile…', lambda path=path, i=ev.record_index: ShotEditor(editor, path, i),
                         'Accent.TButton'))
        ins.value('Behaviour', shot_copy.behaviour(ev.handler))
        ins.value('Appears at frame', str(ev.tick))
        ins.value('Starts at', f'{ev.launch_x}, {ev.launch_y}')
        lasts = shot_copy.time_caption(ev.handler)
        ins.value('Lasts', f'{rec.effective_lifetime} frames or less' if lasts and ev.handler != 5
                  else 'Until the attack removes it')
        if shot_copy.has_speed(ev.handler) and rec.work_param:
            ins.value('Speed', str(rec.work_param))
        for offset, caption in shot_copy.animations(ev.handler, rec.flags):
            rid = int.from_bytes(rec.raw[offset:offset + 4], 'little')
            if rid:
                found = (editor._effect_moves or {}).get(rid)
                ins.value(caption, names.animation(editor, rid), colour=None if found else T.WARN)
        if ev.handler == 5:
            _steered(editor, ins, ev)
        if ev.handler01_timer_exemption_is_code_proven:
            _beam(editor, ins, ev)
        _references(ins, ev)
        ins.text('The preview shows the pictures at their starting point. In the game the path also depends on '
                 'the stage, the opponents and the buttons that are held.')


def _steered(editor, ins, ev):
    ins.value('Control', 'Steered with the D-pad while it flies')
    ins.value('Trail', 'Up to 12 pieces')
    if editor.tick >= ev.tick:
        trail = steeredtrail.hiei_handler05_source_plan(ev.record, editor.tick - ev.tick)
        ins.value('Pieces in the preview', str(len(trail.sources)))
        ins.evidence('Trail history position', 'Direct', str(trail.history_write_index))


def _beam(editor, ins, ev):
    ins.value('Repeated pieces', 'Shown (estimated)' if editor.show_shot_repeat_model.get() else 'Hidden')
    model = (shotprojection.project_handler01_unobstructed(
        ev.record, max(0, editor.tick - ev.tick), editor.facing_left.get()) if editor.tick >= ev.tick else None)
    if model:
        ins.value('Pieces in the preview', str(len(model.sprites)))
        ins.evidence('Trail spacing and speed', 'Direct',
                     f'Counter: {model.next_spacing_q8}; speed: {model.velocity_q8} (q8 units)')


def _references(ins, ev):
    """Where the facts above come from; for the code and its tests."""
    rec = ev.record
    ins.evidence('Projectile behavior type', 'Direct', f'Handler 0x{ev.handler:02X} at {rec.handler_address}')
    if ev.handler == 0:
        ins.evidence('How the start and end effects play', 'Direct',
                     'FUN_0216EB8C selects source+0x0C; FUN_0216E5A0 uses work+0x1C on teardown')
    if ev.handler05_timer_exemption_is_code_proven:
        for _field, _resource, part in ev.handler05_source_roles:
            ins.evidence('Trail part details', 'Direct', part)
        ins.evidence('Direction values', 'Direct', 'Up: Y-0x40; Down: Y+0x40; Left: X-0x40; Right: X+0x40')
        ins.evidence('Steering behavior', 'Direct',
                     'FUN_0216BE0C and FUN_0216C028; timer exemption via work+0x26 bit1 from FUN_0216B910')
        if ev.move_id == 0x0009832C:
            ins.evidence('Exact status behavior', 'Limited',
                         'frame 112 chara_action(10,18); DAT_0217215C[18]=0x24; '
                         'FUN_021593E8 writes fighter+0xBC=0x140 on start')
    if ev.handler01_timer_exemption_is_code_proven:
        ins.evidence('How repeated effects end', 'Direct',
                     'Handler01 sets work+0x26 flag2 in 0216B4F4; '
                     '0216AF04 skips countdown. Retirement depends on contact state.')
        ins.evidence('How repeat parts appear', 'Direct',
                     'Original 0216B514 constructs +0x0C at launch; 0216BA2C reads +0x10 and creates '
                     'repeated body pieces when spacing counter 0x1800 crosses threshold.')
    profile = dynamicgeometry.shot_dynamic_path(ev.handler)
    ins.evidence('Projectile movement calculation', 'Direct',
                 str(profile.per_frame_update) + '; ov06 0x02172864 constructor / 0x0217278C updater')
    ins.evidence('Movement path details', 'Limited', profile.position_model)
    ins.evidence('Movement conditions', 'Limited', ', '.join(profile.runtime_dependencies))
    ins.evidence('Movement references', 'Direct', ', '.join(profile.native_functions))

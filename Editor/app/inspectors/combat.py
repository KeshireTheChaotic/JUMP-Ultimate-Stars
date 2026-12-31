"""What the hitboxes of an animation do, edited in place.

Main 0207D440 turns a hitbox type into a row of the character's hit table or a
shared record; 02080F14 reads damage, gauge, status and knockback from it. The
damage is the number before the game's own modifiers.
"""
from __future__ import annotations

import tkinter as tk
from tkinter import messagebox

from app import hit_copy, theme as T
from app.ui_copy import field_label, part_name
from app.widgets.resource_picker import preview_widget
from app.problems import reason
from jus_formats import chrbin
from jus_package import movecombat


#: The two numbers push the character that is hit, or place it when the hit grabs (main 02080F14, 0207BF50).
GRABS_ONE = 0x1000
PUSH = (('knockback_x', 'Push away', -128, 127, 'Away from the attacker. A grab holds the character at this distance.'),
        ('knockback_y', 'Push up', -128, 127, 'Upwards. A grab holds the character at this height.'))
PLACE = (('knockback_x', 'Held at, sideways', -128, 127, 'Where the grabbed character is held.'),
         ('knockback_y', 'Held at, height', -128, 127, 'Where the grabbed character is held.'))


def render_move_contacts(editor, inspector, form, move):
    if not form or editor.root_data is None:
        return
    try:
        links = movecombat.collisions_for_move(editor.root_data, form, move)
    except (OSError, KeyError, ValueError):
        inspector.value('Hits', 'The hit table of this character could not be read.', colour=T.WARN)
        return
    if not links:
        return
    inspector.section('What the hitboxes do',
                      note='A change applies to every animation that uses the same hit.')
    rows: dict[int, list] = {}
    for item in links:
        when = f'from frame {item.tick}' if item.tick is not None else 'whole animation'
        where = f'{part_name(editor.almt.node_names[item.node])}, {field_label(item.field).lower()} ({when})'
        if item.record is None:
            missing = item.record_index is not None
            inspector.value(where, 'This hit does not exist for the character.' if missing
                            else hit_copy.hit_name(item.work_id), colour=T.BAD if missing else T.MUTED)
            continue
        rows.setdefault(item.record_index, []).append((where, item))
    for index, uses in sorted(rows.items()):
        _render_record_editor(editor, inspector, uses[0][1], [w for w, _ in uses])
    inspector.evidence('Source record lookup', 'Direct',
                       'ARM9 main 0207D440: builtin work <0x100, chr/col row (work-0x100) for authored ids')
    inspector.evidence('Contact and status', 'Direct',
                       'ARM9 main 02080F14: +0x02 flash priority, +0x03 signed status lane, +0x04 damage, '
                       '+0x05 gauge, +0x07 stun, +0x0C/+0x0D knockback; ov06 0215AF34 +0x01 reaction')


def _combo(ins, caption, choices, value, tip=None, on_change=None):
    choices, current = hit_copy.with_current(choices, value)
    var = tk.StringVar(master=ins, value=current)
    ins.combo(caption, var, list(choices), tip, width=30, on_change=on_change)
    return lambda: choices[var.get()]


def _picture(editor, ins, caption, choices, value, animation, tip):
    """A list of pictures with the chosen one drawn below it."""
    holder = []

    def draw():
        for child in holder[0].winfo_children():
            child.destroy()
        rid = animation(read())
        if rid:
            preview_widget(holder[0], editor, 'GenerateID', rid).pack(anchor='w')
        else:
            tk.Frame(holder[0], height=1, bg=T.PANEL).pack()
    read = _combo(ins, caption, choices, value, tip, on_change=draw)
    holder.append(ins.widget(lambda parent: tk.Frame(parent, bg=T.PANEL)))
    draw()
    return read


def _option_boxes(ins, attack, flags):
    boxes = []
    for bit, text, tip in hit_copy.options(attack):
        var = tk.BooleanVar(master=ins, value=bool(flags & bit))
        boxes.append((bit, var))
        ins.check(text, var, tip or None)

    def read():
        value = flags
        for bit, var in boxes:
            value = value | bit if var.get() else value & ~bit
        return value
    return read


def _render_record_editor(editor, ins, link, uses):
    rec = link.record
    v = rec.field_values()
    attack, flags = bool(v['class']), rec.raw_word08
    name = hit_copy.hit_name(link.work_id)
    ins.section(name, note='Used by ' + '; '.join(uses) + '.')
    read = {
        'class': _combo(ins, 'Kind', hit_copy.priorities(), v['class'],
                        'When two attacks meet, the one with the higher strength wins.'),
        'reaction': _combo(ins, 'Reaction', hit_copy.reactions(), v['reaction'],
                           'What the character that is hit does.'),
        'status': _combo(ins, 'Status', hit_copy.statuses(), v['status'],
                         'A status the character that is hit gets.'),
        'flash_priority': _combo(ins, 'Hit flash', hit_copy.FLASHES, v['flash_priority'],
                                 'When several attacks hit at once, the lowest number is shown.'),
    }
    nums = {}
    for key, label, lo, hi, tip in (
            ('base_damage', 'Damage', -128, 127, 'Before the game adds its own bonuses. A negative number heals.'),
            ('contact', 'Gauge lost', -128, 127, 'Special gauge the character that is hit loses. A negative number fills it.'),
            ('accumulator', 'Extra stun', -128, 127, 'Added to the time the character stays stunned.'),
            ('guard_time', 'Extra guard time', 0, 255, 'Added to the time a blocked hit keeps the other character '
                                                       'in the guard.'),
            *(PLACE if flags & GRABS_ONE else PUSH)):
        nums[key] = tk.StringVar(master=ins, value=str(v[key]))
        ins.spin(label, nums[key], lo, hi, tip)
    ins.section(f'{name}: picture and sound')
    own = hit_copy.own_pictures(editor.root_data, link.source_path.rsplit('/', 1)[-1].rsplit('.', 1)[0])
    read['picture'] = _picture(
        editor, ins, 'Hit picture', hit_copy.pictures(own), v['picture'],
        lambda value: hit_copy.picture_animation(value, own),
        'Shown where the hit lands, with its own sound. Some abilities change the damage of strikes or blades.')
    read['word'] = _picture(
        editor, ins, 'Sound word', hit_copy.words(own), v['word'],
        lambda value: hit_copy.picture_animation(value, own, word=True), 'Written above the hit.')
    read['word_size'] = _combo(ins, 'Word size', hit_copy.WORD_SIZES, v['word_size'])
    read['word_colour'] = _combo(ins, 'Word colour', hit_copy.WORD_COLOURS, v['word_colour'])
    ins.section(f'{name}: options')
    options = _option_boxes(ins, attack, flags)

    def apply():
        try:
            values = {name: reader() for name, reader in read.items()}
            values.update({name: int(var.get()) for name, var in nums.items()})
        except ValueError:
            messagebox.showerror('Hit', 'Enter whole numbers.', parent=editor)
            return
        try:
            apply_col_fields(editor, link, values, options())
        except ValueError as exc:
            messagebox.showerror('Hit', reason(exc, 'These values cannot be stored.'), parent=editor)

    ins.buttons(('Apply', apply, 'Accent.TButton'))


def apply_col_fields(editor, link, values: dict[str, int], options: int | None = None) -> bool:
    """Stage new values and options for one hit. Returns True if anything changed."""
    if link.record is None or editor.root_data is None or link.record_index is None:
        raise ValueError('This hit cannot be edited.')
    member = link.source_path.rsplit('|', 1)[-1]
    table = chrbin.parse(editor.root_data.read(link.source_path), member)
    if table.stride != 20:
        raise ValueError('The hit table of this character could not be read.')
    old = table.col_record(link.record_index)
    if old.raw != link.record.raw:
        raise ValueError('This hit was changed elsewhere. Select the animation again.')
    patched = old.replace_fields(**values)
    if options is not None:
        patched = patched.replace_options(options)
    if patched.raw == old.raw:
        return False
    updated = table.replace_record(link.record_index, patched.raw)
    if chrbin.parse(updated.build(), member).col_record(link.record_index).raw != patched.raw:
        raise ValueError('The change could not be stored.')
    editor.root_data.write(link.source_path, updated.build())
    editor.update_dirty()
    editor.status.set(f'{hit_copy.hit_name(link.work_id)} changed. Save to write it.')
    editor.refresh_inspector()
    return True

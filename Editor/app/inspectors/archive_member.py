"""Details of the selected file in the Archive workspace."""
import struct
import tkinter as tk
from tkinter import messagebox

from app import hit_copy, mission_copy, names, shot_copy, table_copy, theme as T
from jus_formats import alod,bintables,chrbin,deckcompanion,gametables
from jus_package.project import join

#: File kinds by extension (alar.TYPE_BY_EXT and the shipped files).
KINDS = {'.dtx': 'Sprite', '.dig': 'Image', '.amt': 'Animations', '.aod': 'Part links', '.aar': 'Archive',
         '.atm': 'Tile map', '.bin': 'Data', '.cam': 'Camera', '.txt': 'Text', '.ncl': 'Colours', '.aft': 'Font'}
FOLDERS = {'chr/shot/': 'Projectiles', 'chr/col/': 'Hits', 'chr/effect/': 'Hit effects'}


def kind_of(name: str) -> str:
    for folder, text in FOLDERS.items():
        if name.startswith(folder):
            return text
    return KINDS.get('.' + name.rsplit('.', 1)[-1].lower(), 'Data')


def kind(entry) -> str:
    return kind_of(entry.name)


def size_text(length: int) -> str:
    return f'{length} bytes' if length < 1024 else f'{length / 1024:,.1f} KB'


def render_archive_member_details(editor, hex_id):
    ins = editor.member_details
    ins.clear()
    if getattr(editor, '_table', None):
        editor._table_details(ins, *editor._table)
        return
    if not editor.container:
        ins.section('Archive')
        ins.text('Select an archive in the Project panel.')
        return
    arc = editor.root_data.archive(editor.container)
    ins.section('Archive', note=names.stem(editor.container))
    ins.value('Files', str(len(arc.entries)))
    ins.buttons(('Add file…', editor.add_member), ('Check archive', editor.rebuild_check))
    e = editor._selected_member()
    if e is None:
        return
    ins.section('File', note=e.name)
    ins.value('Kind', kind(e))
    ins.value('Size', size_text(len(e.data)))
    if e.name_hash is not None and arc.expected_hash(e) != e.name_hash:
        ins.value('Problem', 'The game cannot find this file by its name.', colour=T.BAD)
    ins.buttons(('Extract…', editor.extract_member), ('Replace…', editor.replace_member),
                ('Remove', editor.remove_member))
    if e.ext == '.aod':
        _part_links(ins, alod.parse(e.payload()))
    if editor.container.endswith('deck/Deck.aar') and len(e.payload()) == 0x40:
        _deck_text(editor, ins, deckcompanion.parse(e.payload()))
    if editor.container.endswith('deck/Deck.aar') and len(e.payload()) == 0x5C:
        _deck(editor, ins, bintables.parse_deck(e.payload()))
    if e.ext == '.bin':
        _game_list(editor, ins, e)
    if chrbin.kind_of(e.name) in ('shot', 'col', 'effect'):
        _character_table(editor, ins, e)


def _part_links(ins, table):
    from app.ui_copy import part_name
    ins.section('Part links', note='Which part follows which.')
    for node in table.nodes:
        ins.value(part_name(node.name), f'Follows {part_name(node.parent).lower()}' if node.parent
                  else 'Moves on its own')
    ins.evidence('Observed descriptors', 'Cross-checked',
                 '1,247 original ALOD files: all 1,078 observed property descriptors '
                 'are 0x00000010 ParentNodeID (4-byte source node names). '
                 'ARM9 main 02020F7C registers ParentNodeID; unknown bytes preserved.')


def _profile_list(editor, path):
    """{'12: Tokyo': 12} from one of the game's lists of names."""
    try:
        table = gametables.view(path, editor.root_data.read(path))
    except (OSError, ValueError, KeyError):
        return {}
    return {table_copy.label(r): i for i, r in enumerate(table.records)}


def _deck_text(editor, ins, companion):
    """The rival who uses a deck: DeckSelect ov01 0215EE38 reads +0x34/+0x35 and calls main 02075788
    (pname.bin) / 02075678 (location.bin). Battles and wins: jus_formats.deckcompanion."""
    ins.section('Rival', note='The player who comes with this deck.')
    name, comment = tk.StringVar(value=companion.name), tk.StringVar(value=companion.comment)
    ins.entry('Name', name, 'Up to 9 characters.')
    ins.entry('Comment', comment, 'Up to 31 letters, or 15 Japanese characters.')
    lists = []
    for caption, choices, value, tip in (
            ('Profile title', mission_copy.personalities(editor.root_data) or _profile_list(editor, 'bin/pname.bin'),
             companion.profile_name_index, 'Also decides how the computer plays this rival. The strength goes from 0 to 7.'),
            ('Place', _profile_list(editor, 'bin/location.bin'), companion.location_index, None)):
        choices, current = hit_copy.with_current(choices, value, f'{value}: Not in the game data')
        var = tk.StringVar(value=current)
        ins.combo(caption, var, list(choices), tip)
        lists.append((choices, var))
    battles, wins = tk.StringVar(value=str(companion.battles)), tk.StringVar(value=str(companion.wins))
    ins.entry('Battles', battles)
    ins.entry('Wins', wins, 'Not more than the battles.')
    member = editor._selected_member()

    def change():
        try:
            counts = [int(var.get()) for var in (battles, wins)]
        except ValueError:
            messagebox.showerror('Rival', 'Battles and wins must be whole numbers.')
            return
        if not 0 <= counts[1] <= counts[0] < 9999:
            messagebox.showerror('Rival', 'Enter fewer than 9999 battles, and not more wins than battles.')
            return
        try:
            changed = companion.replace_name(name.get()).replace_comment(comment.get())
        except ValueError:
            messagebox.showerror('Rival', 'The name or the comment is too long, or the game has no such character.')
            return
        changed = changed.replace_profile(title=lists[0][0][lists[0][1].get()], place=lists[1][0][lists[1][1].get()],
                                          battles=counts[0], wins=counts[1])
        if changed.raw == companion.raw:
            return
        row = editor.member_tree.focus()
        editor.root_data.write(join(editor.container, member.name), changed.build())
        editor.after_archive_edit()
        if editor.member_tree.exists(row):
            editor.member_tree.selection_set(row)
            editor.member_tree.focus(row)
            editor.member_tree.see(row)
            editor._member_details()
        editor.status.set('Rival changed. Save the project to keep it.')
    ins.buttons(('Change rival', change))


def _deck(editor, ins, deck):
    koma = bintables.koma_names(editor.root_data)
    ins.section('Deck', note=deck.name)
    for s in deck.slots:
        if s.empty:
            continue
        label = koma[s.koma].replace('|', ' ').strip() if s.koma < len(koma) else 'Unknown Koma'
        ins.value(f'Column {s.column + 1}, row {s.row + 1}', f'{label} (#{s.koma})')


def _game_list(editor, ins, e):
    try:
        table = gametables.view(e.name, e.payload())
    except (ValueError, struct.error):
        ins.value('Problem', 'This list could not be read.', colour=T.BAD)
        return
    if table is None:
        return
    table = table_copy.readable(editor.root_data, e.name, table)
    ins.section(table_copy.title(e.name, table), note=f'{len(table.records)} entries')
    for r in table.records[:40]:
        label = table_copy.label(r)
        number, _, text = label.partition(': ')
        rest = [f'{name}: {value}' for name, value in table_copy.fields(r)[:6] if value != text]
        ins.value(number, '\n'.join(filter(None, [text, *rest])) or '—')
    if len(table.records) > 40:
        ins.text(f'{len(table.records) - 40} more are not listed here.')


def _character_table(editor, ins, e):
    table = chrbin.parse(e.payload(), e.name)
    if table.kind == 'shot' and table.stride == 32:
        ins.section('Projectiles', note=f'{table.count} in this file')
        if table.count:
            from app.widgets.shot_editor import ShotEditor
            ins.buttons(('Edit projectiles…', lambda: ShotEditor(editor, join(editor.container, e.name))))
        for i in range(table.count):
            rec = table.shot_record(i)
            ins.value(str(i + 1), f'{shot_copy.summary(rec)}\n{names.animation(editor, rec.reference0)}')
        ins.evidence('Shot duration/flags', 'Direct', 'overlay6 02158470/0216ACC8 and per-handler callbacks')
    elif table.kind == 'effect' and table.stride == 8:
        ins.section('Hit effects', note='Shown and heard when an attack hits.')
        for i in range(table.count):
            ins.value(str(i + 1), names.animation(editor, table.effect_record(i).animation_id))
        ins.evidence('Effect animation/audio dispatch', 'Direct',
                     'ov06 02153CE8 reads BattlePrmData+0x14 effect table; '
                     '0206C7FC selects ALMT, and +0x04/+0x06 feed 0207342C sound')
    elif table.kind == 'col' and table.stride == 20:
        ins.section('Hits', note='Change them in the Roster, in the Inspector of an animation that uses them.')
        for i in range(table.count):
            ins.value(f'Hit {i + 1}', hit_copy.summary(table.col_record(i)).capitalize())
        ins.evidence('Impact status / knockback / linked effects', 'Direct',
                     'main 02080F14: source+0x03 status lane, +0x0C/+0x0D '
                     'knockback, +0x0E/+0x0F impact selectors; '
                     'ov06 02153CE8: built-in and character effect routing')

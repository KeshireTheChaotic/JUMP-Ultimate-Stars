"""Details of the selected file in the Archive workspace."""
import struct
from app import hit_copy, names, shot_copy, table_copy, theme as T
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
        _game_list(ins, e)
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


def _deck_text(editor, ins, companion):
    ins.section('Deck text')
    ins.value('Name', companion.name)
    ins.value('Comment', companion.comment)
    for caption, path, index in (('Profile name', 'bin/pname.bin', companion.profile_name_index),
                                 ('Place', 'bin/location.bin', companion.location_index)):
        try:
            table = gametables.view(path, editor.root_data.read(path))
            ins.value(caption, table_copy.label(table.records[index]).partition(': ')[2] or 'None')
        except (OSError, ValueError, IndexError, KeyError):
            ins.value(caption, 'Not found in the game data.', colour=T.WARN)
    ins.evidence('Profile and location indexes', 'Direct',
                 'DeckSelect ov01 0215EE38 reads +0x34/+0x35 and calls '
                 'main 02075788 (pname.bin) / 02075678 (location.bin); 75/75 original indexes valid')


def _deck(editor, ins, deck):
    koma = bintables.koma_names(editor.root_data)
    ins.section('Deck', note=deck.name)
    for s in deck.slots:
        if s.empty:
            continue
        label = koma[s.koma].replace('|', ' ').strip() if s.koma < len(koma) else 'Unknown Koma'
        ins.value(f'Column {s.column + 1}, row {s.row + 1}', f'{label} (#{s.koma})')


def _game_list(ins, e):
    try:
        table = gametables.view(e.name, e.payload())
    except (ValueError, struct.error):
        ins.value('Problem', 'This list could not be read.', colour=T.BAD)
        return
    if table is None:
        return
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

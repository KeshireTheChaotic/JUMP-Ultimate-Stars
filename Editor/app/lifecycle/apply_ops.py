"""R08 original EditorApp apply path, source-preserving transfer."""
from __future__ import annotations
import json
from pathlib import Path
from tkinter import filedialog,messagebox,simpledialog
from app import names
from app.parsing import parse_int
from app.problems import reason
from jus_formats import alar,almt,dstx as dstxmod,sprite
from jus_package import images,package,spriteedit
from jus_package.project import join,split

def mark_almt(editor):
    editor.almt_dirty = True
    editor.update_dirty()


def apply_almt(editor):
    if not editor.almt or not editor.almt_path:
        return
    try:
        data = editor.almt.build()
        almt.parse(data)
    except Exception as exc:  # noqa: BLE001
        messagebox.showerror('Apply animations', f'The animations could not be stored.\n{reason(exc, "A value or a part does not fit into the file.")}')
        return
    editor.root_data.write(editor.almt_path, data)
    container = join(*split(editor.almt_path)[:-1])
    arc = editor.root_data.archive(container)
    rep = package.ImportReport()
    package._sync_spans(arc, rep)
    if arc.version == 2:
        arc.id_low = arc.id_high = None
    editor.root_data.mark_archive_dirty(container)
    editor.almt_dirty = False
    editor._load_effect_catalog()
    editor._refresh_pursuer_links()
    editor.update_dirty()
    editor.populate_archive()
    editor.status.set(f'Animations of {names.stem(editor.almt_path)} applied. Save to write them.')


def export_almt_json(editor):
    if not editor.almt:
        return
    p = filedialog.asksaveasfilename(defaultextension='.json', filetypes=[('JSON', '*.json')],
                                     initialfile=split(editor.almt_path)[-1] + '.json')
    if p:
        Path(p).write_text(json.dumps(almt.to_dict(editor.almt), indent=1) + '\n', encoding='utf-8')


def import_almt_json(editor):
    if not editor.almt:
        return
    p = filedialog.askopenfilename(filetypes=[('JSON', '*.json')])
    if not p:
        return
    try:
        new = almt.from_dict(json.loads(Path(p).read_text(encoding='utf-8')))
    except Exception as exc:  # noqa: BLE001
        messagebox.showerror('Import animations', f'This file could not be read.\n{reason(exc)}')
        return
    editor.checkpoint('import animations')
    editor.almt = new
    editor.mark_almt()
    editor.populate_moves()


def apply_move_props(editor):
    m = editor.move
    if not m:
        return
    try:
        number, duration = int(editor._mv['id'].get()), int(editor._mv['duration'].get())
        if not 0 <= number <= 255:
            raise ValueError('The number must be between 0 and 255.')
        if not 0 <= duration <= 65535:
            raise ValueError('The length must be between 0 and 65535 frames.')
        new = (m.id & ~0xFF | number, duration, (m.flags & ~1) | (1 if editor._mv['loop'].get() else 0))
    except ValueError as exc:
        text = str(exc)
        messagebox.showerror('Animation', 'Enter whole numbers.' if 'invalid literal' in text else text)
        return
    if new == (m.id, m.duration, m.flags):
        return
    editor.checkpoint('animation settings')
    m.id, m.duration, m.flags = new
    m.touch()
    editor.mark_almt()
    editor._move_row(editor.almt.moves.index(m))
    editor.refresh_animation()


def _after_piece_edit(editor):
    d = editor.sprite_d
    fr = d.frames[editor.frame_i]
    if d.version == 2:
        fr.bounds = fr.computed_bounds()
    d.frame_refs = None
    editor.sprite_dirty = True
    editor.update_dirty()
    editor.filmstrip.invalidate(editor.frame_i)
    editor.redraw_sprite()


def apply_piece(editor):
    p = editor._piece()
    if p is None:
        return
    try:
        shape = int(editor._pv['shape'].get().split(':')[0])
        bank = parse_int(editor._pv['bank'].get())
        attr = (p.attr & ~0xFF7F) | shape | (0x10 if editor._pv['h'].get() else 0) | \
            (0x20 if editor._pv['v'].get() else 0) | (0x40 if editor._pv['b2'].get() else 0) | ((bank & 0xFF) << 8)
        new = dstxmod.Piece(parse_int(editor._pv['index'].get()), parse_int(editor._pv['x'].get()),
                            parse_int(editor._pv['y'].get()), attr)
        new.size
        if not (-128 <= new.x <= 127 and -128 <= new.y <= 127) or not 0 <= new.index <= 0xFFFF:
            raise ValueError('X and Y must be between -128 and 127, the image number between 0 and 65535.')
    except (ValueError, KeyError) as exc:
        messagebox.showerror('Piece', reason(exc, 'These values cannot be stored.'))
        return
    if new == p:
        return
    editor.checkpoint('edit piece', kind='sprite')
    editor.sprite_d.frames[editor.frame_i].pieces[editor.piece_i] = new
    editor._after_piece_edit()


def mark_sprite(editor):
    editor.sprite_dirty = True
    editor.update_dirty()


def apply_sprite(editor):
    if not editor.sprite_d or not editor.sprite_dirty:
        return
    d, g = editor.sprite_d, editor.sprite_g
    try:
        if d.embedded is not None and g is not None:
            d.embedded = g.build()
        elif g is not None and editor.sprite_g_path:
            editor.root_data.write(editor.sprite_g_path, g.build())
        editor.root_data.write(editor.sprite_path, d.build())
    except Exception as exc:  # noqa: BLE001
        messagebox.showerror('Apply sprite', f'The sprite could not be stored.\n{reason(exc, "A value or a picture does not fit into the file.")}')
        return
    editor.sprite_dirty = False
    if editor.index:
        editor.index.invalidate()
    editor._frame_cache.clear()
    editor.update_dirty()
    editor.populate_archive()
    editor.status.set(f'Sprite {names.stem(editor.sprite_path)} applied. Save to write it.')


def export_frames(editor):
    d, g = editor.sprite_d, editor.sprite_g
    if not d or not g:
        return
    out = filedialog.askdirectory(title='Folder for the pictures')
    if not out:
        return
    src = sprite.SpriteSource(g)
    canvas = sprite.frame_extent(d)
    meta = {'canvas': list(canvas), 'frames': []}
    for i, fr in enumerate(d.frames):
        if fr.pieces:
            images.save_png(sprite.compose(fr, src, canvas=canvas), g.palettes, Path(out) / f'{i:03d}.png')
        meta['frames'].append({'png': f'{i:03d}.png' if fr.pieces else None,
                               'pieces': [p.to_list() for p in fr.pieces]})
    (Path(out) / 'frames.json').write_text(json.dumps(meta, indent=1), encoding='utf-8')
    editor.status.set(f'Exported {len(d.frames)} frames to {out}')


def _ask_png_origin(editor, path):
    meta = Path(path).with_name('frames.json')
    if meta.is_file():
        try:
            cv = json.loads(meta.read_text(encoding='utf-8'))['canvas']
            return int(cv[0]), int(cv[1])
        except (KeyError, ValueError, IndexError):
            pass
    cv = sprite.frame_extent(editor.sprite_d)
    from app.widgets.number_form import ask_numbers
    values = ask_numbers(editor, 'Picture position', [('Left edge', cv[0], -4096, 4096), ('Top edge', cv[1], -4096, 4096)],
                         'Where the top left corner of the picture goes, in pixels from the centre of the sprite.')
    return None if values is None else tuple(values)


def import_frame(editor, append):
    d, g = editor.sprite_d, editor.sprite_g
    if not d or not g:
        return
    if sprite.SpriteSource(g).is_atlas:
        messagebox.showinfo('Sprite sheet', 'The frames of this sprite share one sprite sheet. Use Import sprite sheet…, '
                            'then edit the pieces.')
        return
    i = len(d.frames) if append else editor.frame_i
    if i is None:
        return
    p = filedialog.askopenfilename(filetypes=[('PNG', '*.png')])
    if not p:
        return
    origin = editor._ask_png_origin(p)
    if origin is None:
        return
    warn = []
    snap = editor._sprite_snapshot()
    try:
        img = images.load_png(Path(p), g.palettes, origin[0], origin[1], warn)
        spriteedit.set_frame_image(d, g, i, img, warn)
    except Exception as exc:  # noqa: BLE001
        messagebox.showerror('Import frame', reason(exc, 'This picture does not fit into the sprite.'))
        return
    editor.checkpoint('import frame', kind='sprite', snap=snap)
    editor.mark_sprite()
    editor.populate_frames(select=i)
    if warn:
        messagebox.showwarning('Import frame', '\n'.join(warn[:20]))


def relayout_frame(editor):
    d, g = editor.sprite_d, editor.sprite_g
    i = editor.frame_i
    if not d or not g or i is None or not d.frames[i].pieces:
        return
    src = sprite.SpriteSource(g)
    if src.is_atlas:
        editor.status.set('The frames of this sprite share one sprite sheet, so their pieces stay as they are.')
        return
    editor.checkpoint('rebuild pieces', kind='sprite')
    img = sprite.compose(d.frames[i], src)
    spriteedit.set_frame_image(d, g, i, img, [], relayout=True)
    editor.mark_sprite()
    editor.piece_i = None
    editor.filmstrip.invalidate(i)
    editor.redraw_sprite()
    editor.status.set(f'Frame {i}: {len(d.frames[i].pieces)} pieces after rebuilding')


def delete_frame(editor):
    d = editor.sprite_d
    i = editor.frame_i
    if d is None or i is None:
        return
    if messagebox.askyesno('Delete frame', f'Delete frame {i}? Later frames move down by one. '
                                           'Animations keep their old frame numbers, so check them afterwards.'):
        editor.checkpoint('delete frame', kind='sprite')
        spriteedit.delete_frame(d, i)
        editor.mark_sprite()
        editor.populate_frames(select=max(0, i - 1))


def export_atlas(editor):
    g = editor.sprite_g
    if not g or not sprite.SpriteSource(g).is_atlas:
        messagebox.showinfo('Sprite sheet', 'This sprite has no sprite sheet.')
        return
    p = filedialog.asksaveasfilename(defaultextension='.png', filetypes=[('PNG', '*.png')])
    if p:
        images.save_png(sprite.atlas_image(g, 0), g.palettes, Path(p))


def import_atlas(editor):
    g = editor.sprite_g
    if not g or not sprite.SpriteSource(g).is_atlas:
        messagebox.showinfo('Sprite sheet', 'This sprite has no sprite sheet.')
        return
    p = filedialog.askopenfilename(filetypes=[('PNG', '*.png')])
    if not p:
        return
    snap = editor._sprite_snapshot()
    try:
        spriteedit.set_atlas_image(g, images.load_png(Path(p), g.palettes, 0, 0))
    except Exception as exc:  # noqa: BLE001
        messagebox.showerror('Sprite sheet', reason(exc, 'This picture does not fit into the sprite sheet.'))
        return
    editor.checkpoint('import sprite sheet', kind='sprite', snap=snap)
    editor.mark_sprite()
    editor.redraw_sprite(thumbs=True)


def edit_palette(editor):
    g = editor.sprite_g
    if not g:
        return
    from app.widgets.palette_editor import PaletteEditor
    PaletteEditor(editor, g.palettes, editor._palette_done)


def _palette_done(editor, banks):
    if not banks or any(len(b) != 16 or not all(0 <= v <= 0xFFFF for v in b) for b in banks):
        messagebox.showerror('Palette', 'Each palette needs 16 colours.')
        return False
    if banks == editor.sprite_g.palettes:
        return True
    editor.checkpoint('edit palette', kind='sprite')
    editor.sprite_g.palettes = [list(bank) for bank in banks]
    editor.mark_sprite()
    editor.redraw_sprite(thumbs=True)
    return True


def extract_member(editor):
    e = editor._selected_member()
    if not e:
        return
    p = filedialog.asksaveasfilename(initialfile=Path(e.name).name)
    if p:
        Path(p).write_bytes(e.payload())


def replace_member(editor):
    e = editor._selected_member()
    if not e:
        return
    p = filedialog.askopenfilename(title=f'Replacement for {e.name}')
    if not p:
        return
    editor.root_data.write(join(editor.container, e.name), Path(p).read_bytes())
    editor.after_archive_edit()


def _new_file_number(editor, arc, name):
    """The number of the file's partner (a sprite and its image share one), else the next free one."""
    base = name.rsplit('.', 1)[0].rstrip('_')
    for entry in arc.entries:
        if entry.name.rsplit('.', 1)[0].rstrip('_') == base and entry.name != name:
            return entry.resource_id
    number = max((e.resource_id + max(1, e.span) for e in arc.entries), default=1)
    used = editor.index.by_rid if editor.index else {}
    while number in used:
        number += 1
    return number


def add_member(editor):
    if not editor.container:
        return
    p = filedialog.askopenfilename(title='File to add')
    if not p:
        return
    name = simpledialog.askstring('Add file', 'Name of the file in this archive:', initialvalue=Path(p).name,
                                  parent=editor)
    if not name:
        return
    arc = editor.root_data.archive(editor.container)
    number = 0
    if arc.version == 2:
        from app.widgets.number_form import ask_numbers
        answer = ask_numbers(editor, 'Add file', [('File number', _new_file_number(editor, arc, name), 0, 0xFFFFFF)],
                             'Animations and sprites find files by their number. A sprite and its image share one.')
        if answer is None:
            return
        number = alar.TYPE_BY_EXT.get(Path(name).suffix.lower(), 0) << 24 | answer[0]
    try:
        entry = alar.Entry(name, b'', number)
        entry.set_payload(Path(p).read_bytes(), False)
        editor.root_data.add(editor.container, entry)
    except Exception as exc:  # noqa: BLE001
        messagebox.showerror('Add file', reason(exc, 'This file cannot be added.'))
        return
    editor.after_archive_edit()


def remove_member(editor):
    e = editor._selected_member()
    if e and messagebox.askyesno('Remove file', f'Remove {e.name} from this archive?'):
        editor.root_data.remove(join(editor.container, e.name))
        editor.after_archive_edit()


def after_archive_edit(editor):
    if editor.index:
        editor.index.rebuild()
    editor.update_dirty()
    editor.select_container(editor.container, editor._char_of(editor.container) if len(editor.scope) > 1 else None)


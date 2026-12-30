"""Export and import of Screen workspace backgrounds as PNG."""
from __future__ import annotations

import re
import tkinter as tk
from pathlib import Path
from tkinter import filedialog, messagebox

from jus_package import backgroundedit, scenes
from jus_package.project import join, split
from app.problems import reason


def _problem(exc: Exception) -> str:
    """Plain text for an import that was refused (the checks are worded for developers)."""
    text = str(exc)
    for part, plain in (
            ('the complete', 'The PNG must have the size of the whole background.'),
            ('exported from', 'This PNG was exported from another background.'),
            ('a different DSIG', 'This PNG was exported from another background.'),
            ('override sources', 'This PNG was exported from another version of this background.'),
            ('partial alpha', 'Every pixel must be either solid or fully transparent.'),
            ('no unreferenced', 'The picture needs more different tiles than there is room for. '
                                'Repeat more of the existing picture.')):
        if part in text:
            return plain
    return 'This PNG cannot be used for this background. Nothing was changed.'


def _title(ws, layer):
    return ws._layer_title(layer.name) if hasattr(ws, '_layer_title') else layer.name


def _layer_for_row(ws, row):
    iid = str(row.get('id', '')) if row else ''
    return next((layer for layer in ws.layers if layer.name == iid), None)


def _translation_folder(ws) -> Path:
    root = ws.app.root_data
    candidate = Path(root.root).parent / 'Translation' if root else Path.cwd()
    previous = getattr(ws, '_background_png_folder', None)
    if previous and Path(previous).is_dir():
        return Path(previous)
    return candidate if candidate.is_dir() else Path.cwd()


def _overrides(ws, layer):
    return tuple(ws.cfg.get(layer.name, {}).get('palette_overrides', ()))


def show_background_menu(ws, row, event):
    layer = _layer_for_row(ws, row)
    if layer is None or not layer.image_path:
        return
    if ws.sel != layer.name:
        ws.sel = layer.name
        ws.refresh_inspector()
        ws.view.redraw()
    menu = tk.Menu(ws.app, tearoff=False)
    menu.add_command(
        label='Export as PNG…',
        command=lambda: export_background(ws, layer.atm_path))
    menu.add_command(
        label='Import PNG…',
        command=lambda: import_background(ws, layer.atm_path))
    menu.add_separator()
    menu.add_command(label='Files…', command=ws._edit_source_assets)
    try:
        menu.tk_popup(event.x_root, event.y_root)
    finally:
        menu.grab_release()
    return 'break'


def show_view_background_menu(ws, event):
    """Right-click a source-backed region; select its upper visible BG layer."""
    if not ws.layers:
        return
    x, y = ws.view.to_world(event.x, event.y)
    target = None
    screen = None
    for name, (ox, oy) in (('Top', (0, 0)), ('Bottom', (0, 192 + 28))):
        if ox <= x < ox+256 and oy <= y < oy+192:
            screen = name
            x, y = x-ox, y-oy
            break
    if screen is None:
        return
    for name in reversed(ws.order):
        cfg = ws.cfg.get(name, {})
        img = ws.images.get(name)
        if (cfg.get('screen') != screen or img is None
                or not ws._shown(name)):
            continue
        px = (int(x)+cfg['sx']) % img.width
        py = (int(y)+cfg['sy']) % img.height
        if img.getpixel((px,py))[3] > 0:
            target = name
            break
    if target is None and ws.sel in ws.order and ws.cfg.get(ws.sel,{}).get('screen') == screen:
        target = ws.sel
    if target is None:
        target = next((name for name in reversed(ws.order)
                       if ws.cfg.get(name, {}).get('screen') == screen
                       and ws.images.get(name) is not None),None)
    if target:
        return show_background_menu(ws, {'id':target}, event)


def export_background(ws, atm_path: str):
    layer = next((l for l in ws.layers if l.atm_path == atm_path), None)
    if not layer or not layer.image_path:
        return
    name = re.sub(r'[^A-Za-z0-9_.-]+','_',split(layer.atm_path)[-1])
    basename = Path(name).stem + '_background.png'
    path = filedialog.asksaveasfilename(
        parent=ws.app, title=f'Export {_title(ws, layer)}',
        initialdir=str(_translation_folder(ws)), initialfile=basename,
        defaultextension='.png', filetypes=[('PNG picture','*.png')])
    if not path:
        return
    try:
        backgroundedit.export_background_png(
            ws.app.root_data, layer, Path(path), _overrides(ws, layer))
    except OSError as exc:
        messagebox.showerror('Export background', reason(exc), parent=ws.app)
        return
    except (ValueError, KeyError):
        messagebox.showerror('Export background', 'This background cannot be exported as a PNG.', parent=ws.app)
        return
    ws._background_png_folder = str(Path(path).parent)
    ws.app.status.set(f'{_title(ws, layer)} exported to {Path(path).name}.')


def import_background(ws, atm_path: str):
    layer = next((l for l in ws.layers if l.atm_path == atm_path), None)
    if not layer or not layer.image_path:
        return
    path = filedialog.askopenfilename(
        parent=ws.app, title=f'Import {_title(ws, layer)} ({layer.size[0]} × {layer.size[1]} pixels)',
        initialdir=str(_translation_folder(ws)), filetypes=[('PNG picture','*.png')])
    if not path:
        return
    ws._background_png_folder = str(Path(path).parent)
    root = ws.app.root_data
    overrides = _overrides(ws, layer)
    # Include all same-archive maps referencing the same image, even those
    # not displayed in the current scene variant; do not edit their tiles.
    other = list(ws.layers)
    parts = split(layer.atm_path)
    try:
        if len(parts) > 1:
            container = join(*parts[:-1])
            other += scenes.find_layers(root, container)
        unique = {x.atm_path:x for x in other}
        other = list(unique.values())
        try:
            patch = backgroundedit.plan_background_import(
                root, layer, Path(path), override_paths=overrides,
                other_layers=other)
        except backgroundedit.PaletteMismatch as exc:
            # Non-native colours cannot fit 4/8bpp without quantisation.
            # Never silently quantise antialiased or newly coloured text.
            if 'partial alpha' in str(exc):
                raise
            if not messagebox.askyesno(
                    'Import background',
                    f'{exc.count} pixels have colours that this background does not have.\n\n'
                    'Use the closest colours instead?',
                    parent=ws.app):
                return
            patch = backgroundedit.plan_background_import(
                root, layer, Path(path), override_paths=overrides,
                other_layers=other, allow_nearest=True)
        if (patch.atm_bytes == root.read(patch.atm_path)
                and patch.image_bytes == root.read(patch.image_path)):
            ws.app.status.set(f'{_title(ws, layer)} already looks like this PNG.')
            return
        aliases = [_title(ws, item) + ' (' + ws.cfg[item.name]['screen'].lower() + ' screen)' for item in ws.layers
                   if item.atm_path == layer.atm_path and item.name != layer.name]
        if aliases and not messagebox.askyesno(
                'Import background',
                'This picture is also used by ' + ', '.join(aliases) + '.\n\n'
                'It will change everywhere. Continue?', parent=ws.app):
            return
        backgroundedit.stage_background_patch(root, patch)
    except (ValueError, KeyError, OSError) as exc:
        messagebox.showerror('Import background', _problem(exc), parent=ws.app)
        return
    ws.app.update_dirty()
    # Reload from the staged original resources and reselect the layer.
    if ws.mode.get() == 'Scenes' and ws.scene_id is not None:
        ws.load_scene(ws.scene_id, preserve_selection=True)
    elif ws.archive:
        ws.load(ws.archive)
    matching = next((l for l in ws.layers if l.atm_path == atm_path),None)
    if matching:
        ws.sel = matching.name
        ws.refresh()
    ws.app.status.set(
        f'{_title(ws, layer)} replaced.'
        + (f' {patch.quantized_pixels} pixels got the closest colour.' if patch.quantized_pixels else '')
        + ' Use Save to keep it.')

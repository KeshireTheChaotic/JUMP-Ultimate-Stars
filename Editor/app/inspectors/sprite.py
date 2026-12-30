"""Details of the selected sprite, frame and piece."""
import tkinter as tk
from app import names
from jus_formats import dstx as dstxmod,sprite

def render_sprite_inspector(editor, hex_id, shape_label):
    ins = editor.details
    ins.clear()
    d, g = editor.sprite_d, editor.sprite_g
    if d is None:
        ins.section('Sprite')
        ins.text('Choose a character on the left, then a sprite above.')
        return
    p = editor._piece()
    if p is not None:
        ins.section(f'Piece {editor.piece_i}')
        editor._pv = {'index': tk.StringVar(value=str(p.index)), 'x': tk.StringVar(value=str(p.x)),
                    'y': tk.StringVar(value=str(p.y)),
                    'shape': tk.StringVar(value=shape_label(p.shape) if p.shape in dstxmod.SHAPES else str(p.shape)),
                    'h': tk.BooleanVar(value=p.hflip), 'v': tk.BooleanVar(value=p.vflip),
                    'b2': tk.BooleanVar(value=bool(p.attr & 0x40)), 'bank': tk.StringVar(value=str(p.bank))}
        ins.spin('X', editor._pv['x'], -128, 127, on_change=editor.apply_piece)
        ins.spin('Y', editor._pv['y'], -128, 127, on_change=editor.apply_piece)
        ins.combo('Size', editor._pv['shape'], [shape_label(c) for c in sorted(dstxmod.SHAPES)],
                  on_change=editor.apply_piece)
        ins.spin('Picture', editor._pv['index'], 0, 65535, 'Which part of the image this piece shows.',
                 on_change=editor.apply_piece)
        ins.spin('Palette', editor._pv['bank'], 0, 255, on_change=editor.apply_piece)
        ins.check('Mirror horizontally', editor._pv['h'], on_change=editor.apply_piece)
        ins.check('Mirror vertically', editor._pv['v'], on_change=editor.apply_piece)
        ins.check('Only 4 colours', editor._pv['b2'], 'The piece is stored with 4 instead of 16 colours.',
                  on_change=editor.apply_piece)
    if editor.frame_i is not None:
        fr = d.frames[editor.frame_i]
        ins.section(f'Frame {editor.frame_i}')
        ins.value('Pieces', str(len(fr.pieces)))
        r = sprite.frame_rect(fr)
        ins.value('Size', f'{r[2] - r[0]} × {r[3] - r[1]} pixels' if r else 'Empty')
    ins.section('Sprite', note=names.stem(editor.sprite_path) or None)
    ins.value('Frames', str(len(d.frames)))
    if g is None:
        ins.text('The picture of this sprite is missing, so it cannot be shown.')
        return
    ins.section('Palette', note='Click a row to use it for the selected piece.')
    ins.widget(editor._palette_widget)
    ins.buttons(('Edit colours…', editor.edit_palette))

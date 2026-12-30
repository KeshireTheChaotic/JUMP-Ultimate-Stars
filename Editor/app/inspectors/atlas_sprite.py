"""Actions for sprites whose frames share one sprite sheet."""
from __future__ import annotations

from jus_formats import sprite
from .sprite import render_sprite_inspector as _original_inspector


def render_sprite_inspector(editor, hex_id, shape_label) -> None:
    _original_inspector(editor, hex_id, shape_label)
    g = editor.sprite_g
    if g is None or not sprite.SpriteSource(g).is_atlas:
        return
    ins = editor.details
    ins.section('Sprite sheet', note='The frames of this sprite share one picture.')
    ins.buttons(('Export…', editor.export_atlas), ('Import…', editor.import_atlas),
                ('Replace this frame…', lambda: editor.import_frame(False)))
    ins.text('A larger picture uses free space of the sheet. You are asked before other frames change.')

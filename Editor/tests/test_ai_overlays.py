"""The AI overlays of the Animation and Level workspaces: off until switched on."""
import os
import sys
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from jus_formats import battleai  # noqa: E402

DATA = Path(os.environ.get('JUS_DATA', r'D:\Library\Development\JUS\data'))


@unittest.skipUnless((DATA / 'chr/ChrBin.aar').is_file() and (DATA / 'stage/stage.aar').is_file(),
                     'requires extracted data')
class AiOverlays(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        from app.editor import EditorApp
        cls.app = EditorApp(str(DATA))
        cls.app.geometry('1440x920')
        cls.app.update()

    @classmethod
    def tearDownClass(cls):
        cls.app.destroy()

    def texts(self, canvas, tag='all'):
        return [canvas.itemcget(i, 'text') for i in canvas.find_withtag(tag) if canvas.type(i) == 'text']

    def test_animation_overlay(self):
        from app.renderers import animation
        app = self.app
        self.assertFalse(app.show_ai_profile.get())
        rec = battleai.HitRecord
        blocks = [b for e in app.root_data.archive('chr/ChrBin.aar').entries
                  if e.payload()[:4] == b'AIPM' for b in battleai.parse_aipm(e.payload()).blocks.values() if b.records]
        block = blocks[0]
        self.assertIsInstance(block.records[0], rec)
        first, _ = block.records[0].active
        drawn = []
        vp = SimpleNamespace(rect=lambda *a, **k: drawn.append(a), text=lambda *a, **k: None)
        info = []
        with patch.object(app, '_ai_block', return_value=block):
            animation.draw_ai_profile(app, vp, first, info)
        self.assertEqual(drawn, [r.rect for r in block.records])
        self.assertEqual(info, [])
        with patch.object(app, '_ai_block', return_value=None):
            animation.draw_ai_profile(app, vp, 0, info)
        self.assertEqual(len(info), 1)

    def test_animation_check_box_loads_and_hides_the_areas(self):
        app = self.app
        with patch('app.renderers.animation.draw_ai_profile') as draw, \
                patch.object(app, '_ai_block', return_value=None) as block:
            app.refresh_animation()
            app.redraw_view()
            draw.assert_not_called()
            block.assert_not_called()
            app.show_ai_profile.set(True)
            app.ai_overlay_changed()
            shown = draw.called or app.move is None
            app.show_ai_profile.set(False)
            draw.reset_mock()
            app.ai_overlay_changed()
            draw.assert_not_called()
        self.assertTrue(shown)

    def test_level_overlay(self):
        app = self.app
        app.show_workspace('level')
        level = app.suite['level']
        self.assertFalse(level.show_ai_nav.get())
        with patch.object(battleai, 'parse_aimv', wraps=battleai.parse_aimv) as parse:
            level.load('bg_bb')
            app.update()
            parse.assert_not_called()
            canvas = level.view.canvas
            self.assertFalse(canvas.find_withtag('ai_nav'))
            self.assertFalse(level.ai_nav_bar.winfo_ismapped())
            level.show_ai_nav.set(True)
            level.ai_nav_changed()
            app.update()
            parse.assert_called_once()
            self.assertTrue(level.ai_nav_bar.winfo_ismapped())
            lines = [i for i in canvas.find_withtag('ai_nav') if canvas.type(i) == 'line']
            graph = level._ai_nav
            self.assertEqual(len(lines), sum(len(graph.edges(k)) for k in range(7)))
            self.assertTrue(lines)
            level.ai_nav_link.set(battleai.LINK_TYPES[2])
            level.ai_nav_changed()
            app.update()
            lines = [i for i in canvas.find_withtag('ai_nav') if canvas.type(i) == 'line']
            self.assertEqual(len(lines), len(graph.edges(2)))
            level.show_ai_nav.set(False)
            level.ai_nav_changed()
            app.update()
            self.assertFalse(canvas.find_withtag('ai_nav'))
            self.assertFalse(level.ai_nav_bar.winfo_ismapped())

    def test_level_animated_cells_are_drawn_into_their_layer(self):
        app = self.app
        app.show_workspace('level')
        level = app.suite['level']
        level.load('bg_kk')
        app.update()
        layer = next(l for l in level.layers if l.name.startswith('bg_kk_01'))
        base = level.images[layer.name]
        shown = level._preview_bg_image(layer, base)
        box = (104, 192, 104 + 80, 192 + 56)
        self.assertNotEqual(shown.crop(box).tobytes(), base.crop(box).tobytes())
        self.assertNotIn('cell', ' '.join(self.texts(level.view.canvas)))


if __name__ == '__main__':
    unittest.main()

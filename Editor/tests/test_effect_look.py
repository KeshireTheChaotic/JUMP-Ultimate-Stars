"""Order and opacity of GenerateID effects (0206CA8C, 020239DC, 02015008)."""
import sys
import unittest
from pathlib import Path
from types import SimpleNamespace

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from jus_formats import almt  # noqa: E402
from jus_package import draworder  # noqa: E402


def node(*tracks):
    return almt.NodeAnim(list(tracks))


def keyed(field, *pairs):
    return almt.Track(field, True, keys=[almt.Key(t, v) for t, v in pairs])


SPAWN = keyed('GenerateID', (3, 0x100))


class EffectLook(unittest.TestCase):
    def test_start_values(self):
        look = draworder.effect_look
        self.assertEqual(look(node(SPAWN), 3, 3).draw_prio, 0xC4000)
        self.assertEqual(look(node(SPAWN), 3, 3, flags=8).draw_prio, 0xC4000 - 0x33000)
        near = almt.Track('DrawPrio', False, value=0x90000)
        self.assertEqual(look(node(near, SPAWN), 3, 9).draw_prio, 0x90000)
        self.assertEqual(look(node(near, SPAWN), 3, 9).opacity, 1.0)

    def test_priority_0x80000_leaves_the_effects_own_value(self):
        same = almt.Track('DrawPrio', False, value=0x80000)
        self.assertEqual(draworder.effect_look(node(same, SPAWN), 3, 3).draw_prio, 0xC4000)
        self.assertEqual(draworder.effect_look(node(same, SPAWN), 3, 3, common=True).draw_prio, 0x80000)

    def test_priority_is_copied_once_but_alpha_follows_the_node(self):
        prio = keyed('DrawPrio', (0, 0x90000), (5, 0xA0000))
        alpha = keyed('Alpha', (0, 0x1000), (6, 0x800), (8, 0))
        n = node(prio, alpha, SPAWN)
        at = lambda tick: draworder.effect_look(n, 3, tick)
        self.assertEqual([at(t).draw_prio for t in (3, 5, 9)], [0x90000] * 3)
        self.assertEqual([at(t).alpha for t in (3, 6, 8)], [0x1000, 0x800, 0])
        self.assertEqual(at(8).opacity, 0.0)
        self.assertTrue(0.45 < at(6).opacity < 0.55)

    def test_see_through_effects_move_forward_and_back(self):
        n = node(keyed('Alpha', (0, 0x1000), (4, 0x800), (6, 0x1000)), SPAWN)
        self.assertEqual([draworder.effect_look(n, 3, t).draw_prio for t in (3, 4, 6)], [0xC4000, 0xBC000, 0xC4000])
        self.assertEqual(draworder.set_translucent(0xC8000, False, True), (0xC8000, True))

    def test_polygon_alpha_range(self):
        self.assertEqual([draworder.polygon_alpha(a) for a in (0, 0x1000)], [0, 31])
        self.assertEqual((draworder.opacity(0), draworder.opacity(0x1000)), (0.0, 1.0))

    def test_back_to_front(self):
        items = [SimpleNamespace(name=n, look_prio=p, born=b)
                 for n, p, b in (('old', 0xC4000, 1), ('near', 0x80000, 0), ('new', 0xC4000, 5), ('far', 0xD0000, 9))]
        self.assertEqual([i.name for i in draworder.back_to_front(items)], ['far', 'old', 'new', 'near'])


if __name__ == '__main__':
    unittest.main()

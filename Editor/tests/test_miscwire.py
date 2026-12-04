import unittest
from jus_formats import miscwire,dwcwire
class TestWire(unittest.TestCase):
    def test_passmarks(self):
        v=miscwire.PassMarks(((3,7),(5,9)))
        self.assertEqual(miscwire.parse_passmarks(v.build()),v)
    def test_pattern(self):
        v=miscwire.Pattern(1,1,64,((2,3),(-1,-1)),((1,1,0,0,0,2,1),),(7,))
        self.assertEqual(miscwire.parse_pattern(v.build()),v)
        with self.assertRaises(ValueError):miscwire.parse_pattern(v.build()[:-1])
    def test_palette(self):
        v=miscwire.PaletteScript(((0,2,8,42),))
        self.assertEqual(miscwire.parse_palette(v.build()),v)
    def test_cells(self):
        v=dwcwire.Cells((dwcwire.Cell(2,((1,2,3),)),dwcwire.Cell(7,((3,2,1),))),b'\0\0')
        self.assertEqual(dwcwire.parse_cells(v.build()),v)
        with self.assertRaises(ValueError):dwcwire.parse_cells(v.build()[:-3])
    def test_words_tiles(self):
        self.assertEqual(dwcwire.parse_words(b'\x01\x02').words,(513,))
        self.assertEqual(dwcwire.parse_tiles(bytes(64)).build(),bytes(64))


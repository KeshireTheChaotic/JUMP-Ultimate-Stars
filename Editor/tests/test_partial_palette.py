import unittest
from jus_formats import dsig,altm
from jus_package.tilemap import render
class TestPartialPalette(unittest.TestCase):
    def test_partial_extended_palette(self):
        m=altm.AltmFile(width=1,height=1,entries=[0x1000])
        d=dsig.DsigFile(mode=dsig.MODE_TILED8,palettes=[[0]*16 for _ in range(17)],payload=bytes([15])*64)
        im,w=render(m,d);self.assertEqual(w,[]);self.assertEqual(im.getpixel((0,0)),(0,0,0,255))
        d.payload=bytes([16])*64
        im,w=render(m,d);self.assertTrue(w);self.assertEqual(im.getpixel((0,0)),(255,0,255,255))

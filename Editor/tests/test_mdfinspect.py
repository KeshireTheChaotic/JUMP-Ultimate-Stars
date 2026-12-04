import unittest
from struct import pack
from jus_formats import mdf, mdfinspect

class TestMdfInspect(unittest.TestCase):
    def script(self):
        load=mdf.Command(0,0,bytes([1,0])+pack('<hh',192,192)+bytes([0,3,0,0,1,0])+bytes(4)+b'a.atm\0\0\0')
        wait=mdf.Command(6,0,pack('<hH',12,0))
        move=mdf.Command(2,0,pack('<BBhhh',1,2,128,96,20))
        effect=mdf.Command(5,0,pack('<HBBBBH',4,7,0x20,1,2,0))
        layers=mdf.Command(15,0,bytes([0,64,64,4,1,32,32,8,2,64,64,4]))
        return mdf.Mdf(0,1,0,(b'a.dig',),b'',(mdf.Track((load,wait,move,effect,layers)),),())
    def test_events(self):
        s=self.script();events=list(mdfinspect.events(s))
        self.assertEqual(events[0].resource,'demo/a.atm')
        self.assertEqual(events[0].texture,'demo/a.dig')
        self.assertEqual(events[2].wait_cursor,12)
        self.assertEqual(events[2].blocking,'position callback')
        self.assertEqual(events[3].blocking,'effect callback')
        self.assertEqual(events[4].command.operands()['layers'][1]['format_raw'],8)
        self.assertEqual(mdf.parse(s.build()),s)
    def test_missing_links(self):
        s=self.script()
        self.assertEqual(mdfinspect.validate_links(s,{'demo/a.atm','demo/a.dig'}),[])
        self.assertTrue(mdfinspect.validate_links(s,{'demo/a.atm'}))
    def test_invalid_texture(self):
        from dataclasses import replace
        with self.assertRaises(ValueError):list(mdfinspect.events(replace(self.script(),texture_names=(),preload_count=0)))

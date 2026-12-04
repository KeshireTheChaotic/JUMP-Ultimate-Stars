import unittest
from struct import pack
from jus_formats import mdf,mdfplacement,mdfinspect

class TestMdfPlacement(unittest.TestCase):
    def test_settled_target(self):
        p=bytes([1,0])+pack('<hh',192,128)+bytes([0,3,0,8,1,0])+bytes(4)+b'a.atm\0\0\0'
        cmds=(mdf.Command(0,0,p),mdf.Command(1,0,pack('<BBhhh',1,0,100,90,0)),
              mdf.Command(2,0,pack('<BBhhh',1,2,150,90,4)),
              mdf.Command(6,0,pack('<hH',12,0)),mdf.Command(3,0,bytes([1,0,0,0])))
        s=mdf.Mdf(0,1,0,(b'a.dig',),b'',(mdf.Track(cmds),),())
        v=list(mdfplacement.placements(s,2))[0].slots[0]
        self.assertIsNone(v.position)
        self.assertEqual(v.target,(150,90))
        self.assertIsNotNone(v.position_fixed)
        self.assertGreater(v.position_fixed[0],100*4096)
        self.assertLess(v.position_fixed[0],150*4096)
        self.assertEqual(v.origin_argument,(96,72))
        self.assertEqual(v.priority,3)
        self.assertEqual(list(mdfplacement.placements(s,4))[0].slots[0].position,(150,90))
        self.assertEqual(list(mdfplacement.placements(s,16))[0].slots,())
    def test_async_scale(self):
        p=bytes([1,0])+pack('<hh',192,128)+bytes([0,3,0,8,1,0])+bytes(4)+b'a.atm\0\0\0'
        cmds=(mdf.Command(0,0,p),mdf.Command(1,0,pack('<BBhhh',1,0,100,90,0)),
              mdf.Command(6,0,pack('<hH',4,0)),
              mdf.Command(4,0,pack('<BBhHH',1,0,4,140,0)),
              mdf.Command(6,0,pack('<hH',8,0)))
        s=mdf.Mdf(0,1,0,(b'a.dig',),b'',(mdf.Track(cmds),),())
        v=list(mdfplacement.placements(s,4))[0].slots[0]
        self.assertEqual((v.scale_percent,v.scale_stored),(120,110))
        v=list(mdfplacement.placements(s,8))[0].slots[0]
        self.assertEqual((v.scale_percent,v.scale_stored),(140,110))
    def test_authored_keys(self):
        e=mdfinspect.AnimationEvent(0,0,4,'a.aar','a.amt',1,10,60,0,False,((0,3),(5,7)))
        self.assertEqual(e.bounds_at(4),3)
        self.assertEqual(e.bounds_at(5),7)
        with self.assertRaises(ValueError):e.bounds_at(11)

import unittest
from jus_formats import mdftransform as t
class TestTransform(unittest.TestCase):
    def test_signed_division(self):
        self.assertEqual(t.divrem(-7,3),(-2,-1))
        self.assertEqual(t.divrem(7,0),(7,0))
        self.assertEqual(t.divrem(-7,0),(-7,0))
    def test_rounding(self):
        self.assertEqual(t.position_delta(0,7,3),2*4096+4096//3)
        self.assertEqual(t.position_delta(0,8,3),3*4096)
        self.assertEqual(t.position_delta(0,-8,3),-3*4096)
        self.assertEqual(t.position_delta(0,5,2),5*4096//2)
        self.assertEqual(t.scale_delta(100,108,3),3)
        self.assertEqual(t.scale_delta(100,92,3),-3)
        self.assertEqual(t.scale_delta(100,105,2),2)
    def test_endpoints(self):
        start=t.Position.pixels(120,-50)
        for n in (1,2,3,17,60):
            self.assertEqual(t.position_after(start,(-13,200),n,n),t.Position.pixels(-13,200))
            self.assertEqual(t.scale_after(100,155,n,n),155)
    def test_zero_duration(self):
        self.assertEqual(t.scale_after(100,150,0,1),150)
        self.assertEqual(t.scale_after(150,100,0,1),100)
    def test_double_mode_guard(self):
        with self.assertRaises(ValueError):t.position_after(t.Position.pixels(0,0),(2,3),4,4,True)


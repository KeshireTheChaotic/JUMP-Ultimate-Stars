"""Synthetic tests require no original game code or data."""
import unittest
from dataclasses import replace
from jus_formats import mdf

class MdfTest(unittest.TestCase):
    def fixture(self):
        return mdf.Mdf(7, 1, 0, (b'a.dig',), b'\0\x99',
                       (mdf.Track((mdf.Command(6, 0, b'\x10\0\0\0'),)),
                        mdf.Track((mdf.Command(255, 3, b'abc'),))),
                       (mdf.Reference(b'\x01\0\0', b'a.atm\0\x99'),))

    def test_roundtrip(self):
        obj=self.fixture()
        self.assertEqual(mdf.parse(obj.build()), obj)

    def test_edit(self):
        obj=self.fixture()
        edited=replace(obj, tracks=(mdf.Track((mdf.Command(6, 0, b'\x20\0\0\0'),)),obj.tracks[1]))
        self.assertEqual(mdf.parse(edited.build()), edited)

    def test_operands(self):
        from struct import pack
        self.assertEqual(mdf.Command(2,0,pack('<BBhhh',2,1,-5,8,20)).operands(),
                         {'slot':2,'flags':1,'x':-5,'y':8,'duration_raw':20})
        self.assertEqual(mdf.Command(6,0,pack('<hH',80,0)).operands()['frames'],80)

    def test_bounds(self):
        b=self.fixture().build()
        for i in range(len(b)):
            with self.subTest(i=i), self.assertRaises(ValueError):
                mdf.parse(b[:i])

    def test_bad_instruction_size(self):
        b=bytearray(self.fixture().build())
        start=int.from_bytes(b[10:12], 'little')
        b[start+10:start+12]=b'\0\0'
        with self.assertRaises(ValueError):
            mdf.parse(b)

if __name__=='__main__':
    unittest.main()


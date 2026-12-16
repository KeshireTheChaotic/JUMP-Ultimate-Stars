import json
import struct
import tempfile
import unittest
from pathlib import Path
from compare_lcd import W,H,audit,read_lcd,compare

def bmp(path, rgb=(0,0,0), bottom_up=False):
    r,g,b=rgb
    data=bytes((b,g,r,255))*(W*H)
    path.write_bytes(struct.pack("<2sIHHI",b"BM",54+len(data),0,0,54)
        +struct.pack("<IiiHHIIiiII",40,W,H if bottom_up else -H,1,32,0,len(data),0,0,0,0)+data)

class CaptureTests(unittest.TestCase):
    def test_exact_and_color_quantization(self):
        a=bytes(W*H*3)
        b=bytearray(a); b[0]=7
        self.assertEqual(compare(a,b)["changed_pixels"],1)
        self.assertEqual(compare(a,b,3)["changed_pixels"],0)
        b[0]=8
        self.assertEqual(compare(a,b,3)["bounds"],[0,0,0,0])
    def test_manifest(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp)
            bmp(root/"native.bmp"); bmp(root/"port.bmp",bottom_up=True)
            self.assertEqual(read_lcd(root/"native.bmp"),read_lcd(root/"port.bmp"))
            m=root/"pairs.json"
            row={"label":"start","native_frame":10,"port_frame":12,
                "native":{"top":"native.bmp","bottom":"native.bmp"},
                "port":{"top":"port.bmp","bottom":"port.bmp"}}
            m.write_text(json.dumps([row]))
            self.assertTrue(audit(m,2)["passed"])
            self.assertFalse(audit(m,0)["passed"])
            bmp(root/"port.bmp",(8,0,0))
            self.assertFalse(audit(m,2)["passed"])
            m.write_text(json.dumps([row,row]))
            with self.assertRaises(ValueError): audit(m,2)
    def test_invalid_capture(self):
        with tempfile.TemporaryDirectory() as tmp:
            f=Path(tmp)/"bad.bmp"; f.write_bytes(b"BM")
            with self.assertRaises(ValueError): read_lcd(f)

if __name__=="__main__": unittest.main()


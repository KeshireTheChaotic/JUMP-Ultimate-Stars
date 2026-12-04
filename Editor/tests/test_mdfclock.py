import unittest
from struct import pack
from jus_formats import mdf,mdfclock

def cmd(op,p):return mdf.Command(op,0,p)
def script(*tracks):return mdf.Mdf(0,0,0,(),b'',tuple(mdf.Track(t) for t in tracks),())
class TestClock(unittest.TestCase):
    def test_wait_and_tracks(self):
        w=cmd(6,pack('<hH',4,0));x=cmd(3,bytes(4))
        s=script((x,w,x),(w,x))
        self.assertEqual([(e.frame,e.track,e.index) for e in mdfclock.known_events(s)],[(0,0,0),(0,0,1),(0,1,0),(4,0,2),(4,1,1)])
    def test_transition(self):
        move=cmd(2,pack('<BBhhh',0,2,0,0,8))
        self.assertEqual(mdfclock.timing(move).delay,8)
        p=cmd(4,pack('<BBhHH',0,1,0,100,0))
        self.assertEqual(mdfclock.timing(p).delay,0)
        p=cmd(4,pack('<BBhHH',0,1,4,100,0))
        self.assertEqual(mdfclock.timing(p).delay,4)
    def test_unknown_barrier(self):
        effect=cmd(10,bytes([4,2,1,0]))
        w=cmd(6,pack('<hH',8,0))
        s=script((effect,w,w),(w,w))
        e=list(mdfclock.schedule(s))
        self.assertEqual([a.label for a in e],['0','B1+0','B1+8','0','8'])
        self.assertIsNone(e[1].frame)
    def test_fade(self):
        fade=cmd(5,pack('<HBBBBH',2,2,32,0,0,0))
        end=cmd(3,bytes(4))
        self.assertEqual(mdfclock.timing(fade).delay,18)
        self.assertEqual(list(mdfclock.schedule(script((fade,end))))[1].frame,18)
        async_fade=cmd(5,pack('<HBBBBH',2,2,0,0,0,0))
        # The outstanding async flag causes another update on each tick.
        self.assertLess(list(mdfclock.schedule(script((async_fade,fade,end))))[2].frame,18)
    def test_cursors(self):
        x=cmd(3,bytes(4));w=cmd(6,pack('<hH',8,0));a=cmd(10,bytes([4,2,1,0]))
        s=script((a,x),(w,x))
        cursors=list(mdfclock.cursors(s,9))
        self.assertEqual((cursors[0].last_index,cursors[0].barrier),(0,0))
        self.assertEqual((cursors[1].last_index,cursors[1].barrier),(1,None))
    def test_shake(self):
        c=cmd(5,pack('<HBBBBH',64,7,32,0,0,0))
        self.assertEqual(mdfclock.timing(c).delay,65)

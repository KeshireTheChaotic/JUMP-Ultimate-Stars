"""Check MDF animation resource and authored-pose coverage against supplied data."""
import argparse
from collections import Counter
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from jus_formats import alar,mdf,mdfclock,mdfinspect,mdfplacement
from jus_package.mdfvisual import AnimationPreview

def main():
    p=argparse.ArgumentParser()
    p.add_argument('data',type=Path)
    args=p.parse_args()
    a=alar.open_nested((args.data/'demo/demo.aar').read_bytes())
    read=lambda n:a.get(n).payload()
    preview=AnimationPreview(read)
    c=Counter();moves=set();poses=set()
    for entry in a.entries:
        if entry.ext!='.mdf':continue
        script=mdf.parse(entry.payload())
        assert script.build()==entry.payload(),entry.name
        seq=tuple(mdfclock.schedule(script))
        end=max(e.frame for e in seq if e.frame is not None)
        for tick in (0,end//2,end):
            assert len(tuple(mdfplacement.placements(script,tick,seq)))==len(script.tracks)
            c['placement snapshots']+=1
        for ev in mdfinspect.animation_events(script,read):
            c['animation commands']+=1
            c['blocking animations']+=ev.blocking
            moves.add((ev.resource,ev.move_id))
            for tick,idx in ev.bounds_keys:
                key=(ev.resource,ev.move_id,tick)
                if key in poses:continue
                im,x,y,frame=preview.frame(ev,tick)
                assert frame==idx and im.width>0 and im.height>0,key
                poses.add(key)
        c['scripts']+=1
    print(dict(c),'unique moves',len(moves),'authored poses',len(poses),'object archives',len(preview.cache))
if __name__=='__main__':main()

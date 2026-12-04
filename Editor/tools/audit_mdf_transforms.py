"""Audit source-derived end-of-dispatch-tick transform projections."""
import argparse
from collections import Counter
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from jus_formats import alar,mdf,mdfclock,mdfinspect,mdfplacement

def main():
    p=argparse.ArgumentParser()
    p.add_argument('data',type=Path)
    args=p.parse_args()
    a=alar.open_nested((args.data/'demo/demo.aar').read_bytes())
    counts=Counter()
    for entry in a.entries:
        if entry.ext!='.mdf':continue
        s=mdf.parse(entry.payload())
        seq=tuple(mdfclock.schedule(s))
        events=tuple(mdfinspect.events(s))
        for ev in seq:
            command=s.tracks[ev.track].commands[ev.index]
            if command.opcode not in (2,4):continue
            name='position' if command.opcode==2 else 'scale'
            counts[name+' commands']+=1
            if ev.frame is None:
                counts[name+' symbolic']+=1
                continue
            if command.opcode==4 and command.operands()['word_06']==0:
                counts['zero duration scale']+=1
            snap=tuple(mdfplacement.placements(s,ev.frame,seq,events))[ev.track]
            slot=next((v for v in snap.slots if v.slot==command.payload[0]),None)
            value=None if slot is None else (slot.position_fixed if command.opcode==2 else slot.scale_percent)
            if value is None:
                counts[name+' unresolved']+=1
                print(entry.name,ev.track,ev.index,ev.frame,slot.interpolation_reason if slot else 'slot absent')
            else:counts[name+' end-of-tick value']+=1
    print(dict(counts))

if __name__=='__main__':main()

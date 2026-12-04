"""Validate MDF corpus and all source-linked tilemap previews. User-supplied data only."""
import argparse
from collections import Counter
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from jus_formats import alar,mdf,mdfinspect,altm,dsig
from jus_package.tilemap import render

def main():
    p=argparse.ArgumentParser()
    p.add_argument('data',type=Path)
    args=p.parse_args()
    a=alar.open_nested((args.data/'demo/demo.aar').read_bytes())
    names={e.name for e in a.entries}
    counts=Counter();pairs=set();warnings=[];n=0
    for e in a.entries:
        if e.ext!='.mdf':continue
        n+=1
        source=e.payload()
        script=mdf.parse(source)
        assert script.build()==source,e.name
        assert not mdfinspect.validate_links(script,names),e.name
        for ev in mdfinspect.events(script):
            counts[ev.command.opcode]+=1
            assert set(ev.command.operands())!={'raw'},(e.name,ev.track,ev.index)
            pair=(ev.resource,ev.texture)
            if not all(pair) or pair in pairs:continue
            pairs.add(pair)
            image,w=render(altm.parse(a.get(pair[0]).payload()),dsig.parse(a.get(pair[1]).payload()))
            if w:warnings.append((pair,w))
    print('MDF files',n,'commands',sum(counts.values()),'linked pairs',len(pairs),'warnings',len(warnings))
    for pair,w in warnings:print(*pair,':','; '.join(w))
if __name__=='__main__':main()

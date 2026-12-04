"""Audit each actual asset with standalone format readers (not Editor or port).

Usage: py -3 tools/audit_portable_formats.py DATA_ROOT [--csv PATH] [--strict]
Unknown files are never counted as decoded merely because they can be read as bytes.
"""
import argparse
import collections
import csv
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from jus_formats import (dwcwire, miscwire, binary, alar, almt, alod, altm, aft, dstx, dsig, koma, ncl,
    mdf, vx, nitrofs, fixedtables, battleai, bintables, deckcompanion,
    gametables, itemprob, jpower, kshape, progression, stagecamera, stagephysics,
    tutorial)

class UnknownFormat(ValueError):
    pass

def decode(name, b):
    ext=Path(name).suffix.lower()
    if not b:
        return 'empty', None
    if ext=='.amt':return 'ALMT',almt.parse(b)
    if ext=='.aod':return 'ALOD',alod.parse(b)
    if ext=='.atm':return 'ALTM',altm.parse(b)
    if ext=='.dig':return 'DSIG',dsig.parse(b)
    if ext=='.dtx':
        flag=b[5]&127
        if flag==4:return 'DSTX/koma',koma.parse(b)
        if flag in (5,6):return 'DSTX/layout',dstx.parse_layout(b)
        return 'DSTX/sprite',dstx.parse(b)
    if ext=='.mdf':return 'MDF',mdf.parse(b)
    if ext=='.cam':return 'stage camera',stagecamera.parse(b)
    if ext=='.mob':return 'stage MOB',stagephysics.parse_mob(b)
    if ext=='.ncl':return 'NCCL',ncl.parse(b)
    if ext=='.aft':return 'ALFT',aft.parse(b)
    if ext=='.ipf':return 'item probability',itemprob.ItemProb.parse(b)
    if ext=='.vx':return 'VXDS',vx.parse(b)
    if ext=='.char' and name=='ChildRom/icon.char':return 'child icon tiles',nitrofs.parse_icon(b)
    if ext=='.plt' and name=='ChildRom/icon.plt':return 'child icon palette',nitrofs.parse_icon_palette(b)
    if ext=='.srl':return 'NDS container (not executable)',nitrofs.parse_rom(b)
    if ext=='.sdat':
        from ndspy.soundArchive import SDAT
        return 'SDAT (ndspy)',SDAT(b)
    if ext!='.bin':raise UnknownFormat('unregistered extension')
    if name=='opening/PassMark.bin':return 'PassMark mapping',miscwire.parse_passmarks(b)
    if name=='opening/pattern.bin':return 'stroke database',miscwire.parse_pattern(b)
    if name=='stage/SuddenDeath.bin':return 'palette script',miscwire.parse_palette(b)
    if name=='dwc/utility.bin':return 'DWC NitroFS',nitrofs.parse_utility(b)
    if name in fixedtables.SCHEMAS:return 'fixed '+name,fixedtables.parse(name,b)
    if name=='bin/stage.bin':return 'stage catalog',fixedtables.parse_stage(b)
    if name=='bin/koma.bin':return 'Koma records',kshape.CardTable.parse(b)
    if name=='bin/kshape.bin':return 'Koma shapes',kshape.ShapeTable.parse(b)
    if name=='bin/jpower.bin':return 'JPower',jpower.parse(b)
    if name in tutorial.TUTORIAL_FILES:return 'tutorial',tutorial.Script.parse(b)
    if name.startswith(('chr/col/','chr/shot/','chr/effect/')):
        kind=name.split('/')[1]
        return 'ChrBin '+kind,fixedtables.parse_character(kind,b)
    if name.startswith('chr/ai/'):
        if name.endswith('/ai_param.bin'):return 'AI params',battleai.parse_ai_param(b)
        if b[:4]==b'AIPM':return 'AIPM',battleai.parse_aipm(b)
        if b[:4]==b'AIMV':return 'AIMV',battleai.parse_aimv(b)
        raise UnknownFormat('unrecognized AI table')
    if name.startswith('stage/'):return 'stage BIN',stagephysics.parse_stage_bin(b)
    if name.startswith('deck/'):
        if len(b)==0x40:return 'deck companion',deckcompanion.parse(b)
        if len(b)==0x5c:return 'deck preset',bintables.parse_deck(b)
        raise UnknownFormat('unrecognized deck record')
    if name in ('jgalaxy/battle.bin','jgalaxy/mission.bin'):
        return 'mission definitions',progression.DefinitionTable.parse(b)
    if name=='jgalaxy/jgalaxy.bin':return 'galaxy graph',progression.GalaxyGraph.parse(b)
    if name in bintables.GROUPED:
        return 'grouped text',bintables.grouped_text(b,*bintables.GROUPED[name])
    if name=='bin/chr_b_t.bin':return 'battle text',fixedtables.parse_battle_text(b)
    if name in ('bin/title.bin','bin/infoname.bin','bin/clearlst.bin') or name.startswith(('bin/deck/','bin/info/')):
        return 'text table',bintables.text_table(b)
    if gametables.is_palette_script(name,b):return 'palette script',miscwire.parse_palette(b)
    view=gametables.view(name,b)
    if view is not None:return 'game table '+view.title,view
    raise UnknownFormat('no verified standalone reader registered')

def audit(root):
    rows=[]; counts=collections.Counter(); archives=0; embedded=0
    def visit(b,path,name):
        nonlocal archives,embedded
        if name.lower().endswith('.aar'):
            try:
                a=alar.open_nested(b)
                archives+=1
                for e in a.entries:visit(e.payload(),path+'::'+e.name,e.name)
            except Exception as e:rows.append((path,'ALAR','error',repr(e)))
            return
        try:
            compressed=binary.is_dscp(b)
            if compressed:b=binary.dscp_unwrap(b)
            family,obj=decode(name,b)
            if obj is None:state='empty'
            elif callable(getattr(obj,'build',None)):
                state='byte-exact' if obj.build()==b else 'readable; rebuild differs'
            else:state='readable'
            if compressed:family='DSCP + '+family
            rows.append((path,family,state,'DSCP inner payload checked' if compressed else ''))
            if name.lower().endswith('.dtx'):
                off=int.from_bytes(b[8:10],'little')
                if b[off:off+4]==b'DSIG':
                    embedded+=1
                    o=dsig.parse(b[off:])
                    if o.build()!=b[off:]:rows.append((path+'::embedded DSIG','DSIG','error','rebuild differs'))
        except UnknownFormat as e:rows.append((path,'unknown','missing',str(e)))
        except Exception as e:rows.append((path,'unverified','error',repr(e)))
    files=[f for f in root.rglob('*') if f.is_file() and f.suffix.lower()!='.orig']
    for f in sorted(files):
        p=f.relative_to(root).as_posix()
        visit(f.read_bytes(),p,p)
    print('physical',len(files),'archives',archives,'leaf rows',len(rows),'embedded DSIGs',embedded)
    for _,fam,status,_ in rows:counts[fam,status]+=1
    for (fam,status),count in sorted(counts.items()):print(count,fam,status)
    print('STATUS',dict(collections.Counter(r[2] for r in rows)))
    for path,fam,status,detail in rows:
        if status in ('missing','error','readable; rebuild differs'):print(status,path,detail)
    return rows

def audit_dwc(data):
    from ndspy.soundArchive import SDAT
    root=nitrofs.parse_utility(data)
    rows=[]
    for member in root.members:
        name=member.name or str(member.file_id)
        b=root.read(member.file_id)
        try:
            inner=name[:-2] if name.endswith('.l') else name
            if inner!=name:b=binary.lz10_decompress(b)
            ext=Path(inner).suffix.lower()
            parser={'.nsc':dwcwire.parse_words,'.ncl':dwcwire.parse_words,
                    '.ncg':dwcwire.parse_tiles,'.nce':dwcwire.parse_cells,
                    '.bmg':dwcwire.parse_chunks,'.nftr':dwcwire.parse_chunks,
                    '.srl':nitrofs.parse_rom,'.char':nitrofs.parse_icon,
                    '.plt':nitrofs.parse_icon_palette,'.sdat':SDAT}[ext]
            obj=parser(b)
            if callable(getattr(obj,'build',None)):
                status='byte-exact' if obj.build()==b else 'readable; rebuild differs'
            else:status='readable'
            rows.append((name,ext,status,'decompressed payload' if inner!=name else ''))
        except Exception as e:rows.append((name,'unknown','error',repr(e)))
    return rows


def main():
    p=argparse.ArgumentParser();p.add_argument('root',type=Path)
    p.add_argument('--csv',type=Path);p.add_argument('--dwc-csv',type=Path);p.add_argument('--strict',action='store_true')
    a=p.parse_args();rows=audit(a.root)
    if a.csv:
        with a.csv.open('w',encoding='utf-8',newline='') as f:
            w=csv.writer(f);w.writerow(('path','family','status','detail'));w.writerows(rows)
    if a.dwc_csv:
        nested=audit_dwc((a.root/'dwc/utility.bin').read_bytes())
        with a.dwc_csv.open('w',encoding='utf-8',newline='') as f:
            w=csv.writer(f);w.writerow(('path','family','status','detail'));w.writerows(nested)
        print('DWC STATUS',dict(collections.Counter(r[2] for r in nested)))
        rows+=nested
    if a.strict and any(r[2] in ('missing','error','readable; rebuild differs') for r in rows):return 1
    return 0

if __name__=='__main__':sys.exit(main())


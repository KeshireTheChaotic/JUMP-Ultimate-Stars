"""Build a source-only structural toolkit archive, with a dependency audit.

No ROM, assembly, game implementation, runtime-derived roster or Editor app.
Existing code licensing is not certified by this packaging step.
"""
import argparse, ast, pathlib, sys, zipfile
ROOT=pathlib.Path(__file__).resolve().parents[1]
MODULES=tuple('binary hashes alar almt alod altm notetrack dstx dsig sprite koma ncl sdat aft audio battleai bintables deckcompanion gametables infotext itemprob jpower kshape progression stagecamera stagephysics tutorial mdf mdfinspect mdfclock mdfplacement mdftransform vx nitrofs fixedtables miscwire dwcwire'.split())
OPTIONAL={'PIL','ndspy'}
def main():
    p=argparse.ArgumentParser()
    p.add_argument('output',type=pathlib.Path)
    args=p.parse_args()
    selected=set(MODULES)
    files={}
    for module in MODULES:
        source=(ROOT/'jus_formats'/f'{module}.py').read_text(encoding='utf-8-sig')
        for node in ast.walk(ast.parse(source)):
            if isinstance(node,ast.ImportFrom) and node.level:
                deps={node.module} if node.module else {a.name for a in node.names}
                if deps-selected:raise ValueError((module,'missing local dependencies',deps-selected))
            elif isinstance(node,ast.ImportFrom) and node.module:
                deps={node.module.split('.')[0]}
                if deps-set(sys.stdlib_module_names)-OPTIONAL:raise ValueError((module,deps))
            elif isinstance(node,ast.Import):
                deps={a.name.split('.')[0] for a in node.names}
                if deps-set(sys.stdlib_module_names)-OPTIONAL:raise ValueError((module,deps))
        files[f'jus_formats/{module}.py']=source
    files['jus_formats/__init__.py']='"""Standalone resource wire formats; optional image/audio dependencies."""\n'
    files['README.md']='Source-only structural library. Add this directory to Python path. Optional Pillow for aft and ndspy for audio. No original game files included. Review source/license before redistribution.\n'
    args.output.parent.mkdir(parents=True,exist_ok=True)
    with zipfile.ZipFile(args.output,'w',zipfile.ZIP_DEFLATED) as z:
        for name,source in files.items():z.writestr(name,source)
    print('Packaged',len(MODULES),'modules:',args.output)
if __name__=='__main__':main()

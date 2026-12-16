"""Traced non-button TopMenu sprites and emulator-capture variant metadata.

The original scene and primary widget manifest remain independent. This file
only reads the embedded code/source-backed metadata; missing runtime CharaData
animation is left unresolved rather than replaced with an invented sprite.
"""
from __future__ import annotations
import json
from pathlib import Path
from jus_package.screencomposition import PlacedWidget,place_widget,screen_for_engine

PATH=Path(__file__).with_name('screen_extras.json')

def load_metadata()->dict:
    obj=json.loads(PATH.read_text(encoding='utf-8'))
    if obj.get('version')!=1 or obj.get('scene')!=3 or len(obj.get('elements',[]))!=12:
        raise ValueError('Unsupported original TopMenu extras manifest')
    return obj

def scene_widgets_override(scene:dict,variant_id:str|None)->dict:
    if scene['id']!=3 or variant_id!='captured':
        return scene
    cfg=load_metadata()['snapshot']
    copy=dict(scene)
    copy['widgets']=[dict(w) for w in scene['widgets']]
    for w in copy['widgets']:
        override=cfg['disabled_icon_moves'].get(str(w['id']))
        if override:
            w['move_id']=override
            w['name']=w['name']+' (captured disabled)'
            w['snapshot_evidence']='JUS.ml2: live widget +0x124=8, source fallback index8'
    return copy

def title_actors(root, tick: int) -> tuple[list[PlacedWidget], list[str]]:
    """Title_Add 0x0214FB6C / FUN_02151238, logo callback 0x02150B74.

    Authored motion time starts at the logo build-up, independent of scene fade.
    The port's TitleScene is a development reference only. No runtime import.
    """
    results, errors = [], []
    def add(identifier, name, bank, move, origin, screen, time, alpha=1.0):
        spec = dict(id=identifier, name=name, kind='sprite',
                    origin=origin, screen=screen, allow_layout_edit=False,
                    resource_archive=f'title/title.aar|title/{bank}.aar',
                    sprite=f'{bank}.dtx', animation=f'{bank}.amt',
                    move_id=hex(move),
                    source='arm9_ov00 0x0214FB6C; 0x02151238; 0x02150B74',
                    layout_evidence='Original Title_Add actor placement',
                    screen_evidence='Title main=Top, sub=Bottom')
        try:
            actor = place_widget(root, spec, time)
            if alpha != 1:
                actor.image.putalpha(actor.image.getchannel('A').point(
                    lambda a: round(a * alpha)))
            results.append(actor)
        except (ValueError, KeyError, IndexError, OSError) as exc:
            errors.append(f'{identifier}: {exc}')
    if tick >= 16:
        add('title-glow-1', 'Logo glow 1', 'title_effect', 0x720000,
            [128,72], 'Top', tick-16, 0xE66/4096)
        add('title-glow-2', 'Logo glow 2', 'title_effect', 0x720001,
            [128,72], 'Top', tick-16, 0xCCC/4096)
    add('title-logo', 'Title logo', 'logo_copy', 0x710000 if tick < 16 else 0x710001,
        [128,72], 'Top', tick if tick < 16 else tick-16)
    add('title-copy', 'Copyright subtitle', 'logo_copy', 0x710002,
        [128,168], 'Top', tick)
    add('title-start', 'Press Start', 'start', 0x700000,
        [128,96], 'Bottom', tick)
    return results, errors


def visible_extras(root,scene:dict,variant_id:str|None, tick:int=0)->tuple[list[PlacedWidget],list[str]]:
    if scene['id']==2:
        return title_actors(root,tick)
    if scene['id']!=3:return [],[]
    md=load_metadata()
    results,errors=[],[]
    for entry in md['elements']:
        spec=dict(entry)
        spec['screen'] = screen_for_engine(spec['engine'],0)
        if spec['id']=='info-icon' and variant_id!='captured':
            # TopMenu_Add -> CommonInfo_Create(0,-1,1,-1), then
            # CommonInfo_Create sets object+0x40 to param_1 (0). The
            # initial steady-position icon0 is code-backed independently
            # of the optional emulator state comparison.
            spec['state_condition']=('Constructor-initial information mode0 only; '
                                     'other modes select different authored ALMT moves')
            spec['snapshot_evidence']=('functions_layout/arm9_ov00/arm9_ov00_02153cfc.c#L444; '
                                      'functions_layout/arm9_ov12/arm9_ov12_021bcf1c.c#L31-L49')
        if variant_id=='captured' and spec['id']=='label:3':
            spec['move_id']=md['snapshot']['disabled_label_moves']['3']
            spec['name']+=' (captured disabled)'
            spec['snapshot_evidence']='JUS.ml2 active fallback label mode 0x00500020'
        try:
            results.append(place_widget(root,spec,tick))
        except (ValueError,KeyError,IndexError,OSError) as exc:
            errors.append(f'{spec["id"]}: {exc}')
    return results,errors

def captured_deck_caption(variant_id:str|None)->str|None:
    if variant_id!='captured':return None
    return load_metadata()['snapshot']['deck_caption']

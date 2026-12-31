"""Plain wording for the objects of a stage (jus_formats.stagephysics, stageauthoring)."""
from __future__ import annotations

from jus_formats import stagephysics

# name, what it does
COLLIDERS = {
    0: ('Empty', 'Nothing collides here.'),
    1: ('Ground', 'Solid floor and sides. A character can jump into it from below.'),
    2: ('Breakable wall', 'Solid until its health is used up.'),
    3: ('Solid block', 'Solid on every side.'),
    4: ('One-way platform', 'Characters stand on it and can pass from below or drop through.'),
    5: ('One-way platform on a wall', 'Belongs to a breakable wall and appears when the wall breaks.'),
    6: ('One-way platform with conveyor', 'Moves characters who stand on it.'),
    7: ('Outside the stage, below', 'Characters who fall here are out.'),
    8: ('Left edge', 'Solid edge of the stage.'),
    9: ('Right edge', 'Solid edge of the stage.'),
    10: ('Bottom edge', 'Solid edge of the stage.'),
    11: ('Outside the stage, side', 'Characters who get here are out.'),
    12: ('Moving platform', 'Moves together with its platform.'),
}
assert set(COLLIDERS) == set(stagephysics.COLLIDER_TYPES)

GIMMICKS = {
    0: ('Object that reacts to hits', 'Plays its reaction when it is hit.'),
    1: ('Timed object', 'Switches on and off after the times below.'),
    2: ('Conveyor switch', 'Changes the direction of its conveyors when it is hit.'),
    3: ('Decoration', 'Does nothing.'),
    4: ('Hazard', 'Creates a hazard at one of its points about every 2 seconds.'),
    5: ('Hazard with warning', 'Creates a hazard at one of its points about every 2 seconds, after a warning.'),
    6: ('Hazard, slow', 'Creates a hazard at one of its points about every 3 seconds.'),
    7: ('Trap', 'Works when its switch is hit.'),
    8: ('Trap switch', 'Sets off its traps when it is hit, at most every 3 seconds.'),
    9: ('Platform switch', 'Stops its moving platforms for 3 seconds when it is hit.'),
    10: ('Stage event', 'Repeats after the times below, with a warning before it starts.'),
    11: ('Cannon', 'Aims and shoots about every 3 seconds.'),
}
assert set(GIMMICKS) == set(stagephysics.GIMMICK_TYPES)

#: Item boxes: 0x0216646C draws the kind of box (first number), 0x02165944 drops as many items as its second
#: number and draws each one from the chances (kinds 0x02171624 / 0x02171630, J-Power 0x02171608).
NOTES = {
    'itemcategory': 'Each new box is one of three kinds. The chances should add up to 100.',
    'itemweights': 'What an item box drops. The game mixes these chances with its general ones; '
                   'the item timing sets how much this stage counts.',
    'itemjpower': 'Only in missions. The share replaces other items.',
}
#: One of the kinds 0x18..0x1E, 0x08..0x16, 0x20..0x2A, 0x2C..0x32, 0x34..0x38 and 0x3D; their effects are the hits of
#: chr/col/item.bin that item/item01.aar uses, and 0x02166AC8 for the ones that strike the opponents.
_DROPS = ('Special gauge', 'HP', 'Helpful effects', 'Harmful effects', 'Strikes at all opponents', 'Bomb')
#: Records and values that are only stored numbers without a known meaning. They stay as they are.
HIDDEN_KINDS = {'stage-tail'}
_HIDDEN = {'reserved_u16_0E'}

_FIELDS = {
    'x': 'X', 'y': 'Y', 'width': 'Width', 'height': 'Height', 'type_id': 'Kind', 'speed': 'Speed',
    'interval': 'Frames between items', 'item_set': 'Item set', 'stage_weight': 'Influence of this stage in %',
    'jpower_factor': 'Share of J-Power in %', 'speed_index': 'Speed', 'motion_kind': 'Movement',
    'source_offset_x_s8': 'Left edge', 'source_offset_y_s8': 'Top edge', 'source_u16_08': 'Half width',
    'source_u16_0A': 'Thickness', 'sprite_variant': 'Look', 'variant': 'Look', 'health': 'Health',
    'wait_count': 'Wait in frames',
    **{f'category_{i}_weight': f'Box {i + 1}: chance in %' for i in range(3)},
    **{f'category_{i}_aux_raw': f'Box {i + 1}: items inside' for i in range(3)},
}


def collider(type_id: int) -> str:
    return COLLIDERS.get(type_id, ('Unknown',))[0]


def gimmick(type_id: int) -> str:
    return GIMMICKS.get(type_id, ('Unknown object',))[0]


def field(name: str, gimmick_type: int | None = None) -> str | None:
    """Caption of a value, or None when it is not shown."""
    if name in _HIDDEN:
        return None
    if name in ('timer_0', 'timer_1'):
        first, second = (('Frames between events', 'Frames it lasts') if gimmick_type == 10 else ('Frames off', 'Frames on'))
        return first if name == 'timer_0' else second
    if name.startswith('weight_') and name[7:].isdigit():
        return _DROPS[int(name[7:])]
    if name.startswith('jpower_') and name[7:].isdigit():
        return f'Points of kind {int(name[7:]) + 1}'
    return _FIELDS.get(name, name.replace('_', ' ').capitalize())


def title(model, kind: str, i: int) -> str:
    """Name of a record in the object list."""
    if kind in ('path',):
        return f'Platform {(i >> 8) + 1}, step {(i & 0xFF) + 1}'
    fixed = {'spawner': 'Item timing', 'itemweights': 'Item chances', 'itemjpower': 'Item chances with J-Power',
             'itemcategory': 'Item boxes'}
    if kind in fixed:
        return fixed[kind]
    if kind in ('trigger', 'gimmick'):
        return f'{gimmick(model.m.gimmicks[i].type_id)} {i + 1}'
    if kind == 'gimmick-visual':
        return f'Look of object {i + 1}'
    if kind == 'collider':
        return f'{collider(model.g.collision_boxes[i].type_id)} {i + 1}'
    return {'item': 'Item point', 'symbol': 'J-Symbol point', 'grip': 'Grip point', 'floor': 'Moving platform',
            'floor-shape': 'Shape of platform', 'wallhp': 'Health of wall', 'conveyor': 'Conveyor'}.get(
                kind, kind.capitalize()) + f' {i + 1}'


#: Choices for the values of a moving platform (stagephysics.FLOOR_MOTION, FLOOR_SPEEDS in 1/256 pixel per frame)
FLOOR_MOTIONS = {0: 'Follows its path', 1: 'Appears and disappears', 2: 'Sinks while stood on',
                 3: 'Follows its path while stood on', 4: 'Breaks when stood on too long', 5: 'Follows its path (2)'}
FLOOR_SPEEDS = {i: f'{speed / 256:g} pixels per frame' for i, speed in enumerate(stagephysics.FLOOR_SPEEDS)}


def choices(name: str) -> dict[int, str] | None:
    """Wording for the values of a field that is a choice."""
    if name == 'type_id':
        return {i: text for i, (text, _) in COLLIDERS.items()}
    return {'motion_kind': FLOOR_MOTIONS, 'speed_index': FLOOR_SPEEDS}.get(name)


def number(value) -> str:
    """'127.996' instead of the stored 127.99609375."""
    return f'{value:.3f}'.rstrip('0').rstrip('.') if isinstance(value, float) else str(value)

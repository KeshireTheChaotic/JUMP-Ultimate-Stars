"""Plain names for the screens of the game (jus_package.nativescenes, screenvariants, screenextras)."""
from __future__ import annotations

#: Scene ids 0..45. Several ids share a source file; what they are was read in the scene creators
#: (docs/reference/scenes.md of the project, main 0206F90C ... 0207037C).
SCENES = {
    0: 'Copyright', 1: 'Opening', 2: 'Title', 3: 'Main menu', 4: 'Deck selection', 5: 'Deck check',
    6: 'Stage selection', 7: 'Rule selection', 8: 'Text input', 9: 'Deck editor', 10: 'Deck editor tutorial',
    11: 'Test battle of the deck editor', 12: 'Battle', 13: 'Results', 14: 'Demo scene', 15: 'Versus screen',
    16: 'J-Galaxy', 17: 'J-Galaxy stage', 18: 'J-Quiz in J-Galaxy', 19: 'J-Galaxy results', 20: 'Ending',
    21: 'J-Arena menu', 22: 'J-Arena mission', 23: 'J-Arena', 24: 'J-Arena', 25: 'J-Arena mission results',
    26: 'J-Arena', 27: 'J-Arena', 28: 'J-Arena ranking', 29: 'J-Power Koma list', 30: 'J-Power', 31: 'J-Quiz',
    32: 'Database', 33: 'Koma book', 34: 'Options', 35: 'Communication menu', 36: 'Communication: waiting',
    37: 'Communication: deck and data', 38: 'Communication: passing by', 39: 'Communication: leader selection',
    40: 'J-Quiz rules', 41: 'Wi-Fi connection', 42: 'Wi-Fi error', 43: 'Download Play: waiting',
    44: 'Download Play: battle', 45: 'Download Play: results',
}

#: Versions of a screen, by their id in jus_package.screenvariants.
_VERSIONS = {
    'Title — active backgrounds': 'Normal', 'Title — constructed alternatives': 'Other version',
    'TopMenu — original constructor (runtime-dependent)': 'Normal',
    'Captured melonDS main menu (comparison only)': 'Example with a deck',
    'Deck Select — standard': 'Normal', 'Deck Select — selector 6': 'Against the computer', 'Deck Select — selector 5': 'Other version',
    'Deck Check — default window': 'Normal', 'Deck Check — alternate window map': 'Alternate window',
    'Stage Select — solo': 'One player', 'Rule Select — local entry': 'One player',
    'Rule Select — communication entry': 'Communication', 'Rule Select — local swapped LCDs': 'One player, screens swapped',
    'Rule Select — communication swapped LCDs': 'Communication, screens swapped',
    # Input_Add 0215F41C: the scene's argument picks what is typed.
    'Input — mode 0': 'Name of a new deck', 'Input — mode 1': 'Rename a deck', 'Input — mode 2': 'Player name',
    'Input — mode 3': 'Friend code',
    'Ending — Piece background 00 / source state': 'Picture 1', 'Ending — Piece background 01 / source state': 'Picture 2',
    'Database — list 0': 'List 1', 'Database — list 1': 'List 2', 'Database — list 2': 'List 3',
    'Database — comic/series': 'Comics',
}

_SPRITES = {
    'Copyright subtitle': 'Copyright line', 'Right decorative/action glyph': 'Corner picture', 'B / Back': 'Back button',
    'Information icon/title (captured mode 0)': 'Information icon', 'Explanation speech box': 'Speech bubble',
}

TEXT_PROBLEM = 'The text is too long or uses characters the game does not have.'
NO_BACKGROUND = 'This screen has no fixed background. The game draws it while it runs.'
CHOSEN_BY_GAME = '(chosen by the game)'
MODES = {'Scenes': 'Menus', 'Screens': 'Backgrounds', 'Elements': 'Sprites'}
MODE_TIPS = {'Scenes': 'The screens of the game as they are put together',
             'Screens': 'All background pictures, by file', 'Elements': 'All menu sprites, by file'}
PLACES = {'Top': 'Top screen', 'Bottom': 'Bottom screen', 'Hidden': 'Hidden'}


def scene(number: int) -> str:
    return f'{number}: {SCENES.get(number, "Unknown screen")}'


def version(label: str, count: int) -> str:
    """Name of a version; a screen with a single one calls it Normal."""
    if count == 1:
        return 'Normal'
    text = _VERSIONS.get(label)
    if text is None:
        text = label.split(' — ', 1)[-1]
        text = text[:1].upper() + text[1:]
    return text


def sprite(name: str) -> str:
    if name.endswith(' (captured disabled)'):
        return sprite(name[:-len(' (captured disabled)')]) + ' (switched off)'
    head, _, rest = name.partition(': ')
    if head.isdigit() and rest == 'bottom menu label':
        return f'Menu label {int(head) + 1}'
    if name.startswith('J-Arena widget '):
        return f'Menu button {int(name.rsplit(" ", 1)[1]) + 1}'
    return _SPRITES.get(name, name)


def words(text: str) -> str:
    """The help texts separate words with '|', a blank character of the game's font."""
    return text.replace('|', ' ')


def stored(text: str) -> str:
    """Back to the stored form (no shipped help text holds an ordinary space)."""
    return text.replace(' ', '|')

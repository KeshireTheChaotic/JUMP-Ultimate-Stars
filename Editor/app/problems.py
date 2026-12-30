"""Reasons for error boxes, in plain words.

A message raised in app/ is written for the person who uses the Editor. The
checks of jus_formats and jus_package name fields and formats of the files, so
their messages are translated here, or replaced by a general reason.
"""
from __future__ import annotations

import os
from pathlib import Path

from app import ui_copy

APP = os.path.normcase(str(Path(__file__).resolve().parent)) + os.sep
DAMAGED = 'The file is damaged or of another kind.'

#: Part of a message of the file libraries -> what a person can do with it.
KNOWN = (
    ('invalid literal', 'Enter a whole number.'),
    ('could not convert', 'Enter a number.'),
    ('cannot identify image', 'The file is not a picture that the Editor can read.'),
    ('beyond the current', 'The picture does not fit.'),
    ('signed 8-bit offset range', 'The picture is too large, or too far from the origin of the sprite.'),
    ('width must be a multiple of 16', 'The width of the picture must be a multiple of 16 pixels.'),
    ('are edited through the atlas', 'The frames of this sprite share one picture. Import the sprite sheet instead.'),
    ('field table is full', 'This file cannot hold more kinds of properties.'),
    ('exceeds move duration', 'An event is after the end of the animation.'),
    ('Event tick must be', 'The frame must be between 0 and 65534.'),
    ('Data root not found', 'The folder does not exist.'),
    ('Duplicate member', 'The archive already has a file with this name.'),
    ('member name too long', 'The name is too long.'),
    ('inactive cell', 'This upgrade is not used by the game.'),
    ('unsigned 16-bit resource', 'Enter six numbers between 0 and 65535.'),
    ('Cannot delete final script', 'The last step ends the tutorial and has to stay.'),
    ('must be nonempty', 'Enter a text.'),
    ('String pool too large', 'The texts of this tutorial are too long.'),
    ('Install editor requirements', 'Sound needs an extra package. Start the Editor with run_editor.bat to install it.'),
    ('No sound/', 'The game folder has no sound file.'),
    ('voice limit', 'Too many sounds are playing.'),
    ('requires Windows', 'Sounds can only be played on Windows.'),
)


def _raised_in_app(exc: BaseException) -> bool:
    tb = exc.__traceback__
    if tb is None:
        return False
    while tb.tb_next is not None:
        tb = tb.tb_next
    return os.path.normcase(tb.tb_frame.f_code.co_filename).startswith(APP)


def _file_reason(exc: OSError) -> str:
    name = Path(str(exc.filename)).name if exc.filename else 'the file'
    if isinstance(exc, FileNotFoundError):
        return f'{name} was not found.'
    if isinstance(exc, PermissionError):
        return f'Windows does not allow access to {name}. Another program may be using it.'
    return f'{exc.strerror}: {name}' if exc.filename else str(exc.strerror)


def reason(exc: BaseException, otherwise: str = DAMAGED) -> str:
    """Why something failed, for a person; `otherwise` when only a developer could use the message."""
    if isinstance(exc, OSError) and exc.strerror:
        return _file_reason(exc)
    text = str(exc)
    for part, plain in KNOWN:
        if part in text:
            return plain
    if text and type(exc).__name__ in ('ValueError', 'Problem', 'OSError') and _raised_in_app(exc) \
            and not ui_copy.is_technical(text):
        return text
    return otherwise

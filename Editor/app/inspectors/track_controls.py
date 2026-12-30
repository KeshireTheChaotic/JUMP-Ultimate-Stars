"""Controls for animation properties. A stored value without wording of its own is kept."""
import copy
import math
import re
import tkinter as tk
from tkinter import ttk, messagebox, colorchooser

from app import hit_copy, names
from app.inspectors.events import EFFECT_OPTIONS
from app.ui_copy import field_label
from app.problems import reason
from jus_formats import almt


TOGGLES = {'ParentLink', 'HFlip', 'VFlip', 'Disp', 'ZWriteEnable', 'ZTestEnable'}


def validate_value(field, value):
    kind = almt.value_kind(field)
    count = 2 if kind == 's16x2' else 4 if kind == 's16x4' else int(kind[4:]) if kind.startswith('u32x') else 0
    values = value if count else [value]
    if count and (not isinstance(value, list) or len(value) != count):
        raise ValueError(f'{field_label(field)} needs {count} numbers.')
    lo, hi = (-32768, 32767) if kind.startswith('s16') else (0, (1 << (32 if count else 8 * almt.field_width(field))) - 1)
    if any(not isinstance(v, int) or not lo <= v <= hi for v in values):
        raise ValueError(f'{field_label(field)}: enter whole numbers from {lo} to {hi}.')
    almt.encode_value(field, value)
    return value


def commit_value(editor, track, value, tick=None):
    """One history item, no duplicate keys; never mutate on failed validation."""
    validate_value(track.field, value)
    if track.keyed:
        tick = editor.tick if tick is None else tick
        if not 0 <= tick <= 0xFFFE:
            raise ValueError('The frame must be between 0 and 65534.')
        key = next((k for k in track.keys if k.tick == tick), None)
        if key and key.value == value:
            return
    elif track.value == value:
        return
    editor.checkpoint(f'change {field_label(track.field)}')
    if track.keyed:
        if key:
            key.value = copy.deepcopy(value)
        else:
            track.keys.append(almt.Key(tick, copy.deepcopy(value)))
            track.keys.sort(key=lambda k: k.tick)
        editor.sel_key = tick
    else:
        track.value = copy.deepcopy(value)
    track.touch()
    editor._track_done()


def default_value(field):
    if field == 'Scale':
        return [4096] * 3
    if field == 'Color':
        return [4096] * 4
    if field == 'Alpha':
        return 4096
    if field in ('Disp', 'ZWriteEnable', 'ZTestEnable'):
        return 1
    kind = almt.value_kind(field)
    return ([0, 0] if kind == 's16x2' else [0] * 4 if kind == 's16x4'
            else [0] * int(kind[4:]) if kind.startswith('u32x') else 0)


#: How a jump label is stored: a plain number, 0xFF00-0F for the labels of automatic
#: jumps, 0xFF80-8F for the automatic jumps themselves (seek 0x0201F93C, ov06 0x02155688).
_MARKERS = {'Label': (0, 0, 0xFEFF), 'Automatic label': (0xFF00, 1, 16), 'Automatic jump to label': (0xFF80, 1, 16)}


def split_marker(value: int) -> tuple[str, int]:
    for kind, (base, first, _last) in _MARKERS.items():
        if base and base <= value <= base + 0xF:
            return kind, value - base + first
    return 'Label', value


class ValueControls:
    """Reusable in both the Inspector and the Add property window."""
    def __init__(self, editor, ins, field, value, on_apply, button='Apply'):
        self.editor, self.ins, self.field = editor, ins, field
        self.original = copy.deepcopy(value)
        self.variables = []
        self.on_apply = on_apply
        self.reader = None
        self.first = None
        self.build(value)
        ins.buttons((button, self.apply, 'Accent.TButton'))

    def integer(self, label, value, lo, hi):
        var = tk.StringVar(master=self.ins, value=str(value))
        self.variables.append(var)
        widget = self.ins.spin(label, var, lo, hi, on_change=self.apply)
        self.first = self.first or widget
        return var

    def choice(self, label, choices, value, text=None, width=30):
        """A list of wordings for stored numbers."""
        choices, current = hit_copy.with_current(choices, value, text)
        var = tk.StringVar(master=self.ins, value=current)
        self.variables.append(var)
        self.ins.combo(label, var, list(choices), on_change=self.apply, width=width)
        self.reader = lambda: choices[var.get()]

    def fixed(self, label, value, signed=True):
        """A 20.12 number shown as a decimal; the stored value stays exact while the text is unchanged."""
        shown = value - 0x100000000 if signed and value & 0x80000000 else value
        text = f'{shown / 4096:.12g}'
        var = tk.StringVar(master=self.ins, value=text)
        self.variables.append(var)
        self.first = self.first or self.ins.entry(label, var, on_return=self.apply)

        def read():
            if var.get() == text:
                return value
            number = float(var.get())
            if not math.isfinite(number):
                raise ValueError('Enter a number.')
            raw = round(number * 4096)
            lo, hi = (-0x80000000, 0x7FFFFFFF) if signed else (0, 0xFFFFFFFF)
            if not lo <= raw <= hi:
                raise ValueError('This number is too large.')
            return raw & 0xFFFFFFFF
        return var, read

    def apply(self):
        try:
            value = validate_value(self.field, self.reader())
        except (ValueError, OverflowError, TypeError) as exc:
            text = str(exc)
            messagebox.showerror(field_label(self.field), 'Enter a number.' if 'could not convert' in text
                                 or 'invalid literal' in text else text, parent=self.ins.winfo_toplevel())
            return
        try:
            self.on_apply(value)
        except (ValueError, OverflowError, TypeError) as exc:
            messagebox.showerror(field_label(self.field), reason(exc, 'These values cannot be stored.'), parent=self.ins.winfo_toplevel())

    def build(self, value):
        f, ins = self.field, self.ins
        if f in TOGGLES or re.fullmatch(r'CollisionEnable\d+', f):
            var = tk.BooleanVar(master=ins, value=bool(value))
            self.variables.append(var)
            ins.check('On', var, on_change=self.apply)
            self.reader = lambda: value if bool(value) == var.get() else int(var.get())
        elif f == 'EffectFlags':
            variables = []
            for bit, text in EFFECT_OPTIONS.items():
                var = tk.BooleanVar(master=ins, value=bool(value & bit))
                self.variables.append(var)
                variables.append((bit, var))
                ins.check(text, var, on_change=self.apply)
            known = sum(EFFECT_OPTIONS)
            self.reader = lambda: value & ~known | sum(bit for bit, var in variables if var.get())
        elif f == 'Alpha':
            var, self.reader = self.fixed('Opacity (0 to 1)', value, signed=False)

            def slider(parent):
                scale = ttk.Scale(parent, from_=0, to=1, value=min(1, value / 4096),
                                  command=lambda v: var.set(f'{float(v):.4f}'))
                scale.bind('<ButtonRelease-1>', lambda e: self.apply())
                scale.bind('<KeyRelease>', lambda e: self.apply())
                return scale
            ins.widget(slider)
        elif f == 'DrawPrio':
            _var, self.reader = self.fixed('Draw order', value)
        elif f in ('Position', 'Scale'):
            readers = [self.fixed(axis, raw)[1] for axis, raw in zip(('X', 'Y', 'Z'), value)]
            self.reader = lambda: [read() for read in readers]
        elif f == 'Color':
            self.colour(value)
        elif isinstance(value, list):
            captions = ('Left', 'Top', 'Right', 'Bottom') if f.startswith('CollisionRect') else ('X', 'Y', 'Z')
            signed = almt.value_kind(f).startswith('s16')
            variables = [self.integer(name, v, -32768 if signed else 0, 32767 if signed else 0xFFFFFFFF)
                         for name, v in zip(captions, value)]
            self.reader = lambda: [int(var.get()) for var in variables]
        elif f.startswith('CollisionType'):
            self.choice('Effect', self.hit_choices(), value, 'A hit this character does not have', width=34)
        elif f == 'Marker':
            kind, number = split_marker(value)
            kinds = tk.StringVar(master=ins, value=kind)
            var = self.integer('Number', number, 0, 0xFEFF)
            self.variables.append(kinds)
            ins.combo('Kind', kinds, list(_MARKERS), on_change=self.apply)

            def read_marker():
                base, first, last = _MARKERS[kinds.get()]
                number = int(var.get())
                if not first <= number <= last:
                    raise ValueError(f'Enter a number from {first} to {last}.')
                return base + number - first
            self.reader = read_marker
        elif f == 'BlendMode':
            self.choice('Style', {f'Style {n}': n for n in range(8)}, value)
        elif f in ('TextureID', 'GenerateID'):
            self.picked(value)
        elif f in ('BoundsIndex', 'PatternNo'):
            var = tk.StringVar(master=ins, value='None' if value == 65535 else str(value))
            self.variables.append(var)
            self.first = ins.spin('Frame', var, 0, 65534, 'Leave empty or enter None to show nothing.',
                                  on_change=self.apply)
            self.reader = lambda: 65535 if var.get().strip().lower() in ('', 'none') else int(var.get())
            self.thumbnails(value, lambda v: var.set('None' if v == 65535 else str(v)))
            if f == 'PatternNo':
                ins.text('Sprite frame does the same. Use only one of the two.')
        else:
            var = self.integer('Angle' if f == '2DRot' else 'Value', value, 0, (1 << (8 * almt.field_width(f))) - 1)
            self.reader = lambda: int(var.get())

    def hit_choices(self):
        root = getattr(self.editor, 'root_data', None)
        try:
            form = self.editor._move_source_form()[0] if root is not None else None
            return hit_copy.hit_choices(root, form)
        except (AttributeError, TypeError, ValueError, OSError, KeyError):
            return hit_copy.hit_choices(None, None)

    def thumbnails(self, value, choose):
        from app.widgets.resource_picker import ResourcePicker, preview_widget
        self.ins.widget(lambda parent: preview_widget(parent, self.editor, self.field, value))

        def pick():
            ResourcePicker(self.ins.winfo_toplevel(), self.editor, self.field,
                           lambda selected: (choose(selected), self.apply()))
        self.ins.buttons(('Choose from pictures…', pick))

    def picked(self, value):
        """An image or effect: chosen from its pictures, never typed as a number."""
        chosen = [value]
        self.reader = lambda: chosen[0]
        if self.field == 'TextureID':
            self.ins.value('Image', names.image(self.editor, value))
        else:
            self.ins.value('Effect', names.animation(self.editor, value))
        self.thumbnails(value, lambda selected: chosen.__setitem__(0, selected))

    def colour(self, value):
        channels = list(value)

        def swatch(raw):
            return '#%02x%02x%02x' % tuple(max(0, min(255, round(v * 255 / 4096))) for v in raw[:3])
        label = self.ins.widget(lambda parent: tk.Label(parent, height=2, background=swatch(channels)))

        def choose():
            picked, _ = colorchooser.askcolor(swatch(channels), parent=self.ins.winfo_toplevel())
            if picked:
                channels[:3] = [round(c * 4096 / 255) for c in picked]
                label.configure(background=swatch(channels))
                self.apply()
        self.ins.buttons(('Choose colour…', choose))
        _var, opacity = self.fixed('Opacity (0 to 1)', value[3], signed=False)
        self.reader = lambda: channels[:3] + [opacity()]


def render_track_controls(editor, ins, track, focus_value=False):
    from app.timeline.interactions import toggle_keyed
    key = next((k for k in track.keys if k.tick == editor.sel_key), None) if track.keyed else None
    target = key.tick if key else editor.tick
    value = key.value if key else editor._active_value(track, target)
    if value is None:
        value = default_value(track.field)
    ins.value('Applies to', 'The whole animation' if not track.keyed else
              f'Frame {target}' + (' (adds a key)' if key is None else ''))
    if key:
        tick = tk.StringVar(master=ins, value=str(key.tick))
        ins.spin('Key at frame', tick, 0, 65534, on_change=lambda: editor.set_key(tick.get(), key.value))
    controls = ValueControls(editor, ins, track.field, value,
                             lambda v: commit_value(editor, track, v, target))
    ins._value_controls = controls
    if focus_value and controls.first:
        controls.first.focus_set()
        controls.first.select_range(0, 'end')
    if key:
        ins.buttons(('Delete key', editor.delete_selected_key))
    ins.buttons(('Use one value' if track.keyed else 'Change over time', lambda: toggle_keyed(editor)),
                ('Remove property', editor.delete_track))

"""Nothing the window shows may use developer wording, addresses or hexadecimal numbers."""
import ast
import re
import unittest
from pathlib import Path

from app import problems, ui_copy
from app.inspectors import archive_member

ROOT = Path(__file__).resolve().parents[1]

#: Calls whose texts reach the window: Inspector rows, dialogs, menus, widgets, status bar.
SHOWING = {
    'section', 'text', 'value', 'check', 'spin', 'combo', 'entry', 'buttons', 'number',
    'add_command', 'add_cascade', 'add_checkbutton', 'add_radiobutton', 'heading', 'create_text',
    'showinfo', 'showwarning', 'showerror', 'askyesno', 'askokcancel', 'askyesnocancel', 'askquestion',
    'askstring', 'askinteger', 'ask_numbers', 'askopenfilename', 'asksaveasfilename', 'askdirectory',
    'configure', 'config', 'set', 'title', 'Label', 'Button', 'Checkbutton', 'Radiobutton', 'LabelFrame',
    'Panel', 'tip', 'reason', 'problem', 'ValueError', 'Problem', 'checkpoint',
}
#: Options that carry a style, a key or a stored name, not a text.
NOT_TEXT = {'style', 'tags', 'tag', 'font', 'fill', 'bg', 'fg', 'foreground', 'background', 'cursor', 'state',
            'anchor', 'side', 'orient', 'sticky', 'kind', 'values_key', 'initialfile', 'defaultextension', 'colour'}


def shown_texts(tree):
    """(line, text) of every literal text handed to one of the calls above."""
    def literals(node):
        if isinstance(node, ast.Constant):
            if isinstance(node.value, str):
                yield node.lineno, node.value
        elif isinstance(node, ast.JoinedStr):
            for part in node.values:
                if isinstance(part, ast.Constant):
                    yield node.lineno, part.value
                elif part.format_spec is not None:
                    spec = ''.join(p.value for p in part.format_spec.values if isinstance(p, ast.Constant))
                    if re.search(r'[xX]$', spec):
                        yield node.lineno, '0x1'          # a number shown in hexadecimal
        elif isinstance(node, (ast.BinOp, ast.IfExp, ast.Tuple, ast.List, ast.BoolOp, ast.Starred)):
            for child in ast.iter_child_nodes(node):
                if not (isinstance(node, ast.IfExp) and child is node.test):
                    yield from literals(child)

    for node in ast.walk(tree):
        if not isinstance(node, ast.Call):
            continue
        name = node.func.attr if isinstance(node.func, ast.Attribute) else getattr(node.func, 'id', '')
        if name not in SHOWING:
            continue
        for value in [*node.args, *(k.value for k in node.keywords if k.arg not in NOT_TEXT)]:
            yield from literals(value)


class PlainWordingTests(unittest.TestCase):
    def test_no_window_text_uses_developer_wording(self):
        found = []
        for path in sorted((ROOT / 'app').rglob('*.py')):
            for line, text in shown_texts(ast.parse(path.read_text('utf-8-sig'))):
                if ui_copy.is_technical(text) and ui_copy.label(text) == text:
                    found.append(f'{path.relative_to(ROOT)}:{line}: {text[:90]!r}')
        self.assertEqual(found, [])

    def test_scan_sees_texts_and_ignores_evidence(self):
        tree = ast.parse("ins.value('Type', f'ALMT {n:04X}')\nins.evidence('x', 'Direct', 'FUN_02012345')")
        texts = [text for _, text in shown_texts(tree)]
        self.assertTrue(any(ui_copy.is_technical(t) for t in texts))
        self.assertNotIn('FUN_02012345', texts)

    def test_every_stored_property_has_a_name(self):
        from jus_formats import almt
        for field in almt.FIELD_NOTES:
            field = field.replace('#', '0')
            self.assertFalse(ui_copy.is_technical(ui_copy.field_label(field)), field)
            self.assertFalse(ui_copy.is_technical(ui_copy.field_help(field) or ''), field)

    def test_file_kinds_are_words(self):
        for name in ('a.dtx', 'a.amt', 'a.aod', 'chr/col/bb_b_01.bin', 'chr/shot/bb_b_01.bin', 'a.xyz'):
            self.assertFalse(ui_copy.is_technical(archive_member.kind_of(name)), name)


class ProblemTests(unittest.TestCase):
    @staticmethod
    def caught(call, *args):
        try:
            call(*args)
        except Exception as exc:  # noqa: BLE001
            return exc
        raise AssertionError('nothing was raised')

    def test_library_messages_are_not_shown(self):
        from jus_formats import almt
        exc = self.caught(almt.parse, b'not an animation file')
        self.assertTrue(ui_copy.is_technical(str(exc)))
        self.assertEqual(problems.reason(exc), problems.DAMAGED)
        self.assertEqual(problems.reason(exc, 'Other.'), 'Other.')

    def test_number_and_file_errors_say_what_to_do(self):
        self.assertEqual(problems.reason(self.caught(int, 'abc')), 'Enter a whole number.')
        self.assertEqual(problems.reason(self.caught(float, 'abc')), 'Enter a number.')
        text = problems.reason(self.caught(open, str(ROOT / 'no such file.png')))
        self.assertEqual(text, 'no such file.png was not found.')

    def test_messages_written_in_the_app_are_kept(self):
        from app.mission_copy import leading
        self.assertEqual(problems.reason(self.caught(leading, 'abc', 'Points')),
                         'Points: enter a whole number.')

    def test_known_reasons_are_plain(self):
        for _, plain in problems.KNOWN:
            self.assertFalse(ui_copy.is_technical(plain), plain)


if __name__ == '__main__':
    unittest.main()

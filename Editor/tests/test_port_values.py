"""Values the port explained: readers, setters that touch only their own bytes, and their wording."""
import os
import struct
import unittest
from pathlib import Path

from app import ability_copy, event_copy, hit_copy, mission_copy, move_copy, shot_copy, stage_copy, table_copy, upgrade_copy
from app.ui_copy import is_technical
from jus_formats import chrbin, deckcompanion, gametables, jpower
from jus_formats.progression import DefinitionTable
from jus_package.project import DataRoot

DATA = os.environ.get('JUS_DATA') or os.environ.get('JUS_DATA_ROOT')


def changed(a, b):
    return {i for i, (x, y) in enumerate(zip(a, b)) if x != y}


def battle(**computers):
    record = bytearray(0xA4)
    record[0x70:0x80] = struct.pack('<I3B2bBH4B', 600, 0, 4, 5, -1, 2, 1, 60, 7, 9, 9, 9)
    for slot in range(3):
        struct.pack_into('<HHIbBH', record, 0x80 + 12 * slot, 0xFFFF, 0xFFFF, 0xFFFFFFFF, -1, 0xFF, 0xFFFF)
    struct.pack_into('<HHIbBH', record, 0x80, 12, 34, 0x220, 7, 1, 0)
    return struct.pack('<I', 1) + bytes(record)


class Missions(unittest.TestCase):
    def setUp(self):
        self.blob = battle()
        self.table = DefinitionTable.parse(self.blob)

    def offsets(self):
        return {i - 4 for i in changed(self.blob, self.table.build())}

    def test_reads_the_settings(self):
        d = self.table.get(0)
        self.assertEqual((d.rule_number, d.rule, d.player_deck, d.rule_item), (600, 5, -1, 2))
        self.assertEqual((d.items_on, d.teams_on), (True, True))
        first = d.computer(0)
        self.assertEqual((first.deck, first.personality, first.switched_off, first.present, first.team), (12, 34, 0x220, True, 1))
        self.assertFalse(d.computer(1).present)
        with self.assertRaises(IndexError):
            d.computer(3)

    def test_setters_touch_only_their_bytes(self):
        self.table.set_switches(0, items=False, teams=True)
        self.assertEqual(self.offsets(), {0x7C})
        self.assertEqual(self.table.get(0).data[0x7C], 6)          # the stage switch stays
        self.setUp()
        self.table.set_player_deck(0, 3)
        self.assertEqual(self.offsets(), {0x77})
        self.setUp()
        self.table.set_rule_numbers(0, number=601)
        self.assertEqual(self.offsets(), {0x70})
        self.table.set_rule_numbers(0, item=9)
        self.assertEqual(self.offsets(), {0x70, 0x78})

    def test_computer_player_keeps_its_presence_byte(self):
        self.table.set_computer(0, 0, deck=13, personality=34, switched_off=0x221, team=2)
        self.assertEqual(self.offsets(), {0x80, 0x84, 0x89})
        self.setUp()
        self.table.set_computer(0, 1, deck=0, personality=0, switched_off=0, team=2)
        self.assertTrue(self.table.get(0).computer(1).present)
        self.assertLessEqual(self.offsets(), set(range(0x8C, 0x96)))
        for bad in ({'team': 4}, {'deck': 256}, {'personality': -1}):
            with self.assertRaises(ValueError):
                self.table.set_computer(0, 0, **{'deck': 0, 'personality': 0, 'switched_off': 0, 'team': 0, **bad})

    def test_numbers_depend_on_the_rule(self):
        self.assertEqual(mission_copy.rule_number(17)[0], 'Items to collect')
        self.assertIsNone(mission_copy.rule_number(0))
        self.assertEqual(mission_copy.rule_item(12)[1]['Special gauge +10'], 9)
        self.assertIsNone(mission_copy.rule_item(1))
        bits = [bit for bit, _text in mission_copy.SWITCHED_OFF]
        self.assertEqual(sorted(bits), [b for b in range(22) if b not in (9, 15, 16)])


class Upgrades(unittest.TestCase):
    def catalog(self):
        rows = bytearray(2 * 0x130)
        struct.pack_into('<I', rows, 0, 10)
        struct.pack_into('<I', rows, 0x130, 20)

        def cell(row, group, slot, *values):
            struct.pack_into('<BBHHH6H', rows, row * 0x130 + 4 + group * 0x3C + slot * 0x14, *values)
        cell(0, 0, 0, 2, 0, 1, 11, 0, 5, 0, 0, 0, 0, 0)
        cell(0, 1, 1, 3, 0, 2, 7, 0, 0, 0, 0, 0, 0, 0)          # link 3: one row up in the column before
        cell(1, 0, 0, 1, 7, 1, 21, 0, 0, 1, 0, 0, 0, 0)         # waits for branch 7
        return jpower.parse(bytes(rows))

    def test_what_has_to_be_bought_before(self):
        c = self.catalog()
        self.assertIsNone(c.before(c.cell(0, 0, 0)))
        self.assertEqual(c.before(c.cell(0, 1, 1)).target_id, 11)
        self.assertEqual((c.branch_target(7), c.branch_source(7)), (20, 10))
        self.assertIsNone(c.branch_source(8))

    def test_wording(self):
        c = self.catalog()
        self.assertEqual(upgrade_copy.costs(c.cell(0, 0, 0)), '5 of kind 1')
        self.assertEqual(upgrade_copy.target(None, c, c.cell(0, 1, 1)), 'Branch: an upgrade of Koma 20 (#20)')
        self.assertEqual(upgrade_copy.conditions(None, c, c.cell(1, 0, 0)), ['Buy the branch in the upgrades of Koma 10 (#10)'])
        self.assertEqual(upgrade_copy.conditions(None, c, c.cell(0, 1, 1)),
                         ['Buy “Koma: Koma 11 (#11)” first', 'Own Koma 20 (#20)'])


class Rivals(unittest.TestCase):
    def test_profile_keeps_the_other_bytes(self):
        raw = 'AB'.encode('utf-16-le').ljust(20, b'\0') + b'Hi'.ljust(32, b'\0') + bytes((1, 2, 1, 9, 0, 0, 0, 0, 5, 6, 7, 8))
        old = deckcompanion.parse(raw)
        new = old.replace_profile(title=40, place=90, battles=300, wins=299)
        self.assertEqual((new.profile_name_index, new.location_index, new.battles, new.wins), (40, 90, 300, 299))
        self.assertEqual(changed(raw, new.build()), {0x34, 0x35, 0x38, 0x39, 0x3A, 0x3B})
        for bad in ({'battles': 1, 'wins': 2}, {'battles': 9999, 'wins': 0}):
            with self.assertRaises(ValueError):
                old.replace_profile(title=0, place=0, **bad)


class HitsAndProjectiles(unittest.TestCase):
    def test_hit_options_touch_only_their_number(self):
        record = chrbin.ColRecord(bytes(range(20)))
        new = record.replace_options(0x2400)
        self.assertEqual(new.raw[:8] + new.raw[12:], record.raw[:8] + record.raw[12:])
        self.assertEqual(new.raw[8:12], struct.pack('<I', 0x2400))
        with self.assertRaises(ValueError):
            record.replace_options(-1)

    def test_every_option_has_one_wording(self):
        for attack in (True, False):
            texts = [text for _bit, text, *_ in hit_copy.options(attack)]
            self.assertEqual(len(texts), len(set(texts)))
        for handler in shot_copy.BEHAVIOURS:
            options = shot_copy.options(handler)
            self.assertEqual(len({text for _bit, text in options}), len(options), handler)
            self.assertFalse([t for _b, t in options if is_technical(t)])


class Wording(unittest.TestCase):
    def test_nothing_that_is_known_is_called_unknown(self):
        self.assertNotIn('Not confirmed', ' '.join(map(str, vars(ability_copy).values())))
        self.assertEqual(len(set(event_copy.ITEMS.values())), len(event_copy.ITEMS))
        self.assertEqual({move_copy.ROLES[n] for n in (0x14, 0x15)}, {'Hanging on a ledge', 'Climbing up a ledge'})
        self.assertEqual(stage_copy.field('category_0_aux_raw'), 'Box 1: items inside')
        self.assertEqual(stage_copy.field('weight_5'), 'Bomb')

    def test_message_windows(self):
        record = gametables.Record('0: x', [('lines', '2'), ('width', '13'), ('window', '1')])
        self.assertEqual(table_copy.fields(record), [('Lines', '2'), ('Width in characters', '13'), ('Closing', 'Two buttons')])


@unittest.skipUnless(DATA and Path(DATA, 'bin/jpower.bin').is_file(), 'game data not present')
class RealData(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.root = DataRoot(DATA)

    def test_every_upgrade_names_its_target_and_its_conditions(self):
        rows = upgrade_copy.upgrade_list(self.root, self.root.read('bin/jpower.bin'))
        for row in rows:
            for name, text in row.fields:
                self.assertFalse(name.partition(': ')[2].isdigit(), (row.label, name))
                self.assertFalse(is_technical(name) or is_technical(text), (name, text))

    def test_secret_entry_changes_only_its_numbers(self):
        blob = self.root.read('bin/secret.bin')
        settings = table_copy.settings(self.root, 'bin/secret.bin', 7)
        self.assertEqual([s[0] for s in settings], ['Battles needed', 'Galaxy'])
        same = [struct.unpack_from(s[2], blob, s[1])[0] for s in settings]
        self.assertEqual(table_copy.change(blob, settings, same), blob)
        self.assertLessEqual(changed(blob, table_copy.change(blob, settings, [1, 2])), {58, 59, 60, 61})

    def test_mission_lists_cover_the_game(self):
        graph = self.root.read('jgalaxy/jgalaxy.aar|jgalaxy/mission.bin')
        table = DefinitionTable.parse(graph)
        player, computer = mission_copy.decks(self.root, 'priv'), mission_copy.decks(self.root, 'jadv')
        people = mission_copy.personalities(self.root)
        for i in range(struct.unpack_from('<I', graph)[0]):
            d = table.get(i)
            self.assertIn(d.player_deck, {-1, *player.values()})
            for slot in range(min(d.opponents - 1, 3)):
                entry = d.computer(slot)
                if entry.present:
                    self.assertIn(entry.deck, computer.values())
                    self.assertIn(entry.personality, people.values())
                    self.assertLess(entry.team, 4)


if __name__ == '__main__':
    unittest.main()

"""The generator's paths the map fixture does not reach (tools review 2026-10-30): a knob, a spring selector and a command
classified from their input events (the knob and the spring are 1.2.7's own, the command synthetic: 1.2.7 has none), a
knob push's words, the checklist steps, the digit-tag rewrite and main() end to end."""
import contextlib
import io
import json
import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import generate_a350_map as gen
from a350_fixture import FixtureBuilder, write_package


def _ie(ie_id, **fields):
    ie = {'id': ie_id, 'tt_desc': '', 'tt_value': '', 'units': '', 'init': '', 'set_code': '', 'inc_code': '', 'dec_code': ''}
    ie.update(fields)
    return ie


def _classified(ie, loc=None):
    return gen.classify(gen.new_entry(ie, 'OVERHEAD', 'PANEL', 'TITLE'), ie, loc or {})


class KindTests(unittest.TestCase):
    def test_a_percent_control_writing_its_l_var_is_a_knob(self):
        # AIRLINER_AIR_TEMP_COCKPIT, A350 1.2.7.
        c = _classified(_ie('AIRLINER_AIR_TEMP_COCKPIT', units='percent',
                            init='(L:INI_TEMP_KNOB1) 0 max 100 min (>O:AIRLINER_AIR_TEMP_COCKPIT_Position)',
                            set_code='p0 0 max 100 min s0 (>O:AIRLINER_AIR_TEMP_COCKPIT_Position) l0 (>L:INI_TEMP_KNOB1) '
                                     '(O:AIRLINER_AIR_TEMP_COCKPIT_Position) 3.6 * dnor (>O:_KnobAnimVar)',
                            dec_code='(L:INI_TEMP_KNOB1) p0 - (>B:AIRLINER_AIR_TEMP_COCKPIT_Set)'))
        self.assertEqual(('knob', 'L:INI_TEMP_KNOB1', 1.0), (c['kind'], c['state_var'], c['scale']))
        self.assertEqual('AIRLINER_AIR_TEMP_COCKPIT_Set', c['event'])

    def test_a_percent_control_clamping_its_value_before_the_write_is_a_knob(self):
        # AIRLINER_FCU_DISPLAY_BRT, A350 2.0.0: the value is clamped to 5 to 100 before the L:var write.
        c = _classified(_ie('AIRLINER_FCU_DISPLAY_BRT', units='percent',
                            set_code='p0 0 max 100 min s0 (>O:AIRLINER_FCU_DISPLAY_BRT_Position) '
                                     'l0 5 max 100 min (>L:INI_FCU_DISPLAY_BRT)'))
        self.assertEqual(('knob', 'L:INI_FCU_DISPLAY_BRT', 1.0), (c['kind'], c['state_var'], c['scale']))

    def test_a_three_position_selector_with_a_neutral_middle_springs_back_to_it(self):
        # AIRLINER_OIS_AVNCS_EFB_LEFT, A350 1.2.7: EFB, NEUTRAL, AVNCS.
        loc = {'INI.TOOLTIPS.OIS_AVNCS_EFB_LEFT.0': 'EFB', 'INI.TOOLTIPS.OIS_AVNCS_EFB_LEFT.1': 'NEUTRAL',
               'INI.TOOLTIPS.OIS_AVNCS_EFB_LEFT.2': 'AVNCS'}
        c = _classified(_ie('AIRLINER_OIS_AVNCS_EFB_LEFT', units='numbers',
                            init='(L:INI_OIS_AVNCS_EFB_LEFT) sp0 l0 (>O:AIRLINER_OIS_AVNCS_EFB_LEFT_Position)',
                            set_code='p0 2 min 0 max (>O:AIRLINER_OIS_AVNCS_EFB_LEFT_Position) (O:AIRLINER_OIS_AVNCS_EFB_LEFT_Position) '
                                     's0 l0 0 == if{ 0 sp0 l0 (>L:INI_OIS_AVNCS_EFB_LEFT) l0 (>O:PrevPos) g1 } '
                                     'l0 1 == if{ 1 sp0 l0 (>L:INI_OIS_AVNCS_EFB_LEFT) l0 (>O:PrevPos) g1 } '
                                     'l0 2 == if{ 2 sp0 l0 (>L:INI_OIS_AVNCS_EFB_LEFT) l0 (>O:PrevPos) g1 } :1',
                            dec_code='(O:AIRLINER_OIS_AVNCS_EFB_LEFT_Position) p0 - (>B:AIRLINER_OIS_AVNCS_EFB_LEFT_Set)',
                            tt_value='(B:AIRLINER_OIS_AVNCS_EFB_LEFT, Number) sp0 l0 0 == if{ (R:1:INI.TOOLTIPS.OIS_AVNCS_EFB_LEFT.0) quit } '
                                     'l0 1 == if{ (R:1:INI.TOOLTIPS.OIS_AVNCS_EFB_LEFT.1) quit } '
                                     'l0 2 == if{ (R:1:INI.TOOLTIPS.OIS_AVNCS_EFB_LEFT.2) quit }'), loc)
        self.assertEqual(('spring', 1, 'L:INI_OIS_AVNCS_EFB_LEFT'), (c['kind'], c['rest'], c['state_var']))
        self.assertEqual({'0': 'EFB', '1': 'NEUTRAL', '2': 'AVNCS'}, dict(c['positions']))

    def test_a_constant_written_to_a_command_shown_by_another_l_var_is_a_command(self):
        loc = {'INI.TOOLTIPS.EXAMPLE.OFF': 'OFF', 'INI.TOOLTIPS.EXAMPLE.ON': 'ON'}
        c = _classified(_ie('AIRLINER_EXAMPLE', units='boolean',
                            set_code='1 (>L:INI_EXAMPLE_COMMAND)',
                            tt_value='(L:INI_EXAMPLE_STATE, number) 0 == if{ (R:1:INI.TOOLTIPS.EXAMPLE.OFF) } '
                                     'els{ (R:1:INI.TOOLTIPS.EXAMPLE.ON) }'),
                        loc)
        self.assertEqual(('command', 'L:INI_EXAMPLE_STATE'), (c['kind'], c['state_var']))


class KnobActionTests(unittest.TestCase):
    def test_a_knob_push_or_pull_reads_its_words_beside_the_title(self):
        loc = {'INI.TOOLTIPS.FCU_SPD_KNOB.PUSH': 'MANAGED SPEED', 'INI.TOOLTIPS.FCU_SPD_KNOB.PULL': 'SELECTED SPEED'}
        self.assertEqual('MANAGED SPEED', gen.knob_action(loc, 'INI.TOOLTIPS.FCU_SPD_KNOB.TITLE', 'AIRLINER_FCU_SPD_KNOB_PUSH'))
        self.assertEqual('SELECTED SPEED', gen.knob_action(loc, 'INI.TOOLTIPS.FCU_SPD_KNOB.TITLE', 'AIRLINER_FCU_SPD_KNOB_pull'))
        self.assertIsNone(gen.knob_action(loc, 'INI.TOOLTIPS.FCU_SPD_KNOB.TITLE', 'AIRLINER_FCU_SPD_KNOB'))
        self.assertIsNone(gen.knob_action(loc, 'INI.TOOLTIPS.FCU_SPD_KNOB.ACTION', 'AIRLINER_FCU_SPD_KNOB_PUSH'))


class ChecklistStepTests(unittest.TestCase):
    def test_each_control_takes_the_first_live_step_naming_it(self):
        data = {'controls': [
            {'id': 'AIRLINER_ELEC_BAT_1', 'state_var': 'L:INI_BATTERY_1_SWITCH', 'event': 'AIRLINER_ELEC_BAT_1_Set', 'checklist': None},
            {'id': 'AIRLINER_APU_MASTER', 'state_var': 'L:INI_APU_MASTER', 'event': 'AIRLINER_APU_MASTER_Set', 'checklist': None},
            {'id': 'AIRLINER_EXT_1', 'state_var': None, 'event': 'AIRLINER_EXT_1_Set', 'checklist': None},
            {'id': 'AIRLINER_NOT_NAMED', 'state_var': None, 'event': None, 'checklist': None},
        ]}
        xml = ('<Checklist>'
               '<!-- <Checkpoint><Instrument id="NOT_NAMED"/></Checkpoint> -->'
               '<Checkpoint><Instrument id="ELEC_BAT_1"/></Checkpoint>'
               '<Checkpoint><Test Code="(L:INI_APU_MASTER) 1 =="/></Checkpoint>'
               '<Checkpoint><Action Code="1 (>B:AIRLINER_EXT_1_Set)"/><Instrument id="ELEC_BAT_1"/></Checkpoint>'
               '</Checklist>')
        gen.add_checklist_steps(data, xml)
        self.assertEqual([1, 2, 3, None], [c['checklist'] for c in data['controls']])


class ReadBehaviorTests(unittest.TestCase):
    def test_part_marker_tags_beginning_with_a_digit_are_read(self):
        with tempfile.TemporaryDirectory() as d:
            path = os.path.join(d, 'A350_Interior.behavior.xml')
            with open(path, 'w', encoding='utf-8') as f:
                f.write('<ModelBehaviors><Component ID="A350_INTERIOR"><0FAB/><12AB/></Component></ModelBehaviors>')
            self.assertIsNotNone(gen.read_behavior(path))


def _second_file(ie_id='AIRLINER_SPEED_BRAKE_LEVER'):
    """A cockpit file of its own (the SST one): its own component tree and one lever."""
    f = FixtureBuilder()
    root = f.component('A350_INTERIOR_SST')
    pedestal = f.component('PEDESTAL', root)
    throttle = f.component('THROTTLE', pedestal)
    f.inputevent(throttle, ie_id, units='Boolean', set_code='1 (>L:INI_SPEED_BRAKE_COMMAND)')
    return f.build()


def _package(pkg, behaviors=None, **options):
    import test_generate_a350_map as fixture
    files = {gen.BEHAVIOR_FILES[0]: fixture._fixture(), gen.BEHAVIOR_FILES[1]: _second_file(),
             gen.BEHAVIOR_FILES[2]: FixtureBuilder().build()}
    files.update(behaviors or {})
    write_package(pkg, {k: v for k, v in files.items() if v is not None}, fixture.LOC, **options)


class ThreeFileTests(unittest.TestCase):
    def test_all_three_behavior_files_are_read(self):
        self.assertEqual(3, len(gen.BEHAVIOR_FILES))
        third = FixtureBuilder()
        fuel = third.component('FUEL_PANEL')
        third.inputevent(fuel, 'AIRLINER_FUEL_XFR_VALVE', units='Boolean', set_code='1 (>L:INI_FUEL_XFR_COMMAND)')
        with tempfile.TemporaryDirectory() as pkg:
            _package(pkg, {gen.BEHAVIOR_FILES[2]: third.build()})
            merged = gen.read_behaviors(pkg)
            ids = {c['id'] for c in gen.build_map(merged, {})['controls']}
        self.assertEqual(12 + 1 + 1, len(ids))
        self.assertLessEqual({'AIRLINER_ELEC_BAT_1', 'AIRLINER_SPEED_BRAKE_LEVER', 'AIRLINER_FUEL_XFR_VALVE'}, ids)

    def test_a_missing_behavior_file_names_itself(self):
        with tempfile.TemporaryDirectory() as pkg:
            _package(pkg, {gen.BEHAVIOR_FILES[1]: None})
            with self.assertRaises(FileNotFoundError) as caught:
                gen.read_behaviors(pkg)
        self.assertIn('A350_Interior_SST.behavior.xml', str(caught.exception))

    def test_a_control_defined_twice_fails(self):
        with tempfile.TemporaryDirectory() as pkg:
            _package(pkg, {gen.BEHAVIOR_FILES[1]: _second_file('AIRLINER_elec_bat_1')})
            with self.assertRaises(ValueError) as caught:
                gen.read_behaviors(pkg)
            message = str(caught.exception)
            self.assertIn(os.path.join(pkg, gen.BEHAVIOR_FILES[0]), message)
            self.assertIn(os.path.join(pkg, gen.BEHAVIOR_FILES[1]), message)
        twice = FixtureBuilder()
        node = twice.component('SST')
        twice.inputevent(node, 'AIRLINER_TWICE', units='Boolean', set_code='1 (>L:A_COMMAND)')
        twice.inputevent(node, 'AIRLINER_TWICE', units='Boolean', set_code='1 (>L:B_COMMAND)')
        with tempfile.TemporaryDirectory() as pkg:
            _package(pkg, {gen.BEHAVIOR_FILES[1]: twice.build()})
            with self.assertRaises(ValueError) as caught:
                gen.read_behaviors(pkg)
        self.assertIn('AIRLINER_TWICE', str(caught.exception))
        self.assertIn('A350_Interior_SST.behavior.xml', str(caught.exception))

    def test_the_speed_brake_lever_comes_from_the_second_file(self):
        with tempfile.TemporaryDirectory() as pkg:
            _package(pkg, version='2.0.0')
            out = os.path.join(pkg, 'map.json')
            with contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(0, gen.main(['--package', pkg, '--out', out]))
            with open(out, encoding='utf-8') as f:
                data = json.load(f)
        lever = {c['id']: c for c in data['controls']}['AIRLINER_SPEED_BRAKE_LEVER']
        self.assertEqual(('PEDESTAL', 'THROTTLE'), (lever['area'], lever['panel']))
        # The first file's controls keep their own tree.
        self.assertEqual('OVERHEAD', {c['id']: c for c in data['controls']}['AIRLINER_ELEC_BAT_1']['area'])
        for name in ('A350_Interior.behavior.xml', 'A350_Interior_SST.behavior.xml', 'Fuel_Panel.behavior.xml'):
            self.assertIn(name, data['generator'])

    def test_the_checklist_file_is_found_or_named(self):
        with tempfile.TemporaryDirectory() as pkg:
            _package(pkg, checklist_preset='A350-900_No_Cabin')
            self.assertTrue(gen.find_checklist(pkg).endswith(os.path.join('A350-900_No_Cabin', 'checklist', gen.CHECKLIST_FILE)))
        with tempfile.TemporaryDirectory() as pkg:
            _package(pkg, checklist=None)
            with self.assertRaises(FileNotFoundError) as caught:
                gen.find_checklist(pkg)
        self.assertIn(gen.CHECKLIST_FILE, str(caught.exception))
        self.assertIn('presets', str(caught.exception))


class MainTests(unittest.TestCase):
    def test_main_writes_the_map_from_a_package(self):
        with tempfile.TemporaryDirectory() as pkg:
            _package(pkg, {gen.BEHAVIOR_FILES[1]: FixtureBuilder().build()}, version='1.2.7')
            out = os.path.join(pkg, 'map.json')
            printed = io.StringIO()
            with contextlib.redirect_stdout(printed):
                self.assertEqual(0, gen.main(['--package', pkg, '--out', out]))
            with open(out, encoding='utf-8') as f:
                data = json.load(f)
            self.assertEqual('1.2.7', data['package_version'])
            self.assertEqual(12, len(data['controls']))
            self.assertEqual(1, {c['id']: c for c in data['controls']}['AIRLINER_ELEC_BAT_1']['checklist'])
            self.assertIn('controls 12', printed.getvalue())


if __name__ == '__main__':
    unittest.main()

import contextlib
import csv
import io
import json
from pathlib import Path
import tempfile
import unittest

from validate_playlog import EVENT, INPUT, validate


class ValidatorChecks(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.folder = Path(self.temp.name)
        self.events = []
        names = ['countdown_start', 'trial_start', 'gameplay_start', 'boost_press', 'boost_press', 'fish_collected', 'damage', 'trial_end']
        for i, name in enumerate(names):
            row = dict.fromkeys(EVENT, '')
            seconds = -3 if i == 0 else i
            row.update(time=seconds, frame=100+i, unix_ms=1797332400000+1000*seconds, event_type=name, sequence=i)
            if name == 'trial_end': row['reason'] = 'completed'
            if name == 'damage': row.update(target_type='Shark', speed_before=3, speed_after=1.5)
            self.events.append(row)
        self.write('events_trial1.csv', EVENT, self.events)
        summary = dict(id=1, score=5, hit_num=1, hit_rate=2, damage_count=1, boost_press_count=2)
        self.write('20261215_200000_000.csv', list(summary), [summary])
        progress = dict(run_id='test', elapsed_seconds=30, distance=5.5, player_x=0, player_y=0, speed=3)
        self.write('20261215_200000_000_player_progress.csv', list(progress), [progress])
        self.write('input_trial1.csv', INPUT, [dict.fromkeys(INPUT, '') | {'phase': name, 'trial_index': 1, 'time': t, 'frame': 100+t, 'unix_ms': 1797332400000+t*1000} for name,t in [('trial_start',0), ('trial_end',7)]])
        (self.folder/'log_metadata.json').write_text(json.dumps(dict(log_schema_version='2.0.0', assembly_mvid='test', game='test')), encoding='utf-8')

    def tearDown(self):
        self.temp.cleanup()

    def write(self, name, header, rows):
        with (self.folder/name).open('w', encoding='utf-8-sig', newline='') as f:
            writer = csv.DictWriter(f, header)
            writer.writeheader()
            writer.writerows(rows)

    def run_validation(self, **kwargs):
        with contextlib.redirect_stdout(io.StringIO()):
            validate(self.folder, 'fish', **kwargs)

    def test_complete_run(self):
        self.run_validation()

    def test_event_count_mismatch(self):
        self.events[3]['event_type'] = 'unknown'
        self.write('events_trial1.csv', EVENT, self.events)
        with self.assertRaisesRegex(AssertionError, 'hit_rate'):
            self.run_validation()

    def test_duplicate_boundary(self):
        self.events[3]['event_type'] = 'trial_end'
        self.write('events_trial1.csv', EVENT, self.events)
        with self.assertRaisesRegex(AssertionError, 'trial_end'):
            self.run_validation()

    def test_time_goes_backwards(self):
        self.events[3]['unix_ms'] = 1
        self.write('events_trial1.csv', EVENT, self.events)
        with self.assertRaisesRegex(AssertionError, 'backwards'):
            self.run_validation()

    def test_reordered_input_columns(self):
        self.write('input_trial1.csv', list(reversed(INPUT)), [dict.fromkeys(INPUT, '')])
        with self.assertRaisesRegex(AssertionError, 'input header'):
            self.run_validation()

    def test_aborted_run(self):
        self.events[-1]['reason'] = 'aborted'
        self.write('events_trial1.csv', EVENT, self.events)
        with self.assertRaisesRegex(AssertionError, 'aborted'):
            self.run_validation()

    def test_baseline_column_reordering(self):
        baseline=self.folder/'baseline'
        baseline.mkdir()
        (baseline/'20261115_200000_000.csv').write_text('score,id,hit_num,hit_rate\n', encoding='utf-8')
        (baseline/'20261115_200000_000_player_progress.csv').write_text('run_id,elapsed_seconds,distance,player_x,player_y,speed\n', encoding='utf-8')
        with self.assertRaisesRegex(AssertionError, 'column prefix changed'):
            self.run_validation(baseline=baseline)


if __name__ == '__main__':
    unittest.main()

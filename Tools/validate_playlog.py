#!/usr/bin/env python3
"""Validate one completed run; stdlib only. See PLAYLOG_FORMAT.md."""
import argparse
from collections import Counter, defaultdict
import csv
import json
import math
from pathlib import Path
import re

INPUT = 'trial_index,time,frame,unix_ms,device,control,phase,value,mouse_x,mouse_y,time_source'.split(',')
EVENT = 'time,frame,unix_ms,event_type,sequence,target_id,target_type,position_x,position_y,position_z,from_x,from_y,from_z,speed_before,speed_after,score_delta,combo,shot_id,outcome,reason,distance,details'.split(',')

def read(path):
    with path.open(encoding='utf-8-sig', newline='') as f:
        reader = csv.DictReader(f)
        rows = list(reader)
        assert reader.fieldnames and len(reader.fieldnames) == len(set(reader.fieldnames)), f'{path.name}: missing/duplicate header'
        assert all(None not in row and None not in row.values() for row in rows), f'{path.name}: malformed CSV row'
        return reader.fieldnames, rows

def kind(path):
    if path.name == 'events_trial1.csv': return 'journal'
    if path.name == 'input_trial1.csv': return 'input'
    if path.name.endswith('_player_progress.csv'): return 'progress'
    if path.name.endswith('_events.csv'): return 'events'
    if path.name.endswith('_stage.csv'): return 'stage'
    if re.fullmatch(r'\d{8}_\d{6}_\d{3}(?:_\d+)?\.csv', path.name): return 'summary'
    return None

def validate(folder, game, baseline=None, require_countdown=True):
    files = {}
    for p in folder.glob('*.csv'):
        k = kind(p)
        if k:
            assert k not in files, f'multiple {k} files; select a single run directory'
            files[k] = (p, *read(p))
    for k in ['journal', 'input', 'summary', 'progress']:
        assert k in files, f'missing {k}'
    metadata = json.loads((folder/'log_metadata.json').read_text(encoding='utf-8-sig'))
    assert metadata['log_schema_version'] == '2.0.0', 'wrong schema version'
    assert metadata.get('assembly_mvid') and metadata.get('game'), 'missing build identity'
    assert files['input'][1] == INPUT, 'input header changed'
    assert files['journal'][1] == EVENT, 'event header changed'
    events = files['journal'][2]
    counts = Counter(e['event_type'] for e in events)
    for boundary in ['trial_start', 'gameplay_start', 'trial_end']:
        assert counts[boundary] == 1, f'{boundary}: expected exactly one'
    if require_countdown:
        assert counts['countdown_start'] == 1, 'missing countdown (use --no-countdown for a route without one)'
    assert counts['countdown_start'] <= 1, 'duplicate countdown'
    assert [int(e['sequence']) for e in events] == list(range(len(events))), 'event sequence has gaps/duplicates'
    for key, cast in [('time',float), ('frame',int), ('unix_ms',int)]:
        values = [cast(e[key]) for e in events]
        assert all(math.isfinite(v) for v in values), f'{key}: non-finite value'
        assert values == sorted(values), f'{key}: time went backwards'
    assert all(int(e['unix_ms']) > 1700000000000 for e in events), 'invalid UTC epoch'
    assert next(e for e in events if e['event_type']=='trial_end')['reason'] == 'completed', 'run aborted/incomplete'
    input_rows = files['input'][2]
    for boundary in ['trial_start', 'trial_end']:
        assert sum(r['phase']==boundary for r in input_rows)==1, f'input {boundary} missing/duplicated'
    for row in input_rows:
        assert int(row['trial_index']) == 1, 'unexpected input trial index'
        assert math.isfinite(float(row['time'])) and float(row['time']) >= 0, 'invalid input time'
        assert int(row['frame']) >= 0 and float(row['unix_ms']) > 1700000000000, 'invalid input timestamp'
    input_end=next(r for r in input_rows if r['phase']=='trial_end')
    event_end=next(e for e in events if e['event_type']=='trial_end')
    assert abs(float(input_end['time'])-float(event_end['time'])) < 0.001, 'input/event end clocks differ'
    assert abs(float(input_end['unix_ms'])-int(event_end['unix_ms'])) <= 1000, 'input/event end UTC differs by over 1 second'
    summary = files['summary'][2]
    assert len(summary)==1, 'expected one summary row'
    summary=summary[0]
    def equal(column, expected):
        assert column in summary, f'missing summary column: {column}'
        assert math.isclose(float(summary[column]), expected, abs_tol=1e-4), f'{column}: summary={summary[column]}, events={expected}'
    if game == 'penguin':
        mapping={'seal_collision':'stats_seal_collision','wall_collision':'stats_wall_collision','wall_reflect':'stats_wall_reflect',
                 'obstacle_collision':'stats_obstacle_collision','fall_detected':'stats_fall_count','respawn':'stats_respawn_count',
                 'ice_reached':'stats_ice_reached','checkpoint_reached':'stats_checkpoint_reached'}
        for event,column in mapping.items(): equal(column,counts[event])
        for fish,column in [('FishNormal','stats_fish_normal'),('FishGold','stats_fish_gold')]:
            number=sum(e['event_type']=='fish_collected' and e['target_type']==fish for e in events)
            equal(column, number)
            legacy = 'fish_normal' if fish=='FishNormal' else 'fish_gold'
            if legacy in summary: equal(legacy, number)
        equal('stats_fish_total', counts['fish_collected'])
        if 'course_out' in summary: equal('course_out', counts['fall_detected'])
        for column,event in [('stats_goal_reached','goal_enter'),('stats_stage_cleared','stage_clear'),('stats_game_over','game_over'),('stats_time_up','time_up')]:
            assert column in summary and summary[column].lower() in ['true','false','1','0'], f'invalid {column}'
            assert (summary[column].lower() in ['true','1']) == (counts[event]>0), f'{column} disagrees with events'
        equal('stats_play_time', float(event_end['time']))
        assert 'events' in files and 'unix_ms' in files['events'][1], 'legacy event UTC not appended'
        old_counts=Counter(e['event_type'] for e in files['events'][2])
        for event in mapping: assert old_counts[event]==counts[event], f'legacy/new {event} mismatch'
    elif game == 'fish':
        equal('hit_num',counts['fish_collected'])
        equal('hit_rate',counts['boost_press']) # deliberately retained historical semantics
        equal('damage_count',counts['damage'])
        equal('boost_press_count',counts['boost_press'])
        equal('score', math.floor(float(files['progress'][2][-1]['distance'])))
        for e in events:
            if e['event_type']=='damage':
                assert e['target_type'] and e['speed_before'] and e['speed_after'], 'damage details missing'
                assert float(e['speed_after']) <= float(e['speed_before']), 'damage unexpectedly accelerated player'
    else:
        equal('shot_count', counts['shot'])
        equal('hit_count', sum(e['event_type']=='target_caught' and e['outcome']=='reward' for e in events))
        equal('miss_hit_count', sum(e['event_type']=='target_caught' and e['outcome']=='penalty' for e in events))
        equal('score', sum(float(e['score_delta']) for e in events if e['event_type']=='score_changed'))
        equal('max_combo_count', max([int(e['combo']) for e in events if e['event_type']=='target_caught']+[0]))
        assert files['progress'][1][-2:]==['score','combo'], 'progress columns not appended'
        shots={e['shot_id']:e for e in events if e['event_type'] in ['shot','shot_carryover']}
        results={e['shot_id']:e for e in events if e['event_type']=='shot_result'}
        assert len(shots)==counts['shot']+counts['shot_carryover'] and len(results)==counts['shot_result'] and shots.keys()==results.keys(), 'unpaired/duplicate shots'
        caught=defaultdict(list)
        for e in events:
            if e['event_type']=='target_caught': caught[e['shot_id']].append(e)
        assert set(caught)<=shots.keys(), 'capture without a shot/carryover'
        for shot_id,result in results.items():
            ids=[e['target_id'] for e in caught[shot_id]]
            assert all(ids) and len(ids)==len(set(ids)), f'shot {shot_id}: duplicate/missing target ID'
            assert math.isclose(float(result['score_delta']),sum(float(e['score_delta']) for e in caught[shot_id]),abs_tol=1e-4), f'shot {shot_id}: lost score'
            assert result['details']=='|'.join(e['target_type'] for e in caught[shot_id]), f'shot {shot_id}: lost target type'
        spawned={e['target_id'] for e in events if e['event_type']=='target_spawned'}
        assert len(spawned)==counts['target_spawned'], 'spawn ID reused'
        removed=[e['target_id'] for e in events if e['event_type'] in ['target_escaped','target_removed']]
        assert len(removed)==len(set(removed)) and set(removed)<=spawned, 'duplicate/unmatched target removals'
    if baseline:
        old={kind(p):read(p)[0] for p in baseline.glob('*.csv') if kind(p)}
        checked=[]
        for k,header in old.items():
            if k in files:
                assert files[k][1][:len(header)]==header, f'{k}: existing column prefix changed'
                checked.append(k)
        assert {'summary','progress'} <= set(checked), 'baseline needs summary and progress CSVs'
        print('PASS existing column prefixes:', ', '.join(checked))
    print('PASS', game, folder)
    print('Events:',json.dumps(counts,ensure_ascii=False,sort_keys=True))
    print('Build:',metadata.get('build_guid'),metadata['assembly_mvid'])
    print('VIDEO REVIEW REQUIRED: verify the three flashes and game events against unix_ms/frame; CSV alone cannot establish visual alignment.')

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('run_folder',type=Path)
    parser.add_argument('--game',choices=['penguin','fish','chameleon'],required=True)
    parser.add_argument('--baseline',type=Path)
    parser.add_argument('--no-countdown',action='store_true')
    args=parser.parse_args()
    try: validate(args.run_folder,args.game,args.baseline,not args.no_countdown)
    except (AssertionError,ValueError,KeyError,OSError) as e: parser.exit(1,f'FAIL: {e}\n')

if __name__=='__main__': main()

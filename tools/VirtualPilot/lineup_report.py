# Compare two VirtualPilot runs on their runway lineups: how far the nose swings past the heading
# the lineup tone steers to, how often the tone changes side, and how long lining up takes.
# py lineup_report.py runs/BEFORE runs/AFTER
#
# Reads the LINEUP|kind|icao|key|first,max,swings5,panFlips,seconds,linedUp,bursts,smallBursts
# lines FlyTaxi writes beside each CODES line (docs/virtual-pilot.md) and pairs them scenario by
# scenario.
import sys, glob, statistics

FIELDS = ('first', 'max', 'swings5', 'flips', 'seconds', 'linedUp', 'bursts', 'small')

def load(d):
    out = {}
    for f in glob.glob(d + '/*.results.txt'):
        for l in open(f, encoding='utf-8', errors='ignore'):
            p = l.rstrip('\n').split('|')
            if p[0] != 'LINEUP' or len(p) != 5: continue
            v = p[4].split(',')
            if len(v) != len(FIELDS): continue
            out[(p[1], p[2], p[3])] = dict(zip(FIELDS, map(float, v)))
    return out

def stats(xs):
    xs = sorted(xs)
    return (f"median {statistics.median(xs):6.1f}  p75 {xs[int(len(xs) * 0.75)]:6.1f}  "
            f"p90 {xs[int(len(xs) * 0.9)]:6.1f}  max {xs[-1]:6.1f}")

def describe(name, rows):
    print(f"{name}: {len(rows)} lineups, {sum(1 for r in rows if r['linedUp'] == 1)} lined up, "
          f"{sum(1 for r in rows if r['max'] >= 10)} with a swing of 10 degrees or more, "
          f"{sum(1 for r in rows if r['swings5'] >= 2)} with two or more swings of 5 or more")
    for field, label in (('first', 'first swing, degrees'), ('max', 'largest swing, degrees'),
                         ('flips', 'pan side flips'), ('bursts', 'tone bursts'),
                         ('small', 'bursts within 3 degrees'), ('seconds', 'seconds to lined up')):
        print(f"    {label:24} {stats([r[field] for r in rows])}")

def main():
    before, after = load(sys.argv[1]), load(sys.argv[2])
    keys = sorted(set(before) & set(after))
    print(f"paired lineups: {len(keys)}   only before: {len(set(before) - set(after))}   only after: {len(set(after) - set(before))}")
    if not keys: return
    describe('BEFORE', [before[k] for k in keys])
    describe('AFTER ', [after[k] for k in keys])
    worse = [k for k in keys if before[k]['linedUp'] == 1 and after[k]['linedUp'] == 0]
    better = [k for k in keys if before[k]['linedUp'] == 0 and after[k]['linedUp'] == 1]
    print(f"lined up before but not after: {len(worse)}   after but not before: {len(better)}")
    for k in worse[:10]: print('    lost:', ' | '.join(k))
    print('largest swings AFTER:')
    for k in sorted(keys, key=lambda k: -after[k]['max'])[:10]:
        print(f"    {after[k]['max']:6.1f} (before {before[k]['max']:6.1f})  {' | '.join(k)}")

if __name__ == '__main__':
    main()

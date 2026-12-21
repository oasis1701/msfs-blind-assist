"""How far the nose swings past the lineup tone's target, read from a pilot's own taxi_guidance logs.

py lineup_log_stats.py [--gate] %APPDATA%\\MSFSBlindAssist\\logs\\taxi_guidance*.log

Read-only. Runway lineup frames are the seg=-1 rows (gate lineups, with --gate, seg=-2); their
segBrg column is the heading the tone steers to. A swing-through is the nose crossing that heading while yawing at 3 deg/s or more; its
overshoot is how far past it the nose gets before the yaw stops. "Lead needed" is overshoot
divided by the turn rate at the crossing: the lead (IAircraftDefinition.TaxiTurnLeadSeconds) that
would have put the tone's center where this pilot needed it. The harness measures its simulated
lineups the same way (LineupSwingMeter, docs/virtual-pilot.md). First used for the runway lineup
lead, 2026-11-28 (docs/taxi-guidance.md, "Turn rollout anticipation").
"""
import re, sys, os, glob, statistics
from datetime import datetime

RX = re.compile(
    r'^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d+) .*lat=([-\d.]+),lon=([-\d.]+),hdg=([-\d.]+),gs=([-\d.]+),'
    r'seg=(-?\d+),segBrg=([-\d.]+),w=([-\d.]+),nxtTurn=(\d),tLat=[-\d.]+,tLon=[-\d.]+,raw=([-\d.]+),smooth=([-\d.]+)')
HDR = re.compile(r'^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d+) .*=== Guidance icao=(\S+) dest=(.*?) segments=')

def norm(a):
    return (a + 540.0) % 360.0 - 180.0

def load(paths):
    sessions = []
    cur = None
    for p in paths:
        with open(p, encoding='utf-8', errors='replace') as f:
            for line in f:
                m = HDR.match(line)
                if m:
                    cur = {'icao': m.group(2), 'dest': m.group(3), 'frames': []}
                    sessions.append(cur)
                    continue
                m = RX.match(line)
                if m and cur is not None:
                    t = datetime.strptime(m.group(1), '%Y-%m-%d %H:%M:%S.%f')
                    cur['frames'].append((t, float(m.group(4)), float(m.group(5)), int(m.group(6)),
                                          float(m.group(7)), float(m.group(10)), float(m.group(11))))
    return sessions

def runs(frames, want):
    """Consecutive frames whose seg satisfies want(seg), split on gaps over 3 s."""
    out, cur = [], []
    for fr in frames:
        if want(fr[3]):
            if cur and (fr[0] - cur[-1][0]).total_seconds() > 3.0:
                out.append(cur); cur = []
            cur.append(fr)
        elif cur:
            out.append(cur); cur = []
    if cur: out.append(cur)
    return out

def rates(run):
    r = [0.0]
    for i in range(1, len(run)):
        dt = (run[i][0] - run[i-1][0]).total_seconds()
        r.append(norm(run[i][1] - run[i-1][1]) / dt if dt > 0.01 else 0.0)
    # 3-frame mean: the log rounds headings to 0.1 degree, which is 1 deg/s of noise per frame
    return [statistics.fmean(r[max(0, i-1):i+2]) for i in range(len(r))]

def swings(run, min_rate=3.0):
    """(time, rate at crossing, overshoot deg, seconds to peak, gs) per swing-through."""
    e = [norm(fr[4] - fr[1]) for fr in run]      # + = target is right of the nose
    r = rates(run)
    out = []
    i = 1
    while i < len(run):
        # Both frames within 90 degrees of the target: a sign change near +-180 is the wrap, not a crossing.
        # A frame in which the TARGET moved more than 10 degrees is the target jumping (the entry stub
        # handing over to the centerline intercept), not the nose crossing it: it starts no swing and
        # ends one being measured.
        jumped = lambda k: abs(norm(run[k][4] - run[k-1][4])) > 10.0
        if (e[i-1] * e[i] < 0 and abs(e[i-1]) < 90 and abs(e[i]) < 90 and not jumped(i)
                and abs(r[i]) >= min_rate and (r[i] > 0) == (e[i-1] > 0)):
            sgn = 1 if r[i] > 0 else -1
            peak, j = 0.0, i
            while j < len(run) and r[j] * sgn > 0.3 and not (j > i and jumped(j)):
                peak = max(peak, -sgn * e[j])
                j += 1
            out.append((run[i][0], r[i], peak, (run[min(j, len(run)-1)][0] - run[i][0]).total_seconds(), run[i][2]))
            i = max(j, i + 1)
        else:
            i += 1
    return out, e, r

def main():
    # --gate: the gate lineups (seg=-2 rows, which start at the arrival radius and are short).
    gate = '--gate' in sys.argv
    wanted, min_frames, what = (-2, 15, 'gate') if gate else (-1, 20, 'runway')
    # Windows shells hand a wildcard through unexpanded.
    paths = sorted((p for a in sys.argv[1:] if a != '--gate' for p in (glob.glob(a) or [a])), key=os.path.getmtime)
    sessions = load(paths)
    print(f'{len(sessions)} guidance sessions in {len(paths)} files')
    all_first, all_sw = [], []
    n_runs = n_swung = 0
    for s in sessions:
        for run in runs(s['frames'], lambda seg: seg == wanted):
            if len(run) < min_frames: continue
            sw, e, r = swings(run)
            moving = [k for k, fr in enumerate(run) if fr[2] > 0.5]
            if not moving: continue
            n_runs += 1
            e0 = e[moving[0]]
            peak_rate = max(abs(x) for x in r)
            big = [x for x in sw if x[2] >= 5.0]
            dur = (run[-1][0] - run[0][0]).total_seconds()
            print(f"{run[0][0]:%m-%d %H:%M} {s['icao']:5} {s['dest']:14} turn={e0:7.1f} peakRate={peak_rate:5.1f} dur={dur:5.0f}s "
                  f"swings>=5deg={len(big)}  " + ' '.join(f"[{x[1]:+.0f}/s over {x[2]:.0f} in {x[3]:.1f}s @{x[4]:.0f}kt]" for x in sw if x[2] >= 2.0))
            if sw: all_first.append(sw[0])
            all_sw.extend(sw)
            if big: n_swung += 1
    print()
    print(f'{what} lineups with movement: {n_runs}, with a swing of 5 degrees or more: {n_swung}')
    fo = [x for x in all_first if abs(x[1]) >= 5]
    if fo:
        ov = sorted(x[2] for x in fo)
        print(f'first swing-through at >=5 deg/s: n={len(fo)} median overshoot={statistics.median(ov):.1f} '
              f'p75={ov[int(len(ov)*0.75)]:.1f} max={ov[-1]:.1f}')
        need = sorted(x[2] / abs(x[1]) for x in fo)
        print(f'  lead each needed (overshoot / rate): median={statistics.median(need):.2f}s p75={need[int(len(need)*0.75)]:.2f}s max={need[-1]:.2f}s')
    for lo, hi in ((3, 8), (8, 14), (14, 40)):
        b = [x for x in all_sw if lo <= abs(x[1]) < hi]
        if b:
            ov = sorted(x[2] for x in b)
            need = sorted(x[2] / abs(x[1]) for x in b)
            print(f'all swing-throughs at {lo}-{hi} deg/s: n={len(b)} overshoot median={statistics.median(ov):.1f} max={ov[-1]:.1f}; '
                  f'needed lead median={statistics.median(need):.2f}s')

if __name__ == '__main__':
    main()

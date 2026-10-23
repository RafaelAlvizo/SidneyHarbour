"""Summarise a Tools/test_online_on_d.ps1 run (LocalToolData/Online/test/<run>).

Each copy of the game wrote <role>-samples.csv: its own position ("self") and every remote avatar ("remote")
against Netcode server time, 20 times a second.  For every observer/owner pair this lines the avatar the
observer drew up with where the owner really was, finds the display delay (interpolation + network), and
reports the remaining position error, jumps, animation and flag agreement.  Writes report.md next to the data.

Usage:  python Tools/online_test_report.py <run folder>
"""
import bisect
import csv
import glob
import math
import os
import sys

FLAGS = {1: 'active', 2: 'seated', 4: 'groundsit', 8: 'talking', 16: 'dancing', 32: 'swimming', 64: 'airborne', 128: 'hidden', 256: 'interior'}


def load(path):
    rows = []
    with open(path, newline='', encoding='utf-8') as f:
        for r in csv.DictReader(f):
            try:
                rows.append(dict(t=float(r['t']), st=float(r['server']), who=r['who'], cid=r['client'], name=r['name'],
                                 x=float(r['x']), y=float(r['y']), z=float(r['z']), yaw=float(r['yaw']),
                                 anim=float(r['anim'] or 0), flags=int(r['flags'] or 0), vis=r['visible'] == '1', model=r['model']))
            except (ValueError, KeyError):
                pass
    return rows


def at(track, times, st):
    """Owner position at server time st (linear between samples); None outside the track."""
    i = bisect.bisect_left(times, st)
    if i <= 0 or i >= len(times):
        return None
    a, b = track[i - 1], track[i]
    if b['st'] - a['st'] > 0.5:      # a gap (or a teleport) in the owner's own log
        return None
    u = (st - a['st']) / max(1e-6, b['st'] - a['st'])
    return (a['x'] + (b['x'] - a['x']) * u, a['y'] + (b['y'] - a['y']) * u, a['z'] + (b['z'] - a['z']) * u, a, b)


def dist(p, q):
    return math.sqrt((p[0] - q[0]) ** 2 + (p[1] - q[1]) ** 2 + (p[2] - q[2]) ** 2)


def main(run):
    files = sorted(glob.glob(os.path.join(run, '*-samples.csv')))
    data = {os.path.basename(f)[:-len('-samples.csv')]: load(f) for f in files}
    lines = ['# Online test report', '', 'Run: `%s`' % run, '']
    # who is who: a role's own client id
    owner_of = {}
    for role, rows in data.items():
        ids = {r['cid'] for r in rows if r['who'] == 'self'}
        if ids:
            owner_of[role] = ids.pop()
    lines.append('| role | client id | samples |')
    lines.append('|---|---|---|')
    for role, rows in data.items():
        lines.append('| %s | %s | %d |' % (role, owner_of.get(role, '?'), len(rows)))
    lines.append('')
    for role in data:
        for kind in ('checks', 'events'):
            p = os.path.join(run, '%s-%s.txt' % (role, kind))
            if os.path.exists(p):
                with open(p, encoding='utf-8') as f:
                    body = f.read().strip()
                lines += ['## %s %s' % (role, kind), '', '```', body, '```', '']
    lines += ['## Remote avatar accuracy (observer sees owner)', '',
              '| observer | owner | moving samples | display delay | mean error | p95 error | max error | max step | anim diff | flag lag |',
              '|---|---|---|---|---|---|---|---|---|---|']
    worst = []
    for obs, rows in data.items():
        for owner, own_rows in data.items():
            if owner == obs or owner not in owner_of:
                continue
            cid = owner_of[owner]
            track = [r for r in own_rows if r['who'] == 'self']
            if len(track) < 10:
                continue
            times = [r['st'] for r in track]
            seen = [r for r in rows if r['who'] == 'remote' and r['cid'] == cid and r['vis'] and r['flags'] & 1]
            if len(seen) < 10:
                lines.append('| %s | %s | %d | - | - | - | - | - | - | - |' % (obs, owner, len(seen)))
                continue
            # moving samples, away from teleports (owner jumps > 3 m between its own samples)
            tele = [track[i]['st'] for i in range(1, len(track)) if dist((track[i]['x'], track[i]['y'], track[i]['z']), (track[i - 1]['x'], track[i - 1]['y'], track[i - 1]['z'])) > 3]

            def near_tele(st):
                return any(abs(st - t) < 1.5 for t in tele)

            best = None
            for d_ms in range(0, 1201, 10):
                d = d_ms / 1000.0
                errs = []
                for r in seen:
                    if near_tele(r['st']):
                        continue
                    o = at(track, times, r['st'] - d)
                    if o is None:
                        continue
                    errs.append(dist((r['x'], r['y'], r['z']), o[:3]))
                if len(errs) > 20:
                    m = sum(errs) / len(errs)
                    if best is None or m < best[1]:
                        best = (d, m, sorted(errs), len(errs))
            if not best:
                continue
            d, mean, errs, n = best
            p95 = errs[int(0.95 * (len(errs) - 1))]
            # largest step between consecutive drawn samples, outside teleports (a smooth avatar never jumps)
            steps = [dist((seen[i]['x'], seen[i]['y'], seen[i]['z']), (seen[i - 1]['x'], seen[i - 1]['y'], seen[i - 1]['z']))
                     for i in range(1, len(seen)) if not near_tele(seen[i]['st']) and seen[i]['st'] - seen[i - 1]['st'] < 0.2]
            # animation speed parameter: what the owner sent vs what the avatar received, at the same delay
            adiff = []
            for r in seen:
                o = at(track, times, r['st'] - d)
                if o is not None:
                    adiff.append(abs(r['anim'] - o[3]['anim']))
            # flags (dance, sit, jump...): how long after the owner the observer saw each change
            lags = []
            for bit in (16, 4, 64, 128):
                for i in range(1, len(track)):
                    if (track[i]['flags'] & bit) and not (track[i - 1]['flags'] & bit):
                        t_on = track[i]['st']
                        hit = next((r['st'] for r in seen if r['st'] >= t_on - 0.05 and r['flags'] & bit), None)
                        if hit is not None and hit - t_on < 5:
                            lags.append(hit - t_on)
            lines.append('| %s | %s | %d | %d ms | %.3f m | %.3f m | %.3f m | %.3f m | %.3f | %s |' % (
                obs, owner, n, d * 1000, mean, p95, errs[-1], max(steps) if steps else 0,
                sum(adiff) / max(1, len(adiff)), ('%d ms (%d changes)' % (1000 * sum(lags) / len(lags), len(lags))) if lags else '-'))
            worst.append((obs, owner, mean, p95))
    lines.append('')
    lines.append('Display delay = how far behind the owner the avatar is drawn (Netcode interpolation buffer + network); '
                 'errors are measured after removing that delay. Max step = biggest move between two 50 ms samples outside teleports.')
    results = []
    for role in data:
        p = os.path.join(run, '%s-checks.txt' % role)
        if os.path.exists(p):
            with open(p, encoding='utf-8') as f:
                last = [l for l in f.read().splitlines() if l.startswith('RESULT')]
            results.append('%s: %s' % (role, last[-1] if last else '?'))
    lines += ['', '## Results', ''] + ['- ' + r for r in results]
    with open(os.path.join(run, 'report.md'), 'w', encoding='utf-8') as f:
        f.write('\n'.join(lines) + '\n')
    print('\n'.join(lines))


if __name__ == '__main__':
    if len(sys.argv) < 2:
        print(__doc__); sys.exit(2)
    main(sys.argv[1])

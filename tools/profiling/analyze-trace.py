"""Summarizes a VOXEL_DEBUG log (perf lines: avg/worst ms, GPU, calls per frame) and a VOXEL_TRACE timeline
(per-call duration distribution per section/zone, frame-time percentiles, the worst frames with their
sections and call counts, worker busy time). usage: analyze-trace.py game.log trace.json"""
import json, re, sys, statistics as st
from collections import defaultdict

log, trace = sys.argv[1], sys.argv[2]

# ---- perf lines: per-section window averages ----
sec = re.compile(r'(\w+) ([\d.]+)~([\d.]+)(?:/([\d.]+)~([\d.]+))? x([\d.]+)\^(\d+)')
rows = defaultdict(list)
heads = []
for line in open(log, encoding='utf-8', errors='replace'):
    if not line.startswith('perf frame'): continue
    head, _, body = line.partition(' | ')
    m = re.search(r'frame ([\d.]+)ms (\d+)fps cpu ([\d.]+) gpu ([\d.-]+) gc (\d+)/(\d+)/(\d+) .*?chunks (\d+)/(\d+)', head)
    heads.append(m.groups())
    for part in body.split(' | '):
        mm = sec.match(part.strip())
        if mm: rows[mm.group(1)].append(mm.groups()[1:])
n = len(heads)
fr = [float(h[0]) for h in heads]
print(f'== {log}: {n} windows, frame avg {st.mean(fr):.2f} ms, median {st.median(fr):.2f}, worst window {max(fr):.2f}')
print('gc/s avg gen0/1/2:', *(round(st.mean(int(h[i]) for h in heads),1) for i in (4,5,6)))
print(f"{'section':12}{'cpuAvg':>8}{'cpuWorstMax':>12}{'gpuAvg':>8}{'gpuWorst':>9}{'calls/f':>9}{'maxCalls':>9}")
agg = []
for k, v in rows.items():
    cpu = st.mean(float(x[0]) for x in v); worst = max(float(x[1]) for x in v)
    g = [float(x[2]) for x in v if x[2]]; gw = [float(x[3]) for x in v if x[3]]
    calls = st.mean(float(x[4]) for x in v); mc = max(int(x[5]) for x in v)
    agg.append((cpu, k, worst, st.mean(g) if g else None, max(gw) if gw else None, calls, mc))
for cpu, k, worst, g, gw, calls, mc in sorted(agg, reverse=True):
    print(f"{k:12}{cpu:8.3f}{worst:12.2f}{(f'{g:.3f}' if g is not None else '--'):>8}{(f'{gw:.2f}' if gw is not None else '--'):>9}{calls:9.1f}{mc:9d}")

# ---- trace: per-call distributions ----
data = json.load(open(trace, encoding='utf-8'))
ev = data['traceEvents']
names = {e['tid']: e['args']['name'] for e in ev if e['ph'] == 'M'}
by = defaultdict(list)
frames = []
main_tid = next(t for t, nm in names.items() if nm == 'main')
main = []
for e in ev:
    if e['ph'] != 'X': continue
    if e['name'] == 'frame': frames.append((e['ts'], e['dur'])); continue
    key = e['name'] if e['tid'] == main_tid else 'W:' + e['name']
    by[key].append(e['dur'])
    if e['tid'] == main_tid: main.append((e['ts'], e['dur'], e['name']))
def pct(a, p): a = sorted(a); return a[min(len(a)-1, int(p*len(a)))]
print(f'\n== trace: {len(frames)} frames; per-call duration (us)')
print(f"{'zone':18}{'calls':>9}{'total ms':>10}{'mean':>9}{'p50':>8}{'p99':>9}{'max':>10}{'>1ms calls':>11}")
for k, v in sorted(by.items(), key=lambda kv: -sum(kv[1])):
    print(f"{k:18}{len(v):9d}{sum(v)/1000:10.1f}{st.mean(v):9.1f}{pct(v,.5):8.1f}{pct(v,.99):9.1f}{max(v):10.1f}{sum(1 for x in v if x>1000):11d}")

# frame time histogram + spikes
fd = [d/1000 for _, d in frames]
print('\nframe ms p50 %.2f p90 %.2f p99 %.2f p99.9 %.2f max %.2f; frames>16.7: %d, >33: %d, >100: %d' % (
    pct(fd,.5), pct(fd,.9), pct(fd,.99), pct(fd,.999), max(fd), sum(x>16.7 for x in fd), sum(x>33 for x in fd), sum(x>100 for x in fd)))
main.sort()
import bisect
starts = [m[0] for m in main]
worst = sorted(frames, key=lambda f: -f[1])[:15]
print('\nworst frames (section breakdown, ms; calls):')
for ts, dur in worst:
    i = bisect.bisect_left(starts, ts); acc = defaultdict(lambda: [0.0, 0])
    while i < len(main) and main[i][0] < ts + dur:
        acc[main[i][2]][0] += main[i][1]/1000; acc[main[i][2]][1] += 1; i += 1
    top = sorted(acc.items(), key=lambda kv: -kv[1][0])[:5]
    claimed = sum(v[0] for v in acc.values())
    print(f"  t={ts/1e6:7.2f}s {dur/1000:7.2f} ms  unclaimed {dur/1000-claimed:6.2f} | " + ', '.join(f'{k} {v[0]:.2f}({v[1]})' for k, v in top))

# worker busy
tot_s = (frames[-1][0] - frames[0][0]) / 1e6
wb = defaultdict(float)
for e in ev:
    if e['ph'] == 'X' and e['tid'] != main_tid: wb[names.get(e['tid'], e['tid'])] += e['dur']/1e6
print(f'\nworker busy over {tot_s:.0f}s:', ', '.join(f'{k}: {v:.1f}s' for k, v in sorted(wb.items(), key=lambda kv: -kv[1])))

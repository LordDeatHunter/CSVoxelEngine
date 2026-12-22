"""Frame-time benchmark: runs one or more Release builds of the game on a scenario, interleaved, and reports what an
average cannot show: percentiles, 1% lows, whether the CPU or the GPU held the frame, and for a comparison the
difference with its 99% confidence interval and a verdict. Built on VOXEL_FRAMELOG (Core/FrameLog: one CSV row per frame)
and VOXEL_ARMS (Core/FrameArms: an A/B inside one process). See "Benchmarking" in docs/agents/dev-tools.md.

  python tools/perf-bench.py run                                        one build, one run
  python tools/perf-bench.py run --exe before=<root> --exe after=<root> --rounds 4      two builds, interleaved
  python tools/perf-bench.py run --arms "high;high,shadows=off"         graphics options, in-process
  python tools/perf-bench.py run --arms 2                               prototype code reading FrameArms.Current
  python tools/perf-bench.py report <folder>                            print the report again

An --exe root is a repo checkout (or a git worktree) already built in Release."""
import argparse, csv, ctypes, json, os, re, subprocess, sys, tempfile, time
from pathlib import Path
import numpy as np

REPO = Path(__file__).resolve().parent.parent
FIXED = ['t', 'wall', 'wait', 'gc', 'arm', 'mark', 'chunks', 'visible', 'gpuComplete']
ARM_BLOCK = 40       # FrameArms.BlockFrames
ARM_DROP = 8         # frames after a switch still carry the other arm's GPU work (ChunkDrawBatch.Slots and the swap chain)
SKIP_PHASES = {'', 'travel'}


def run_one(root, scenario, log, graphics, arms, extra, time_of_day, timeout):
    game = root / 'OpenGLTest'
    exe = game / 'bin/Release/net10.0' / ('VoxelEngine.exe' if os.name == 'nt' else 'VoxelEngine')
    if not exe.exists():
        sys.exit(f'No Release build at {exe}; run: dotnet build OpenGLTest/VoxelEngine.csproj -c Release')
    script = Path(scenario)
    if not script.exists():
        script = REPO / 'OpenGLTest/visual-examples' / f'{scenario}.json'
    env = {k: v for k, v in os.environ.items() if not k.startswith('VOXEL_')}
    env.update(VOXEL_SCRIPT=str(script.resolve()), VOXEL_TIME=str(time_of_day), VOXEL_FRAMELOG=str(log.resolve()))
    if graphics: env['VOXEL_GRAPHICS'] = graphics
    if arms: env['VOXEL_ARMS'] = arms
    env.update(extra)
    log.unlink(missing_ok=True)  # a crashed run must not report an earlier run's frames
    with open(log.with_suffix('.log'), 'w', encoding='utf-8') as out:
        with subprocess.Popen([str(exe)], cwd=game, env=env, stdout=out, stderr=subprocess.STDOUT) as process:
            try:
                code = process.wait(timeout)
            except subprocess.TimeoutExpired:
                process.kill()
                raise
            peak = peak_memory(process)
    if code or not log.exists():
        sys.exit(f'{exe} exited with {code}, frame log {"written" if log.exists() else "missing"}; see {log.with_suffix(".log")}')
    return peak


def peak_memory(process):
    """The most memory a finished process held (peak commit, driver included) in MB; None where the OS is not asked."""
    if os.name != 'nt': return None
    counters = (ctypes.c_size_t * 10)()     # PROCESS_MEMORY_COUNTERS: two DWORDs, then eight SIZE_Ts, the last the peak commit
    if not ctypes.windll.psapi.GetProcessMemoryInfo(ctypes.c_void_p(int(process._handle)), counters, 72): return None
    return round(counters[8] / 2 ** 20)


def load(path):
    with open(path, encoding='utf-8') as f:
        rows = list(csv.reader(f))
    head, body = rows[0], rows[1:]
    marks = np.array([r[5] for r in body])
    data = np.array([[0.0 if i == 5 else float(v) for i, v in enumerate(r)] for r in body])
    return head, data, marks


def stats(head, d):
    """One phase of one run (or one arm of it) -> named numbers, all in ms but fps."""
    col = {n: i for i, n in enumerate(head)}
    wall = d[:, col['wall']]
    cpu = [i for i, n in enumerate(head) if n.startswith('c:')]
    gpu = [i for i, n in enumerate(head) if n.startswith('g:')]
    whole = d[d[:, col['gpuComplete']] > 0]
    slowest = np.sort(wall)[-max(1, len(wall) // 100):]
    out = {
        'frames': len(wall), 'fps': 1000 / wall.mean(), 'mean': wall.mean(), 'p50': np.percentile(wall, 50),
        'p99': np.percentile(wall, 99), 'max': wall.max(), 'low1': 1000 / slowest.mean(),
        'cpu': d[:, cpu].sum(1).mean() - d[:, col['wait']].mean(), 'wait': d[:, col['wait']].mean(),
        'gpu': whole[:, gpu].sum(1).mean() if len(whole) else float('nan'),
        'gpuHeld': (d[:, col['wait']] > 0.05).mean(), 'gc': d[:, col['gc']].mean(), 'over8': int((wall > 8).sum()),
    }
    for i in cpu: out[head[i]] = d[:, i].mean()
    for i in gpu: out[head[i]] = whole[:, i].mean() if len(whole) else float('nan')
    out['c:lighting'] -= out['wait']      # the fence wait sits in that row
    return out


def bound(s):
    """The share of frames that blocked on the fence: those the GPU held, the rest the CPU did. Read this, not the GPU
    column, for who is the limit: a TIME_ELAPSED range spans the GPU's idle time too, so a CPU-bound frame's passes
    read longer than their work."""
    return f"GPU {100 * s['gpuHeld']:.0f}%"


def phases(marks):
    seen = []
    for m in marks:
        if m not in seen and m not in SKIP_PHASES: seen.append(m)
    return seen


def slow_frames(head, d, count=5):
    col = {n: i for i, n in enumerate(head)}
    cpu = [(i, n[2:]) for i, n in enumerate(head) if n.startswith('c:')]
    for row in d[np.argsort(-d[:, col['wall']])[:count]]:
        top = sorted(((row[i], n) for i, n in cpu), reverse=True)[:3]
        other = row[col['wall']] - sum(row[i] for i, _ in cpu)
        yield (f"    {row[col['wall']]:6.1f} ms at {row[col['t']] / 1000:5.1f}s  gc {row[col['gc']]:.1f}  fence {row[col['wait']]:.1f}  "
               f"other {other:.1f}  " + '  '.join(f'{n} {v:.1f}' for v, n in top))


def interval(deltas):
    """Mean and 99% interval (Student t) of per-round or per-block differences: 99 because a report tests dozens of rows,
    and at 95 one in twenty of them would read as a change that is not there."""
    deltas = np.asarray(deltas, float)
    if len(deltas) < 2: return deltas.mean(), float('inf')
    n = len(deltas) - 1
    t99 = {1: 63.7, 2: 9.92, 3: 5.84, 4: 4.60, 5: 4.03, 6: 3.71, 7: 3.50, 8: 3.36, 9: 3.25}.get(n, 2.58 + 6.0 / n)
    return deltas.mean(), t99 * deltas.std(ddof=1) / np.sqrt(len(deltas))


def compare(title, names, pairs, base):
    """pairs: per round (or block pair) a (before, after) stats pair."""
    print(f'\n  {title}: {names[1]} against {names[0]}, {len(pairs)} pairs (negative ms = faster)')
    keys = [k for k in ('mean', 'p50', 'p99', 'cpu', 'gpu') if k in base] + sorted(
        (k for k in base if k[:2] in ('c:', 'g:')), key=lambda k: -abs(np.nanmean([b[k] - a[k] for a, b in pairs])))[:6]
    for key in keys:
        if key not in pairs[0][0]: continue
        deltas = [b[key] - a[key] for a, b in pairs if a[key] == a[key] and b[key] == b[key]]
        if not deltas: continue
        mean, half = interval(deltas)
        verdict = 'one pair, no verdict' if half == float('inf') else 'noise' if abs(mean) <= half else 'FASTER' if mean < 0 else 'SLOWER'
        before = np.nanmean([a[key] for a, _ in pairs])
        print(f'    {key:14}{before:8.3f} -> {before + mean:8.3f}  {mean:+7.3f} ms ({100 * mean / before if before else 0:+5.1f}%)  '
              f'+-{half:.3f}  {verdict}')


def arm_pairs(head, runs, arm):
    """Each block of arm against the average of the arm 0 blocks right before and right after it, so a scene that is still
    settling (or a clock that drifts) falls on both sides alike instead of always on the arm that runs first."""
    for d in runs:
        blocks = [(a, stats(head, rows)) for a, rows in arm_blocks(head, d)]
        for _, s in blocks:
            del s['p99']     # 32 frames hold no 99th percentile
        for i, (a, s) in enumerate(blocks):
            if a != arm: continue
            before = next((b for k, b in reversed(blocks[:i]) if k == 0), None)
            after = next((b for k, b in blocks[i + 1:] if k == 0), None)
            if before and after: yield {k: (before[k] + after[k]) / 2 for k in before}, s


def arm_blocks(head, d):
    """The contiguous runs of one arm, each without its first ARM_DROP frames."""
    arms = d[:, head.index('arm')].astype(int)
    edges = np.flatnonzero(np.diff(arms)) + 1
    for block in np.split(np.arange(len(arms)), edges):
        if len(block) == ARM_BLOCK: yield arms[block[0]], d[block[ARM_DROP:]]


def report(folder):
    meta = json.loads((folder / 'meta.json').read_text(encoding='utf-8'))
    runs = {}
    for name in meta['exes']:
        runs[name] = [load(folder / f'{name}.r{r}.csv') for r in range(1, meta['rounds'] + 1)]
    names = list(runs)
    sizes = {size for name in names for r in range(1, meta['rounds'] + 1)
             for size in re.findall(r'Frame log: \d+ frames at (\d+x\d+)', (folder / f'{name}.r{r}.log').read_text('utf-8', 'replace'))}
    arms = meta['arms']
    head = runs[names[0]][0][0]
    print(f"{meta['scenario']}, graphics {meta['graphics'] or 'saved'}, VOXEL_TIME {meta['time']}, {meta['rounds']} round(s), window {' and '.join(sorted(sizes)) or 'size unknown'}")
    for name, peaks in meta.get('peaks', {}).items():
        if None not in peaks: print(f'  peak memory {name}: ' + ', '.join(f'{p:,}' for p in peaks) + ' MB')
    for phase in phases(runs[names[0]][0][2]):
        print(f'\n== {phase}')
        print(f"  {'build':14}{'round':>5}{'fps':>7}{'1%low':>7}{'mean':>7}{'p50':>7}{'p99':>7}{'max':>7}{'cpu':>7}{'gpu':>7}{'wait':>6}{'gc':>6}{'>8ms':>6}  bound")
        per = {n: [] for n in names}
        for r in range(meta['rounds']):
            for n in names:
                h, d, m = runs[n][r]
                s = stats(h, d[m == phase])
                per[n].append(s)
                print(f"  {n:14}{r + 1:5}{s['fps']:7.0f}{s['low1']:7.0f}{s['mean']:7.2f}{s['p50']:7.2f}{s['p99']:7.2f}{s['max']:7.1f}"
                      f"{s['cpu']:7.2f}{s['gpu']:7.2f}{s['wait']:6.2f}{s['gc']:6.3f}{s['over8']:6}  {bound(s)}")
        first = per[names[0]]
        for side, label in (('c:', 'cpu'), ('g:', 'gpu')):
            rows = sorted(((np.nanmean([s[k] for s in first]), k[2:]) for k in first[0] if k.startswith(side)), reverse=True)
            print(f'  {label}: ' + '  '.join(f'{n} {v:.2f}' for v, n in rows[:9] if v >= 0.005))
        if not arms:
            h, d, m = runs[names[0]][0]
            print('  slowest frames:')
            for line in slow_frames(h, d[m == phase]): print(line)
        for n in names[1:]:
            compare(phase, (names[0], n), list(zip(per[names[0]], per[n])), first[0])
        if arms:
            labels = arms.split(';') if ';' in arms else [f'arm {i}' for i in range(int(arms))]
            for n in names:
                for a in range(1, len(labels)):
                    pairs = list(arm_pairs(head, [d[m == phase] for h, d, m in runs[n]], a))
                    if pairs: compare(f'{phase} {n}', (labels[0], labels[a]), pairs, pairs[0][0])


def extra_env(entries, name):
    pairs = {}
    for entry in entries:
        key, value = entry.split('=', 1)
        build, _, key = key.rpartition(':')
        if build in ('', name): pairs[key] = value
    return pairs


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest='command', required=True)
    run = commands.add_parser('run')
    run.add_argument('--exe', action='append', metavar='NAME=ROOT', help='a build to run; repeat to compare (default: this checkout)')
    run.add_argument('--scenario', default='perf-bench', help='a visual-examples name or a path')
    run.add_argument('--rounds', type=int, default=1)
    run.add_argument('--graphics', default='high', help="a VOXEL_GRAPHICS value; '' for the saved settings")
    run.add_argument('--arms', default='', help='a VOXEL_ARMS value')
    run.add_argument('--env', action='append', default=[], metavar='[NAME:]KEY=VALUE',
                     help='an environment variable for every build, or for one (a runtime knob compared on the same root)')
    run.add_argument('--time', type=float, default=147)
    run.add_argument('--timeout', type=int, default=400)
    run.add_argument('--out')
    again = commands.add_parser('report')
    again.add_argument('folder')
    args = parser.parse_args()
    if args.command == 'report':
        report(Path(args.folder))
        return
    exes = dict(e.split('=', 1) for e in args.exe) if args.exe else {'build': str(REPO)}
    folder = Path(args.out or Path(tempfile.gettempdir()) / f'perf-bench-{time.strftime("%Y%m%d-%H%M%S")}')
    folder.mkdir(parents=True, exist_ok=True)
    order = list(exes)
    peaks = {name: [] for name in order}
    for r in range(1, args.rounds + 1):
        # Every other round runs backward, so a slow drift (heat, another program) falls on both builds alike
        for name in order if r % 2 else reversed(order):
            print(f'-- round {r} {name}', flush=True)
            peak = run_one(Path(exes[name]).resolve(), args.scenario, folder / f'{name}.r{r}.csv', args.graphics, args.arms,
                    extra_env(args.env, name), args.time, args.timeout)
            peaks[name].append(peak)
    (folder / 'meta.json').write_text(json.dumps(dict(exes=order, rounds=args.rounds, scenario=args.scenario,
        graphics=args.graphics, arms=args.arms, time=args.time, peaks=peaks)), encoding='utf-8')
    report(folder)
    print(f'\nFrame logs in {folder}')


if __name__ == '__main__':
    main()

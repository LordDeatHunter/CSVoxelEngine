"""Speedscope (dotnet-trace) analyzer: per-thread-group inclusive/exclusive wall time.
usage: speed.py file.json [focus-substring ...]
Thread groups: main (the thread whose stacks hold Program.OnRender), workers by name prefix."""
import json, sys, re
from collections import defaultdict

data = json.load(open(sys.argv[1], encoding='utf-8'))
focus = sys.argv[2:]
frames = [f['name'] for f in data['shared']['frames']]

def short(n):
    n = re.sub(r'\(.*', '', n)
    n = n.replace('VoxelEngine!VoxelEngine.', '').replace('System.Private.CoreLib!', '')
    return n[:110]

IDLE = re.compile(r'WaitOne|WaitHandle|Monitor\.Wait|SpinWait|Thread\.Sleep|ManualResetEventSlim\.Wait|SemaphoreSlim\.Wait|LowLevelLifoSemaphore|PortableThreadPool.*WaitForWork|BlockingCollection|Thread\.Join|LowLevelMonitor')

groups = defaultdict(lambda: {'incl': defaultdict(float), 'excl': defaultdict(float), 'total': 0.0, 'busy': 0.0,
                              'focus': {f: defaultdict(float) for f in focus}, 'threads': 0})

for prof in data['profiles']:
    name = prof['name']
    evs = prof['events']
    # classify thread by its stacks
    stack = []; last = None; acc = []
    seen = set(frames[e['frame']] for e in evs[:200000])
    sig = lambda k: any(k in x for x in seen)
    g = ('main' if sig('Program.OnRender') or sig('Program.OnUpdate') else
         'chunkGen' if sig('ChunkGenerationWorker.WorkerLoop') else
         'lodGen' if sig('LodWorkerPool.WorkerLoop') else
         'meshPool' if sig('RunMeshWork') else
         'gc' if sig('gc_heap') or sig('GCHeap') else name)
    G = groups[g]; G['threads'] += 1
    for e in evs:
        t = e['at']
        if last is not None and stack and t > last:
            dt = t - last
            G['total'] += dt
            names = [frames[i] for i in stack]
            if not any(IDLE.search(n) for n in names):
                G['busy'] += dt
                top = short(names[-1])
                if top in ('CPU_TIME', 'UNMANAGED_CODE_TIME') and len(names) > 1:
                    top = short(names[-2]) + (' [native]' if top == 'UNMANAGED_CODE_TIME' else '')
                G['excl'][top] += dt
                for n in set(short(x) for x in names): G['incl'][n] += dt
                for f in focus:
                    for k, n in enumerate(names):
                        if f in n:
                            if k + 1 < len(names): G['focus'][f][short(names[k + 1])] += dt
                            else: G['focus'][f]['<self>'] += dt
                            break
        last = t
        if e['type'] == 'O': stack.append(e['frame'])
        else:
            if stack: stack.pop()

unit = data['profiles'][0].get('unit', 'milliseconds')
for g, G in sorted(groups.items(), key=lambda kv: -kv[1]['busy']):
    if G['busy'] < 200: continue
    print(f"\n######## {g} ({G['threads']} threads) busy {G['busy']/1000:.1f}s of {G['total']/1000:.1f}s sampled ({unit})")
    print('-- top exclusive:')
    for n, v in sorted(G['excl'].items(), key=lambda kv: -kv[1])[:25]:
        print(f"  {v/G['busy']*100:5.1f}%  {n}")
    print('-- top inclusive (VoxelEngine/Silk/GC only):')
    shown = 0
    for n, v in sorted(G['incl'].items(), key=lambda kv: -kv[1]):
        if not re.search(r'^(?!System)|GC|Silk', n) : continue
        print(f"  {v/G['busy']*100:5.1f}%  {n}"); shown += 1
        if shown >= 45: break
    for f in focus:
        d = G['focus'][f]
        if not d: continue
        tot = sum(d.values())
        print(f'-- children of *{f}* ({tot/G["busy"]*100:.1f}% of busy):')
        for n, v in sorted(d.items(), key=lambda kv: -kv[1])[:15]:
            print(f"  {v/tot*100:5.1f}%  {n}")

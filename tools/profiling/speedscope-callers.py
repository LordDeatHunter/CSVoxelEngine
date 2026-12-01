"""usage: parents.py speedscope.json group-signature target-substring [depth]
Attributes time where target is on the stack to the nearest VoxelEngine ancestor chain (depth frames)."""
import json, sys, re
from collections import defaultdict
d = json.load(open(sys.argv[1], encoding='utf-8')); sigk, target = sys.argv[2], sys.argv[3]; depth = int(sys.argv[4]) if len(sys.argv) > 4 else 2
fr = [f['name'] for f in d['shared']['frames']]
sh = lambda n: re.sub(r'\(.*', '', n).replace('VoxelEngine!VoxelEngine.', '')[:90]
acc = defaultdict(float); tot = 0
for p in d['profiles']:
    evs = p['events']
    if not any(sigk in fr[e['frame']] for e in evs[:200000]): continue
    st = []; last = None
    for e in evs:
        t = e['at']
        if last is not None and st and t > last:
            names = [fr[i] for i in st]
            idx = next((k for k, n in enumerate(names) if target in n), None)
            if idx is not None:
                anc = [sh(n) for n in names[:idx] if n.startswith('VoxelEngine!')][-depth:]
                acc[' > '.join(anc)] += t - last; tot += t - last
        last = t
        if e['type'] == 'O': st.append(e['frame'])
        elif st: st.pop()
print(f'{target} under {sigk}: {tot/1000:.1f}s')
for k, v in sorted(acc.items(), key=lambda kv: -kv[1])[:12]: print(f'  {v/tot*100:5.1f}%  {k}')

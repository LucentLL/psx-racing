# endjudge.py <trace.csv> <finish m> : CHECK: past the finish the road stays open: where the finishers stand, and how long any traffic or racer stands within 250 m of it
import sys,csv,collections
fin=float(sys.argv[2]); C=collections.defaultdict(list)
for r in csv.DictReader(open(sys.argv[1])):
    s=float(r['s'])
    if s>fin-400: C[r['car']].append((float(r['t']),s,float(r['lat']),float(r['kmh'])))
# the test itself must have worked: traffic must have come past the finish line
past={c for c,l in C.items() if 'TRAFFIC with' in c and any(x[1]>fin for x in l)}; print('traffic that came past the finish: %d cars%s'%(len(past),'' if len(past)>4 else '   <- THE TEST ITSELF FAILED, nothing proven'))
T1=max(l[-1][0] for l in C.values()); worst=0
for c,l in sorted(C.items(),key=lambda q:q[1][0][0]):
    st=None; best=(0,0,0,0); go=[]
    for t,s,a,k in l+[(l[-1][0],0,0,99)]:
        if k<3: st=st or (t,s,a)
        elif st: 
            if t-st[0]>best[0]: best=(t-st[0],st[0],st[1],st[2])
            st=None
    if 'TRAFFIC' in c: worst=max(worst,best[0])
    if best[0]>4 or 'TRAFFIC' not in c: print('%-46s %4.0f to %4.0f s, last at %5.0f m %+.1f across; longest stand %3.0f s from %3.0f s at %5.0f m %+.1f'%(c[:46],l[0][0],l[-1][0],l[-1][1],l[-1][2],*best))
print('%s traffic stands %.0f s at the most past the finish'%('FAIL' if worst>20 else 'ok  ',worst))

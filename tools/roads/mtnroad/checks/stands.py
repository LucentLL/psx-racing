# stands.py <trace.csv> [seconds] : every traffic car that stands longer than this: place, time, and what stands or drives ahead of it on its side within 40 m
import sys,csv,collections
R=[(float(r['t']),r['car'],float(r['s']),float(r['lat']),float(r['kmh'])) for r in csv.DictReader(open(sys.argv[1]))]; lim=float(sys.argv[2]) if len(sys.argv)>2 else 10; C=collections.defaultdict(list); B=collections.defaultdict(list)
for x in R: C[x[1]].append(x); B[int(x[0])].append(x)
out=[]
for c,l in C.items():
    if 'TRAFFIC' not in c: continue
    st=None
    for x in l+[(9e9,c,0,0,99)]:
        if x[4]<3 and (st is None or x[0]-last<3): st=st or x; last=x[0]
        else:
            if st and last-st[0]>lim:
                d=1 if 'with' in c else -1; n={}
                for y in B[int(st[0])+3]:
                    g=(y[2]-st[2])*d
                    if y[1]!=c and 1<g<40 and abs(y[3]-st[3])<2.6: n[y[1]]=(round(g),round(y[3],1),round(y[4]))
                out.append((st[0],last-st[0],c,st[2],st[3],sorted(n.items(),key=lambda q:q[1][0])[:2]))
            st=None
            if x[4]<3 and x[0]<9e8: st=x; last=x[0]
for o in sorted(out): print('%5.0f s for %4.0f s %-44s at %5.0f m %+.1f ahead: %s'%(o[0],o[1],o[2][:44],o[3],o[4],o[5]))

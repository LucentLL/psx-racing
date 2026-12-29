# racejudge.py <wide.json> <trace.csv> [name=from-to ...] : who left the pavement, where; does traffic stay in its lane (a check that runs by itself for every laid road)
import sys,json,numpy as np,collections
J=json.load(open(sys.argv[1])); print({k:(len(v) if hasattr(v,'__len__') else v) for k,v in J.items() if k in ('from','to','wl','wr','lf','lb')})
i0=J['from']; wl,wr=np.array(J['wl'],float),np.array(J['wr'],float); S=4.*(J['i0']+np.arange(len(wl))) if 'i0' in J and not hasattr(J['i0'],'__len__') else 4.*(i0+np.arange(len(wl)))
print('road data %.0f to %.0f m, left edge %.1f..%.1f right %.1f..%.1f'%(S[0],S[-1],wl.min(),wl.max(),wr.min(),wr.max()))
Z=[(a.split('=')[0],*map(float,a.split('=')[1].split('-'))) for a in sys.argv[3:]]; cars=collections.defaultdict(list); tra=collections.defaultdict(list)
for l in open(sys.argv[2],encoding='utf-8'):
    f=l.strip().split(',')
    if len(f)<7: continue
    try: r=(float(f[0]),float(f[2]),float(f[3]),float(f[4]),float(f[5]),float(f[6]))
    except ValueError: continue
    (tra if f[1].startswith('TRAFFIC') else cars)[f[1]].append(r)
def edge(s): return np.interp(s,S,wl),np.interp(s,S,wr)
def runs(a,on,gap=1.5):
    out=[]
    for r in a[on]:
        if out and r[0]-out[-1][-1][0]<gap: out[-1].append(r)
        else: out.append([r])
    return out
print('\nCARS: metres of the car centre past the pavement edge (0.8 m = half a car, all wheels off); stands = under 5 mph for more than 3 s')
for n,v in sorted(cars.items()):
    a=np.array(v); a=a[(a[:,1]>=S[0])&(a[:,1]<=S[-1])]
    if not len(a): print(' ',n,'never on the piece'); continue
    L,R=edge(a[:,1]); L,R=np.abs(L),np.abs(R); over=np.maximum(a[:,2]-R,-a[:,2]-L)
    bad=runs(a,over>-.5); st=[r for r in runs(a,a[:,3]<8) if r[-1][0]-r[0][0]>3]
    print(f'  {n:28s} {len(a)} looks, {a[:,3].min()/1.609:.0f} to {a[:,3].max()/1.609:.0f} mph, nearest to the edge {-over.max():.1f} m at {a[over.argmax(),1]:.0f} m; wheels past the edge {len(bad)} times'+''.join(f'; {r[0][1]:.0f}-{r[-1][1]:.0f} m {r[-1][0]-r[0][0]:.1f} s' for r in bad[:6])+(f'; STANDS '+', '.join(f'{r[0][1]:.0f} m {r[-1][0]-r[0][0]:.0f} s' for r in st[:4]) if st else ''))
    for z,z0,z1 in Z:
        q=(a[:,1]>=z0)&(a[:,1]<=z1)
        if q.any(): print(f'      {z:14s} across {a[q,2].min():+.1f} to {a[q,2].max():+.1f} m, least room {-over[q].max():.1f} m, slowest {a[q,3].min()/1.609:.0f} mph')
print('\nTRAFFIC: off = metres off its own lane')
for d in ('with','against'):
    v=[np.array(x) for k,x in tra.items() if k.split()[1]==d]
    if not v: print('  none',d); continue
    a=np.concatenate(v); a=a[(a[:,1]>=S[0])&(a[:,1]<=S[-1])]; a=a[a[:,4]>0]
    if not len(a): print('  none',d,'on the piece'); continue
    print(f'  {d:8s} {len(v)} cars, {len(a)} looks: across {np.percentile(a[:,2],1):+.1f} to {np.percentile(a[:,2],99):+.1f} m, off its lane 95 % within {np.percentile(abs(a[:,5]),95):.2f} m, most {abs(a[:,5]).max():.2f}; past the edge {int(((a[:,2]>np.abs(edge(a[:,1])[1])-.6)|(-a[:,2]>np.abs(edge(a[:,1])[0])-.6)).sum())} looks')
    for z,z0,z1 in Z:
        q=(a[:,1]>=z0)&(a[:,1]<=z1)
        if q.any(): print(f'      {z:14s} across {np.median(a[q,2]):+.1f} m in the middle, {a[q,2].min():+.1f} to {a[q,2].max():+.1f}, {int(q.sum())} looks')

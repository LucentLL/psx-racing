import json,csv,math,sys; sys.argv=['x']; sys.path.insert(0,'.'); from street import *
P='C:/Users/mcgee/PSXWork/lanes145/paint/b1/zones.json'; Z=json.load(open(P)); D={r[0]:(float(r[2]),float(r[3]),list(map(int,r[4].split())),list(map(int,r[7].split()))) for r in list(csv.reader(open('C:/Users/mcgee/PSXWork/batch1/LIST2.tsv'),delimiter='\t'))[1:]}
c=City('D:/Claude Code/scratch_1224/batch1/root12/Assets/PSXRacing/Resources/charlotte_city.bytes'); adj={}
for i,e in enumerate(c.E): adj.setdefault(e['a'],[]).append(i); adj.setdefault(e['b'],[]).append(i)
nm=lambda i:c.E[i].get('name') or ''
def walk(n,i,far=130):
    Q=None; ids=[]
    while True:
        e=c.E[i]; p=c.P[i] if e['a']==n else c.P[i][::-1]; Q=p if Q is None else np.r_[Q,p[1:]]; ids.append(i); n=e['b'] if e['a']==n else e['a']
        if cum(Q)[-1]>far: break
        t=p[-1]-p[-2]; t=t/np.hypot(*t); best=None
        for j in adj[n]:
            if j==i: continue
            f=c.E[j]; q=c.P[j] if f['a']==n else c.P[j][::-1]; u=q[1]-q[0]; u=u/np.hypot(*u); s=u@t+(.3 if nm(j)==nm(i) else 0)
            if best is None or s>best[0]: best=(s,j)
        if best is None or best[0]<.8: break
        i=best[1]
    return Q,ids
if 'City' in globals():
  for k,(x,z,ns,ps) in D.items():
    O=np.array([x,z]); arms=[(n,i) for n in ns for i in ps if n in (c.E[i]['a'],c.E[i]['b']) and not (c.E[i]['a'] in ns and c.E[i]['b'] in ns)]
    T=[(n,i) for n,i in arms if 'Tryon' in nm(i)]; W=[]
    for n,i in T: Q,ids=walk(n,i); W.append((Q,ids))
    north=max(W,key=lambda w:at(w[0],[min(40,cum(w[0])[-1])])[0].sum()); south=[w for w in W if w is not north][0]
    a=at(south[0],[40])[0]; b=at(north[0],[40])[0]; h=math.degrees(math.atan2(*(b-a)[::-1])); d=(b-a)/np.hypot(*(b-a)); n_=np.array([-d[1],d[0]]); o=O-n_*0
    bend=lambda Q:max(abs(((at(Q,np.arange(0,min(100,cum(Q)[-1]),5))-O)@n_)))
    print(k,'main heading %.1f'%h,'south',south[1],'bends %.1f'%bend(south[0]),'north',north[1],'bends %.1f'%bend(north[0]))
    Z[k]={'file':k,'at':[x,z],'heading':round(h,2),'road':[[[-100,-9.5,9.5],[100,-9.5,9.5]]]}
    for n,i in arms:
        if 'Tryon' in nm(i): continue
        Q,ids=walk(n,i); L=cum(Q)[-1]; a=at(Q,[8])[0]; b=at(Q,[min(L,92)])[0]; hh=math.degrees(math.atan2(*(b-a)[::-1])); dd=(b-a)/np.hypot(*(b-a)); oo=a-dd*8; nn=np.array([-dd[1],dd[0]]); v=[(p-oo)@nn for p in at(Q,np.arange(0,min(L,95),5))]
        kk=k+('w' if (b-O)@n_>0 else 'e'); kk=kk if kk not in Z or Z[kk].get('mk')!=2 else kk+'2'
        Z[kk]={'file':k,'at':[round(float(oo[0]),2),round(float(oo[1]),2)],'heading':round(hh,2),'road':[[[8,-8,8],[95,-8,8]]],'mk':2}; print('  ',kk,nm(i),ids,'heading %.1f'%hh,'length %.0f'%L,'bends %.1f'%max(map(abs,v)))
for q in Z.values(): q.pop('mk',None)
json.dump(Z,open(P,'w'),indent=1)

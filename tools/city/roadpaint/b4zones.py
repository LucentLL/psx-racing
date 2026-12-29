# b3zones.py [write] : frames of the fourth ten (LIST4.tsv) for zones.json: the main street through the place, the side streets w (left of it) and e. Old frames stay; without "write" it only prints.
import json,csv,math,sys; GO='write' in sys.argv; sys.argv=['x']; sys.path.insert(0,'.'); from street import *
P='C:/Users/mcgee/PSXWork/lanes145/paint/b1/zones.json'; Z=json.load(open(P)); old=set(Z)
MAIN=dict(B7='Brevard',B8='Brevard',B9='Brevard',C9='College',D4='4th',MD='4th',PK='Tryon',SL='South Boulevard',SO='South Boulevard',RS='South Boulevard')
D={r[0]:(float(r[2]),float(r[3]),list(map(int,r[4].split()))) for r in list(csv.reader(open('C:/Users/mcgee/PSXWork/batch1/LIST4.tsv'),delimiter='\t'))[1:] if r}
c=City('D:/Claude Code/scratch_1224/batch1/root20/Assets/PSXRacing/Resources/charlotte_city.bytes'); adj={}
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
for k,(x,z,ns) in D.items():
    O=np.array([x,z]); arms=[]
    for n in ns:
        for i in adj[n]:
            if c.E[i]['a'] in ns and c.E[i]['b'] in ns: print('  ',k,'inside',i,nm(i),'%.0f m'%cum(c.P[i])[-1]); continue
            Q,ids=walk(n,i); g=at(Q,[min(40,cum(Q)[-1])])[0]-Q[0]; arms.append((n,i,Q,ids,g/np.hypot(*g)))
    M=[a for a in arms if MAIN[k] in nm(a[1])]; g=sum((a[4] if a[4].sum()>0 else -a[4]) for a in M); h=math.degrees(math.atan2(g[1],g[0])); d=g/np.hypot(*g); n_=np.array([-d[1],d[0]])
    off=[float((at(a[2],[min(40,cum(a[2])[-1])])[0]-O)@n_) for a in M]; W=max(9.5,max(map(abs,off))+7.5)
    print(k,'main',MAIN[k],'heading %.1f'%h,[(a[3],'%.1f'%f,'one way' if c.E[a[1]]['oneway'] else '') for a,f in zip(M,off)])
    Z[k]={'file':k,'at':[x,z],'heading':round(h,2),'road':[[[-100,-round(W,1),round(W,1)],[100,-round(W,1),round(W,1)]]]}
    for n,i,Q,ids,_ in arms:
        if MAIN[k] in nm(i): continue
        L=cum(Q)[-1]; a=at(Q,[min(8,L/3)])[0]; b=at(Q,[min(L,92)])[0]; hh=math.degrees(math.atan2(*(b-a)[::-1])); dd=(b-a)/np.hypot(*(b-a)); oo=a-dd*8; nn=np.array([-dd[1],dd[0]]); v=[float((p-oo)@nn) for p in at(Q,np.arange(0,min(L,95),5))]
        kk=k+('s' if not nm(i) else 'w' if (b-O)@n_>0 else 'e')
        while kk in Z and kk not in old: kk+='2'
        Z[kk]={'file':k,'at':[round(float(oo[0]),2),round(float(oo[1]),2)],'heading':round(hh,2),'road':[[[8,-9,9],[95,-9,9]]]}; print('  ',kk,nm(i),ids,'heading %.1f'%hh,'length %.0f'%L,'bends %.1f'%max(map(abs,v)),'one way' if c.E[i]['oneway'] else '')
print('new',len(set(Z)-old),'changed old',[k for k in D if k in old]); 
if GO: json.dump(Z,open(P,'w'),indent=1); print('written')

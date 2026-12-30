# lanetrk.py WAYS TRACEDIR ZONE.. : every lane the game's cars use inside a zone against the lanes read off the photo (tracks.txt): lanes over 1.3 ft beside a traced one, two lanes on one track, tracks no car uses
import sys,os; W,D,*ZN=sys.argv[1:]; os.environ['PAINT_ZONES']=D; sys.argv=['x']; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import numpy as np,json,paintzones as Z,isl
z=json.load(open(D+'/zones.json')); T=[]
for l in open(D+'/tracks.txt'):
    if l[0]=='#' or ':' not in l: continue
    h,q=l.split(':',1); T.append((h.strip(),np.array([list(map(float,w.split(','))) for w in q.split('#')[0].split()])))
WY=[(k,P if k[1]>0 else P[::-1]) for t,k,ln,P in isl.ways(W) if t=='L']; nb=0   # the file has every lane in the piece's own direction, end -1 drives against it
for n in ZN:
    O,d,nn=Z.frame(n); road=z[n]['road']; road=road if isinstance(road[0][0],list) else [road]; tr=[(h,q if q[0,0]<q[-1,0] else q[::-1],np.sign(q[-1,0]-q[0,0])) for h,q in T if h.split()[0]==n]; use={h:set() for h,_,_ in tr}; out=[]
    for k,P in WY:
        uv=np.c_[(P-O)@d,(P-O)@nn]; ins=np.zeros(len(uv),bool)
        for r in road: r=np.array(r); ins|=(uv[:,0]>=r[0,0]+1)&(uv[:,0]<=r[-1,0]-1)&(uv[:,1]>np.interp(uv[:,0],r[:,0],r[:,1]))&(uv[:,1]<np.interp(uv[:,0],r[:,0],r[:,2]))
        if ins.sum()<6: continue
        q=uv[ins]; s=np.sign(q[-1,0]-q[0,0]); 
        if np.ptp(q[:,0])<.7*np.hypot(*np.diff(q,axis=0).T).sum(): continue   # a street that crosses
        best=None
        for h,t,st in tr:
            m=(q[:,0]>=t[0,0])&(q[:,0]<=t[-1,0])
            if st!=s or m.sum()<5: continue
            e=q[m,1]-np.interp(q[m,0],*t.T); c=(float(np.percentile(abs(e),90)),h,float(np.median(e)),float(q[m,0][abs(e).argmax()]),float(abs(e).max()))
            best=min(best,c) if best else c
        if not best: out.append('   piece %d end %d lane %d: no traced lane in its direction, u %.0f..%.0f v %.1f'%(*k,q[:,0].min(),q[:,0].max(),np.median(q[:,1]))); continue
        use[best[1]].add(k)
        if best[0]>.4: out.append('   piece %d end %d lane %d: %.1f m beside %s (90 %% of the way under %.1f, worst %.1f at u %.0f)'%(*k,best[2],best[1],best[0],best[4],best[3]))
    for h,ks in use.items():
        q=[t for g,t,_ in tr if g==h][0]
        if not ks and np.ptp(q[:,0])>12: out.append('   no car uses %s (u %.0f..%.0f, v %.1f)'%(h,q[0,0],q[-1,0],q[len(q)//2,1]))
        for a in ks:
            for b in ks:
                if a<b and a[:2]==b[:2]: out.append('   two lanes of piece %d on %s'%(a[0],h))
    nb+=len(out); print(n,'lanes',sum(map(len,use.values())),'tracks',len(tr),'faults',len(out)); print('\n'.join(out)) if out else None
print('faults',nb)

# racechk.py DUMPDIR PLAN_WITH_CURBS ISLANDPLAN [OUT.tsv] : the rivals' wheels against the traced curbs and islands, all races, all places (AIRoadDump with PSX_PATH_DUMP_OWN=1)
import sys,glob,os,json,numpy as np
sys.path.insert(0,'D:/Claude Code/wt/lanes1224/tools/city/roadpaint'); import plan_curbs as P
D,PL,IS=sys.argv[1:4]; Z,end,_=P.paint(PL); r=P.R(open(PL,'rb').read()); r.p=end; C=[]
for _ in range(r.u('i')): q=np.array([r.u('ff') for _ in range(r.u('i'))]); C+=list(zip(q,q[1:]))
if os.environ.get('CP'):   # the parking strips' edges end the road too
    import struct; b=open(os.environ['CP'],'rb').read(); p=12
    for _ in range(struct.unpack_from('<i',b,8)[0]): n0,n=struct.unpack_from('<ii',b,p); p+=8; q=np.frombuffer(b,'<f4',2*n,p).reshape(-1,2).astype(float); p+=8*n; C+=list(zip(q[:n0-1],q[1:n0]))+[(q[n0-1],q[n0]),(q[-1],q[0])]
A=np.array([c[0] for c in C]); B=np.array([c[1] for c in C])
box=[]
for q in Z:
    lo,hi=q.min(0),q.max(0)
    for b in box:
        if (lo<b[1]+20).all() and (hi>b[0]-20).all(): b[0]=np.minimum(b[0],lo); b[1]=np.maximum(b[1],hi); break
    else: box.append([lo,hi])
print(len(box),'places',len(C),'curb pieces'); RW=json.load(open('racewidth.json')) if os.path.exists('racewidth.json') else {}
def cross(p,q):
    d=q-p; e=B-A; den=d[0]*e[:,1]-d[1]*e[:,0]; den=np.where(abs(den)<1e-12,1e-12,den); w=A-p; t=(w[:,0]*e[:,1]-w[:,1]*e[:,0])/den; s=(w[:,0]*d[1]-w[:,1]*d[0])/den
    return ((t>=0)&(t<1)&(s>=0)&(s<=1))
def dist(p):
    e=B-A; t=np.clip(((p-A)*e).sum(1)/np.maximum((e*e).sum(1),1e-9),0,1); return np.hypot(*(p-A-e*t[:,None]).T).min()
# a straight piece right across a race line (over 6 m, more than 60 degrees to it) is a street mouth of the outline, not a curb
drop=set()
for f in glob.glob(D+'/*.csv'):
    X=np.array([[float(l.split(',')[0]),float(l.split(',')[2])] for l in open(f) if l[0]!='#'])
    for p,q in zip(X,X[1:]):
        if not any(((p>lo-40)&(p<hi+40)).all() for lo,hi in box): continue
        for i in np.nonzero(cross(p,q))[0]:
            e=B[i]-A[i]; L=np.hypot(*e); c=abs(e@(q-p))/L/max(1e-9,np.hypot(*(q-p)))
            if L>6 and c<.5: drop.add(int(i))
for i in sorted(drop): print('street mouth, not a curb: %.1f,%.1f to %.1f,%.1f'%(*A[i],*B[i]))
k=np.array([i not in drop for i in range(len(A))]); A,B=A[k],B[k]
out=[]; per={}; wh={}
for f in sorted(glob.glob(D+'/*.csv')):
    nm=os.path.basename(f)[:-4]; L=[l.rstrip('\n').split(',') for l in open(f) if l[0]!='#']; X=np.array([[float(l[0]),float(l[2])] for l in L]); T=np.gradient(X,axis=0); T/=np.maximum(np.hypot(*T.T),1e-9)[:,None]; R=np.c_[T[:,1],-T[:,0]]
    routed=len(L[0])>7 and L[0][7]!=''; hr=np.array([float(l[4]) for l in L]); hl=np.array([float(l[5]) for l in L])
    # a road built from the city's streets (leg_*) must carry the rivals' own line, a fixed route (line_*) must have its width in racewidth.json: the game places its cars by that width (TrafficSystem.RaceLanesCentre)
    if len(L[0])<9: sys.exit('RIVALS\' OWN LINES MISSING in '+nm+': dump made without PSX_PATH_DUMP_OWN=1; nothing checked')
    if not routed and not (nm.startswith('line_') and nm[5:] in RW): sys.exit('NO RIVALS\' LINE AND NO ROUTE WIDTH for '+nm+'; nothing checked')
    if routed:
        own=np.array([float(l[6]) for l in L]); one=np.array([l[7]=='1' for l in L]); jn=np.array([l[8]=='1' for l in L])
        W={k:np.where(one,np.where(jn,0,np.clip(k,-hl+1.6,hr-1.6)),own+np.where(jn,0,np.clip(k*.3,-.5,.5))) for k in(-3.,0.,3.)}
    else:
        rw,ow=RW[nm[5:]]; per2=max(1,int((rw-.8)//7.32)); c=0 if ow else per2*min(3.66,rw/(2*per2))/2; W={k:np.full(len(X),k*.6 if ow else c+np.clip(k*.3,-.5,.5)) for k in(-3.,0.,3.)}
    for bi,(lo,hi) in enumerate(box):
        m=((X>lo)&(X<hi)).all(1)
        if not m.any(): continue
        key=(bi,nm); worst=9
        for k,w in W.items():
            for sd in(-.85,.85):
                Q=X+R*(w+sd)[:,None]
                for i in np.nonzero(m)[0]:
                    if i+1>=len(Q): continue
                    if cross(Q[i],Q[i+1]).any(): out.append((bi,nm,k,sd,round(float(Q[i][0]),1),round(float(Q[i][1]),1),i))
                    e=dist(Q[i])
                    if e<worst: worst=e; wh[key]=(k,sd,Q[i].round(1).tolist(),'lane %.2f own %s R%.2f L%.2f'%(w[i],L[i][6] if routed else '-',hr[i],hl[i]))
        per[key]=worst
for bi,(lo,hi) in enumerate(box):
    a=[v for (b,n),v in per.items() if b==bi]; bad=[o for o in out if o[0]==bi]; print('place',bi,((lo+hi)/2).round().tolist(),'lines',len(a),'over a curb',len(set((o[1]) for o in bad)),'nearest wheel %.2f m'%(min(a) if a else 9))
    for (b,m),v in sorted(per.items(),key=lambda q:q[1])[:int(os.environ.get('NEAR','0'))*(1 if a else 0)]:
        if b==bi: print('   ',m,'%.2f m'%v,wh[(b,m)])
    seen=set()
    for o in bad:
        if any(q[0]==o[1] and abs(q[1]-o[4])+abs(q[2]-o[5])<25 for q in seen): continue   # every place of a race, not only its first one
        seen.add((o[1],o[4],o[5])); print('   ',o[1],'spot %+.0f'%o[2],o[4:6])
if len(sys.argv)>4: open(sys.argv[4],'w').write('\n'.join('\t'.join(map(str,o)) for o in out))

# uc/rampedge.py TILES LIST DATA OUT.tsv : pavement edge of every ramp piece in the tiles, every 5 m: baked (road or curb from the tile files) against the county's survey (roadway) and the ramp width file. Feet; side L/R of the piece's direction.
# FW=1: the freeway pieces of charlotte_fwyplace.bytes instead of the ramps. A row whose side is open for more than 40 ft on either (gore, crossing) is left out. Prints the stretches of 30 ft or more where the two differ by over 3 ft.
import sys,os,struct,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\pysite",r'D:\Claude Code\wt\ground\tools\city']
import tri,streetfile as F,shapely,county_pavement as cp; from walkbank import ras,S,R; from shapely.ops import unary_union
D,LI,K,O=sys.argv[1:5]; L={tuple(map(int,l.split(','))) for l in open(LI) if ',' in l}; k=F.Kit(K); G=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg')
b=open(K+'/Assets/PSXRacing/Resources/'+('charlotte_fwyplace' if os.environ.get('FW') else 'charlotte_rampwidth')+'.bytes','rb').read(); n=struct.unpack_from('<Iii',b,0)[2]; at=12; W={}
for _ in range(n): e,w,c=struct.unpack_from('<iBH',b,at); at+=7; W.setdefault((e,w),[]).append(np.frombuffer(b,'<f4',2*c,at).reshape(-1,2)); at+=8*c
Z={}
def tile(i,j):
    if (i,j) not in Z:
        f=D+'/t%d_%d.bin'%(i,j)
        if not os.path.exists(f): Z[i,j]=None
        else:
            M=dict(zip(tri.NM,tri.meshes(f))); m=np.zeros((S,S),bool)
            for q in ('roads','kerbs'):
                if M.get(q) is not None: m|=ras(M[q][0],i*256.,j*256.)>-1e8
            Z[i,j]=m
    return Z[i,j]
def baked(P):
    o=np.zeros(len(P),bool); t=np.floor(P/256).astype(int)
    for i,j in {tuple(q) for q in t}:
        m=tile(i,j); w=(t==(i,j)).all(1)
        if m is None: return None
        q=((P[w]-[i*256.,j*256.])*R).astype(int).clip(0,S-1); o[w]=m[q[:,1],q[:,0]]
    return o
def reach(h,U):  # last place from the middle outward that is still road
    z=np.where(~h)[0]; return U[z[0]] if len(z) else 99.
U=np.arange(0,18 if os.environ.get('FW') else 15,.25); LIM=17 if os.environ.get('FW') else 12; out=[]; PC=sorted({e for e,_ in W})
for e in PC:
    q=np.asarray(k.P[e],float)
    if not any(tuple(t) in L for t in np.floor(q/256).astype(int)): continue
    s=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]; T=np.arange(2.5,s[-1],5.); g=lambda v:np.c_[np.interp(v,s,q[:,0]),np.interp(v,s,q[:,1])]
    P=g(T); t=g(T+1)-g(T-1); t/=np.hypot(*t.T)[:,None]; nl=np.c_[-t[:,1],t[:,0]]
    sv=unary_union([x for y,_,x in G.query(*(q.min(0)-20),*(q.max(0)+20)) if y!='Sidewalk']); shapely.prepare(sv)
    for a,p,m in zip(T,P,nl):
        c=np.interp(a,W[e,2][0][:,0],W[e,2][0][:,1]) if (e,2) in W and W[e,2][0][0,0]<=a<=W[e,2][0][-1,0] else 0.
        r=[e,a,p[0],p[1]]
        for sd,sg in ((0,1),(1,-1)):
            V=p+m*(c+sg*U[:,None]); bk=baked(V); 
            if bk is None: r+=[np.nan]*3; continue
            w=[np.interp(a,x[:,0],x[:,1]) for x in W.get((e,sd),[]) if x[0,0]<=a<=x[-1,0]]
            r+=[reach(bk,U)+sg*c,reach(shapely.contains_xy(sv,V),U)+sg*c,w[0] if w else np.nan]
        out.append(r)
A=np.array(out); ft=3.28084; open(O,'w').write('piece\ts\tx\tz\tbaked_L\tsurvey_L\tfile_L\tbaked_R\tsurvey_R\tfile_R\n'+''.join('%d\t%.0f\t%.0f\t%.0f\t'%tuple(r[:4])+'\t'.join('%.1f'%(v*ft) for v in r[4:])+'\n' for r in out)); tot=bad=0
for i,sd in ((4,'left'),(7,'right')):
    ok=(A[:,i]>.5)&(A[:,i+1]>.5)&(A[:,i]<LIM)&(A[:,i+1]<LIM); d=np.where(ok,(A[:,i]-A[:,i+1])*ft,0); tot+=ok.sum(); bad+=(np.abs(d)>3).sum(); j=0
    while j<len(A):
        if abs(d[j])>3:
            h=j
            while h+1<len(A) and A[h+1,0]==A[j,0] and abs(d[h+1])>3 and d[h+1]*d[j]>0: h+=1
            if h-j>=1: print('%d %s s %.0f-%.0f: baked is %.1f ft (at most %.1f) %s than the survey, at (%.0f,%.0f), width file %s'%(A[j,0],sd,A[j,1],A[h,1],abs(np.median(d[j:h+1])),np.abs(d[j:h+1]).max(),'wider' if d[j]>0 else 'narrower',A[(j+h)//2,2],A[(j+h)//2,3],'silent' if np.isnan(A[j:h+1,i+2]).all() else 'speaks'))
            j=h
        j+=1
print('%d of %d edges compared are over 3 ft off (%.0f %%)'%(bad,tot,100*bad/max(tot,1)))

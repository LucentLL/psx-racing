# count_painted.py <folder of the road dump rd<tx>_<tz>.f32> <trace files...> : painted shapes that stand in the finished road mesh, against the traced ones, per place and kind.
# The dump: CityPatchPics with P7P_ROADDUMP=1. Paint that an island covers still counts as built here: see under_islands.py. A painted shape = mesh triangles that lie wholly inside it cover it; an unpainted one has none.
import sys,glob,os,numpy as np,collections
import plan_bytes as B, paintplan as pp, paintzones as Z
D=sys.argv[1]; T=[]; tiles=set()
for f in glob.glob(D+'/rd*.f32'):
    k=os.path.basename(f)[2:-4].rsplit('_',1); tiles.add((int(k[0]),int(k[1]))); T.append(np.fromfile(f,'<f4').reshape(-1,3,3)[:,:,[0,2]].astype(float))
T=np.concatenate(T); lo=T.min(1); hi=T.max(1); mid=T.mean(1); e1=T[:,1]-T[:,0]; e2=T[:,2]-T[:,0]; ar=abs(e1[:,0]*e2[:,1]-e1[:,1]*e2[:,0])/2
N=dict(WB='broken lane line',WD='dotted line',W1='white line',W2='double white',WW='wide white',Y1='yellow line',Y2='double yellow',YB='broken yellow',SB='stop bar',CW='crosswalk',YT='yield teeth')
tot=collections.OrderedDict(); miss=[]; out=0; far=0; rim=[]; SH=[]
def inside(q,P,tol):   # P (...,2) inside the convex polygon q
    e=np.roll(q,-1,0)-q; l=np.hypot(*e.T); l[l<1e-6]=1e9
    return np.all([(e[j,0]*(P[...,1]-q[j,1])-e[j,1]*(P[...,0]-q[j,0]))/l[j]>-tol for j in range(len(q))],0)
for fn in sys.argv[2:]:
    z=os.path.basename(fn)[:-4]; zp,_=B.areas(z)
    for it in pp.load(fn):
        it=B.to_rim(it,zp)   # led on to the rim as in the plan: a line is counted in pieces of 4 m from its first point
        for c,q,at,dr,h,v0 in B.items(it):
            q,A=B.ccw(q); got=B.union_part(q,zp)
            if got<=.02*A: far+=1; continue
            if got<.995*A: rim.append((z,it['kind'],q.mean(0).round(1).tolist(),round(got/A,2)))
            m=q.mean(0)
            if (int(m[0]//256),int(m[1]//256)) not in tiles: out+=1; continue
            g=np.flatnonzero((lo[:,0]>q[:,0].min()-.02)&(hi[:,0]<q[:,0].max()+.02)&(lo[:,1]>q[:,1].min()-.02)&(hi[:,1]<q[:,1].max()+.02))
            g=g[np.all(inside(q,T[g],.02),1)] if len(g) else g; SH.append((z,it['kind'],q,m,min(1,got/A),g))
own=np.unique(np.concatenate([x[5] for x in SH])); PT=T[own]; pl=PT.min(1); ph=PT.max(1); rng=np.random.default_rng(1)
for z,k,q,m,part,g in SH:
    t=tot.setdefault((z,k),[0,0]); t[0]+=1; tri=np.array([[q[0],q[i],q[i+1]] for i in range(1,len(q)-1)]); w=np.array([B.ccw(x)[1] for x in tri]); w=w/w.sum()
    r=rng.random((60,2)); r[r.sum(1)>1]=1-r[r.sum(1)>1]; x=tri[rng.choice(len(tri),60,p=w)]; P=x[:,0]+r[:,:1]*(x[:,1]-x[:,0])+r[:,1:]*(x[:,2]-x[:,0])
    c=np.flatnonzero((ph[:,0]>P[:,0].min())&(pl[:,0]<P[:,0].max())&(ph[:,1]>P[:,1].min())&(pl[:,1]<P[:,1].max())); hit=np.zeros(60,bool)
    for i in c: hit|=inside(B.ccw(PT[i])[0],P,.003)
    s=hit.mean()/part
    if s>.85: t[1]+=1
    else: miss.append((z,k,m.round(1).tolist(),round(float(s),2)))
for (z,k),(a,b) in tot.items(): print('%-3s %-4s %-17s traced %4d built %4d%s'%(z,k,N.get(k,''),a,b,'' if a==b else '   MISSING %d'%(a-b)))
print('traced marks outside the areas %d, cut at their rim %d'%(far,len(rim))); [print('  cut at the rim',*m) for m in rim[:20]]
print('ALL traced %d built %d, outside the tiles drawn %d'%(sum(a for a,b in tot.values()),sum(b for a,b in tot.values()),out))
for m in miss[:40]: print('  not whole',*m)

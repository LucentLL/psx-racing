# uc/oldpaint.py TILE.bin [y limit] : every strip of the road mesh that is no plain surface (slot not 92..95), its height over the plain surface right there, and its lateral places
import sys,os,numpy as np,collections,shapely; os.environ['OWEND']='4300'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat,ow
M,sl=seat.tile(sys.argv[1]); T,S=M[1][:2]; U=M[1][3]; k=np.array(sl[1])[S]; n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0])[:,1]; ok=n>2e-4; T,k,U=T[ok],k[ok],U[ok]; pl=(k>=92)&(k<96); A=T[pl]; B=T[~pl]; kb=k[~pl]; ub=U[~pl]
tr=shapely.STRtree([shapely.box(*t[:,[0,2]].min(0),*t[:,[0,2]].max(0)) for t in A]); R=collections.defaultdict(list)
for t,q,u in zip(B,kb,ub):
    c=t.mean(0); s=ow.sy(c[None,[0,2]])
    if s.ndim<2 or not np.isfinite(s).all() or not -6<s[0,1]<26: continue
    h=[]
    for i in tr.query(shapely.Point(c[0],c[2])):
        a,b,d=A[i]; D=(b[0]-a[0])*(d[2]-a[2])-(d[0]-a[0])*(b[2]-a[2]); v=((c[0]-a[0])*(d[2]-a[2])-(d[0]-a[0])*(c[2]-a[2]))/D; w=((b[0]-a[0])*(c[2]-a[2])-(c[0]-a[0])*(b[2]-a[2]))/D
        if v>=-1e-6 and w>=-1e-6 and v+w<=1.000001: h.append(a[1]+v*(b[1]-a[1])+w*(d[1]-a[1]))
    ar=np.cross(t[1]-t[0],t[2]-t[0])[1]/2; R[(int(q),round(float(u[:,0].min()),2))].append((s[0,0],s[0,1],(c[1]-max(h))*1000 if h else np.nan,ar))
for key,v in sorted(R.items()): v=np.array(v); d=v[:,2]; print('slot %d u %.2f: %d tris %.1f m2, s %.0f..%.0f, y %.1f..%.1f, over the surface %.1f / %.1f / %.1f mm, nothing under %d'%(*key,len(v),v[:,3].sum(),v[:,0].min(),v[:,0].max(),v[:,1].min(),v[:,1].max(),np.nanmin(d),np.nanmedian(d),np.nanmax(d),np.isnan(d).sum()))

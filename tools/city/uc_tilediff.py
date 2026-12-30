# uc/tilediff.py TILESA TILESB [OUT.tsv] : every place where two bakes of the same tiles differ: triangles that are in one and not in the other (to the centimeter), gathered into places 25 m apart
import sys,os,glob,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat
from scipy.cluster.hierarchy import fcluster,linkage
A,B=sys.argv[1:3]; NM={0:'top0',1:'asphalt',2:'mesh2'}; n=same=0; R=[]
def tris(p):
    M,sl=seat.tile(p); o={}
    for mi,m in enumerate(M):
        if m is None or not len(m[0]): continue
        t=np.round(m[0]*100).astype(np.int64); t=np.take_along_axis(t,np.lexsort((t[:,:,1],t[:,:,2],t[:,:,0]),axis=1)[:,:,None],1).reshape(-1,9); o[mi]={tuple(r) for r in t}
    return o
fa={os.path.basename(f) for f in glob.glob(A+'/t*_*.bin')}; fb={os.path.basename(f) for f in glob.glob(B+'/t*_*.bin')}; print(len(fa),'and',len(fb),'tiles, only in one:',sorted(fa^fb)[:5])
for f in sorted(fa&fb):
    n+=1
    if open(A+'/'+f,'rb').read()==open(B+'/'+f,'rb').read(): same+=1; continue
    a,b=tris(A+'/'+f),tris(B+'/'+f)
    for mi in set(a)|set(b):
        for w,d in((-1,a.get(mi,set())-b.get(mi,set())),(1,b.get(mi,set())-a.get(mi,set()))):
            for t in d: R.append((mi,w,(t[0]+t[3]+t[6])/300,(t[2]+t[5]+t[8])/300,f))
print(n,'tiles compared,',same,'the same byte for byte,',len(R),'triangles differ')
if R:
    X=np.array([r[2:4] for r in R]); K=np.unique(np.round(X/2).astype(int),axis=0)*2.; g=fcluster(linkage(K,'single'),25,'distance') if len(K)>1 else np.ones(1,int); from scipy.spatial import cKDTree; j=cKDTree(K).query(X)[1]; o=['x\tz\tsize_m\ttriangles\tmeshes\ttiles']
    for q in range(1,g.max()+1):
        m=g[j]==q; c=X[m]; mm=sorted({R[i][0] for i in np.flatnonzero(m)}); o.append('%.0f\t%.0f\t%.0f x %.0f\t%d\t%s\t%s'%(*c.mean(0),*np.ptp(c,axis=0),m.sum(),','.join(map(str,mm)),','.join(sorted({R[i][4] for i in np.flatnonzero(m)}))))
    print('\n'.join(o[:60])); 
    if len(sys.argv)>3: open(sys.argv[3],'w',newline='\n').write('\n'.join(o)+'\n')

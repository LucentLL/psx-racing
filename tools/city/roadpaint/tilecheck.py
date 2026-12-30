# tilecheck.py TILEDIR [ROADS_MODULE] [OUT.tsv] [CITYFILE] : the finished tiles against the profiles they were made from. Every line of a profile must lie in the tiles, and no other line may lie on its pavement.
#  MISSING  a profile line without paint for more than MISS metres (broken lines: more than their own gap)      FOREIGN  a painted line along the road, more than 0.30 m beside every line of the profile, over 1.5 m long
#  BESIDE   paint that belongs to a profile line but lies 0.15 to 0.30 m off for more than 5 m            CUTS  a line across the road at 3 to 60 degrees to it, over 1.5 m   COLOR  yellow where the profile has white, or the other way round
#  (12-30 09:55) before a stretch counts as MISSING the painted figures themselves are asked, triangle by triangle: thinned tiles hold a dot as two or three large triangles, and the reader of lines lost one or two of them here and there. Paint counts as seen where a point within 10 cm of the line lies on it.
# exit code 1 while anything is found. Crossings (r.J) are left out: there only the junction's own paint lies.
import sys,os,glob,importlib,collections; AV=sys.argv[1:]; sys.argv=['x']; C='C:/Users/mcgee/PSXWork/medians145/cs'; os.chdir('D:/Claude Code/scratch_1224/lanes'); sys.path[:0]=['.','old',C,C+'/gate']
import numpy as np
from scipy.spatial import cKDTree
src=open(C+'/gate/gate.py',encoding='utf-8').read(); i0=src.index('# ------------------------------------------------------------------ the tile file'); G={}
exec(src[:i0].split("CWF=")[0]+src[i0:src.index('\ndef ',src.index('def paint('))],G)   # only its reader
FT=.3048; MISS=2.
G2={}; i1=src.index('    T=[];M=[];S=[]\n'); exec(src[:i0].split("CWF=")[0]+src[i0:i1]+'    return raw,sl\n',G2)   # the same reader, stopped before it looks for lines: the triangles as they are
class Paint:   # is there paint at these points?  p(points, colour 0 white 1 yellow) -> yes/no
    def __init__(s,d,box):
        s.fs={}; s.d=d; s.c={}
    def tile(s,k):
        if k in s.c: return s.c[k]
        from shapely import polygons; from shapely.strtree import STRtree
        f='%s/t%d_%d.bin'%(s.d,*k); P={0:[],1:[]}
        if os.path.exists(f):
            raw,sl=G2['parse'](f)
            for m,g,t,u in raw:
                z=int(sl[1][g]) if m==1 else -1
                if z not in G2['COL'] or u is None: continue
                for c,y in G2['COL'][z]: P[y%10].append(t[(np.abs(u-c)<.0085).all(1)][:,:,[0,2]])
        s.c[k]={c:STRtree(polygons(np.concatenate(v))) for c,v in P.items() if v and sum(map(len,v))}
        return s.c[k]
    def __call__(s,p,col):
        from shapely import points,buffer
        o=np.zeros(len(p),bool); kx=np.floor(p/256).astype(int)
        for dx in(-1,0,1):
            for dz in(-1,0,1):   # a tile's paint may reach over its edge
                for k in set(map(tuple,kx+[dx,dz])):
                    m=(np.abs((p-(np.array(k)*256+128))).max(1)<128+40)&~o
                    if not m.any(): continue
                    t=s.tile(k).get(col)
                    if t is not None: i=np.flatnonzero(m); o[i[np.unique(t.query(buffer(points(p[i]),.1),predicate='intersects')[0])]]=True
        return o
def tiles(d,box):
    S=[]
    nm=lambda f:[int(v) for v in os.path.basename(f)[1:-4].split('_')]
    for f in sorted(glob.glob(d+'/t*_*.bin')):
        x,z=nm(f)
        if x*256>box[1]+300 or x*256<box[0]-560 or z*256>box[3]+300 or z*256<box[2]-560: continue   # tiles are 256 m, named by their corner
        s=G['parse'](f)[2]; k=(s[:,0]>box[0])&(s[:,0]<box[1])&(s[:,2]>box[2])&(s[:,2]<box[3]); S.append(s[k])
    return np.concatenate(S)
def check(nm,r,S,cut=None,pt=None):
    M,T,N=r.B.M,r.B.T,r.B.N; t=cKDTree(M); A,B=S[:,[0,2]],S[:,[3,5]]; O=[]; n=len(r.g); L=np.hypot(*(B-A).T); k=np.maximum(1,np.ceil(L/.5).astype(int)); id_=np.repeat(np.arange(len(S)),k); f=(np.arange(k.sum())-np.repeat(np.cumsum(k)-k,k)+.5)/np.repeat(k,k); P=A[id_]+(B-A)[id_]*f[:,None]
    d,j=t.query(P); ok=(d<25)&(j>0)&(j<n-1); P,id_,j=P[ok],id_[ok],j[ok]; y=((P-M[j])*N[j]).sum(1); dr=(B-A)[id_]/np.maximum(L[id_],1e-9)[:,None]; an=np.degrees(np.arctan2((dr*N[j]).sum(1),(dr*T[j]).sum(1))); an=(an+90)%180-90; u=r.g[j]+((P-M[j])*T[j]).sum(1)
    in_=(y<r.EL[j]+.25)&(y>r.ER[j]-.05)&np.isfinite(r.EL[j])
    J=np.zeros(n,bool); [J.__setitem__(slice(int(max(0,a)),int(b)+1),True) for a,b in r.J]
    if cut: s0=min(q[1] for q in cut); s1=max(q[2] for q in cut); J|=(r.g<s0+1)|(r.g>s1-1)
    LS=r.lines(); near=np.full(len(P),9.); own=np.full(len(P),-1); st=np.abs(an)<(8 if True else 0)
    for q,(yy,a,b,col,ds) in enumerate(LS):
        v=np.abs(np.interp(u,r.g,np.nan_to_num(yy,nan=99.))-y); v[(u<a-1.6)|(u>b+1.6)]=9; h=v<near; near[h]=v[h]; own[h]=q
    x=in_&~J[j]; res=[]
    def group(mask,what,lo,ex=lambda k:''):
        idx=np.flatnonzero(mask)
        if not len(idx): return
        idx=idx[np.lexsort((np.round(y[idx]/.6),u[idx]))]; used=np.zeros(len(idx),bool)
        for a in range(len(idx)):   # chains along the road: next bit within 1.5 m ahead and 0.4 m beside
            if used[a]: continue
            ch=[idx[a]]; used[a]=True
            for b in range(a+1,len(idx)):
                if u[idx[b]]-u[ch[-1]]>1.5: break
                if not used[b] and abs(y[idx[b]]-y[ch[-1]])<.4: ch.append(idx[b]); used[b]=True
            ln=u[ch[-1]]-u[ch[0]]; ln=max(ln,abs(y[ch[-1]]-y[ch[0]]))
            if ln>=lo: res.append((what,nm,round(float(u[ch[0]])),round(float(u[ch[-1]])),round(float(y[ch[0]]),1),round(float(y[ch[-1]]),1),round(float(P[ch[0]][0]),1),round(float(P[ch[0]][1]),1),ex(ch)))
    side=lambda ch:'white' if np.median(S[id_[ch],6])<2 else 'color %d'%np.median(S[id_[ch],6])
    group(x&st&(near>.3),'FOREIGN',1.5,lambda ch:'%s, %.1f m beside the nearest line of the profile'%(side(ch),np.median(near[ch])))
    group(x&~st&(np.abs(an)<60),'CUTS',1.5,lambda ch:'%s, at %d degrees'%(side(ch),np.median(np.abs(an[ch]))))
    group(x&st&(near>.15)&(near<=.3),'BESIDE',5.,lambda ch:'%.2f m'%np.median(near[ch]))
    for q,(yy,a,b,col,ds) in enumerate(LS):
        w=(own==q)&(near<.3); s=np.sort(u[w]); g=np.r_[a,s,b]; lim=(3.0 if ds==0 else 10.6 if ds==1 else 4.5)+(0 if ds==0 else 0)
        for c,e in zip(g,g[1:]):
            m=(int(c)+int(e))//2
            if e-c>max(MISS,lim if ds else MISS) and not J[int(np.clip(c+1,0,n-1)):int(np.clip(e,1,n))].all():
                if pt is not None:
                    z=np.arange(max(c-.5,0),min(e+.5,n-1),.1); yz=np.interp(z,r.g,yy); h0=np.clip(z.astype(int),0,n-1); k=np.isfinite(yz); z=z[k]; h0=h0[k]
                    if len(z):
                        X=M[h0]+T[h0]*(z-r.g[h0])[:,None]+N[h0]*yz[k][:,None]; on=pt(X,0 if col=='w' else 1); zz=np.r_[c,z[on],e]; g2=np.diff(zz).max()
                        if g2<=max(MISS,lim if ds else MISS): continue
                h=int(np.clip(round(c),0,n-1)); p=M[h]+N[h]*yy[h]; res.append(('MISSING',nm,round(float(c)),round(float(e)),round(float(yy[h]),1),round(float(yy[int(np.clip(round(e),0,n-1))]),1),round(float(p[0]),1),round(float(p[1]),1),'%s %s'%({'w':'white','y':'yellow'}[col],('solid','broken','dots')[ds] if ds<3 else ds)))
    return res
if __name__=='__main__':
    if os.environ.get('PROFILE'):   # the profile program the tiles were made with
        import importlib.util as U; sp=U.spec_from_file_location('profile',os.environ['PROFILE']); q=U.module_from_spec(sp); sys.modules['profile']=q; sp.loader.exec_module(q)
    m=importlib.import_module(AV[1] if len(AV)>1 else 'lap7')
    if len(AV)>3: m.CITY=AV[3]
    O,c,cut=m.final(); X=np.concatenate([r.B.M for r in O.values()]); S=tiles(AV[0],(X[:,0].min()-60,X[:,0].max()+60,X[:,1].min()-60,X[:,1].max()+60)); print(len(S),'bits of paint'); R=[]
    PT=Paint(AV[0],None)
    for nm,r in O.items(): R+=check(nm,r,S,cut.get(nm),PT)
    R.sort(key=lambda q:(q[1],q[2])); cn=collections.Counter(q[0] for q in R)
    if len(AV)>2: open(AV[2],'w').write('class\troad\tfrom\tto\tleft1\tleft2\tx\tz\tnote\n'+''.join('\t'.join(map(str,q))+'\n' for q in R))
    [print(*q) for q in R]; print('TILES AGAINST PROFILES:','PASS' if not R else 'FAIL',dict(cn)); sys.exit(bool(R))

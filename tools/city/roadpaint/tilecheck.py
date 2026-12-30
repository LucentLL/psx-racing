# tilecheck.py TILEDIR [ROADS_MODULE] [OUT.tsv] [CITYFILE] : the finished tiles against the profiles they were made from. Every line of a profile must lie in the tiles, and no other line may lie on its pavement.
#  MISSING  a profile line without paint for more than MISS metres (broken lines: more than their own gap)      FOREIGN  a painted line along the road, more than 0.30 m beside every line of the profile, over 1.5 m long
#  BESIDE   paint that belongs to a profile line but lies 0.15 to 0.30 m off for more than 5 m            CUTS  a line across the road at 3 to 60 degrees to it, over 1.5 m   COLOR  yellow where the profile has white, or the other way round
# exit code 1 while anything is found. Crossings (r.J) are left out: there only the junction's own paint lies.
import sys,os,glob,importlib,collections; AV=sys.argv[1:]; sys.argv=['x']; C='C:/Users/mcgee/PSXWork/medians145/cs'; os.chdir('D:/Claude Code/scratch_1224/lanes'); sys.path[:0]=['.','old',C,C+'/gate']
import numpy as np
from scipy.spatial import cKDTree
src=open(C+'/gate/gate.py',encoding='utf-8').read(); i0=src.index('# ------------------------------------------------------------------ the tile file'); G={}
exec(src[:i0].split("CWF=")[0]+src[i0:src.index('\ndef ',src.index('def paint('))],G)   # only its reader
FT=.3048; MISS=2.
def tiles(d,box):
    S=[]
    nm=lambda f:[int(v) for v in os.path.basename(f)[1:-4].split('_')]
    for f in sorted(glob.glob(d+'/t*_*.bin')):
        x,z=nm(f)
        if x*256>box[1]+300 or x*256<box[0]-560 or z*256>box[3]+300 or z*256<box[2]-560: continue   # tiles are 256 m, named by their corner
        s=G['parse'](f)[2]; k=(s[:,0]>box[0])&(s[:,0]<box[1])&(s[:,2]>box[2])&(s[:,2]<box[3]); S.append(s[k])
    return np.concatenate(S)
def check(nm,r,S,cut=None):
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
                h=int(np.clip(round(c),0,n-1)); p=M[h]+N[h]*yy[h]; res.append(('MISSING',nm,round(float(c)),round(float(e)),round(float(yy[h]),1),round(float(yy[int(np.clip(round(e),0,n-1))]),1),round(float(p[0]),1),round(float(p[1]),1),'%s %s'%({'w':'white','y':'yellow'}[col],('solid','broken','dots')[ds] if ds<3 else ds)))
    return res
if __name__=='__main__':
    if os.environ.get('PROFILE'):   # the profile program the tiles were made with
        import importlib.util as U; sp=U.spec_from_file_location('profile',os.environ['PROFILE']); q=U.module_from_spec(sp); sys.modules['profile']=q; sp.loader.exec_module(q)
    m=importlib.import_module(AV[1] if len(AV)>1 else 'lap7')
    if len(AV)>3: m.CITY=AV[3]
    O,c,cut=m.final(); X=np.concatenate([r.B.M for r in O.values()]); S=tiles(AV[0],(X[:,0].min()-60,X[:,0].max()+60,X[:,1].min()-60,X[:,1].max()+60)); print(len(S),'bits of paint'); R=[]
    for nm,r in O.items(): R+=check(nm,r,S,cut.get(nm))
    R.sort(key=lambda q:(q[1],q[2])); cn=collections.Counter(q[0] for q in R)
    if len(AV)>2: open(AV[2],'w').write('class\troad\tfrom\tto\tleft1\tleft2\tx\tz\tnote\n'+''.join('\t'.join(map(str,q))+'\n' for q in R))
    [print(*q) for q in R]; print('TILES AGAINST PROFILES:','PASS' if not R else 'FAIL',dict(cn)); sys.exit(bool(R))

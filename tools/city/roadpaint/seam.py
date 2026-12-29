# seam.py DIR A:B .. : a yellow line (or an edge line) that runs on from place A into place B meets itself at the joint: both ends take the middle value, eased in over 15 m. Prints the step it found.
import sys,os,re; D=sys.argv[1]; os.environ['PAINT_ZONES']=D; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import numpy as np,json,paintzones as Z
z=json.load(open(D+'/zones.json')); E=15.
def main(n): r=z[n]['road']; r=r[0] if isinstance(r[0][0],list) else r; return r[0][0],r[-1][0]
def lines(n,u,sg):
    """long lines of place n whose end lies at its joint u: row number, points, which end, v at the joint"""
    out=[]; fr=None
    for i,l in enumerate(open('%s/%s.txt'%(D,n)).read().split('\n')):
        if l.startswith('frame '): fr=l.split()[1]; continue
        t=l.split('#')[0].split()
        if fr!=n or not t or t[0] not in('Y2','Y1','W1'): continue
        P=np.array([list(map(float,w.split(','))) for w in t[1:] if re.fullmatch(r'-?[\d.]+,-?[\d.]+',w)])
        if len(P)<2 or np.hypot(*(P[-1]-P[0]))<16: continue
        k=0 if abs(P[0,0]-u)<abs(P[-1,0]-u) else -1
        if abs(P[k,0]-u)<4: Q=P if P[0,0]<P[-1,0] else P[::-1]; out.append((i,P,t[0],float(np.interp(u,*Q.T))))
    return out
def move(n,row,P,u,dv):
    U=np.unique(np.round(np.r_[P[:,0],u-np.sign(u-P[:,0].mean())*np.linspace(0,E,4)],2)); U=U[(U>=P[:,0].min())&(U<=P[:,0].max())]; Q=P if P[0,0]<P[-1,0] else P[::-1]
    V=np.interp(U,*Q.T)+dv*np.clip(1-np.abs(U-u)/E,0,1); q=np.c_[U,V]; q=q if P[0,0]<P[-1,0] else q[::-1]
    f='%s/%s.txt'%(D,n); L=open(f).read().split('\n'); t=L[row]; pt=re.compile(r'-?[\d.]+,-?[\d.]+'); a,b=(t.split('#',1)+[''])[:2]; rest=' '.join(w for w in a.split()[1:] if not pt.fullmatch(w))
    L[row]=a.split()[0]+'  '+' '.join('%.2f,%.3f'%tuple(x) for x in q)+(' '+rest if rest else '')+(' #'+b if b else ''); open(f,'w').write('\n'.join(L))
for pr in sys.argv[2:]:
    A,B=pr.split(':'); ua=main(A)[1]; ub=main(B)[0]; Fa,Fb=Z.frame(A),Z.frame(B)
    for i,P,k,va in lines(A,ua,1):
        p=Fa[0]+ua*Fa[1]+va*Fa[2]; w=(p-Fb[0])@Fb[2]; c=[(abs(v-w),j,Q,v) for j,Q,kk,v in lines(B,ub,-1) if kk==k and abs(v-w)<.6]
        if not c: print(A,B,k,'v %.2f runs on without a partner'%va); continue
        _,j,Q,v=min(c,key=lambda x:x[0]); d=v-w; print(A,B,k,'step %.2f m'%d)
        if abs(d)>.01: move(A,i,P,ua,d/2); move(B,j,Q,ub,-d/2)
# the same for the car lanes: matched by direction and nearest place, each lane once, up to 0.8 m
F=D+'/tracks.txt'; L=open(F).read().split('\n'); T={}
for i,l in enumerate(L):
    if l[:1]=='#' or ':' not in l: continue
    h,q=l.split(':',1); T[i]=(h,np.array([list(map(float,w.split(','))) for w in q.split('#')[0].split()]))
def lanes(n,u,sg):
    out=[]
    for i,(h,P) in T.items():
        if h.split()[0]!=n or np.ptp(P[:,0])<16: continue
        Q=P if P[0,0]<P[-1,0] else P[::-1]
        if min(abs(Q[0,0]-u),abs(Q[-1,0]-u))<4 and Q[0,0]-4<=u<=Q[-1,0]+4: out.append((i,int(np.sign(P[-1,0]-P[0,0])),float(np.interp(u,*Q.T))))
    return out
def tmove(i,u,dv):
    h,P=T[i]; Q=P if P[0,0]<P[-1,0] else P[::-1]; U=np.unique(np.round(np.r_[Q[:,0],u-np.sign(u-Q[:,0].mean())*np.linspace(0,E,4)],2)); U=U[(U>=Q[0,0])&(U<=Q[-1,0])]
    q=np.c_[U,np.interp(U,*Q.T)+dv*np.clip(1-np.abs(U-u)/E,0,1)]; q=q if P[0,0]<P[-1,0] else q[::-1]; T[i]=(h,q); L[i]=h+': '+' '.join('%g,%.2f'%tuple(x) for x in q)
for pr in sys.argv[2:]:
    A,B=pr.split(':'); ua=main(A)[1]; ub=main(B)[0]; Fa,Fb=Z.frame(A),Z.frame(B); a=[(i,s,(Fa[0]+ua*Fa[1]+v*Fa[2]-Fb[0])@Fb[2]) for i,s,v in lanes(A,ua,1)]; b=lanes(B,ub,-1); used=set()
    for d,i,j in sorted((abs(v-w),i,j) for i,s,v in a for j,r,w in b if s==r):
        if d>.8 or i in used or j in used: continue
        used|={i,j}; v=[x[2] for x in a if x[0]==i][0]; w=[x[2] for x in b if x[0]==j][0]
        if d>.02: print(T[i][0],T[j][0],'lane step %.2f m'%(w-v)); tmove(i,ua,(w-v)/2); tmove(j,ub,-(w-v)/2)
    for i,s,v in a+b:
        if i not in used: print(T[i][0],'has no lane to meet at v %.2f'%v)
open(F,'w').write('\n'.join(L))

# usnap.py FILE [write] : moves dashes, stop bars, the two long lines of a crosswalk and arrows ALONG the road onto the photo (paintplan.py snap moves lines only sideways); what is hidden takes the middle shift of its line or frame
import sys,re; A=sys.argv[1:]; sys.argv=['x']; import numpy as np,strips as S,paintzones as Z; from scipy.ndimage import map_coordinates as mc,gaussian_filter as g
f=A[0]; T=open(f).read().rstrip('\n').split('\n'); K=20; IM={}
def img(z):
    if z not in IM:
        r=Z.ZONES[z]['road'][0]; a,b=int(min(q[0] for q in r))-8,int(max(q[0] for q in r))+8; h=max(max(abs(q[1]),abs(q[2])) for q in r)+3; a=max(a,-112); b=min(b,112)
        I=np.asarray(S.row(z,'u',a,b,0,h,K,plain=True,grid=False)[0].convert('RGB')).astype(float).mean(2); m=g(I,1.0*K); sd=np.sqrt(g((I-m)**2,2*K))+1.5; IM[z]=((I-m)/sd,a,h)
    return IM[z]
def smp(z,u,v): F,a,h=img(z); return mc(F,[(h-np.asarray(v))*K,(np.asarray(u)-a)*K],order=1,mode='nearest')
def along(P,s): P=np.array(P); L=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; return np.stack([np.interp(s,L,P[:,0]),np.interp(s,L,P[:,1])],-1)
SH=np.arange(-.6,.601,.05)
def dash(z,P,a,b):
    e=np.arange(-1.1,b-a+1.1,.05); q=[]
    for d in (-.05,.05):
        p=along2(P,a+e); q.append(smp(z,p[:,0],p[:,1]+d))
    y=np.mean(q,0); R=[]
    for s in SH:
        i=(e>s+.1)&(e<b-a+s-.1); o=((e<s-.15)&(e>s-.6))|((e>b-a+s+.15)&(e<b-a+s+.6)); R.append(y[i].mean()-y[o].mean())
    k=int(np.argmax(R)); return SH[k],R[k]
def along2(P,s):
    P=np.array(P,float); L=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; i=np.clip(np.searchsorted(L,s,side='right')-1,0,len(P)-2); t=(s-L[i])/(L[i+1]-L[i]); return P[i]+(P[i+1]-P[i])*t[:,None]
def bar(z,p,q,w):
    p,q=np.array(p,float),np.array(q,float); d=q-p; L=np.hypot(*d); d/=L; n=np.array([-d[1],d[0]]); n=n*(1 if n[0]>=0 else -1); s=np.arange(.15,L-.1,.1); e=np.arange(-1.2,1.21,.05); X=p+np.outer(s,d)
    Y=np.array([np.median(smp(z,X[:,0]+n[0]*c,X[:,1]+n[1]*c)) for c in e]); R=[Y[abs(e-c)<w/2-.02].mean()-Y[(abs(e-c)>w/2+.1)&(abs(e-c)<w/2+.45)].mean() for c in SH]; k=int(np.argmax(R)); return SH[k],R[k],n
frame=None; allS={}; jobs=[]
for i,l in enumerate(T):
    if l.startswith('frame'): frame=l.split()[1]; continue
    t=l.split('#')[0].split()
    if not t or l[0]=='#': continue
    P=[tuple(map(float,x.split(','))) for x in t[1:] if re.fullmatch(r'-?[\d.]+,-?[\d.]+',x)]; w=[float(x[2:]) for x in t if x.startswith('w=')]
    if t[0] in('WB','WD','YB') and 'dashes=' in l:
        D=[tuple(map(float,x.split(':'))) for x in re.search(r'dashes=(\S+)',l)[1].split(',')]; r=[dash(frame,P,a,b) for a,b in D]; jobs.append((i,frame,'D',P,D,r)); sg=np.sign(P[-1][0]-P[0][0]) or 1; allS.setdefault(frame,[]).extend(s*sg for s,c in r if c>1.2 and abs(s)<.45)
    elif t[0]=='SB': r=bar(frame,P[0],P[1],w[0] if w else .6); jobs.append((i,frame,'SB',P,None,r)); allS.setdefault(frame,[]).extend([r[0]]*2 if r[1]>1 and abs(r[0])<.45 else [])
    elif t[0]=='CW': r=[bar(frame,P[0],P[1],.3),bar(frame,P[3],P[2],.3)]; jobs.append((i,frame,'CW',P,None,r))
    elif t[0]=='AR': jobs.append((i,frame,'AR',P,None,None))
for i,fr,k,P,D,r in jobs:
    m=float(np.median(allS[fr])) if allS.get(fr) else 0.; fm=lambda p:'%.2f,%.2f'%tuple(p); l=T[i]; pts=[x for x in l.split() if re.fullmatch(r'-?[\d.]+,-?[\d.]+',x)]
    def put(new):
        s=l
        for a,b in zip(pts,new): s=s.replace(a,'\0'+b,1)
        T[i]=s.replace('\0','')
    if k=='D':
        ok=[s for s,c in r if c>1.2 and abs(s)<.45]; me=np.median(ok) if ok else (m*(np.sign(P[-1][0]-P[0][0]) or 1)); nd=[(a+(s if c>1.2 and abs(s)<.45 else me),b+(s if c>1.2 and abs(s)<.45 else me)) for (a,b),(s,c) in zip(D,r)]
        lo=min(a for a,_ in nd)
        if lo<0: q=np.array(P); d=q[0]-q[1]; d/=np.hypot(*d); P2=[tuple(q[0]+d*-lo)]+P[1:]; put([fm(p) for p in P2]); l=T[i]; nd=[(a-lo,b-lo) for a,b in nd]
        q=np.array(P); Lg=np.hypot(*np.diff(q,axis=0).T).sum()-min(lo,0); hi=max(b for _,b in nd)
        if hi>Lg: pts=[x for x in l.split() if re.fullmatch(r'-?[\d.]+,-?[\d.]+',x)]; d=q[-1]-q[-2]; d/=np.hypot(*d); l2=l; j=l.rfind(pts[-1]); l=T[i]=l[:j]+fm(q[-1]+d*(hi-Lg))+l[j+len(pts[-1]):]
        T[i]=re.sub(r'dashes=\S+','dashes='+','.join('%.2f:%.2f'%x for x in nd),l); print(fr,i+1,l[:2],' '.join('%+.2f%s'%(s,'' if c>1.2 else '?') for s,c in r))
    elif k=='SB':
        s,c,n=r; s=s if c>1 and abs(s)<.45 else m; put([fm(np.array(p)+n*s) for p in P]); print(fr,i+1,'SB %+.2f %.1f'%(s,c))
    elif k=='CW':
        (s1,c1,n1),(s2,c2,n2)=r; g1,g2=c1>.6 and abs(s1)<.45,c2>.6 and abs(s2)<.45; s1,s2=(s1 if g1 else s2 if g2 else m),(s2 if g2 else s1 if g1 else m); put([fm(np.array(P[0])+n1*s1),fm(np.array(P[1])+n1*s1),fm(np.array(P[2])+n2*s2),fm(np.array(P[3])+n2*s2)]); print(fr,i+1,'CW %+.2f %.1f  %+.2f %.1f'%(s1,c1,s2,c2))
    else: put([fm((P[0][0]+m,P[0][1]))])
print({k:round(float(np.median(v)),2) for k,v in allS.items()})
if 'write' in A: open(f,'w',newline='\n').write('\n'.join(T)+'\n')

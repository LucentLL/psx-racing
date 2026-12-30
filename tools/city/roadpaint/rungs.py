# rungs.py FILE : finds the bars of every ladder crosswalk without "rungs=" on the photo (pairs of thin bars = style ladder2, single ones = ladder) and writes rungs= / rungs2= into the file
import sys,numpy as np; A=sys.argv[1:]; sys.argv=['x']
import paintplan as pp,paintzones as Z,strips as S; from scipy.ndimage import map_coordinates as mc,gaussian_filter1d as gf; from scipy.signal import find_peaks
import mos
def photo(c,M,q=20):
    N=int(M*q); im,_=mos.pmos(c[0],c[1],M,N); return np.asarray(S.opened(im.convert('RGB'))).astype(float).mean(2),N,M
def samp(I,c,P): L,N,M=I; q=N/M; return mc(L,[N/2-(P[...,1]-c[1])*q,(P[...,0]-c[0])*q+N/2],order=1)
out=[]; fr=None
for l in open(A[0],encoding='utf-8'):
    r=l.rstrip('\n'); t=r.split('#')[0].split()
    if t and t[0]=='frame': fr=t[1]
    if not t or t[0]!='CW' or 'rungs=' in r or 'style=lines' in r or 'style=bars' in r or 'hidden' in t: out.append(r); continue
    O,d,n=Z.frame(fr); X=np.array([O+d*u+n*v for u,v in (map(float,w.split(',')) for w in t[1:5])]); a,b,cc,dd=X; c=X.mean(0); I=photo(c,np.ptp(X,0).max()+6); La=np.hypot(*(b-a)); Lb=np.hypot(*(cc-dd)); K=int(La*20); f=np.linspace(0,1,K); R=[]
    for g0,g1 in ((.15,.45),(.55,.85)):
        B=0
        for g in np.linspace(g0,g1,8): B=B+samp(I,c,(a+(dd-a)*g)[None]+f[:,None]*((b+(cc-b)*g)-(a+(dd-a)*g))[None])
        R.append(B/8)
    st=20*La/K*1.0; px=K/La; B=(R[0]+R[1])/2; W=gf(B,.2*px); base=gf(B,1.6*px); q=W-base; pk,_=find_peaks(q,distance=1.0*px,prominence=4); s=pk/px; dp=np.diff(s); per=float(np.median(dp)) if len(dp) else 1.5
    # one regular row, fitted over all peaks; the phase from the median
    best=min(((np.abs(((s-ph+p/2)%p)-p/2).mean()/p+abs(p-per)*.02,p,ph) for p in np.arange(per*.93,per*1.07,.01) for ph in np.arange(0,p,.03)),default=(1,per,per/2)); _,p,ph=best; N=np.arange(ph,La+.01,p)
    n0=[int(q[2:]) for q in t if q.startswith('n=')]
    if n0 and len(N)>n0[0]: k=n0[0]; N=max((N[i:i+k] for i in range(len(N)-k+1)),key=lambda M:np.interp(M*px,np.arange(K),q).sum())
    F=[]
    for x in N:
        j=np.abs(s-x).argmin() if len(s) else None; F.append(float(s[j]) if j is not None and abs(s[j]-x)<.28*p else float(x))
    # each side by itself: where the bar crosses at a quarter and at three quarters
    G1=[];G2=[]
    for x in F:
        y=[]
        for Bk in R:
            i0=int(max(0,(x-.3*p)*px)); i1=int(min(K,(x+.3*p)*px)); w=gf(Bk,.2*px)[i0:i1]; y.append((i0+int(w.argmax()))/px if len(w) else x)
        m=np.clip(y[1]-y[0],-.5,.5); mid=(y[0]+y[1])/2; G1.append(mid-m); G2.append(mid+m)
    slope=np.median(np.array(G2)-np.array(G1)); G1=[x-slope/2 for x in F]; G2=[x+slope/2 for x in F]
    # single or double bars: is the middle of a bar darker than its two sides?
    prof=np.mean([np.interp(np.linspace(-.6,.6,49),(np.arange(K)/px)-x,B) for x in F[1:-1]],0) if len(F)>2 else np.zeros(49); dip=min(prof[14:20].max(),prof[29:35].max())-prof[22:27].min(); st='ladder2'
    w=[q for q in t[5:] if not q.startswith(('n=','style='))]+['style='+st,'rungs='+','.join('%.2f'%x for x in G1),'rungs2='+','.join('%.2f'%(x*Lb/La) for x in G2)]
    out.append(' '.join(t[:5]+w)+(' #'+r.split('#',1)[1] if '#' in r else '')); print(fr,'CW %.1f m'%La,'bars',len(F),'found',len(pk),'pitch %.2f'%p,'dip %.1f'%dip,st,'slant %.2f'%slope)
open(A[0],'w',encoding='utf-8',newline='\n').write('\n'.join(out)+'\n')

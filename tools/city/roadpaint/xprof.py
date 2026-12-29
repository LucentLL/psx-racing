# xprof.py ZONE u0,v0 u1,v1 [half=6] [parts=1] : lines in deep shadow: brightness averaged along the direction of a line, at offsets to its left (+) and right (-); prints the narrow bright peaks (sigma above the local spread)
import sys; A=[a for a in sys.argv[1:] if '=' not in a]; kw=dict(a.split('=') for a in sys.argv[1:] if '=' in a); sys.argv=['x']
import numpy as np,mos,paintzones as Z; from scipy.ndimage import map_coordinates as mc,gaussian_filter1d as g
O,d,n=Z.frame(A[0]); a,b=[np.array(list(map(float,p.split(',')))) for p in A[1:3]]; H=float(kw.get('half',6)); N=int(kw.get('parts',1)); a,b=[O+p[0]*d+p[1]*n for p in (a,b)]
c=(a+b)/2; L=np.hypot(*(b-a)); M=L+2*H+4; S=int(M*20); I=np.asarray(mos.pmos(c[0],c[1],M,S)[0].convert('RGB')).astype(float); gy=I.mean(2); ye=I[...,:2].mean(2)-I[...,2]; t=(b-a)/L; l=np.array([-t[1],t[0]]); of=np.arange(-H,H+.01,.05)
def prof(J,s0,s1):
    s=np.arange(s0,s1,.05); P=a+s[:,None,None]*t+of[None,:,None]*l; x=(P[...,0]-c[0]+M/2)*20-.5; y=(M/2-(P[...,1]-c[1]))*20-.5; q=mc(J,[y,x],order=1); q=np.log(q+8) if J is gy else q; return np.median(q-np.median(q,1,keepdims=True),0)
for k in range(N):
    s0,s1=L*k/N,L*(k+1)/N; R=[]
    for nm,J in (('white',gy),('yellow',ye)):
        p=prof(J,s0,s1); q=g(p,1.2)-g(p,9); s=1.48*np.median(abs(q-np.median(q)))+1e-9; pk=[i for i in range(2,len(q)-2) if q[i]==q[i-2:i+3].max() and q[i]/s>3]; R.append(nm+' '+' '.join('%.2f(%.0f)'%(of[i],q[i]/s) for i in pk))
    print('%.1f..%.1f m'%(s0,s1),' | '.join(R))

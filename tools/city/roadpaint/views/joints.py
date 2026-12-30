# joints.py : where one road of the lap goes on in the next: every line and both pavement edges, the jump sideways in feet
import sys; sys.path[:0]=['.']; sys.argv=['x']; import lap7 as L7,numpy as np
O,c,cut=L7.final()
J=[('Harris out','Harris south end'),('Harris back','Harris to Clay'),('Harris from Clay','Harris out'),('University from Ikea','University east'),('University east','University beyond'),('University from east','University west'),('University west','University to Ikea'),('Tryon from Periwinkle','Tryon north'),('Tryon south','Tryon to Periwinkle')]
def at(r,j):
    X={}
    for b in r.band:
        z=b[0]
        for k,n in((1,'l'),(2,'r')):
            v=b[k][j]
            if np.isfinite(v): X[(z.kind+str(z.k),n)]=(r.B.M[j]+r.B.N[j]*v,round(float(v),2))
    for n,v in(('EL',r.EL[j]),('ER',r.ER[j])):
        if np.isfinite(v): X[('edge',n)]=(r.B.M[j]+r.B.N[j]*v,round(float(v),2))
    return X
for a,b in J:
    A,B=O[a],O[b]; i=len(A.g)-2; s=float(B.sy(A.B.M[i])[0]); j=int(np.clip(round(s),1,len(B.g)-2)); xa,xb=at(A,i),at(B,j); print('== %s -> %s | end at (%.0f,%.0f), next begins there at %.1f m'%(a,b,*A.B.M[-1],s)); 
    for k,(p,v) in sorted(xa.items(),key=lambda q:-q[1][1]):
        y=float(B.sy(p)[1]); q=min(((abs(y-w),kk,w) for kk,(pp,w) in xb.items() if (kk[0]=='edge')==(k[0]=='edge') and (k[0]!='edge' or kk[1]==k[1])),default=None); print('   %-10s %6.2f  jump to %-10s %+5.1f ft'%(' '.join(k),v,' '.join(q[1]) if q else '-',(q[2]-y)/.3048 if q else 99))

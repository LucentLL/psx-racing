# dash2.py IN OUT : the 10 ft dashes of long broken lines (WB YB) in the photo, for machine readings: bright stretches of 1.8 to 4.6 m along the line against their own surroundings (20 m each way), the best chain of them at 40 ft steps; what a car or a tree hides is filled in from the spacing
import sys; F,OUT=sys.argv[1:3]; sys.argv=['x']; sys.path.insert(0,'.')
import numpy as np, paintplan as pp; from perp import prof
Q=12.192; o=[]; fr=None
for ln,l in enumerate(open(F,encoding='utf-8'),1):
    r=l.rstrip('\n'); t=r.split('#')[0].split(); note=r.split('#',1)[1] if '#' in r else ''
    if t and t[0]=='frame': fr=t[1]
    if not t or t[0] not in('WB','YB') or 'hidden' in t or 'fix' in t: o.append(r); continue
    X=np.array([list(map(float,w.split(','))) for w in t[1:] if '=' not in w and ',' in w]); P=pp.smooth(X); s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; S=[]; B=[]
    for i in range(len(P)-1):
        w,v=prof(fr,P[i],P[i+1],.8,k=20); v=v.astype(float); b=v.mean(2) if t[0]=='WB' else v[...,0]-.6*v[...,2]
        S+=list(np.linspace(s[i],s[i+1],len(b),endpoint=False)); B+=list(np.maximum(b[:,np.abs(w)<=.22].max(1)-np.median(b[:,np.abs(w)>.45],1),-20))
    S=np.array(S); B=np.convolve(np.pad(np.array(B),4,'edge'),np.ones(9)/9,'valid'); st=np.arange(0,s[-1]+5,5.); H=np.interp(S,st,[np.percentile(B[np.abs(S-x)<20],88) for x in st]); on=B>np.maximum(.5*H,6); G=[]; i=0
    while i<len(on):
        if on[i]:
            j=i
            while j+1<len(on) and (on[j+1] or j+6<len(on) and on[j+1:j+6].any()): j+=1
            if 1.8<=S[j]-S[i]<=4.6: G.append(((S[i]+S[j])/2,S[j]-S[i],float(B[i:j+1].mean()/max(H[i],6))))
            i=j+1
        else: i+=1
    if not G: o.append(r+'   # no dash seen'); print(ln,t[0],'no dash seen'); continue
    best=[]; 
    for a,(x,w,q) in enumerate(G):
        c=(q,-1,0)
        for b in range(a):
            d=x-G[b][0]; m=max(1,round(d/Q)); dev=abs(d-m*Q)
            if dev<=.7+.12*m: v=best[b][0]+q-(dev/.7)**2*.4-.12*(m-1); c=max(c,(v,b,m))
            elif d>25: c=max(c,(best[b][0]+q-1.5,b,0))
        best.append(c)
    k=max(range(len(G)),key=lambda z:best[z][0]); C=[]
    while k>=0: C.append((k,best[k][2])); k=best[k][1]
    C=C[::-1]; L=float(np.clip(np.median([G[k][1] for k,_ in C]),2.7,3.4)); D=[]; first=G[C[0][0]][0]; x=first-Q
    while x+L/2>0: D.append((x,0)); x-=Q
    D=D[::-1]
    for (k,m) in C:
        x=G[k][0]
        if D and D[-1][1] is not None and C[0][0]!=k:
            p=D[-1][0]; n=max(1,m if m else round((x-p)/Q))
            for z in range(1,n): D.append((p+(x-p)*z/n,0))
        D.append((x,1))
    x=D[-1][0]+Q
    while x-L/2<s[-1]: D.append((x,0)); x+=Q
    J=[(max(0,x-L/2),min(s[-1],x+L/2)) for x,_ in D]; J=[a for a in J if a[1]-a[0]>1.2]; seen=sum(a[1] for a in D); print(ln,t[0],fr,'%.0f m'%s[-1],'dashes',len(J),'seen',seen,'candidates',len(G),'length %.2f'%L)
    rest=[w for w in t[1:] if '=' in w and not w.startswith(('n=','dashes='))]; o.append(' '.join([t[0]+' ']+['%.2f,%.2f'%tuple(q) for q in X]+rest+['n=%d'%len(J),'dashes='+','.join('%.2f:%.2f'%a for a in J)])+'   #'+note+', dashes seen %d of %d'%(seen,len(J)))
open(OUT,'w',encoding='utf-8',newline='\n').write('\n'.join(o)+'\n')

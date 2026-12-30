# bare42.py : as bare41, but with the lines of ALL roads (a channel's or the next road's line counts too)
import sys; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np
O=V.lap7.final()[0]; W=[]
for R in O.values():
    for l in R.lines():
        M=R.xy(np.asarray(l[0],float))[int(max(0,l[1])):int(l[2])]; M=M[np.isfinite(M).all(1)]
        if len(M): W.append(M)
W=np.concatenate(W)
for nm,r in O.items():
    n=len(r.g); C=r.xy(np.zeros(n)); lo,hi=np.nanmin(C,0)-25,np.nanmax(C,0)+25; P=W[((W>lo)&(W<hi)).all(1)]; Q=np.array(V.proj(r,P)); Q=Q[np.isfinite(Q).all(1)&(abs(Q[:,1])<22)]; bad=[]
    for j in range(n):
        if bool(r.iJ[j]) or not(np.isfinite(r.EL[j]) and np.isfinite(r.ER[j])): bad.append(0); continue
        q=Q[abs(Q[:,0]-j)<1.2,1]; ys=sorted([y for y in q if r.ER[j]-.2<y<r.EL[j]+.2]+[float(r.EL[j]),float(r.ER[j])]); g=[(b-a,(a+b)/2) for a,b in zip(ys,ys[1:])]; m=max(g); bad.append(m if m[0]>5.2 else 0)
    j=0
    while j<n:
        if bad[j]:
            k=j
            while k<n and bad[k]: k+=1
            if k-j>=12: m=max(bad[j:k]); x=r.xy(np.full(n,m[1]))[(j+k)//2]; print('%-32s %5d-%-5d %4.1f ft wide at y %.1f  (%.0f,%.0f)'%(nm,j,k,m[0]/.3048,m[1],x[0],x[1]))
            j=k
        else: j+=1

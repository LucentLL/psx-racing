# gapyel.py : on every two-way street the two yellow lines keep their sides and one spacing (no crossing, no bulge under 3 ft, no kink)
import sys; sys.path[:0]=['.']; sys.argv=['x']; import lap7,numpy as np,profile as PF
O=lap7.final()[0]; S=list(dict.fromkeys(r.two for r in O.values() if getattr(r,'two',None)))
for T in S:
    A,B=T.A,T.B; n=T.n; Y=np.full((2,n),np.nan)
    for R,y,a,b,d in T.yellow():
        if d: continue
        k=np.arange(int(a),min(n,int(b))); 
        if R is A: Y[0,k]=y[k]
        else: Y[1,n-1-k]=-y[k]
    g=Y[1]-Y[0]; bad=np.nan_to_num(g,nan=1.)<.19; out=[(a,b,float(np.nanmin(g[a:b]))) for a,b,x in PF.runs(list(bad)) if x]
    nar=np.nan_to_num(g,nan=9.)<.23; bul=[(a,b,float(np.nanmax(g[a:b]))) for a,b,x in PF.runs(list(nar)) if not x and a>0 and b<n and np.nanmax(np.nan_to_num(g[a:b],nan=9.))<1.]
    kk=[]
    for q in Y:
        d=np.gradient(q); t=np.abs(d[3:]-d[:-3]); kk+=[int(i)+1 for i in np.flatnonzero(np.nan_to_num(t)>.09)]
    print('%-22s'%T.name,'too close or crossed',[(a,b,round(v,2)) for a,b,v in out],'| bulge',[(a,b,round(v,2)) for a,b,v in bul],'| kink at',sorted(set(k//4*4 for k in kk)))

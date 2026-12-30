# waylanes.py WAYS [LIMIT] : the lanes the cars drive (ways of the lane dump) against the lanes of the profiles: where a car lane runs more than LIMIT metres beside the middle of a full lane, and full lanes nobody drives
import sys; AV=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']; import lap7,numpy as np,isl,collections
LIM=float(AV[1]) if len(AV)>1 else .45; O,c,cut=lap7.final(); W=collections.defaultdict(list)
for ty,k,_,P in isl.ways(AV[0]):
    if ty=='L': W[k[0],k[1]].append((k,np.array(P,float)[:,:2]))
tot=bad=0
for nm,r in O.items():
    f=[q for q in (r.two.ch if getattr(r,'two',None) else r.ch)]; B=[]
    for (i,a,b) in cut[nm]:
        d=1
        if getattr(r,'two',None): d=1 if r is r.two.A else 0
        for k,P in W.get((i,d),W.get((i,1),[]) if not getattr(r,'two',None) else W.get((i,-1),[])):
            j=((P[:,None]-r.B.M[None,int(max(0,a-3)):int(b+4)])**2).sum(2).argmin(1)+int(max(0,a-3)); y=((P-r.B.M[j])*r.B.N[j]).sum(1); run=[]
            for g,v in zip(j,y):
                if any(x-1<=g<=q+1 for x,q in r.J) or g<=a+1 or g>=b-1: continue
                C=[(ya[g]+yb[g])/2 if ya[g]-yb[g]<r.w*1.04 else float(np.clip(v,yb[g]+r.w/2-.1,ya[g]-r.w/2+.1)) for z,ya,yb in r.band if np.isfinite(ya[g]) and ya[g]-yb[g]>r.w*.8]; tot+=1   # a lane wider than usual (a ramp's): anywhere in it with a usual half lane to both its lines
                if C:
                    e=min(C,key=lambda q:abs(q-v))-v
                    if abs(e)>LIM: bad+=1; run.append((g,e))
            if run: B.append((i,k[2] if len(k)>2 else '',run[0][0],run[-1][0],len(run),max((abs(e),e) for _,e in run)[1]))
    for q in B: print(nm,'piece %d lane %s: stations %d to %d, %d places, up to %+.1f m'%q)
print(bad,'of',tot,'metres of lane beside their lane')

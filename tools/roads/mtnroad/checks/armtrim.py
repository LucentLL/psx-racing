# armtrim.py <in> <out> <station>:<metres out> [...] : a side road ends so many metres out (it ran on into a house)
import sys,json,numpy as np,safejson
d=json.load(open(sys.argv[1]))
for q in sys.argv[3:]:
    s,m=map(float,q.split(':')); r=min(d['roads'],key=lambda r:abs(r['st']-s)); P=np.array(r['xz']).reshape(-1,2); c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; k=int((c<m-.3).sum()); n=len(P); e=[np.interp(m,c,P[:,i]) for i in(0,1)]
    r['xz']=[round(float(x),3) for x in np.r_[P[:k].ravel(),e]]
    for f in('y','edge','centre'):
        v=r.get(f)
        if isinstance(v,list) and len(v)==n: r[f]=v[:k]+[round(float(np.interp(m,c,v)),3)]
    r['lenM']=m; print(r['cls'],r['st'],'%.0f -> %.0f m'%(c[-1],m),{f:len(v) if isinstance(v,list) else v for f,v in r.items() if f not in('xz','marks')})
safejson.save(d,sys.argv[2])

# turn lanes against the county's outer curb and MEDIANS' island outlines: how far the lane's outer line stands off the curb -> tmp/curbgap.txt
import sys,json,csv; sys.path[:0]=['.']; sys.argv=['x']
import numpy as np,lapview as V
from shapely.geometry import Polygon,LineString,Point; from shapely.strtree import STRtree
O=V.lap7.final()[0]
from profile import runs
C=np.array([[float(r['x']),float(r['z'])] for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_ground/curbs_c7.tsv',encoding='utf-8'),delimiter='\t') if r['edge']=='outer' and r['x'] and r['z']])
RG=[Polygon(i['ring']).buffer(0) for i in json.load(open('C:/Users/mcgee/PSXWork/batch1/from_medians/islands_photo.json'))['islands'] if len(i['ring'])>3]
for nm,r in O.items():
    g=r.g; n=len(g); J=np.zeros(n,bool)
    for a,b in r.J: J[int(a):int(b)+1]=True
    q=np.array([r.sy(p) for p in C if np.hypot(*(r.B.M-p).T).min()<25]); 
    for sd in 'LR':
        TL=np.zeros(n,bool)
        for z in r.slots:
            if z.kind==sd: TL|=(g>=z.o1-2)&(g<=z.c0)
        d=np.full(n,np.nan)
        if sd=='R' and len(q):
            for j in np.flatnonzero(TL&~J&np.isfinite(r.lo)):
                k=q[(np.abs(q[:,0]-j)<3)&(q[:,1]<r.lo[j]+1.5)&(q[:,1]>r.lo[j]-6)]
                if len(k): d[j]=r.lo[j]-k[:,1].max()
        if sd=='L':
            Pm=r.xy(np.nan_to_num(r.hi)); 
            for j in np.flatnonzero(TL&~J&np.isfinite(r.hi)):
                N=r.B.N[j]; ln=LineString([Pm[j]-1.5*N,Pm[j]+4*N]); best=np.nan
                for R in RG:
                    x=R.intersection(ln)
                    if not x.is_empty: t=min(np.dot(np.array(p)-Pm[j],N) for ge in getattr(x,'geoms',[x]) for p in ge.coords); best=np.nanmin([best,t])
                d[j]=best
        lim=.65 if sd=='L' else .9
        bad=TL&~J&(np.nan_to_num(d)>lim); neg=TL&~J&(np.nan_to_num(d)<-.25)
        for w,B in(('OFF',bad),('IN',neg)):
            for a,b,x in runs(list(B)):
                if x and b-a>=4:
                    ar=[(round(q_[0],1),q_[1]) for q_ in (getattr(r,'photo_arrows',None) or r.own.get(nm,{}).get('arrows',())) if a-1<=q_[0]<=b+1 and (q_[1] in(1,3,5) if sd=='L' else q_[1] in(4,5,6))]
                    m=int((a+b)//2); x_=r.xy(np.zeros(n))[m]
                    print('%-4s%-24s %s %5d-%-5d %.2f mean %.2f max (%.0f,%.0f) arrows %s'%(w,nm,sd,a,b,np.nanmean(d[a:b]),np.nanmax(d[a:b]) if w=='OFF' else np.nanmin(d[a:b]),x_[0],x_[1],ar),flush=True)

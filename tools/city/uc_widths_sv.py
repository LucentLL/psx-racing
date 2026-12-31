# uc/widths_sv.py DATA piece .. : plan width left/right beside the county's edge of pavement (medians cut out), every 4 m, in m
import sys,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\wt\ground\tools\city']; import streetfile as F,county_pavement as cp,shapely
from shapely.ops import unary_union
k=F.Kit(sys.argv[1]); G=cp.County(r'C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg')
for e in map(int,sys.argv[2:]):
    P=np.asarray(k.P[e],float); c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; h,kn=k.lrec(k.lane['laneplan_read'][0][e],c[-1]); lo,hi=P.min(0)-30,P.max(0)+30; q=list(G.query(*lo[:2],*hi[:2])); pv=unary_union([shapely.make_valid(g) for t,_,g in q if t=='Edge-of-Pavement']); kinds={t for t,_,g in q}; o=[]
    for s in np.arange(1,min(c[-1],float(80)),6):
        p=np.array([np.interp(s,c,P[:,0]),np.interp(s,c,P[:,1])]); r=np.array([np.interp(s+1,c,P[:,0]),np.interp(s+1,c,P[:,1])])-np.array([np.interp(s-1,c,P[:,0]),np.interp(s-1,c,P[:,1])]); u=r/np.hypot(*r); n=np.array([-u[1],u[0]]); t=np.arange(0,30,.1); w=[]
        for sg in(1,-1): X=p+n*t[:,None]*sg; m=np.flatnonzero(~shapely.contains_xy(pv,X[:,0],X[:,1])); w.append(t[m[0]] if len(m) else 99)
        pl=[np.interp(s,kn[0],kn[1][:,j])/100 for j in(0,1)] if kn is not None else (0,0); o.append('%d: %.1f/%.1f (%.1f/%.1f)'%(s,*w,*pl))
    print(e,'len %.0f'%c[-1],'from',P[0].round(0),'| survey (plan):',' | '.join(o))
print(kinds)

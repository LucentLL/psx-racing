# uc/tooth.py DATA OUTLINEDIR PROFILE x,z .. : what makes the outer edge at a point: the lane plan's own half width, the curb rows, the profile's edge (m from the street's line)
import sys,csv,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F; from olsplit import split
k=F.Kit(sys.argv[1]); C=split(open(sys.argv[2]+'/charlotte_outlines.bytes','rb').read())[2]; PF=[r for r in csv.DictReader(open(sys.argv[3]),delimiter='\t')]; Q=np.array([(float(r['right_edge_x'] or 'nan'),float(r['right_edge_z'] or 'nan')) for r in PF]); PC=np.array([int(r['piece']) for r in PF])
for a in sys.argv[4:]:
    p=np.array(list(map(float,a.split(',')))); i=np.nanargmin(np.hypot(*(Q-p).T)); e=PC[i]; P=np.asarray(k.P[e],float)[:,:2]; c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; at=lambda s:np.array([np.interp(s,c,P[:,0]),np.interp(s,c,P[:,1])])
    g=np.arange(0,c[-1],.5); s0=g[np.argmin([np.hypot(*(at(s)-p)) for s in g])]; print(a,'piece',e,k.names[k.E[e][2]],'at %.0f of %.0f m'%(s0,c[-1]),PF[i]['road'],PF[i]['station_m'])
    R=np.array(C.get(e,[])).reshape(-1,5)
    for s in np.arange(s0-12,s0+12.1,4):
        if s<0 or s>c[-1]: continue
        m=(PC==e); j=np.flatnonzero(m)[np.argmin(np.abs(np.array([float(PF[q]['piece_s_m']) for q in np.flatnonzero(m)])-s))]; u=at(min(s+1,c[-1]))-at(max(s-1,0)); u/=np.hypot(*u); d=np.dot(Q[j]-at(s),(u[1],-u[0]))
        near=R[np.abs(R[:,0]-s)<1.1] if len(R) else []
        print('   s %.0f profile edge right %.2f | curb rows'%(s,d),[tuple(np.round(x,2)) for x in near][:1])

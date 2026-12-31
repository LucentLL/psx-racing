# yelside.py TILES GAPS.tsv OUT.tsv : at every gap of yeltile's list, how far beside the table's place is the yellow line (nearest within 4 m), and where does the pavement end. + = into the driver's lanes
import sys,os; A=sys.argv[1:]; os.environ['TILES']=A[0]; sys.path[:0]=['.']; sys.argv=['x']; import csv,numpy as np,lapview as V
g=V.tiles(); R=[r for r in csv.DictReader(open('C:/Users/mcgee/PSXWork/batch1/from_lanes/uc_profile41c/profile_c7.tsv'),delimiter='\t') if r['yellow_x']]; f=open(A[2],'w',newline='\n'); f.write('road\tfrom_m\tto_m\tx\tz\tyellow found on %\tyellow beside its place ft (median, most)\tpavement ends beside the place ft (median, most)\n')
for q in csv.DictReader(open(A[1]),delimiter='\t'):
    v=[r for r in R if r['road']==q['road']]; s=np.array([float(r['station_m']) for r in v]); Y=np.array([[float(r['yellow_x']),float(r['yellow_z'])] for r in v]); u=np.arange(float(q['from_m']),float(q['to_m'])+.01,.5)
    X=np.stack([np.interp(u,s,Y[:,j]) for j in(0,1)],-1); a,b=max(0,u[0]-3),u[-1]+3; T=np.stack([np.interp([a,b],s,Y[:,j]) for j in(0,1)],-1); T=(T[1]-T[0])/np.hypot(*(T[1]-T[0])); N=np.array([T[1],-T[0]])   # right of the way of travel
    o=np.arange(-4,4.01,.05); G=X[None]+N*o[:,None,None]; C=V.game(G,u,g).astype(int); y=(C[...,0]>200)&(C[...,2]<90)&(C[...,1]>120); p=(abs(C[...,0]-66)<6)&(abs(C[...,1]-66)<6)|y|(C.min(-1)>230)
    d=[o[np.flatnonzero(y[:,k])[np.argmin(abs(o[np.flatnonzero(y[:,k])]))]] if y[:,k].any() else np.nan for k in range(len(u))]; d=np.array(d)/.3048
    e=[]
    for k in range(len(u)):
        h=np.flatnonzero(~p[:,k]&(o<3)); e.append(o[h].max()/.3048 if len(h) else np.nan)
    e=np.array(e); w=np.nanargmax(abs(d)) if np.isfinite(d).any() else 0
    r='%s\t%s\t%s\t%s\t%s\t%.0f\t%.1f %.1f\t%.1f %.1f'%(q['road'],q['from_m'],q['to_m'],q['x'],q['z'],100*np.isfinite(d).mean(),np.nanmedian(d) if np.isfinite(d).any() else np.nan,d[w],np.nanmedian(e) if np.isfinite(e).any() else np.nan,np.nanmax(e) if np.isfinite(e).any() else np.nan); print(r); f.write(r+'\n')

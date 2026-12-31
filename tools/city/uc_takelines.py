# uc/takelines.py DATA NEW_CITY.bytes : lists what another crew's street file changes against DATA's, section by section
import sys,os,shutil; sys.path[:0]=['uc','.']; import streetfile as F,numpy as np; from streetfile import at
D,NF=sys.argv[1:3]; T='uc/tl_tmp'; shutil.rmtree(T,ignore_errors=True); shutil.copytree(D,T,ignore=shutil.ignore_patterns('CityTracks','CityCheckpoints','city_*','*.json')); shutil.copy(NF,T+'/'+F.R+'charlotte_city.bytes'); a,b=F.Kit(D),F.Kit(T)
print('sections that differ',[t.decode() for t in a.S if a.S[t]!=b.S.get(t)],'| only in one',set(a.S)^set(b.S),'| counts',len(a.E),len(b.E),len(a.N),len(b.N)); print('nodes changed',[i for i in range(len(a.N)) if a.N[i]!=b.N[i]])
for i in range(len(a.E)):
    if a.E[i]!=b.E[i] or not np.array_equal(a.P[i],b.P[i]) or not np.array_equal(a.H.get(i,[0])[0],b.H.get(i,[0])[0]):
        P,Q=np.asarray(a.P[i]),np.asarray(b.P[i]); L=b.L(i); from shapely.geometry import LineString; far=max(LineString(P).distance(__import__('shapely').Point(q)) for q in Q); print(i,a.names[a.E[i][2]],'record same',a.E[i][:12]==b.E[i][:12],'points',len(P),'->',len(Q),'length %.1f -> %.1f'%(a.L(i),L),'ends',np.round(P[0]-Q[0],3),np.round(P[-1]-Q[-1],3),'moved at most %.2f m'%far,'heights',len(a.H[i][0]),'->',len(b.H[i][0]))
        for nm,Z in(('before',P),('after',Q)):
            s=np.arange(0,LineString(Z).length,2.); X=np.array([at(Z,x) for x in s]); w=np.unwrap(np.arctan2(*np.diff(X,axis=0).T[::-1])); print('  ',nm,'smallest radius %.0f m'%(2/max(abs(np.diff(w)).max(),1e-6)))
shutil.rmtree(T)

import sys,shapely; sys.path.insert(0,'.')
from regions import *
from ends import *
import shapely
W3=np.load(__import__('os').path.join(__import__('os').path.dirname(__file__),'brock_waypoints.npy')); J=json.load(open('mesh/brock_wide.json')); bk=json.load(open(R+'Assets/PSXRacing/Art/BlowingRock/brock_bank.json'))
V={}
for p in J['parts']:
    v=np.array(p['v']).reshape(-1,3); t=np.array(p['t']).reshape(-1,3); V.setdefault(p['m'],[]).append(v[t])
V={k:np.vstack(v) for k,v in V.items()}
lap=[(LineString(S.at(np.arange(S0-60,S0-.2,1.))),'before'),(LineString(S.at(np.arange(S1+.2,S1+80,1.))),'after')]
for l,nm in lap:
    B=l.buffer(5.5,cap_style=2)
    for k,T in V.items():
        c=T.mean(1); m=shapely.contains_xy(B,c[:,0],c[:,2]); 
        if m.any(): print(nm,k,m.sum(),'triangles within 5.5 m of the lap line past the end; heights',np.round([c[m,1].min(),c[m,1].max()],1),'at',np.round(c[m][0],1))
print('height of paint over its asphalt:')
from scipy.spatial import cKDTree
A=np.vstack([V['asphalt'].reshape(-1,3),V['gutter'].reshape(-1,3)]); K=cKDTree(A[:,[0,2]])
for k in('yellow','white'):
    q=V[k].reshape(-1,3); d,i=K.query(q[:,[0,2]],k=6); w=1/(d+.05)**2; y=(A[i,1]*w).sum(1)/w.sum(1); e=q[:,1]-y; print(k,np.round(np.percentile(e,[0,1,50,99,100]),3))
for nm,s_,sg in (('START',S0,1),('END',S1,-1)):
    C=S.at(s_); r=S.right(s_); t=np.array([-r[1],r[0]])*sg; Fr=[g for g in getattr(FULL,'geoms',[FULL])]
    for k in('floor','verge'):
        c=V[k].mean(1); a=(c[:,[0,2]]-C)@t; v=(c[:,[0,2]]-C)@r; m=(a<-1)&(a>-59)&(np.abs(v)<19); print(nm,k,m.sum(),np.round(np.unique(np.round(np.column_stack([a[m],v[m],c[m,1]])/5)*5,axis=0),0)[:14].tolist())

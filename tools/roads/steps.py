# open steps between two of my own pieces: walks every triangle side that no other triangle shares at the same height, looks 1 in across it, lists drops > 1 in with no upright face there
import sys,json,re,numpy as np,shapely
from collections import defaultdict
from soup import read,up,Top
from shapely.geometry import LineString
G=read('ground_b12.txt'); GR=Top(np.concatenate([v[up(v)] for k,v in G.items() if k[0].startswith('GroundN')])); OUT=Top(np.concatenate([v[up(v)] for k,v in G.items() if re.match(r'GroundN|SideRoad_\d|Road|Kerb',k[0])])); wp=np.array(json.load(open('wp.json'))); LL=LineString(wp[1935:2364][:,[0,2]])
IN=.0254
def built(f):
    d=json.load(open(f)); T=[];K=[]
    for p in d['parts']:
        if p['m'] in('white','yellow','ramp') or not p['t']: continue
        v=np.array(p['v'],float).reshape(-1,3).copy()
        if p['w']: w=np.array(p['w']); y,_=GR.at(v[:,[0,2]]); m=(w>0)&(y>-1e8); v[m,1]+=(y[m]-.07-v[m,1])*w[m]
        t=np.array(p['t']).reshape(-1,3); T.append(v[t]); K+=[p['m']]*len(t)
    return np.concatenate(T),np.array(K)
def steps(T,K,lim=1.0,ends=False):
    n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]); L=np.linalg.norm(n,axis=1)+1e-12; flat=up(T)&(np.abs(n[:,1])/L>.05); F=T[flat]; KF=K[flat]; top=Top(F)
    A=F[:,[0,1,2]].reshape(-1,3); B=F[:,[1,2,0]].reshape(-1,3); C=F.mean(1).repeat(3,0); kk=KF.repeat(3); q=np.round(np.stack([A,B]),3); key=[tuple(sorted((tuple(a),tuple(b)))) for a,b in zip(q[0].tolist(),q[1].tolist())]; c=defaultdict(int)
    for k in key: c[k]+=1
    solo=np.array([c[k]==1 for k in key])&(np.hypot(*(B-A)[:,[0,2]].T)>.02); A,B,C,kk=A[solo],B[solo],C[solo],kk[solo]; t=(B-A)[:,[0,2]]; h=np.hypot(*t.T); nn=np.c_[t[:,1],-t[:,0]]/h[:,None]; M=(A+B)/2; s=((C-M)[:,[0,2]]*nn).sum(1)>0; nn[s]*=-1
    m=np.maximum(1,(h/.25).astype(int)); i=np.repeat(np.arange(len(A)),m); a=np.concatenate([(np.arange(x)+.5)/x for x in m])[:,None]; P=A[i]+(B-A)[i]*a; o=P[:,[0,2]]+nn[i]*.012; y,_=top.at(o); z,_=OUT.at(o); g=np.maximum(y,z); drop=P[:,1]-g; bad=(drop>lim*IN)&(g>-1e8)
    # an upright (or steep) face at the edge closes it: any triangle that is not flat and spans the drop right there
    S=T[~flat]; sp=shapely.linestrings(np.concatenate([S[:,[0,1,2,0]][:,:,[0,2]]])) if len(S) else []; tr=shapely.STRtree(sp); b=np.nonzero(bad)[0]; pt=shapely.points(P[b][:,[0,2]]+nn[i][b]*.006); j,l=tr.query(pt,predicate='dwithin',distance=.02); lo=np.full(len(b),1e9); hi=np.full(len(b),-1e9); np.minimum.at(lo,j,S[l][:,:,1].min(1)); np.maximum.at(hi,j,S[l][:,:,1].max(1))
    shut=(lo<g[b]+.01)&(hi>P[b][:,1]-.015); b=b[~shut]; r=(P[b],nn[i][b],drop[b],g[b],kk[i][b],(h/m)[i][b]); hw=.5/m[i][b][:,None]; dv=(B-A)[i][b]; return r+(P[b]-dv*hw,P[b]+dv*hw) if ends else r
if __name__=='__main__':
    for f in sys.argv[1:]:
        T,K=built(f); P,N,D,g,k,l=steps(T,K); print(f,'open steps higher than 1 in with no face: %d places, %.0f m'%(len(P),l.sum())); import collections; print('  ',collections.Counter(k).most_common(6)); tr=shapely.STRtree(shapely.points(P[:,[0,2]])); lab=np.full(len(P),-1); n=0
        for i in range(len(P)):
            if lab[i]>=0: continue
            st=[i]; lab[i]=n
            while st:
                for j in tr.query(shapely.points(*P[st.pop()][[0,2]]).buffer(.8)):
                    if lab[j]<0: lab[j]=n; st.append(j)
            n+=1
        R=[]
        for q in range(n): m=lab==q; j=np.nonzero(m)[0][D[m].argmax()]; R.append((l[m].sum()*min(D[m].max(),.5),l[m].sum(),D[m].max()/IN,4*(1935+int(np.hypot(*(wp[1935:2364][:,[0,2]]-P[j][[0,2]]).T).argmin())),LL.distance(shapely.Point(*P[j][[0,2]])),P[j][0],P[j][2],collections.Counter(k[m]).most_common(2)))
        R.sort(key=lambda x:-x[0]); print('  ',n,'places'); [print('   %.1f m long, up to %.1f in at %d m, %.0f m beside (%.1f %.1f) %s'%(q[1:7]+(q[7],)) ) if False else print('   %.1f m long, up to %.1f in at %d m, %.0f m beside (%.1f %.1f) %s'%q[1:]) for q in R[:28]]

# islands: small pieces of leaf ground in the lawn, and lawn triangles so steep that the builder lays rock on them
import sys,json,numpy as np,shapely
import steps as S
from collections import defaultdict
d=json.load(open(sys.argv[1])); T=[];K=[];R=[]
for i,p in enumerate(d['parts']):
    if p['m'] not in('verge','floor'): continue
    v=np.array(p['v'],float).reshape(-1,3).copy(); w=np.array(p['w']); y,_=S.GR.at(v[:,[0,2]]); m=(w>0)&(y>-1e8); v[m,1]+=(y[m]-.07-v[m,1])*w[m]; t=np.array(p['t']).reshape(-1,3); T.append(v[t]); K+=[p['m']]*len(t); R+=[(i,j) for j in range(len(t))]
T=np.concatenate(T); K=np.array(K); n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]); L=np.linalg.norm(n,axis=1)+1e-12; ny=np.abs(n[:,1])/L; ar=L/2
face=ny<.05; kind=np.where(face,'face',np.where(ny<.66,'rock',np.where(K=='floor','leaf','lawn')))
e=defaultdict(list)
for i in np.nonzero(~face)[0]:
    q=[tuple(x) for x in np.round(T[i][:,[0,2]],2)]
    for a in range(3): e[tuple(sorted((q[a],q[(a+1)%3])))].append(i)
nb=defaultdict(set)
for v in e.values():
    for a in v:
        for b in v:
            if a!=b: nb[a].add(b)
seen=set(); out=[]
for i in np.nonzero((kind=='rock')|(kind=='leaf'))[0]:
    if i in seen: continue
    st=[i]; seen.add(i); C=[]
    while st:
        c=st.pop(); C.append(c)
        for b in nb[c]:
            if kind[b]==kind[i] and b not in seen: seen.add(b); st.append(b)
    a=ar[C].sum(); r=[kind[b] for c in C for b in nb[c] if kind[b]!=kind[i]]; c=T[C].mean((0,1)); 
    if .3<a<40: out.append((a,kind[i],4*(1935+int(np.hypot(*(S.wp[1935:2364][:,[0,2]]-c[[0,2]]).T).argmin())),S.LL.distance(shapely.Point(c[0],c[2])),c[0],c[2],len(C),{k:r.count(k) for k in set(r)},ny[C].min()))
out=[o for o in out if o[3]<45]; out.sort(key=lambda o:(o[1],o[2]))
for o in out: print('%s %5.1f m2 at %d m, %.0f m beside (%.1f %.1f), %d triangles, beside %s, steepest ny %.2f'%(o[1],o[0],*o[2:]))
if len(sys.argv)>2:   # leaf islands that touch nothing but lawn become lawn: the same triangles, heights and weights, another part
    seen=set(); mvd=defaultdict(list); tot=0
    for i in np.nonzero(kind=='leaf')[0]:
        if i in seen: continue
        st=[i]; seen.add(i); C=[]
        while st:
            c=st.pop(); C.append(c)
            for b in nb[c]:
                if kind[b]=='leaf' and b not in seen: seen.add(b); st.append(b)
        r=[kind[b] for c in C for b in nb[c] if kind[b]!='leaf']; a=ar[C].sum(); c0=T[C].mean((0,1))
        if a<40 and len(r)>=8 and set(r)=={'lawn'} and S.LL.distance(shapely.Point(c0[0],c0[2]))<45:
            print('to lawn: %.1f m2 at %.0f %.0f'%(a,c0[0],c0[2])); tot+=len(C); [mvd[R[c][0]].append(R[c][1]) for c in C]
    for i,J in mvd.items():
        p=d['parts'][i]; q=next(x for x in d['parts'] if x['m']=='verge' and x['k']==p['k']); t=np.array(p['t']).reshape(-1,3); mp={}
        for j in J:
            for a in t[j]:
                a=int(a)
                if a not in mp: mp[a]=len(q['v'])//3; q['v']+=p['v'][3*a:3*a+3]; q['u']+=p['u'][2*a:2*a+2]; q['w'].append(p['w'][a])
                q['t'].append(mp[a])
        p['t']=[int(x) for x in np.delete(t,J,0).ravel()]
    json.dump(d,open(sys.argv[2],'w',newline=''),separators=(',',':')); print('triangles moved',tot)

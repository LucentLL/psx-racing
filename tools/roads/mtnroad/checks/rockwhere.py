# rockwhere.py <stage> <wide.json> : every outcrop the builder will lay as rock (its own rule): where along the lap, how far out, size, slope
import sys,json,numpy as np; stg,f=sys.argv[1:3]; sys.argv=['x']
import lib; st=lib.Stage(stg); J=json.load(open(f)); P=np.array(st.P)[:,:2] if np.array(st.P).shape[1]==2 else np.array(st.P)[:,[0,2]]
up={}
def top(x):
    while up[x]!=x: up[x]=up[up[x]]; x=up[x]
    return x
T=[]
for p in J['parts']:
    if p['m'] not in('verge','floor'): continue
    v=np.array(p['v'],float).reshape(-1,3); t=np.array(p['t']).reshape(-1,3); a,b,c=v[t[:,0]],v[t[:,1]],v[t[:,2]]; n=np.cross(b-a,c-a); l=np.linalg.norm(n,axis=1); ok=l>1e-5; ny=np.abs(n[:,1])/np.maximum(l,1e-9)
    for i in np.where(ok&(ny<.66))[0]:
        k=[(round(q[0]*50),round(q[2]*50)) for q in (a[i],b[i],c[i])]
        for q in k: up.setdefault(q,q)
        up[top(k[1])]=top(k[0]); up[top(k[2])]=top(k[0]); T.append((k[0],l[i]/2,np.degrees(np.arccos(ny[i])),(a[i]+b[i]+c[i])/3))
G={}
for k,m,d,c in T: G.setdefault(top(k),[]).append((m,d,*c))
for g,q in sorted(G.items(),key=lambda kv:-sum(x[0] for x in kv[1])):
    q=np.array(q); s=q[:,0].sum(); me=(q[:,0]*q[:,1]).sum()/s; mo=q[:,1].max(); rock=not(s<15 or (J.get('wild') and (s<250 or me<57 or mo<62)))
    if s<120: break
    i=np.array([np.argmin(((P-c[[2,4]])**2).sum(1)) for c in q]); t=P[np.minimum(i+1,len(P)-1)]-P[np.maximum(i-1,0)]; t/=np.linalg.norm(t,axis=1)[:,None]; r=np.c_[t[:,1],-t[:,0]]; lat=((q[:,[2,4]]-P[i])*r).sum(1)
    print(f"{'ROCK ' if rock else 'earth'} {i.min()*4:5d} to {i.max()*4:5d} m {'R' if np.median(lat)>0 else 'L'} {np.abs(lat).min():4.1f} to {np.abs(lat).max():4.1f} m out, {q[:,3].max()-q[:,3].min():4.1f} m high, {s:5.0f} m2, mean {me:.0f}, most {mo:.0f} deg")

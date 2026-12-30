# uc/movelist.py OLDTILES NEWTILES OUT.tsv STEP RACE.json chain;chain : a freeway every STEP m, old against new (m from the map's line, + = left of the traffic): lanes' place is read as the pavement's edges, then the nearest concrete barrier, guardrail, column or wall and lamp post on each side, and the race route
import sys,os,json,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import tri; from chainsee import k
A,B,O,ST,RC,CH=sys.argv[1:7]; ST=float(ST); NM=tri.NM; C={}
def mesh(D,i,j):
    if (D,i,j) not in C: f=D+'/t%d_%d.bin'%(i,j); C[D,i,j]=dict(zip(NM,tri.meshes(f))) if os.path.exists(f) else {}
    return C[D,i,j]
r=json.load(open(RC)); 
def pts(o):
    if isinstance(o,list) and o and isinstance(o[0],dict) and 'x' in o[0]: return np.array([[p['x'],p.get('z',p.get('y'))] for p in o],float)
    if isinstance(o,dict):
        for v in o.values():
            q=pts(v)
            if q is not None and len(q)>50: return q
    return None
def cut(D,c,t,n,nm,w):   # u of everything of mesh nm within w m along the road
    o=[]
    for i,j in {(int(np.floor(v[0]/256)),int(np.floor(v[1]/256))) for v in (c-n*24,c,c+n*24)}:
        M=mesh(D,i,j).get(nm)
        if M is None or not len(M[0]): continue
        T=np.asarray(M[0])[:,:,[0,2]]; d=T-c; a=d@t; u=d@n; z=(a.min(1)<w)&(a.max(1)>-w)&(np.abs(u).min(1)<24); 
        if nm=='roads':
            for q,v in zip(a[z],u[z]):   # crossing of the line a=0
                x=[v[p]+(v[(p+1)%3]-v[p])*(-q[p])/(q[(p+1)%3]-q[p]) for p in range(3) if (q[p]<0)!=(q[(p+1)%3]<0)]
                if len(x)>1: o.append((min(x),max(x)))
        else: o+=[(v.min(),v.max()) for q,v in zip(a[z],u[z])]
    o.sort(); m=[]
    for a,b in o:
        if m and a<=m[-1][1]+.05: m[-1][1]=max(m[-1][1],b)
        else: m.append([a,b])
    return m
print({q:type(v).__name__+(str(len(v)) if hasattr(v,'__len__') else '') for q,v in r.items()} if isinstance(r,dict) else type(r)); R=pts(r); print('route points',None if R is None else len(R)); out=[]
for ch in CH.split(';'):
    m0=0.
    for e in map(int,ch.split(',')):
        p=np.asarray(k.P[e],float); s=np.r_[0,np.cumsum(np.hypot(*np.diff(p,axis=0).T))]; g=lambda v:np.array([np.interp(v,s,p[:,0]),np.interp(v,s,p[:,1])])
        for a in np.arange(np.ceil(m0/ST)*ST-m0,s[-1],ST):
            c=g(a); t=g(min(a+4,s[-1]))-g(max(a-4,0)); t/=np.hypot(*t); n=np.array([-t[1],t[0]]); row=[ch.split(',')[0],round(m0+a),e,round(a),round(c[0]),round(c[1]),k.E[e][5]]
            for D in(A,B):
                rd=[q for q in cut(D,c,t,n,'roads',.1) if q[0]<3 and q[1]>-3]; row+=[round(rd[0][1],1),round(rd[0][0],1)] if rd else ['','']
                for nm,w in(('barriers',2.),('guardrails',2.5),('structure',12.),('lampPosts',30.)):
                    q=cut(D,c,t,n,nm,w); lf=[x[0] for x in q if x[0]>3]; rt=[x[1] for x in q if x[1]<-3]; row+=[round(min(lf),1) if lf else '',round(max(rt),1) if rt else '']
            if R is not None:
                d=R-c; z=np.abs(d@t)<6; u=(d@n)[z]; u=u[np.abs(u)<15]; row+=[round(float(np.median(u)),1) if len(u) else '']
            else: row+=['']
            out.append(row)
        m0+=s[-1]
H=['chain','m','piece','s','x','z','lanes']+[w+'_'+q for w in('old','new') for q in('road_L','road_R','barrier_L','barrier_R','rail_L','rail_R','wall_L','wall_R','lamp_L','lamp_R')]+['route']
open(O,'w').write('\t'.join(H)+'\n'+''.join('\t'.join(map(str,r))+'\n' for r in out)); print(len(out),'rows')

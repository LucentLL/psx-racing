# uc/planjoints.py DATA_BEFORE DATA_NEW piece,piece.. : sideways step of the lane plan's outer edges at every joint of the named pieces where two streets run on straight, before and after, in feet. No program run needed.
import sys,collections,numpy as np; sys.path[:0]=['uc','.']; import streetfile as F; from streetfile import at
CH=[int(q) for q in sys.argv[3].split(',')]
def go(d):
    k=F.Kit(d); A=k.lane['laneplan_read'][0]; n=collections.defaultdict(list); out={}
    for i in range(len(k.E)):
        for q in set(k.E[i][:2]): n[q].append(i)
    def edge(i,node):
        L=k.L(i); r=k.lrec(A[i],L)[1]; a=k.E[i][0]==node; P=k.P[i]; s=0 if a else L; p=np.asarray(P[0] if a else P[-1],float); f=lambda x:np.asarray(at(P,x),float); u=f(min(6,L))-p if a else p-f(max(L-6,0)); u=u/np.hypot(*u); nl=np.array([-u[1],u[0]])
        if r is None: return p,u,None,a
        x=np.array(r[0]); v=r[1]; return p,u,(p+nl*float(np.interp(s,x,v[:,0]))/100,p-nl*float(np.interp(s,x,v[:,1]))/100),a
    for i in CH:
        if i>=len(k.E): continue
        for node in k.E[i][:2]:
            p,u,e,a=edge(i,node)
            for j in n[node]:
                if j==i: continue
                _,w,g,b=edge(j,node); oi=u if a else -u; oj=w if b else -w
                if oi@oj>-.85: continue          # the two leave the crossing in opposite directions
                v=None
                if e and g:
                    nl=np.array([-u[1],u[0]]); g=g if w@u>0 else g[::-1]; v=[round(float((q-r)@nl)*3.28084,1) for q,r in zip(e,g)]
                out[tuple(sorted((i,j)))+(node,len(n[node]))]=v
    return out,k
a,_=go(sys.argv[1]); b,k=go(sys.argv[2]); print('pieces, crossing, streets there | place | step left, right in ft: before -> new')
for q in sorted(b): print(q,tuple(round(float(v)) for v in k.N[q[2]][:2]),a.get(q),'->',b[q])

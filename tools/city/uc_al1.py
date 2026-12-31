# uc/al1.py DATA_IN s0 s1 PLAN.json [DATA_OUT] : where the traced road is cut into surfaces of at most 250 m: cut lines clear of side streets and openings; a node on each half in every surface (cut into the street pieces). DATA_OUT = a temporary folder (Kit.save)
import sys,json,numpy as np; sys.path[:0]=['uc','.']; A=sys.argv; sys.argv=[A[0],A[1],A[2],A[3]]; from ow2net import *; sys.argv=A
MB='C:/Users/mcgee/PSXWork/batch1/from_medians/albemarle/'; DR=json.load(open(MB+'driveways.json')); CR=json.load(open(MB+'crossings.json'))
ne={}
for i,e in enumerate(k.E): ne.setdefault(e[0],[]).append(i); ne.setdefault(e[1],[]).append(i)
nm=lambda i:k.names[k.E[i][2]]; P=np.array([n[:2] for n in k.N]); lo=M.min(0)-60; hi=M.max(0)+60; c=[i for i in range(len(P)) if (P[i]>lo).all() and (P[i]<hi).all()]; q=dict(zip(c,sy(P[c])))
al=[i for i in range(len(k.E)) if k.E[i][3]==4 and nm(i).startswith('Albemarle') and any(x in q and np.isfinite(q[x][0]) for x in k.E[i][:2])]; on={x for i in al for x in k.E[i][:2] if x in q and np.isfinite(q[x][0]) and s0-1<q[x][0]<s1+1}
bad=[(2812,2852),(3248,3292),(3364,3408),(3482,3518),(3652,3692),(3928,3978)]   # stations no cut may stand near: (from, to); first the mouths of streets the map lacks (read on the photo)
for x in on:
    o=[i for i in ne[x] if not nm(i).startswith('Albemarle')]
    if o: bad.append((q[x][0]-(48 if any(k.E[i][3]>=1 for i in o) else 25),q[x][0]+(48 if any(k.E[i][3]>=1 for i in o) else 25)))
for r in DR:
    a=sy([r['p0'],r['p1']])[:,0]
    if np.isfinite(a).all() and a.max()>s0-20 and a.min()<s1+20: g=6 if 'apron' in r['kind'] else 16; bad.append((a.min()-g,a.max()+g))
for r in CR['crosswalks']+CR['stop_bars']:
    a=sy([r['p0'],r['p1']])[:,0]
    if np.isfinite(a).all(): bad.append((a.min()-12,a.max()+12))
free=[s for s in np.arange(s0+5,s1-4.9,1.) if not any(a<=s<=b for a,b in bad)]+[s1]; best={s0:(0,None)}
for s in free:
    o=[(v+((s-a-190)/60.)**2+(0 if len([x for x in on if a<q[x][0]<s])>1 else .5),a) for a,(v,_) in best.items() if 60<=s-a<=250]
    if o: best[s]=min(o)
s=s1; C=[s1]
while best[s][1] is not None: s=best[s][1]; C.append(s)
C=C[::-1]; print(len(C)-1,'surfaces, cuts at',[round(x) for x in C]); plan=[]
half=lambda x:0 if q[x][1]<8 else 1
for a,b in zip(C,C[1:]):
    g=[x for x in on if a<q[x][0]<b]; new=[]
    for h in(0,1):
        if any(half(x)==h for x in g): continue
        t=.5*(a+b)+(3. if h else 0); e=None
        for i in al:   # the piece of this half that runs over the place
            c_=cum(k.P[i]); S_=np.arange(2.,c_[-1]-2.,1.)
            if len(S_)<3: continue
            X=sy(np.array([F.at(k.P[i],v) for v in S_])); w=np.isfinite(X[:,0])
            if not w.any() or not X[w,0].min()<=t<=X[w,0].max(): continue
            j=int(np.nanargmin(abs(X[:,0]-t)))
            if (X[j,1]>8)!=bool(h): continue
            e=i; n,f=k.split(i,float(S_[j])); q[n]=X[j]; al.append(f); on.add(n); g.append(n); new.append(n); break
        assert e is not None,(a,b,h)
    plan.append(dict(s0=float(a),s1=float(b),nodes=sorted(int(x) for x in g),new=new)); print('%.0f to %.0f (%.0f m)'%(a,b,b-a),'nodes',sorted(g),'new',new)
json.dump(plan,open(A[4],'w'))
if len(A)>5: k.save(A[5],[])

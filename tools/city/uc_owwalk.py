# uc/owwalk.py DATA_IN LAYTMP PIECES : sidewalk and planting strip along a traced road, from the survey's own walk and pavement polygons, measured out from the surveyed curb
import sys,struct,collections,numpy as np,shapely,importlib.util as iu; sys.path[:0]=['uc','.']; import streetfile as F; from streetfile import at,cum; from shapely.geometry import LineString,Point
_s=iu.spec_from_file_location('sv152','C:/Users/mcgee/PSXWork/ground/j145/uc/svx.py'); SV=iu.module_from_spec(_s); _s.loader.exec_module(SV)
k=F.Kit(sys.argv[1]); PC=[int(x) for x in sys.argv[3].split(',')]; A=np.vstack([k.P[e] for e in PC]); x0,z0=A.min(0)-60; x1,z1=A.max(0)+60
rw=SV.load('C:/Users/mcgee/PSXWork/county_pavement_2026-11-27/Impervious_RightOfWay.gpkg','Impervious_RightOfWay',x0,z0,x1,z1,('subtheme',)); print(collections.Counter(s for g,s in rw)); U=shapely.union_all([g for g,s in rw if s=='Edge-of-Pavement']).buffer(.05).buffer(-.05); W=shapely.union_all([g for g,s in rw if 'alk' in s])
def med(v,w):   # nearest known values into openings of at most 40 m, then the middle of three
    v=list(v); n=len(v); o=v[:]
    for i in range(n):
        if v[i][1]<=0:
            a=next((j for j in range(i-1,max(-1,i-5),-1) if v[j][1]>0),None); b=next((j for j in range(i+1,min(n,i+5)) if v[j][1]>0),None)
            if a is not None and b is not None and b-a<=5: o[i]=v[a] if i-a<=b-i else v[b]
            elif (a is not None and i-a<=2 and b is None) or (b is not None and b-i<=2 and a is None): o[i]=v[a if a is not None else b]
    return [tuple(sorted(o[max(0,i-1):i+2],key=lambda q:q[0])[len(o[max(0,i-1):i+2])//2]) if o[i][1]>0 and all(q[1]>0 for q in o[max(0,i-1):i+2]) else o[i] for i in range(n)]
def edge(c,d,U):   # how far the pavement goes from c in direction d
    r=LineString([c,c+d*30]).intersection(U); r=[q for q in getattr(r,'geoms',[r]) if q.geom_type=='LineString' and q.distance(Point(c))<.6]
    return max(np.hypot(*(np.array(q)-c)) for h in r for q in h.coords) if r else None
def across(c,m,sg,U,W,most):   # (12-31) strip and walk behind the curb, measured square to the CURB: beside a turn lane that swings away the slanted cut made 1.7 m of walk 3 m wide
    d=sg*m; t=np.array([m[1],-m[0]]); ed=edge(c,d,U)
    if ed is None: return (0.,0.)
    q=[(c+t*v,edge(c+t*v,d,U)) for v in(-1.5,1.5)]; n=d
    if all(e is not None and abs(e-ed)<4 for _,e in q): u=(q[1][0]+d*q[1][1])-(q[0][0]+d*q[0][1]); u=u/np.hypot(*u); n=np.array([-u[1],u[0]]); n=n if n@d>0 else -n
    o=c+d*ed; w=LineString([o-n*.3,o+n*12.]).intersection(W); w=[sorted(float((np.array(q)-o)@n) for q in h.coords) for h in getattr(w,'geoms',[w]) if h.geom_type=='LineString' and h.length>.5]
    if not w or ed>most: return (0.,0.)
    a_,b_=min((x[0],x[-1]) for x in w); return (max(0.,round(a_,1)) if a_>.6 else 0.,round(min(3.,b_-max(a_,0)),1))
def steady(c,t,m,sg):   # a concrete path across the planting strip is no walk at the curb (Tryon S 5,111: the walk swung out and back round it): the middle of five places 2.5 m apart
    r=across(c,m,sg,U,W,14); q=[x for x in (across(c+t*v,m,sg,U,W,14) for v in(-5,-2.5,2.5,5)) if x[1]>0]+([r] if r[1]>0 else [])
    if len(q)<4 or r[1]<=0: return r
    a=sorted(x[0] for x in q)[len(q)//2]; return r if abs(r[0]-a)<.8 else min(q,key=lambda x:abs(x[0]-a))
CURB=len(sys.argv)>4   # (4th argument) the road has a curb on the photo all along: a side without a walk keeps the curb alone
def curbside(e,lone): return (CURB and not lone,CURB)
def twin(e):   # the other half of the street: another one-way piece of the same name left of this one, within 30 m
    P=k.P[e]; L=k.L(e); mid=np.array(P).mean(0); near=[LineString(k.P[q]) for q in range(len(k.E)) if q!=e and k.E[q][2]==k.E[e][2] and k.E[q][4]&2 and np.hypot(*(np.array(k.P[q]).mean(0)-mid))<600]; hit=0
    for f_ in(.2,.5,.8):
        c=np.array(at(P,L*f_)); t=np.array(at(P,min(L*f_+1,L)))-np.array(at(P,max(L*f_-1,0))); t/=np.hypot(*t); m=np.array([-t[1],t[0]]); ray=LineString([c+m*2,c+m*30]); hit+=any(ray.intersects(q) for q in near)
    return hit>=2
for e in PC:
    n,s0,b,p=k.strip[e]; P=k.P[e]; L=k.L(e); R=[[],[]]
    for i in range(n):
        s=min(max(s0+10*i,.5),L-.5); c,u,v=[np.array(at(P,q)) for q in(s,min(s+1,L),max(s-1,0))]; t=(u-v)/np.hypot(*(u-v)); m=np.array([-t[1],t[0]])
        for sd,sg in((0,1),(1,-1)):
            R[sd].append(steady(c,t,m,sg))
    lone=bool(k.E[e][4]&2) and k.E[e][3]>=3 and twin(e)   # (12-31) a one-way street by itself (Tryon 4,316 to 5,165) has a walk and a curb on its left too
    if lone: R[0]=[(0.,0.)]*n
    R=[med(r,None) for r in R]; q=b''.join(bytes(int(round(10*v)) for v in(R[0][i][0],R[1][i][0],R[0][i][1],R[1][i][1])) for i in range(n)); k.strip[e]=(n,s0,q,p); wd=[float(np.median([x[1] for x in r if x[1]>0])) if any(x[1]>0 for x in r) else 0. for r in R]
    cu=curbside(e,lone); k.walk[e]=struct.pack('<HfbbBB',n,s0,int(wd[0]>0 or cu[0]),int(wd[1]>0 or cu[1]),int(round(10*wd[0])),int(round(10*wd[1])))+b''.join(bytes((int(round(10*R[0][i][1])),int(round(10*R[1][i][1])))) for i in range(n)); print(e,'left',R[0][::3],'right',R[1][::3])
# (12-31) the side legs at the signals (uc/legs.py): their walks from the survey too, out to where the leg meets the old street; there today's width at the curb
import os,json
if len(sys.argv)>5 and os.path.exists(sys.argv[5]):
    import legs as LG
    LS=[l for l in json.load(open(sys.argv[5])) if not l.get('short')]; q=np.vstack([np.array(l['P']) for l in LS]+[A]); x0,z0=q.min(0)-60; x1,z1=q.max(0)+60
    rw=SV.load('C:/Users/mcgee/PSXWork/county_pavement_2026-11-27/Impervious_RightOfWay.gpkg','Impervious_RightOfWay',x0,z0,x1,z1,('subtheme',)); U=shapely.union_all([g for g,s in rw if s=='Edge-of-Pavement']).buffer(.05).buffer(-.05); W=shapely.union_all([g for g,s in rw if 'alk' in s]); shapely.prepare(U); shapely.prepare(W)
    for l in LS:
        PL=np.array(l['P']); TO=l.get('to',l['row'])
        for e in dict.fromkeys([l['first'],l['last']]+[int(x) for x in l['force']]):
            if e in PC: continue
            n,s0,b,p=k.strip[e]; b=bytearray(b); P=k.P[e]; L=k.L(e); R=[[],[]]; TT=[]; w0=k.walk[e]; old=[tuple(w0[10+2*i:12+2*i]) for i in range((len(w0)-10)//2)]
            for i in range(n):
                s=min(max(s0+10*i,.5),L-.5); c,u,v=[np.array(at(P,q)) for q in(s,min(s+1,L),max(s-1,0))]; t=(u-v)/np.hypot(*(u-v)); m=np.array([-t[1],t[0]]); lt,ly=LG.on(PL,c[None]); lt=float(lt[0]) if abs(float(ly[0]))<4 else 999.; TT.append(lt); _,ln=LG.frame(PL,min(max(lt,0),LG.cum(PL)[-1]-.5)); same=float(m@ln[0])>0
                for sd,sg in((0,1),(1,-1)):
                    if lt>TO+.5 or l.get('inner') and ((l['inner']=='L')==(same==(sg>0))): R[sd].append((0.,0.)); continue
                    R[sd].append(across(c,m,sg,U,W,19))
            k_=[i for i in range(n) if TT[i]<=TO+.5]; R=[med(r,None) for r in R]
            for i in k_: b[4*i:4*i+4]=bytes(min(255,int(round(10*v))) for v in(R[0][i][0],R[1][i][0],R[0][i][1],R[1][i][1]))
            nx=[i for i in range(n) if TT[i]>TO+.5 and (i-1 in k_ or i+1 in k_)]
            for i in nx:
                if i<len(old): b[4*i:4*i+4]=bytes((0,0,old[i][0] if R[0][i-1 if i-1 in k_ else i+1][1]>0 else 0,old[i][1] if R[1][i-1 if i-1 in k_ else i+1][1]>0 else 0))
            k.strip[e]=(n,s0,bytes(b),p); print('LEG',l['name'],l['side'],e,'inner',l.get('inner'),'rows',len(k_),'of',n,'left',[tuple(float(x) for x in R[0][i]) for i in k_[::2]],'right',[tuple(float(x) for x in R[1][i]) for i in k_[::2]])
    # the pieces that lie wholly inside a traced surface (turn lanes at an island, short links): no row there meant 'no walk', and the walk stopped beside them
    import olblock as O; own=set(json.load(open(os.environ.get('OWROAD','albemarle')=='albemarle' and 'uc/ow117/al_own.json' or 'uc/tr/al_own.json'))); done=set(PC)|{e for l in LS for e in [l['first'],l['last']]+[int(x) for x in l['force']]}
    for b_ in O.read(sys.argv[1]+'/CityPlan/charlotte_outlines.bytes')[1]:
        if b_['own'] not in own: continue
        for e in b_['inside']:
            if e in done or not k.strip[e][0]: continue
            done.add(e); n,s0,b,p=k.strip[e]; P=k.P[e]; L=k.L(e); R=[[],[]]
            for i in range(n):
                s=min(max(s0+10*i,.5),L-.5); c,u,v=[np.array(at(P,q)) for q in(s,min(s+1,L),max(s-1,0))]; t=(u-v)/np.hypot(*(u-v)); m=np.array([-t[1],t[0]])
                for sd,sg in((0,1),(1,-1)): R[sd].append(across(c,m,sg,U,W,14))
            k.strip[e]=(n,s0,b''.join(bytes(min(255,int(round(10*v))) for v in(R[0][i][0],R[1][i][0],R[0][i][1],R[1][i][1])) for i in range(n)),p); print('INSIDE',e,'left',[tuple(float(x) for x in q) for q in R[0]],'right',[tuple(float(x) for x in q) for q in R[1]])
k.save(sys.argv[2],[])

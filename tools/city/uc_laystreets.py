# uc/laystreets.py DATA_IN DATA_OUT ORDER,ORDER,.. LOG.json : lays missing side streets of missing_checked.tsv into the street file (on paper; no bake)
# line: the state's center line, pulled into the middle of the county's surveyed pavement; width: the survey; height: the main road's at the mouth, the ground after 25 m (lidar)
# far end: our own street if the line reaches one within REACH m (joins it), else the street's own end, else the cross street nearest to 150 m, else 150 m; an end that joins nothing gets a round turnaround
# divided main road: the street begins at the near roadway; a link crosses the median where the state's line does. A divided side street becomes one wide piece (its divider is MEDIANS'), unless our file already has the two halves at the crossing (then two one-way pieces)
# a piece is cut once per pass, so the work runs in passes. Names are written out.
import sys,os,csv,json,pickle,collections; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; import streetfile as F,numpy as np,shapely; from dem import dem
exec(open('uc/st6a.py').read().split("if __name__")[0].replace('print(','(lambda *a:None)(')); exec(open('uc/smooth6.py').read())
import soft_lots as SLT
src,dst,ORD,LOG=sys.argv[1:5]; REACH=460.; TMP='D:/Claude Code/scratch_1224/ground/t145/laytmp'; H_=np.hypot
W2={'Rd':'Road','Dr':'Drive','Bv':'Boulevard','Blvd':'Boulevard','Py':'Parkway','Pkwy':'Parkway','Av':'Avenue','Ave':'Avenue','Wy':'Way','Cr':'Circle','Cir':'Circle','Tl':'Trail','Ct':'Court','Ln':'Lane','Pl':'Place','St':'Street','Hy':'Highway','Ext':'Extension','Tr':'Terrace','Al':'Alley'}
full=lambda s:' '.join(W2.get(w,w) if i else w for i,w in enumerate(s.split()))
R,Ge=pickle.load(open('C:/Users/mcgee/PSXWork/ground/ncdot/clt.pkl','rb')); SG=[(i,np.asarray(p,float)[:,:2]) for i,g in enumerate(Ge) for p in g if len(p)>1 and R[i]['RouteClass'] not in('80','81','1')]; SG=[(i,p) for i,p in SG if cum(p)[-1]>.5]; SLN=[LineString(p) for _,p in SG]; ST=shapely.STRtree(SLN)
key=lambda p:(int(round(p[0])),int(round(p[1]))); NODE=collections.defaultdict(list)
for j,(i,p) in enumerate(SG): NODE[key(p[0])].append((j,0)); NODE[key(p[-1])].append((j,1))
def at_node(p): x,z=key(p); return [q for a in(-1,0,1) for b in(-1,0,1) for q in NODE.get((x+a,z+b),[])]
BP=[shapely.Polygon(q) for q in SLT.read_buildings(r'C:\Users\mcgee\PSXLab\Assets\PSXRacing\Resources\charlotte_bld.bytes') if len(q)>2]; BP=[q if q.is_valid else q.buffer(0) for q in BP]; BT=shapely.STRtree(BP)
CH={r['order']:r for r in csv.DictReader(open('uc/missing_checked.tsv',encoding='utf-8'),delimiter='\t')}; nm_=lambda j:R[SG[j][0]]['StreetName']; rt=lambda j:R[SG[j][0]]['RouteID']
def outward(p,name,M,street=''):
    """the state's features that leave the main road at the mouth p, each as a point list from the main road outward"""
    o=[]; J=[int(j) for j in ST.query(p.buffer(14),predicate='intersects')]; I=[j for j in J if nm_(j)==name] or sorted([j for j in J if full(nm_(j))!=street and SLN[j].distance(p)<9 and max(M.distance(Point(c)) for c in SG[j][1])>25],key=lambda j:SLN[j].distance(p))[:1]
    for j in I:
        q=SG[j][1]; d=[M.distance(Point(q[0])),M.distance(Point(q[-1]))]; q=q if d[0]<=d[1] else q[::-1]
        if max(d)<14 and cum(q)[-1]<40: continue            # the bit between the two roadways
        o.append((int(j),q))
    return o
def follow(j,q):
    """goes on along the same street over the state's crossings: line, and for every crossing passed its distance and whether another street is there"""
    P=[q]; used={j}; X=[]; L=cum(q)[-1]; name=nm_(j)
    while L<REACH:
        e=q[-1]; c=[(k,s) for k,s in at_node(e) if k not in used]; oth=[k for k,s in c if nm_(k)!=name]; mine=[]
        d=q[-1]-at(q,max(0,cum(q)[-1]-8)) if False else q[-1]-at(q,np.array([max(0,cum(q)[-1]-8)]))[0]; d/=H_(*d)+1e-9
        for k,s in c:
            if nm_(k)!=name: continue
            v=SG[k][1] if s==0 else SG[k][1][::-1]; u=at(v,np.array([min(8,cum(v)[-1])]))[0]-v[0]; u/=H_(*u)+1e-9; mine.append((float(u@d),k,v))
        X.append((L,bool(oth),bool(mine))); mine=[m for m in mine if m[0]>.2]
        if not mine:      # the street goes on straight under another name
            for k,s in c:
                v=SG[k][1] if s==0 else SG[k][1][::-1]; u=at(v,np.array([min(8,cum(v)[-1])]))[0]-v[0]; u/=H_(*u)+1e-9
                if u@d>.94: mine.append((float(u@d),k,v))
        if not mine: break
        _,k,q=max(mine,key=lambda m:m[0]); used.add(k); P.append(q[1:]); q=np.vstack([P[-2][-1:],q[1:]]); L+=cum(q)[-1]
    return np.vstack(P),X
def pair_mean(A,B):
    """middle of the two halves of a divided street, as far as both run beside each other; then the one that goes on"""
    s=np.arange(0,cum(A)[-1],4.); X=at(A,s); lb=LineString(B); Y=[]; w=0.
    for x in X:
        p=Point(x); d=lb.distance(p); t=lb.project(p)
        if d>30 or (t>=lb.length-.1 and d>4): Y.append(x if not Y or w==0 else x); continue
        w=max(w,d); y=np.array(lb.interpolate(t).coords[0]); Y.append((x+y)/2)
    return np.array(Y),w
USED={}; NEWP={}      # piece laid in this run -> its place in the list
class Lay:
    def __init__(k_,d): k_.k=F.Kit(d); k_.LN=[LineString(p) for p in k_.k.P]; k_.T=shapely.STRtree(k_.LN); k_.new=[]
    def h(s,e,x):
        if e in s.k.H: y=s.k.H[e][0]; return float(np.interp(x,np.linspace(0,s.k.L(e),len(y)),y))/100
        return float(dem(*at(s.k.P[e],np.array([x]))[0]))
    def nodeh(s,n):
        v=[s.h(i,0. if e[0]==n else s.k.L(i)) for i,e in enumerate(s.k.E) if n in e[:2]]; return float(np.mean(v))
    def use(s,n): return [i for i,e in enumerate(s.k.E) if n in e[:2]]
    def getnode(s,e,x,near=5.):
        """node of piece e at distance x: an existing one within near m, else a cut (None = this piece was cut in this pass already)"""
        k=s.k; L=k.L(e); a,b=k.E[e][:2]
        if min(x,L-x)<=near or L<2*near: return a if x<L-x else b
        if e in {c[0] for c in k.cuts} or e>=s.e0: return None
        return k.split(e,float(x))[0]
def sidewalks(Q,W):
    """(left, right) width of the sidewalk: 1.8 m where the survey has one beside the curb on more than half of the way, else none"""
    L=cum(Q)[-1]; s=np.arange(24,max(25,L-8),6.); X=at(Q,s); d=at(Q,s+1)-at(Q,s-1); d/=H_(*d.T)[:,None]+1e-9; n=np.c_[-d[:,1],d[:,0]]; b=LineString(Q).buffer(30).bounds; sw=[shapely.make_valid(g) for t,_,g in G.query(*b) if t=='Sidewalk']; o=[]
    if not sw: return 0,0
    sw=unary_union(sw); shapely.prepare(sw); A=np.array(W)
    for sg,c in((1,1),(-1,2)):
        e=np.abs(np.interp(s,A[:,0],A[:,c])); o.append(1.8 if shapely.intersects(shapely.linestrings(np.stack([X+n*sg*(e+.2)[:,None],X+n*sg*(e+5)[:,None]],1)),sw).mean()>.5 else 0)
    return tuple(o)
def ground(Q,h0,h1=None):
    L=cum(Q)[-1]; nq=max(2,int(round(L/10))+1); t=np.linspace(0,L,nq); s=np.arange(0,L+.01,1.); g=np.array([float(dem(*at(Q,np.array([x]))[0])) for x in s]); g=np.convolve(np.pad(g,6,'edge'),np.ones(13)/13,'valid'); g=np.interp(t,s,g); y=g+(h0-g[0])*np.clip(1-t/25,0,1)
    if h1 is not None: y+=(h1-g[-1])*np.clip(1-(L-t)/25,0,1)
    dt=np.abs(t[:,None]-t[None,:]); u=(y[None,:]-.12*dt).max(1); u=np.minimum(u,h0+.12*t)
    if h1 is not None: u=np.minimum(u,h1+.12*(L-t))
    return u,g
def crosspoint(s,line,street,p,rad=70,any_=False):
    """where the line (extended toward the main road) crosses the main road's pieces: [(piece, distance, point)], near one first"""
    o=[]
    for i in s.T.query(p.buffer(rad)):
        i=int(i); e=s.k.E[i]
        if s.k.names[e[2]]!=street and not(any_ and e[3]>=2 and not e[4]&1): continue
        x=s.LN[i].intersection(line)
        for q in getattr(x,'geoms',[x]):
            if q.geom_type=='Point' and not q.is_empty: o.append((q.distance(p),i,s.LN[i].project(q),q))
    o.sort(key=lambda v:v[0]); return o if o or any_ else crosspoint(s,line,street,p,rad,True)
def twin(s,f,street,p,r,o,way):
    """both halves of the divided side street meet the main road at crossings our file has already, each with its own one-way street behind it: two one-way pieces, joined where the state's halves join"""
    k=s.k; N=[]
    for v in f[:2]:
        q=v[1]; d=at(q,np.array([12.]))[0]-q[0]; d/=H_(*d); c=crosspoint(s,LineString(np.vstack([q[0]-d*60,at(q,np.array([25.]))])),street,p)
        if not c: return None
        _,e,x,g=c[0]; n=min(k.E[e][:2],key=lambda n:H_(k.N[n][0]-g.x,k.N[n][1]-g.y)); 
        if H_(k.N[n][0]-g.x,k.N[n][1]-g.y)>9 or not any(k.E[i][4]&2 and k.names[k.E[i][2]]!=street for i in s.use(n)): return None
        N.append(n)
    if N[0]==N[1]: return None
    A,B=f[0][1],f[1][1]; m,gap=pair_mean(A,B); u=at(A,np.array([20.]))[0]-A[0]; w=B[0]-A[0]; right=1 if u[0]*w[1]-u[1]*w[0]<0 else 0    # seen outward: the right half leaves the main road
    la,lb=LineString(A),LineString(B); s_=np.arange(20,min(la.length,200),2.); dd=np.array([lb.distance(la.interpolate(x)) for x in s_]); j=np.flatnonzero(dd<4.); e=float(s_[j[0]]) if len(j) else 150.; e=min(e,max(la.length,lb.length)-28.,min(la.length,lb.length)-1); USED.update({v[0]:o for v in f[:2]})
    J=(np.array(la.interpolate(e).coords[0])+np.array(lb.interpolate(lb.project(la.interpolate(e))).coords[0]))/2; nj=k.node(J,0); G_=[]
    for z,(v,n) in enumerate(zip(f[:2],N)):
        q=v[1]; q=at(q,np.arange(0,LineString(q).project(Point(J))+.01,2.)); n0=np.array(k.N[n][:2]); q=q[[H_(*(x-n0))>14 and H_(*(x-J))>16 and i*2>LineString(q).project(Point(n0)) for i,x in enumerate(q)]]; q=smooth(np.vstack([n0,q,J]),5.); q[0]=n0; q[-1]=J; q=thin(q); out=z==right
        try: ed=edges(q); rr=ed[3]; W=[[float(a),float(np.clip(np.nan_to_num(b[0],nan=4.),2.2,7)),float(-np.clip(np.nan_to_num(-b[1],nan=4.),2.2,7))] for a,b in zip(ed[0],rr)]
        except Exception: W=[[0,4.,-4.],[999,4.,-4.]]
        ob=LineString(f[1-z][1]); ms=[ob.distance(Point(at(q,np.array([a]))[0]))/2 for a,_,_ in W]
        W=[[a,(min(l,g-.05) if out else l),(-min(-r_,g-.05) if not out else r_)] for (a,l,r_),g in zip(W,ms)]      # the inner edge ends in the middle between the halves
        W=[[a,max(1.7,l),-max(1.7,-r_)] for a,l,r_ in W]
        if not out: q=q[::-1]; L=cum(q)[-1]; W=[[L-a,-r_,-l] for a,l,r_ in W[::-1]]
        g=k.street(n if out else nj,q,nj if out else n,full(r['name']),1,(1,0,0x01,0,0),W,oneway=True,speed=40,way=way[0],walk=(0,1.8)); way[0]+=1; G_.append(g); NEWP[g]=o; hh=s.nodeh(n); y,gr=ground(at(A if z==0 else B,np.arange(0,e+.1,2.)),hh); y=y if out else y[::-1]; k.H[g]=(np.round(100*np.interp(np.linspace(0,1,max(2,int(round(k.L(g)/10))+1)),np.linspace(0,1,len(y)),y)).astype(int),[])
    # behind the join: one street to the round end
    line=m if LineString(m).length>e+20 else A if la.length>=lb.length else B; l=LineString(line); s0=l.project(Point(J)); e2=min(l.length,max(s0+30,170.)); q=at(line,np.arange(s0+12,e2+.1,2.)); o_=dict(order=o,name=r['name'],near=N,twin=G_,join=nj,divided_gap=round(gap,1))
    if len(q)<6:      # the state's lines end here: straight on over the apron
        z=max((A[-1],B[-1]),key=lambda v:H_(*(v-J))); u=(z-J)/(H_(*(z-J))+1e-9) if H_(*(z-J))>10 else sum(at(v,np.array([e]))[0]-at(v,np.array([e-25.]))[0] for v in(A,B)); u=u/H_(*u); q=J+u*np.arange(12,27,2.)[:,None]
    if len(q)<5: return dict(o_,piece=G_[0],end=nj,length=round(float(k.L(G_[0])),1),joins='',width=['-'],bad='no room behind the join')
    q=smooth(np.vstack([J,q]),4.); q[0]=J; W=widths(q,4,cum(q)[-1]-2) or [[0,5.,-5.],[999,5.,-5.]]; q=thin(q); q[0]=J; h=float(np.mean([s.h(G_[right],k.L(G_[right])),s.h(G_[1-right],0.)])); g=k.street(nj,q,None,full(r['name']),1,(1,1,0x11,0,0),W,speed=40,way=way[0],walk=(1.8,1.8)); way[0]+=1; y,gr=ground(k.P[g],h); k.H[g]=(np.round(100*y).astype(int),[]); w=[a[1]-a[2] for a in W]
    return dict(o_,piece=g,end=k.E[g][1],length=round(float(k.L(g)+k.L(G_[0])),1),joins=None,width=[round(float(v),1) for v in(min(w),np.median(w),max(w))])
def one(s,o,way):
    r=CH[o]; k=s.k; p=Point(float(r['x']),float(r['z'])); street=r['street']
    if any(k.E[int(i)][4]&32 for i in s.T.query(p.buffer(25))): return dict(order=o,name=r['name'],bad='leg of a roundabout: comes with the circle, by hand')
    M=shapely.unary_union([s.LN[i] for i in s.T.query(p.buffer(300)) if k.names[k.E[i][2]]==street]); f=outward(p,r['name'],M,street)
    if not f: return dict(order=o,name=r['name'],bad='no state line of this name leaves here')
    was=next((USED[j] for j,_ in f if j in USED),None)
    if was: return dict(order=o,name=r['name'],same_street_as=was)
    f=[(j,)+follow(j,q) for j,q in f]
    if len(f)==1 and len(r['name'])>0:   # the other half of a divided street has its own mouth
        for j2 in ST.query(p.buffer(45)):
            if nm_(j2)==r['name'] and rt(j2)!=rt(f[0][0]) and R[SG[j2][0]]['Direction'] in('OO','OI') and R[SG[f[0][0]][0]]['Direction'] in('OO','OI'):
                q=SG[j2][1]; q=q if M.distance(Point(q[0]))<=M.distance(Point(q[-1])) else q[::-1]
                if M.distance(Point(q[0]))<25 and cum(q)[-1]>30: f.append((int(j2),)+follow(int(j2),q)); break
    if len(f)>1:
        t=twin(s,f,street,p,r,o,way)
        if t: return t
    f.sort(key=lambda v:-cum(v[1])[-1]); gap=0.; Q,X=f[0][1],f[0][2]
    if len(f)>1: Q,gap=pair_mean(Q,f[1][1])
    if cum(Q)[-1]>40:
        for i,o2 in NEWP.items():
            if np.mean([s.LN[i].distance(Point(x)) for x in at(Q,np.array([26.,34.,min(45.,cum(Q)[-1])]))])<gap/2+8: return dict(order=o,name=r['name'],same_street_as=o2)
    # the two roadways
    d=at(Q,np.array([12.]))[0]-Q[0]; d/=H_(*d); ext=LineString(np.vstack([Q[0]-d*60,Q])); c=crosspoint(s,LineString(np.vstack([Q[0]-d*60,at(Q,np.array([25.]))])),street,p); seen=[]; c=[x for x in c if not(any(H_(x[3].x-y[3].x,x[3].y-y[3].y)<4 for y in seen) or seen.append(x))]
    if not c:      # the state's line ends beside our main road: straight across to it
        i=int(r['piece']); i=i if s.LN[i].distance(Point(Q[0]))<30 else min((int(j) for j in s.T.query(p.buffer(40)) if k.names[k.E[int(j)][2]]==street),key=lambda j:s.LN[j].distance(Point(Q[0])),default=None)
        if i is None or s.LN[i].distance(Point(Q[0]))>30: return dict(order=o,name=r['name'],bad='the line does not meet the main road')
        x=s.LN[i].project(Point(Q[0])); c=[(0.,i,x,s.LN[i].interpolate(x))]
    near=c[0]; one_=bool(k.E[near[1]][4]&2); far=next((x for x in c[1:] if k.E[x[1]][4]&2 and 6<x[3].distance(near[3])<48),None) if one_ else None
    if any(x[1]in{q[0] for q in k.cuts} and min(x[2],k.L(x[1])-x[2])>5 or x[1]>=s.e0 for x in([near]+([far] if far else [])) ): return None      # next pass
    if any(x[1]in{q[0] for q in k.cuts} for x in([near]+([far] if far else []))): return None
    # an own street reached by the line
    ql=LineString(Q); hit=None; stop=1e9
    for i in s.T.query(ql):
        i=int(i)
        if k.names[k.E[i][2]]==street: continue
        if k.E[i][3]>=5 or k.E[i][4]&1:
            x=s.LN[i].intersection(ql)
            if not x.is_empty: stop=min(stop,ql.project(x.representative_point())-40)
            continue
        x=s.LN[i].intersection(ql)
        for q in getattr(x,'geoms',[x]):
            if q.geom_type!='Point' or q.is_empty: continue
            t=ql.project(q)
            if t<30 or t>REACH or not any(abs(t-a)<14 for a,_,_ in X): continue
            if hit is None or t<hit[0]: hit=(t,i,s.LN[i].project(q))
    if hit is None and cum(Q)[-1]<REACH-5:      # the state's line ends at our street
        i=int(s.T.nearest(Point(Q[-1]))); 
        if s.LN[i].distance(Point(Q[-1]))<9 and k.E[i][3]<5 and not k.E[i][4]&1 and k.names[k.E[i][2]]!=street: hit=(cum(Q)[-1],i,s.LN[i].project(Point(Q[-1])))
    if hit and (hit[1] in{q[0] for q in k.cuts} or hit[1]>=s.e0): return None
    USED.update({v[0]:o for v in f}); nn=s.getnode(near[1],near[2]); assert nn is not None; out=dict(order=o,name=r['name'],near=nn)
    if far:
        A_=np.array(near[3].coords[0]); B_=np.array(far[3].coords[0]); un=shapely.unary_union([SLN[j] for j in ST.query(far[3].buffer(60)) if full(nm_(j))!=street]); reach=max(un.distance(Point(A_+(B_-A_)*t)) for t in(.15,.4,.6,.85)) if not un.is_empty else 99.; out['opening']=round(reach,1)
        if reach<5+gap/2:
            nf=s.getnode(far[1],far[2]); side=set(k.E[i][1] if k.E[i][0]==nn else k.E[i][0] for i in s.use(nn)); others=[n for n in side if H_(k.N[n][0]-k.N[nf][0],k.N[n][1]-k.N[nf][1])<16]
            if nf not in side and not others:
                a,b=np.array(k.N[nn][:2]),np.array(k.N[nf][:2]); g=k.street(nn,[a,b],nf,full(r['name']),1,(1,1,0x01,0,0),[[0,4.,-4.],[99,4.,-4.]],speed=40,way=way[0],walk=(0,0)); way[0]+=1; k.H[g]=(np.round(100*np.array([s.nodeh(nn),s.nodeh(nf)])).astype(int),[]); out['link']=g
            out['far']=nf
    L=min(stop,cum(Q)[-1])
    if L<40: return dict(out,bad='only %.0f m long'%L)
    n0=np.array(k.N[nn][:2])
    if hit and hit[0]>stop: return dict(out,bad='a freeway lies before the street it would join')
    if hit: end=hit[0]
    else:
        cr=[a for a,ot,mi in X if ot and 100<=a<=240]; end=min(cr,key=lambda a:abs(a-150)) if cr else 150.; end=min(end,L); end=L if L<210 and not any(ot for a,ot,mi in X if a>=L-1 and ot) or L-end<40 else end
    q=at(Q,np.arange(0,end+.01,2.)); s0=LineString(q).project(Point(n0)); q=q[[i for i in range(len(q)) if H_(*(q[i]-n0))>14 and 2*i>s0]]; 
    if len(q)<4: return dict(out,bad='too short: %.0f m'%end)
    q=np.vstack([n0,q]); ne=None
    if hit: ne=s.getnode(hit[1],hit[2]); q=np.vstack([[v for v in q if H_(v[0]-k.N[ne][0],v[1]-k.N[ne][1])>12],k.N[ne][:2]])
    q=smooth(q,5.); q[0]=n0; T1=16.
    try: q=center(q,22,T1 if hit else 4); q=smooth(q,4.); q[0]=n0; W=widths(q,22,cum(q)[-1]-(T1 if hit else 6))
    except Exception as ex: W=None; out['note']=str(ex)[:60]
    if hit: q[-1]=k.N[ne][:2]
    if W is None: W=[[0,4.3,-4.3],[999,4.3,-4.3]]; out['width_note']='no survey width: 28 ft'
    w=np.array([a[1]-a[2] for a in W]); st=np.array([a[0] for a in W])
    if not hit:      # a square or a circle of its own at the far end: the street ends before it
        md=float(np.median(w)); z=np.flatnonzero((w>1.45*md)&(st>50)&(st>.4*st[-1]))
        if len(z) and st[z[0]]>45: e_=st[z[0]]-4; q=at(q,np.r_[np.arange(0,e_,2.),e_]); W=[a for a in W if a[0]<=e_+5]; w=np.array([a[1]-a[2] for a in W]); out['cut_before_a_square']=1
    ln=LineString(q); ss=np.arange(28,ln.length-(T1 if hit else 0),4.)
    if len(ss) and np.mean([min([s.LN[int(i)].distance(ln.interpolate(x)) for i in s.T.query(ln.interpolate(x).buffer(12))]+[99.])<9 for x in ss])>.25: return dict(out,bad='runs along a street that is there')
    q=thin(q); q[0]=n0; cls=1; g=k.street(nn,q,ne,full(r['name']),cls,(1,1,0x11,0,0),W,speed=40,way=way[0],walk=sidewalks(q,W)); way[0]+=1; h1=s.nodeh(ne) if hit else None; y,gr=ground(k.P[g],s.nodeh(nn),h1); k.H[g]=(np.round(100*y).astype(int),[])
    NEWP[g]=o; ln=LineString(k.P[g]); st=ln.buffer(float(np.median(w))/2+.5); b=[int(i) for i in BT.query(st) if BP[i].intersection(st).area>3]; hd=np.unwrap(np.arctan2(*np.diff(at(k.P[g],np.arange(0,k.L(g),4.)),axis=0).T[::-1])); 
    out.update(piece=g,walk=[int(k.walk[g][6]),int(k.walk[g][7])],end=k.E[g][1],length=round(float(k.L(g)),1),joins=k.names[k.E[hit[1]][2]] if hit else None,width=[round(float(v),1) for v in(w.min(),np.median(w),w.max())],divided_gap=round(gap,1),off_ground=[round(float((y-gr)[3:].min()),2) if len(y)>3 else 0,round(float((y-gr)[3:].max()),2) if len(y)>3 else 0],steepest=round(float(np.abs(np.diff(y)).max()/(k.L(g)/(len(y)-1))*100),1),turn_per_4m=round(float(np.degrees(np.abs(np.diff(hd)).max())),1) if len(hd)>1 else 0,buildings=len(b),crossings_of_the_state=[(round(a),ot) for a,ot,_ in X if a<REACH][:6])
    if gap: out['pair']=[rt(v[0]) for v in f[:2]]
    return out
if __name__=='__main__':
    todo=ORD.split(','); a=src; OUT=[]; done={}; n=0; way=[max(4200000400,1+max(x[11] for x in F.Kit(src).E if x[11]<4294967295))]
    while todo:
        s=Lay(a); s.e0=len(s.k.E); rest=[]
        for o in todo:
            nc,ne_,nn_=len(s.k.cuts),len(s.k.E),len(s.k.N)
            try: v=one(s,o,way)
            except Exception as ex:
                import traceback; tb=traceback.extract_tb(ex.__traceback__); v=dict(order=o,name=CH[o]['name'],bad='program: %s line %d'%(str(ex)[:50],[t.lineno for t in tb if 'laystreets' in t.filename][-1]))
                if (len(s.k.cuts),len(s.k.E),len(s.k.N))!=(nc,ne_,nn_): v['left_over']=[len(s.k.E)-ne_,len(s.k.N)-nn_]
            if v is None: rest.append(o); continue
            OUT.append(v); print(json.dumps(v))
            s.LN=[LineString(p) for p in s.k.P]; s.T=shapely.STRtree(s.LN)
        assert len(rest)<len(todo),rest; b=TMP+str(n%2)+'_'+os.path.basename(dst); os.makedirs(b,exist_ok=True); s.k.save(b,[]); a=b; todo=rest; n+=1; print('pass',n,len(s.k.E),'pieces; left',rest)
    print('LAST',a); json.dump(OUT,open(LOG,'w'),indent=0)

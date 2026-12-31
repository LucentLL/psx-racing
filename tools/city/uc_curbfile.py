# uc/curbfile.py DATA OUT.tsv LEAST_M NAME[;NAME..] | class>=N : the surveyed pavement edge on both sides of every piece of the named streets, for the step "lanes inward" (LANES). Offsets in m from the street line of DATA, every 2 m from 0 to the end.
# kind: curb | median (edge toward the other half; the survey does not tell curb from grass) | corner, driveway, opening = value drawn across from both sides | bay = real bulge under 260 ft long, depth beside it | none = not known. crossing 1 = box and corner radii
import os,sys,time,collections,numpy as np; D,OUT,LEAST,WHO=sys.argv[1:5]; LEAST=float(LEAST); os.environ['JRINGS']='uc/no_rings.json'; os.environ['JMAP']=D+'/Assets/PSXRacing/Resources/charlotte_city.bytes'; sys.path[:0]=['.','C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb']
import solve as S,shapely; from citytwin import twinside; from scipy.ndimage import minimum_filter1d as mn,maximum_filter1d as mx
E,N,NE,deg=S.E,S.N,S.NE,S.deg; t0=time.time(); ok=lambda e: not(e['cls']==5 or e['link'] or e['bridge'] or e['tunnel'] or e['L']<1)
tot=collections.Counter(); [tot.update({e['name']:e['L']}) for e in E if e['name'] and ok(e)]
if WHO.startswith('class>='): c=int(WHO[7:]); PI=[e['i'] for e in E if ok(e) and e['cls']>=c and e['name'] and tot[e['name']]>LEAST]
else: w=[x.lower() for x in WHO.split(';')]; PI=[e['i'] for e in E if ok(e) and e['name'] and any(x in e['name'].lower() for x in w) and tot[e['name']]>LEAST]
def dirn(e,n,far=15.): p=S.at(e['pts'],e['d'],[0,min(far,e['L'])] if e['a']==n else [e['L'],max(e['L']-far,0)]); u=p[1]-p[0]; return u/(np.hypot(*u)+1e-9)
def ray(e):
    s=np.r_[np.arange(0,e['L']-.5,2.),e['L']]; P=S.at(e['pts'],e['d'],s); U=S.at(e['pts'],e['d'],np.minimum(s+3,e['L']))-S.at(e['pts'],e['d'],np.maximum(s-3,0)); U/=np.hypot(*U.T)[:,None]+1e-9; NL=np.column_stack([-U[:,1],U[:,0]]); o=np.full((4,len(s)),np.nan)
    lo,hi=P.min(0)-42,P.max(0)+42; g=[q if q.is_valid else shapely.make_valid(q) for a,_,q in S.G.query(*lo,*hi) if a=='Edge-of-Pavement']
    if not g: return s,P,NL,o
    pv=shapely.unary_union(g); own={e['i']}|{j for n in(e['a'],e['b']) for j in NE[n] if float(dirn(E[j],n)@dirn(e,n))<.5}   # (a half that leaves the same crossing in the same direction is the other half, not a neighbor)
    for m,sg in ((0,1),(1,-1)):
        Nn=NL*sg; I=shapely.intersection(shapely.linestrings(np.stack([P,P+Nn*40],1)),pv)
        for q,gm in enumerate(I):
            r=[]
            for a,b in sorted((float((np.array(c.coords[0])-P[q])@Nn[q]),float((np.array(c.coords[-1])-P[q])@Nn[q])) for c in getattr(gm,'geoms',[gm]) if c.geom_type=='LineString' and not c.is_empty):
                if r and a-r[-1][1]<.25: r[-1][1]=max(b,r[-1][1])
                else: r.append([a,b])
            if r and r[0][0]<=(.6 if e['oneway'] else 8) and r[0][1]<=38: o[m,q]=r[0][1]; o[2+m,q]=r[0][0] if r[0][0]>.6 else 0
        f=~np.isnan(o[m])
        if f.any():
            k=np.nonzero(f)[0]; a,b=S.ETREE.query(shapely.linestrings(np.stack([P[k]+Nn[k]*2.2,P[k]+Nn[k]*np.maximum(o[m][k],2.3)[:,None]],1)),predicate='intersects')
            for x,y in zip(a,b):
                if int(y) not in own: o[m,k[x]]=np.nan
    return s,P,NL,o
R={i:ray(E[i]) for i in PI}; IN={i:twinside(S,E[i]) for i in PI}; print(len(PI),'pieces, %.1f mi'%(sum(E[i]['L'] for i in PI)/1609.34),'%.0f s'%(time.time()-t0),flush=True)
NX={}
for n in {q for i in PI for q in(E[i]['a'],E[i]['b'])}:
    l=[i for i in NE[n] if i in R and E[i]['a']!=E[i]['b']]; c=[]
    for x in range(len(l)):
        for y in range(x+1,len(l)):
            a,b=E[l[x]],E[l[y]]
            if a['oneway']!=b['oneway'] or a['name']!=b['name'] or (a['oneway'] and not((a['b']==n)!=(b['b']==n))): continue
            k=-float(dirn(a,n)@dirn(b,n)); c.append((k,l[x],l[y])) if k>.8 else None
    used=set()
    for k,a,b in sorted(c,reverse=True):
        if not {a,b}&used: used|={a,b}; NX[a,n]=b; NX[b,n]=a
done=set(); CH=[]
for i in PI:
    if i in done: continue
    n=E[i]['a']; cur=i; seen={i}
    while NX.get((cur,n),cur) not in seen: cur=NX[cur,n]; seen.add(cur); n=E[cur]['a'] if E[cur]['b']==n else E[cur]['b']
    c=[]; st=n
    while cur is not None and cur not in done: f=E[cur]['a']==st; done.add(cur); c.append((cur,f)); st=E[cur]['b'] if f else E[cur]['a']; cur=NX.get((cur,st))
    CH.append(c)
def fill(d,t):
    f=~np.isnan(d); return np.interp(t,t[f],d[f]) if f.any() else d
def opening(d,w): return mx(mn(d,w,mode='nearest'),w,mode='nearest',origin=0 if w%2 else -1)
RES={}; CX={}; cnt=collections.Counter()
for c in CH:
    T=[];ID=[];s0=0.; nod=[]
    for i,f in c:
        s=R[i][0]; L=E[i]['L']; o=np.arange(len(s)) if f else np.arange(len(s))[::-1]; T+=[s0+(s[q] if f else L-s[q]) for q in o]; ID+=[(i,q,f) for q in o]; a,b=(E[i]['a'],E[i]['b']) if f else (E[i]['b'],E[i]['a'])
        if deg[a]>2: nod.append((s0,a))
        s0+=L
        if deg[b]>2: nod.append((s0,b))
    t=np.array(T); side=[]; box=np.zeros(len(t),bool); nod=sorted(set(nod))
    for lr in(0,1):
        d=np.array([R[i][3][lr if f else 1-lr][q] for i,q,f in ID]); K=np.full(len(t),'curb',object); K[np.isnan(d)]='none'
        for tn,_ in nod:   # corner: from the crossing outward until the edge runs steady for 6 m
            for sg in(1,-1):
                ix=np.nonzero((t-tn)*sg>=-1e-6)[0]; ix=ix[np.argsort((t[ix]-tn)*sg,kind='stable')]; ix=ix[abs(t[ix]-tn)<=45]; e_=None
                for j in range(len(ix)-3):
                    v=d[ix[j:j+4]]
                    if abs(t[ix[j]]-tn)>=4 and not np.isnan(v).any() and np.abs(np.diff(v)).max()<.3 and abs(v[3]-v[0])<.6: e_=j; break
                if e_ is None: e_=int((abs(t[ix]-tn)<12).sum())
                K[ix[:e_]]='corner'; box[ix[:e_]]=True
        d1=d.copy(); d1[K=='corner']=np.nan; big=np.where(np.isnan(d1),60.,d1); big[K=='corner']=np.nan
        seg=np.split(np.arange(len(t)),np.nonzero(np.diff((K=='corner').astype(int)))[0]+1); v=np.full(len(t),np.nan); dep=np.zeros(len(t))
        for g in seg:
            if K[g[0]]=='corner' or np.isnan(d1[g]).all(): continue
            x=big[g]; x=-opening(-x,3); o1=opening(x,13) if len(g)>4 else x; o2=opening(o1,41) if len(g)>4 else x
            for z,q in enumerate(g):
                if x[z]>50 and o1[z]>50: K[q]='none'; continue
                if x[z]-o1[z]>.3: K[q]='driveway'; continue
                if o1[z]-o2[z]>.6: K[q]='opening' if o1[z]-o2[z]>5 else 'bay'; dep[q]=o1[z]-o2[z]
                if K[q] in('curb','bay'): v[q]=o1[z]
            for w in np.split(g,np.nonzero(np.diff((K[g]=='bay').astype(int)))[0]+1):
                if K[w[0]]=='bay': dep[w]=np.median(dep[w])
        # light smoothing inside each run without a gap
        for g in np.split(np.arange(len(t)),np.nonzero(np.diff(np.isnan(v).astype(int)))[0]+1):
            if len(g)>4 and not np.isnan(v[g[0]]): y=np.convolve(np.r_[v[g[0]],v[g[0]],v[g],v[g[-1]],v[g[-1]]],np.ones(5)/5,'valid'); v[g]=np.where(abs(y-v[g])<.25,y,v[g])
        f=~np.isnan(v); vv=np.interp(t,t[f],v[f]) if f.any() else v; far=np.array([abs(t[f]-q).min() if f.any() else 9e9 for q in t]); nn=K=='none'; vv[(far>60)|nn]=np.nan; K[(far>60)&~f]='none'; side.append((vv,K,dep))
    for z,(i,q,f) in enumerate(ID):
        for lr in(0,1): own=lr if f else 1-lr; vv,K,dep=side[lr]; k=K[z]; k='median' if k in('curb','bay') and IN[i]==('LR'[own]) else k; RES[i,own,q]=(vv[z],k,dep[z]); cnt[k]+=1
        CX[i,q]=int(box[z])
W=open(OUT,'w',encoding='utf-8',newline='\n'); W.write('piece\tname\ts_m\tcrossing\tright_m\tright_kind\tright_bay_depth_m\tleft_m\tleft_kind\tleft_bay_depth_m\tisland_right_m\tisland_left_m\tx\tz\n'); fm=lambda v:'' if v!=v else '%.2f'%v
for i in PI:
    s,P,NL,o=R[i]
    for q in range(len(s)): l,r=RES[i,0,q],RES[i,1,q]; W.write('\t'.join([str(i),E[i]['name'],'%.3f'%s[q],str(CX[i,q]),fm(r[0]),r[1],fm(r[2]) if r[2] else '',fm(l[0]),l[1],fm(l[2]) if l[2] else '',fm(o[3,q]) if o[3,q]>0 else '',fm(o[2,q]) if o[2,q]>0 else '','%.2f'%P[q,0],'%.2f'%P[q,1]])+'\n')
W.close(); n=sum(cnt.values()); print(len(CH),'chains;',{k:'%.0f %%'%(100*v/n) for k,v in cnt.most_common()},'crossing %.0f %%'%(100*np.mean(list(CX.values()))),'%.0f s'%(time.time()-t0))

# plan_bytes.py out.bytes traces/MC.txt traces/LR.txt ... : traces -> charlotte_paintplan.bytes (PPLN v1: zones, shapes, lines, lane middles, stop bars).
# PAINT_ZONES=folder with zones.json (paintzones.py); tracks.txt beside the first trace = the middle of every traffic lane, in driving direction
import sys,os,struct,math,numpy as np, paintplan as pp, paintzones as Z
H=.06      # half a line's width as the game draws it (0.12 m)
ZONES={p:[(k,S) for k,v in Z.ZONES.items() if v['file']==p for S in v['road']] for p in {v['file'] for v in Z.ZONES.values()}}
def simplify(P,e=.006):
    k=[0,len(P)-1]
    def go(a,b):
        if b-a<2: return
        d=P[b]-P[a]; l=np.hypot(*d); q=P[a+1:b]-P[a]; r=np.abs(q[:,0]*d[1]-q[:,1]*d[0])/l if l>1e-9 else np.hypot(*q.T); i=int(r.argmax())
        if r[i]>e or l>40: i=i if r[i]>e else (b-a)//2-1; k.append(a+1+i); go(a,a+1+i); go(a+1+i,b)
    go(0,len(P)-1); return P[sorted(set(k))]
def strips(P,off,h,col):
    P=simplify(P); N=pp.normals(P) if len(P)>2 else np.repeat([[-(P[1]-P[0])[1],(P[1]-P[0])[0]]]/np.hypot(*(P[1]-P[0])),2,0)
    if len(P)>2:      # miter
        T=np.diff(P,axis=0); T/=np.hypot(*T.T)[:,None]; L=np.c_[-T[:,1],T[:,0]]; N=np.empty_like(P); N[0]=L[0]; N[-1]=L[-1]
        for i in range(1,len(P)-1): m=L[i-1]+L[i]; m/=np.hypot(*m); N[i]=m/max(.5,m@L[i])
    s=0.; o=[]
    for i in range(len(P)-1):
        a,b=P[i]+N[i]*off,P[i+1]+N[i+1]*off; l=np.hypot(*(b-a)); d=(b-a)/l
        o.append((col,np.array([a+N[i]*h,b+N[i+1]*h,b-N[i+1]*h,a-N[i]*h]),a,d,h,s)); s+=l
    return o
def shape(col,q):
    q=np.asarray(q); E=[(np.hypot(*(q[(i+1)%len(q)]-q[i])),i) for i in range(len(q))]; l,i=max(E); d=(q[(i+1)%len(q)]-q[i])/l; n=np.array([-d[1],d[0]]); r=(q-q[i])@n; m=(r.min()+r.max())/2; return (col,q,q[i]+n*m,d,max(.02,(r.max()-r.min())/2),0.)
def items(it):
    k=it['kind']; X=it['xy']
    if k in pp.LINES:
        P=X if it.get('done') else pp.smooth(X,.4 if 'lam' in it else 1.,it.get('lam')); col=int(k[0]=='Y'); s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; L=s[-1]
        if k=='Y2': return strips(P,.12,H,1)+strips(P,-.12,H,1)
        if k in('WB','WD','YB'):
            h=H if k!='WD' else .08
            if 'dashes' in it: D=[tuple(map(float,w.split(':'))) for w in it['dashes'].split(',')]
            else:
                n=int(it['n']) if 'n' in it else 1; l=min(3.05 if k!='WD' else .9,L/n); g=(L-n*l)/(n-1) if n>1 else 0; l=L if n==1 else l; D=[(i*(l+g),i*(l+g)+l) for i in range(n)]
            return [x for a,b in D for x in strips(pp.cut(P,a,b),0,h,col)]
        return strips(P,0,H if k!='WW' else .1,col)
    return [shape(int(c=='Y'),q) for c,q in pp.polys(it)]
def clip(q,z):
    # convex polygon q by convex zone z (both anticlockwise)
    q=list(map(np.asarray,q))
    for i in range(len(z)):
        a=z[i]; d=z[(i+1)%len(z)]-a; o=[]
        for j in range(len(q)):
            p,r=q[j],q[(j+1)%len(q)]; sp=d[0]*(p-a)[1]-d[1]*(p-a)[0]; sr=d[0]*(r-a)[1]-d[1]*(r-a)[0]
            if sp>=0: o.append(p)
            if (sp>=0)!=(sr>=0): o.append(p+(r-p)*sp/(sp-sr))
        q=o
        if len(q)<3: return None
    return np.array(q)
def ccw(q): q=np.asarray(q); a=sum(q[i][0]*q[(i+1)%len(q)][1]-q[(i+1)%len(q)][0]*q[i][1] for i in range(len(q))); return (q if a>0 else q[::-1]),abs(a)/2
def union_part(q,zp):
    import shapely; from shapely.geometry import Polygon
    if not hasattr(union_part,'U') or union_part.k is not zp: union_part.k=zp; union_part.U=shapely.union_all([Polygon(w) for w in zp]).buffer(.002); shapely.prepare(union_part.U)
    p=Polygon(q).buffer(0); return p.area if union_part.U.covers(p) else p.intersection(union_part.U).area
def dashes(it):
    """the shapes of a broken line, dash by dash (a dash on a curve is several)"""
    o=[]
    for x in items(it):
        if x[5]==0. or not o: o.append([])
        o[-1].append(x)
    return o
def share(g,zp): A=[ccw(x[1]) for x in g]; return sum(union_part(q,zp) for q,_ in A)/max(1e-9,sum(a for _,a in A))
PLACES=[p.replace('\\','/').split('/')[-1].split('.')[0] for p in sys.argv[2:]]
def next_place(z,p):
    """the other place of this plan in whose area p lies"""
    for y in PLACES:
        if y==z or y not in ZONES: continue
        for fr,S in ZONES[y]:
            O,d,n=Z.frame(fr); u=(p-O)@d; v=(p-O)@n; q=np.array([x[:3] for x in S],float)
            if q[0,0]<=u<=q[-1,0] and np.interp(u,q[:,0],q[:,1])<=v<=np.interp(u,q[:,0],q[:,2]): return y
    return None
def areas(z):
    """The areas of a place (convex, anticlockwise): the pieces along its roads, then the wedges between them. Two legs that meet at an angle leave a wedge
    where the game's own paint stayed and the traced marks were cut (Camden Road, 12-26): what closing the union by 8 m adds, in triangles, 5 cm over the rim."""
    import shapely; from shapely.geometry import Polygon
    zp=[]
    for fr,S in ZONES[z]:
        O,d,n=Z.frame(fr); S=[list(q) for q in S]
        for e,sg in ((-1,1),(0,-1)):      # (LANES 12-29) where the next place begins less than 0.5 m on, the two areas overlap by a hand: in the gap of 3 to 6 in between them the game's own yellow showed, beside the traced one
            if next_place(z,O+d*(S[e][0]+sg*.5)+n*(S[e][1]+S[e][2])/2) and not next_place(z,O+d*(S[e][0]-sg*.5)+n*(S[e][1]+S[e][2])/2): S[e][0]+=sg*.3
        for a,b in zip(S,S[1:]):
            if b[0]-a[0]>=.1: zp.append(ccw([O+d*a[0]+n*a[1],O+d*b[0]+n*b[1],O+d*b[0]+n*b[2],O+d*a[0]+n*a[2]])[0])
    U=shapely.union_all([Polygon(q) for q in zp]); C=U.buffer(8,join_style=2).buffer(-8,join_style=2); G=lambda g:[p for p in (g.geoms if hasattr(g,'geoms') else [g]) if p.geom_type=='Polygon' and p.area>1e-3]
    C=shapely.union_all([U]+[Polygon(p.exterior) for p in G(C)]); w=[]
    for p in G(C.difference(U)):
        for t in shapely.constrained_delaunay_triangles(p).geoms:
            if t.area<1e-3: continue
            t=t.buffer(.05,join_style=2); w.append(ccw(np.array((t if len(t.exterior.coords)<9 else t.convex_hull).exterior.coords)[:-1])[0])
    # a crosswalk bar, arrow, word or stop bar that sticks out over the rim takes its own ground with it (East Boulevard's east corner); a line is cut at the end of the range
    F=os.environ.get('PAINT_ZONES'); fn=[p for p in sys.argv[1:] if p.replace('\\','/').endswith('/'+z+'.txt')]; fn=fn[0] if fn else F+'/'+z+'.txt'; al=zp+w; m=[]
    for it in pp.load(fn):
        if it['kind'] in ('WB','WD','YB'):      # (LANES 12-29) a dash on the rim: with half of it or more inside it takes its own ground with it, else it is left to the road's own line (no stubs)
            for g in dashes(it): m+=[ccw(np.array(Polygon(x[1]).buffer(.15,join_style=2).convex_hull.exterior.coords)[:-1])[0] for x in g] if .5<=share(g,al)<.995 else []
        if it['kind'] in pp.LINES: continue
        S=[(q,A,union_part(q,al)) for q,A in (ccw(x[1]) for x in items(it))]; on=it['kind']=='CW' and any(g>.02*A for _,A,g in S)      # (LANES 12-29) a crosswalk is one mark: its last bars at the corner are kept too (Morehead at Tryon: two bars lay wholly outside)
        for q,A,g in S:
            if (.02*A<g or on) and g<.995*A: m.append(ccw(np.array(Polygon(q).buffer(.15,join_style=2).convex_hull.exterior.coords)[:-1])[0])
    return zp+w+m,len(w)+len(m)
def to_rim(it,zp):
    """A solid line whose reading ends up to 2.6 m before the rim of its area is led on straight to the rim, where the game's own line begins: before 12-26 20:00 a gap of 3 to 6 ft stayed there."""
    if it['kind'] not in ('Y1','Y2','W1') or 'hidden' in it and it['kind']=='W1': return it
    import shapely; from shapely.geometry import Point
    X=np.array(it['xy'],float); P=pp.smooth(X,.4 if 'lam' in it else 1.,it.get('lam')); l=np.hypot(*np.diff(P,axis=0).T).sum()
    if len(P)<2 or l<(8 if it['kind']=='W1' else 3): return it
    union_part(np.array([P[0]+q for q in ([0,0],[.1,0],[0,.1])]),zp); U=union_part.U; add=[]
    for e,b in ((P[0],P[min(3,len(P)-1)]),(P[-1],P[max(-4,-len(P))])):
        t=(e-b)/max(1e-9,np.hypot(*(e-b))); r=next((r for r in np.arange(0,2.62,.02) if not U.covers(Point(*(e+t*r)))),None); add.append(None if r is None or r<.04 else e+t*(r-.01))
    if add[0] is None and add[1] is None: return it
    # (the ends are put on after the smoothing, 'done': put on before it they bent the whole line by some 5 cm)
    it=dict(it); it['xy']=np.array(([add[0]] if add[0] is not None else [])+list(P)+([add[1]] if add[1] is not None else [])); it['done']=True; to_rim.n+=1; return it
to_rim.n=0
def meet(IT,AR):
    """(LANES 12-29) A line that runs from one place into the next is ONE line: read twice, smoothed twice, its two ends lay 1 to 5 in beside each other at the joint and ran on beside each other for up to 3 m (the driver's view
    of 10th Street). Both take the middle there, eased in over 20 m, and each ends at the joint. Works on the finished (smoothed) lines."""
    import shapely; from shapely.geometry import Polygon,Point
    U={z:shapely.union_all([Polygon(q) for q in zp]).buffer(.002) for z,(zp,_) in AR.items()}; E=[]; rep=[]
    for z,L in IT.items():
        shapely.prepare(U[z])
        for i,it in enumerate(L):
            if it['kind'] not in ('Y1','Y2','W1','WW') or 'fix' in it: continue
            P=np.array(it['xy'],float) if it.get('done') else pp.smooth(np.array(it['xy'],float),.4 if 'lam' in it else 1.,it.get('lam')); s=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]
            if s[-1]<8: continue
            q=np.unique(np.r_[s,np.arange(0,s[-1],.25)]); P=np.c_[np.interp(q,s,P[:,0]),np.interp(q,s,P[:,1])]; s=q; on=shapely.covers(U[z],shapely.points(P))
            if not on.any(): continue
            for e in (0,-1):
                k=int(np.flatnonzero(on)[0 if e==0 else -1]); d=P[k]-P[int(np.clip(k+(12 if e==0 else -12),0,len(P)-1))]
                if np.hypot(*d)<.5 or (s[-1]-s[k] if e else s[k])>6: continue
                E.append(dict(z=z,i=i,e=e,k=k,P=P,s=s,p=P[k],t=d/np.hypot(*d),c=it['kind']))
    C=[]
    for a in range(len(E)):
        for b in range(a+1,len(E)):
            A,B=E[a],E[b]
            if (A['z'],A['i'])==(B['z'],B['i']) or A['c']!=B['c'] or A['t']@B['t']>-.985: continue
            r=B['p']-A['p']; al=r@A['t']; la=float(r@np.array([-A['t'][1],A['t'][0]]))
            if (abs(al)<1.6 and abs(la)<.6) if A['z']!=B['z'] else (abs(al)<.3 and .01<abs(la)<.2): C.append((abs(la),abs(al),a,b,la))   # one line written in two pieces of the same place: only where they touch
    used=set(); new={}
    for w,_,a,b,la in sorted(C):
        if a in used or b in used: continue
        used|={a,b}; A,B=E[a],E[b]; M=(A['p']+B['p'])/2
        if w>.03: rep.append('   %s of %s and %s: %.0f in beside each other at %.1f,%.1f'%(A['c'],A['z'],B['z'],w/.0254,*M))
        for X in (A,B):
            r=M-X['p']; q=X['t']*(r@X['t']); new.setdefault((X['z'],X['i']),[]).append((X,r-q,r@X['t']))
    for (z,i),v in new.items():
        P=v[0][0]['P'].copy(); s=v[0][0]['s']; lo,hi=0,len(P)
        for X,side,al in v:      # the whole end sideways by half the step, fading over 20 m; cut at the joint, a hand's breadth over it
            x=np.abs(s-s[X['k']]); out=(s>s[X['k']]) if X['e'] else (s<s[X['k']]); t=np.where(out,0,np.clip(x/20,0,1)); P=P+side*(1-t*t*(3-2*t))[:,None]
            if X['e']: hi=X['k']+1
            else: lo=X['k']
        Q=[P[lo:hi]]
        for X,side,al in v: e=X['p']+side+X['t']*(al+.02); (Q.append([e]) if X['e'] else Q.insert(0,[e]))
        it=dict(IT[z][i]); it['xy']=np.concatenate(Q); it['done']=True; IT[z][i]=it
    return ['%d lines meet their other half in the next place, %d of them moved'%(len(used)//2,len(rep))]+rep
if __name__=='__main__':
    ZP=[]; SP=[]; rep=[]
    # a line that a joint carries on past the rim of its own place ends in the next place's area: there it stays whole (T8 at 7th Street, 12-28: 4 ft of the double yellow were missing)
    import shapely; from shapely.geometry import Polygon
    NM=lambda f:f.replace('\\','/').split('/')[-1].split('.')[0]; AR={NM(f):areas(NM(f)) for f in sys.argv[2:]}; IT={NM(f):[to_rim(it,AR[NM(f)][0]) for it in pp.load(f)] for f in sys.argv[2:]}; mt=meet(IT,AR)
    U_=shapely.union_all([Polygon(q) for zp,_ in AR.values() for q in zp]).buffer(.002); shapely.prepare(U_)
    for fn in sys.argv[2:]:
        z=fn.replace('\\','/').split('/')[-1].split('.')[0]
        n0=len(SP); lost=0; part=[]; zp,wedges=AR[z]
        for it in IT[z]:
            SH=items(it)
            if it['kind'] in ('WB','WD','YB'): SH=[x for g in dashes(it) for x in g if share(g,zp)>=.5 or all(U_.covers(Polygon(y[1]).buffer(0)) for y in g)]
            for c,q,at,dr,h,v0 in SH:
                got=0.; q,A=ccw(q); P=[]
                # whole inside one zone piece or in the union: kept whole; else clipped at the zone's end
                mids=[clip(q,w) for w in zp]; ar=[(ccw(m)[1] if m is not None else 0.) for m in mids]; got=union_part(q,zp)
                if got>.995*A: P=[q]
                elif got>.02*A: P=[ccw(m)[0] for m,a in zip(mids,ar) if a>1e-4]
                else: lost+=1; part.append((it['kind'],0,q.mean(0).round(1).tolist()))
                if got<.995*A and got>.02*A and sum(a>1e-4 for a in ar)>1 and got>.9*A: P=[q]
                if got<.995*A and it['kind'] in pp.LINES:
                    if U_.covers(Polygon(q).buffer(0)): P=[q]; got=A
                    elif U_.intersects(Polygon(q)): g_=Polygon(q).buffer(0).intersection(U_); P=[ccw(np.array(h_.convex_hull.exterior.coords)[:-1])[0] for h_ in (g_.geoms if hasattr(g_,'geoms') else [g_]) if h_.geom_type=='Polygon' and h_.area>1e-4]
                if .02*A<got<.995*A: part.append((it['kind'],round(got/A,2),q.mean(0).round(1).tolist()))
                for p in P: SP.append((c,p,at,dr,h,v0/12.192))
        ZP+=zp; rep.append('%s: %d areas (%d of them wedges), %d shapes, %d outside, %d over the rim'%(z,len(zp),wedges,len(SP)-n0,lost,len(part)-lost))
        for k,g,m in part: rep.append('   %s %s at %.1f,%.1f'%(k,'outside' if g==0 else '%d %% inside'%(100*g),*m))
    b=struct.pack('<Ii',0x4E4C5050,1)
    for L in ([(0,p,p[0],np.array([1.,0.]),1.,0.) for p in ZP],SP):
        b+=struct.pack('<i',len(L))
        for c,p,at,dr,h,v0 in L: b+=struct.pack('<BB',len(p),c)+b''.join(struct.pack('<ff',*q) for q in p)+struct.pack('<ffffff',at[0],at[1],dr[0],dr[1],h,v0)
    LN=[]
    rep.append('%d lines led on to the rim of their area'%to_rim.n); rep+=mt
    for fn in sys.argv[2:]:
        for it in IT[NM(fn)]:
            if it['kind'] in ('Y2','Y1','W1','WB','WW') or it['kind']=='WD' and 'fix' not in it:
                X=simplify(np.array(it['xy']) if it.get('done') else pp.smooth(it['xy'],1.,it.get('lam')),.03)
                if np.hypot(*np.diff(X,axis=0).T).sum()>2.4: LN.append(X)
    b+=struct.pack('<i',len(LN))+b''.join(struct.pack('<i',len(X))+X.astype('<f4').tobytes() for X in LN); rep.append('lines %d'%len(LN))
    # the middle of every traffic lane in driving direction (final/tracks.txt), then the stop bars (two ends each)
    TR=[]; tf=os.path.dirname(sys.argv[2])+'/tracks.txt'
    if os.path.exists(tf):
        for l in open(tf):
            if l[0]=='#' or not l.strip(): continue
            h,q=l.split(':',1); O,d,nn=Z.frame(h.split()[0]); q=np.array([list(map(float,w.split(','))) for w in q.split()]); X=pp.smooth(O+q[:,:1]*d+q[:,1:]*nn,1.,None); TR.append(simplify(X,.02))
    BA=[np.asarray(it['xy']) for fn in sys.argv[2:] for it in pp.load(fn) if it['kind']=='SB']
    for K in (TR,BA): b+=struct.pack('<i',len(K))+b''.join(struct.pack('<i',len(X))+np.asarray(X).astype('<f4').tobytes() for X in K)
    rep.append('lanes %d, stop bars %d'%(len(TR),len(BA)))
    open(sys.argv[1],'wb').write(b); print('\n'.join(rep),len(b))

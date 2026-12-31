# uc/al2.py DATA PLAN.json OUTDIR : the surfaces between the cut lines, each solved with its rows forced beside the cuts
import sys,json,os,numpy as np,shapely; A=sys.argv; D,PF,OUT=A[1:4];  sys.path[:0]=['uc','.']; import ow; os.environ['JRINGS']=ow.WD+'al_isl.json'; os.environ['JMAP']=D+'/Assets/PSXRacing/Resources/charlotte_city.bytes'; ONLY=[int(x) for x in A[4].split(',')] if len(A)>4 else None
sys.path[:0]=['uc','.']; sys.argv=[A[0]]; import solve as S,out as O,ow; from shapely.geometry import Polygon,LineString
os.makedirs(OUT,exist_ok=True); PLN=json.load(open(PF)); s0,s1=PLN[0]['s0'],PLN[-1]['s1']; S.FAR=290.; S.INNER.clear(); GAP=1.; from legs import at as LG_at
def inner_(LEGS):   # (12-31) the median side of a leg's last row lies on the survey's median curb; the solver's 1.8 m made the game pull the row out over the rounding, and it refused the surface (Harris, node 4503)
    for l in LEGS:
        if not l['oneway']: continue
        P=np.array(l['P']); p,n=LG.frame(P,min(l['row'],LG.cum(P)[-1]-.5)); pv=S.local(p[0],60)[0]; h=[]
        for sg in(1,-1):
            z=LineString([p[0],p[0]+sg*n[0]*20]).intersection(pv); z=[q for q in getattr(z,'geoms',[z]) if q.geom_type=='LineString' and q.distance(shapely.Point(p[0]))<.6]; h.append(max((float(np.hypot(*(np.array(c)-p[0]))) for q in z for c in q.coords),default=1.8))
        L_,R_=h; e=int(l['last']); q=np.asarray(S.E[e]['pts'],float); t=LG.on(P,q[[0,-1]])[0]; fa=bool(t[0]<t[1]); a_,b_=(L_,R_) if fa else (R_,L_); S.INNER[e,'a' if fa else 'b']=[0.,0.,0.,a_,0.,b_,0.]
    print('median side of the last rows',{k:(round(v[3],1),round(v[5],1)) for k,v in S.INNER.items()})

_x=json.load(open(ow.MB+'extras.json')) if os.path.exists(ow.MB+'extras.json') else {}; _g=lambda k:[Polygon(q['ring']).buffer(0) for q in _x.get(k,[]) if len(q.get('ring') or [])>2]; S.PG+=_g('pavement_not_on_photo'); S.PL+=_g('pavement_only_on_photo')+_g('street_under_or_on_bridge')+_g('asphalt_beside_median')   # where the photo counts and not the survey (MEDIANS' extras.json; the other programs: uc/svx.py)
S.ISL=[(Polygon(q['ring']).buffer(0),q) for q in json.load(open(ow.WD+'al_isl.json'))]; S.ISLT=shapely.STRtree([p for p,_ in S.ISL]); O.ISL,O.ISLT=S.ISL,S.ISLT
PLA=json.load(open(ow.WD+'photo_lanes.json')) if os.path.exists(ow.WD+'photo_lanes.json') else []
if PLA:   # a street of the map that is an alley on the photo and no pavement of the county's right of way: {"piece", "width", "open":[from,to] stations of its opening at the curb, "y" of the curb, "length"}
    for q in json.load(open(ow.WD+'photo_lanes.json')):
        P_=np.asarray(S.E[q['piece']]['pts'],float); t_=ow.sy(P_[[0,-1]]); P_=P_ if abs(np.nan_to_num(t_[0,1],nan=999)-7)<abs(np.nan_to_num(t_[1,1],nan=999)-7) else P_[::-1]; ln=LineString(LG_at(P_,np.arange(0,q['length'],1.))); u_,v_=q['open']; y_=q['y']; sg=1 if y_>7 else -1; m_=(u_+v_)/2; h_=q['width']/2; o=ow.xy([(u_-1.5,y_-sg*1.5),(v_+1.5,y_-sg*1.5),(v_,y_+sg*.6),(m_+h_,y_+sg*(1+(v_-m_-h_))),(m_-h_,y_+sg*(1+(m_-h_-u_))),(u_,y_+sg*.6)])
        S.PL.append(shapely.union_all([ln.buffer(h_,cap_style='flat'),Polygon(o).buffer(0)]).buffer(.02)); S.PG[:]=[z_ for p_ in S.PG for z_ in getattr(p_.difference(S.PL[-1].buffer(.05)),'geoms',[p_.difference(S.PL[-1].buffer(.05))]) if z_.geom_type=='Polygon' and z_.area>.05]; print('alley',q['piece'],'pavement from the photo, %.0f sq m'%S.PL[-1].area)
SS=np.arange(s0-250,s1+250,.5); M,T,N=ow.frame(SS)
def sta(p): d=np.asarray(p,float)-M; t=(d*T).sum(1); y=(d*N).sum(1); i=np.where((t[:-1]>=0)&(t[1:]<0)&(abs(y[:-1])<330))[0]; i=i[np.argmin(abs(y[i]))]; return SS[i],y[i]
_tw=S.twin; S.twin=lambda a,b:_tw(a,b) and a['name'] not in ow.APART   # (its north leg's halves stand apart, a planted strip between two curbs)
import legs as LG; LEGS=json.load(open(ow.WD+'legs.json')) if os.path.exists(ow.WD+'legs.json') else []; [l.pop(k,None) for l in LEGS for k in('ctrl','piece','short','inner')]; F={}
inner_(LEGS)
for j,q in enumerate(PLN):
    al_=set(q['nodes']); hv={0:[],1:[]}
    for m in q['nodes']: hv[int(sta(S.N[m])[1]>ow.HALF)].append(m)
    g=set()   # the crossings of each half; a half without one: the node nearest the middle
    for h in [x for x in hv.values() if x]: c3=[m for m in h if len(S.NE[m])>2]; g|=set(c3) if c3 else {min(h,key=lambda m:abs(sta(S.N[m])[0]-(q['s0']+q['s1'])/2))}
    f={}
    for m in g:
        for ei in S.NE[m]:
            e=S.E[ei]; o=e['b'] if e['a']==m else e['a']
            if o in g or not e['name'] or not str(e['name']).startswith(ow.MAIN): continue
            w_=S.walk(m,ei); P,d=w_['P'],w_['d']
            if w_['at'] in g: continue
            X=[(x,sta(S.at(P,d,np.array([x]))[0])[0]) for x in np.arange(0,min(d[-1],168),2.)]; up=X[min(5,len(X)-1)][1]>X[0][1]
            c=(q['s1']-GAP-(0 if j<len(PLN)-1 else 0)) if up else (q['s0']+GAP+(1. if j==0 else 0)); f[ei]=float(np.interp(c,[v for _,v in X],[x for x,_ in X]) if up else np.interp(-c,[-v for _,v in X],[x for x,_ in X]))
    for l in LEGS:   # (the side legs at the signals, uc/legs.py)
        if l['node'] in al_: g|={l['node'],*l['nodes']}; f.update({int(k):v for k,v in l['force'].items()})
    f.update({q_['piece']:q_['row'] for q_ in PLA if any(q_['piece'] in S.NE[m] for m in g)})
    F[tuple(sorted(g))]=f
_solve=S.solve; base=dict(ow.BASE)
def solve(n,G=None):
    k=next(k for k in F if n in k); S.FORCE.clear(); S.FORCE.update(base); S.FORCE.update(F[k]); r=_solve(n,G)
    bad=lambda r:r['why'] or S.ring_of(r)[1]
    if bad(r):   # a side leg the survey does not carry that far (a shopping center's drive) keeps its own short row
        lg=[l for l in LEGS if l['node'] in k]; w0=bad(r)
        for out in [[l] for l in lg]+[lg]:
            S.FORCE.clear(); S.FORCE.update(base); S.FORCE.update({i:v for i,v in F[k].items() if not any(str(i) in l['force'] for l in out)}); r=_solve(n,G)
            if not bad(r):
                for l in out: l['short']=w0; print('LEG SHORT',l['name'],l['side'],l['station'],w0)
                break
    if r['why'] is None and set(r['grp'])!=set(G): r['note'].append('GROWN to %s'%sorted(r['grp']))
    return r
O.solve=solve; todo=[k for i,k in enumerate(F) if ONLY is None or i in ONLY]; K,bad=O.write(OUT,todo)
print(len(K),'surfaces of',len(todo)); [print('REFUSED',*x) for x in bad]
for r in sorted(K,key=lambda r:sta(S.N[min(r['grp'])])[0]):
    p=Polygon(r['g']['ring']); print('nodes',sorted(r['grp']),'area %.0f'%p.area,'points',len(r['g']['ring']),'holes',len(r['g']['holes']),r['note'][:4])
    for q in r['rows']: a,b=sta(q['p']); print('    %s %s row at s %.1f y %.1f, left %.1f right %.1f %s'%(q['piece'],S.E[q['piece']]['name'][:18] if S.E[q['piece']]['name'] else '',a,b,q['dl'],q['dr'],q['in'] or ''))
    print('    open ends',[(round(sta(o[:2])[0]),round(sta(o[:2])[1]),round(o[2],1)) for o in r['opens']])
_a=sys.argv; sys.argv=['x','C:/Users/mcgee/PSXWork/tiles144f','uc/ow117/drives.json']; _b=(D,OUT,F); exec(open('uc/mouthgap.py').read().split('bad=0')[0]); sys.argv=_a; D,OUT,F=_b
for l in LEGS:   # where each leg's surface really ends, and how far today's street lies beside it there
    P=np.array(l['P']); hit=[(a,q) for r in K for a,q in zip(r['arms'],r['rows']) if a['ids'][0]==l['last'] and l['node'] in r['grp']]
    if not hit: print('LEG WITHOUT A ROW',l['name'],l['side'],l.get('short','(its other half has it)')); continue
    if l.get('short'): continue
    a,q=hit[0]; t,_=LG.on(P,[q['p']]); _,y=LG.on(P,[q['L'],q['R']]); l.update(piece=int(q['piece']),to=round(float(t[0]),2),inner=q['in'] or ''); l['from']=round(max((l['cross'] or 20)+15,min((l['cross'] or 20)+LG.OUT_M,l['to']-LG.EASE),l['to']-l['ease']),2); l['today']=LG.section(top,l['P'],l['to']); asp=[x for x in l['today'] if x[2]=='asphalt']; ctrl=[]
    for v,k,nm_ in((y[0],1,'L'),(y[1],0,'R')):
        o=min((x[k] for x in asp),key=lambda z:abs(z-v),default=None); d=0. if o is None or l['inner']==nm_ else float(o-v)
        if o is None or abs(d)>5: print('  no edge of today beside',l['name'],l['side'],nm_,round(float(v),1),o); d=0.
        ctrl.append([round(float(v),2),round(d,2)])
    M_,N_=LG.frame(P,l['to']); cut=LineString([M_[0]+N_[0]*y[0],M_[0]+N_[0]*y[1]]); med=[]
    for j in S.ISLT.query(cut,predicate='intersects'):
        z=cut.intersection(S.ISL[j][0])
        if z.length>.3: v=LG.on(P,np.vstack([np.asarray(w.coords) for w in getattr(z,'geoms',[z])]))[1]; med.append((float(v.min()),float(v.max())))
    old=[x for x in l['today'] if x[2]!='asphalt' and y[1]+1.5<x[0] and x[1]<y[0]-1.5]
    if len(med)==1 and old: m0,m1=med[0]; o0,o1=min(x[0] for x in old),max(x[1] for x in old); ctrl+=[[round(m0,2),round(o0-m0,2)],[round(m1,2),round(o1-m1,2)]]
    if any(z is not l and z.get('piece')==l['piece'] and 'ctrl' in z for z in LEGS): print('LEG %s %s: its two halves end as one'%(l['name'],l['side'])); continue
    if l['inner']:   # one half of a divided street: the median beside it has its two edges, today's median has its own
        sg=1 if l['inner']=='L' else -1; ray=LineString([M_[0],M_[0]+N_[0]*sg*22.]); h=[]
        for j in S.ISLT.query(ray,predicate='intersects'):
            z=ray.intersection(S.ISL[j][0])
            if z.length>.3 and not S.ISL[j][1].get('flat'): v=LG.on(P,np.vstack([np.asarray(w.coords) for w in getattr(z,'geoms',[z])]))[1]*sg; h.append((float(v.min()),float(v.max())))
        own=next((x for x in asp if x[0]<=0<=x[1]),None); nxt=[x for x in asp if own and ((x[0]>=own[1]) if sg>0 else (x[1]<=own[0]))]
        if h and own and nxt:
            m0,m1=min(h); o0=own[1] if sg>0 else -own[0]; o1=min(x[0] for x in nxt) if sg>0 else min(-x[1] for x in nxt)
            if abs(o0-m0)<5 and abs(o1-m1)<5: ctrl=[c_ for c_,k_ in zip(ctrl,'LR') if k_!=l['inner']]+[[round(sg*m0,2),round(sg*(o0-m0),2)],[round(sg*m1,2),round(sg*(o1-m1),2)]]
            else: print('  median of',l['name'],l['side'],'%.1f to %.1f, today %.1f to %.1f: too far apart'%(m0,m1,o0,o1))
        else: print('  no median pair at',l['name'],l['side'],[tuple(round(x,1) for x in y_) for y_ in h],own,nxt[:2])
    l['ctrl']=ctrl; print('LEG %-24s %s ends at %.0f m, runs over from %.0f; [left of the line, shift] %s'%(l['name'],l['side'],l['to'],l['from'],sorted(ctrl)),'medians traced',len(med),'today',len(old))
json.dump(LEGS,open(ow.WD+'legs.json','w'))
ez={'%s %s %d'%(l['name'],l['side'],l['node']):round(min(61.,20*max(abs(k[1]) for k in l['ctrl'])),1) for l in LEGS if 'ctrl' in l and max(abs(k[1]) for k in l['ctrl'])>1.52}; old_=json.load(open(ow.WD+'legs_ease.json')) if os.path.exists(ow.WD+'legs_ease.json') else {}
if any(abs(old_.get(k,LG.EASE)-v)>5 for k,v in ez.items()): old_.update(ez); json.dump(old_,open(ow.WD+'legs_ease.json','w')); print('LEG RUN AGAIN (legs.py, al2.py): longer way over to the old street',ez)

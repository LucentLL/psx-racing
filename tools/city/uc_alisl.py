# uc/alisl.py IN.bytes OUT.bytes s0 s1 : the island plan with MEDIANS' traced medians between two stations of the chain in place of what is there; uc/ow117/al_isl.json = the rings for the outline solver
import sys,struct,json,numpy as np,shapely; sys.dont_write_bytecode=True; A_=sys.argv; sys.path[:0]=['uc','.','C:/Users/mcgee/PSXWork/medians145/cs']; import ow; from shapely.geometry import Polygon,LineString,Point
s0,s1=float(A_[3]),float(A_[4]); MB=ow.MB; pl=lambda g:[x for x in getattr(g,'geoms',[g]) if x.geom_type=='Polygon' and x.area>.05]
WB=500   # how far west a median may begin before the stretch (with 80 m the bed's cut at 690 m was lost and the old concrete stayed under the new grass)
S=np.arange(s0-WB,s1+80,1.); X=ow.xy(np.c_[S,np.full(len(S),7.5)]); mid=LineString(X); band=shapely.union_all([LineString(X[max(0,i):i+6]).buffer(11,cap_style='flat') for i in range(WB,WB+int(s1-s0),5)]).buffer(.1)
import os,legs as LG; LEGS=json.load(open(ow.WD+'legs.json')) if os.path.exists(ow.WD+'legs.json') else []; OVER=[l for l in LEGS if 'ctrl' in l and any(abs(k[1])>.05 for k in l['ctrl'])] if len(A_)>5 else []   # (a fifth word: the second pass, the legs' islands run over to the old street)
LA=[LineString([p for p,t in zip(l['P'],LG.cum(np.array(l['P']))) if t<l.get('to',l['row'])]+LG.at(np.array(l['P']),[l.get('to',l['row'])]).tolist()).buffer(13,cap_style='flat') for l in LEGS if not l.get('short')]; LA=shapely.union_all(LA) if LA else Polygon()
b=open(A_[1],'rb').read(); v,nz,n_p,ns=struct.unpack_from('<iiii',b,4); p=20; Z=b[p:p+20*nz]; p+=20*nz; REC=[]
for _ in range(n_p):
    a=p; h=struct.unpack_from('<ihhBBBH',b,p); p+=13; q=[]
    for j in range(h[6]): g=b[p]; q.append(struct.unpack_from('<2f',b,p+1)); p+=10+(20 if g&2 else 12)
    REC.append((h,b[a:p],q))
SG=[b[p+28*i:p+28*i+28] for i in range(ns)]
st=lambda x,z:mid.project(Point(x,z))+s0-WB   # station of a place
def rng(P): c=np.asarray(P.exterior.coords); c=c[::max(1,len(c)//60)]; t=[st(*q) for q in c]; return min(t),max(t)
across=lambda s:LineString([ow.xy((s,-15))[0],ow.xy((s,30))[0]])
I=[]
for q in json.load(open(MB+'medians.json')):
    g=Polygon(q['ring']).buffer(0)
    if not g.intersects(band.buffer(280)): continue
    a,z=rng(g)
    if a>s1-3 or z<s0+3: continue
    if z>s1+6: g=max(pl(g.difference(across(s1+6).buffer(.01)).buffer(0)),key=lambda x:x.distance(Point(ow.xy((s1+40,7.5))[0])) if x.area>5 else -1); z=s1+6; print('  cut at the east end:',q['name'],round(g.area))
    P=[Polygon(r).buffer(0) for r in (q.get('planted') or [])]; parts=[]
    if q['kind']=='concrete' or not P: parts=[('concrete',g)]
    elif q['kind']=='planted': parts=[('grass',g)]
    else:   # the bed with its own curb, the rest concrete: cut straight across at the bed's ends
        cut=[]; rg,ac=rng,across
        if q.get('side_street') and LEGS:   # (12-31) a side street's median: measured along the side street, not along the main road (the bed covered the whole ring)
            l_=min(LEGS,key=lambda l:(LineString(l['P']).distance(g.centroid),-LineString(l['P']).length)); P_=np.array(l_['P'],float); P_=np.vstack([P_,P_[-1]+(P_[-1]-P_[-2])/np.hypot(*(P_[-1]-P_[-2]))*80])
            rg=lambda x:(lambda t:(float(t.min()),float(t.max())))(LG.on(P_,np.asarray(x.exterior.coords))[0]); ac=lambda t:(lambda M_,N_:LineString([M_[0]-N_[0]*20,M_[0]+N_[0]*20]))(*LG.frame(P_,t)); a,z=rg(g)
        for x in P: u,w=rg(x); cut+=[t for t in(u-.4,w+.4) if a+1.5<t<z-1.5]
        h=g.difference(shapely.union_all([ac(t).buffer(.002,cap_style='flat') for t in cut])) if cut else g
        parts=[('grass' if any(x.intersection(y).area>.3*y.area for x in P) else 'concrete',y) for y in pl(h)]
    for i,(kd,y) in enumerate(parts):
        for l in sorted(OVER,key=lambda l:y.centroid.distance(LineString(l['P'])))[:1]:
            if y.distance(LineString(l['P']))<12 and max(LG.on(np.array(l['P']),np.asarray(y.exterior.coords))[0])>l['from']: y=Polygon(LG.shifted(l,np.asarray(LineString(y.exterior.coords).segmentize(2.).coords))).buffer(0); y=max(pl(y),key=lambda x:x.area); print('  runs over:',q['name'],l['name'],l['side'])
        r=np.asarray(shapely.geometry.polygon.orient(Polygon(y.exterior).simplify(.03),1.).exterior.coords)[:-1]
        if Polygon(r).area>.6: I.append(dict(name=q['name']+('' if len(parts)==1 else ' %d'%i),kind=kd,source='eye',sheet=True,flat=bool(q.get('flat')),ring=[[round(float(a),3),round(float(b),3)] for a,b in r])); print('%-34s %-8s %5.0f sq m  s %.0f to %.0f'%(I[-1]['name'],kd,Polygon(r).area,*rng(Polygon(r))))
if LEGS:   # (12-31, MEDIANS: "planted medians = county survey") a hole of the survey's pavement in a side leg that no traced ring covers is a planted median with its curb (Farm Pond Lane had none)
    import importlib.util as iu; _s=iu.spec_from_file_location('sv152','C:/Users/mcgee/PSXWork/ground/j145/uc/svx.py'); SV=iu.module_from_spec(_s); _s.loader.exec_module(SV); have=shapely.union_all([Polygon(q['ring']).buffer(0) for q in I]+[Polygon(q['ring']).buffer(0) for q in json.load(open(MB+'medians.json'))]); x0,z0,x1,z1=LA.bounds; seen=[]
    for g,t_ in SV.load('C:/Users/mcgee/PSXWork/county_pavement_2026-11-27/Impervious_RightOfWay.gpkg','Impervious_RightOfWay',x0-60,z0-60,x1+60,z1+60,('subtheme',)):
        if t_!='Edge-of-Pavement': continue
        for h in [Polygon(r).buffer(0) for p_ in getattr(g,'geoms',[g]) for r in p_.interiors]:
            if h.area<12 or h.geom_type!='Polygon' or h.intersection(LA).area<.35*h.area or h.intersection(have).area>.2*h.area or any(h.intersection(o).area>.5*h.area for o in seen): continue
            seen.append(h); y=h
            for l in sorted(OVER,key=lambda l:h.centroid.distance(LineString(l['P'])))[:1]:
                if h.distance(LineString(l['P']))<12 and max(LG.on(np.array(l['P']),np.asarray(h.exterior.coords))[0])>l['from']: y=max(pl(Polygon(LG.shifted(l,np.asarray(LineString(h.exterior.coords).segmentize(2.).coords))).buffer(0)),key=lambda x:x.area)
            r=np.asarray(shapely.geometry.polygon.orient(Polygon(y.exterior).simplify(.03),1.).exterior.coords)[:-1]; I.append(dict(name='survey median %d'%len(seen),kind='grass',source='survey',sheet=True,flat=False,ring=[[round(float(a),3),round(float(b_),3)] for a,b_ in r])); print('  survey median: %.0f sq m at (%.0f, %.0f)'%(h.area,h.centroid.x,h.centroid.y))
json.dump(I,open(ow.WD+'al_isl.json','w')); hull=shapely.union_all([Polygon(q['ring']).buffer(0) for q in I]); old={}
for h,r,q in REC:
    if len(q)>2: old.setdefault(h[0],[]).append(Polygon(q).buffer(.004))
O={i:shapely.union_all(g) for i,g in old.items() if any(x.distance(band)<5 or x.intersects(LA) or x.intersects(hull) for x in g)}; hit={i for i,g in O.items() if g.intersects(band) and g.intersection(band).area>.3*g.area or g.intersects(hull) or g.intersection(LA).area>.3}; print('old islands out',{i:(round(O[i].area),[round(t) for t in rng(max(pl(O[i]),key=lambda x:x.area))]) for i in hit})
KN={h[0]:{0:'grass',1:'concrete',2:'mulch',3:'paint'}.get(h[3],'concrete') for h,_,_ in REC}
for i in sorted(hit):   # an old median that goes on past a leg's end stays there
    if O[i].intersection(LA).area<.3: continue
    w=[x for x in pl(O[i].difference(shapely.union_all([LA,band,hull.buffer(.3)])).buffer(-.05).buffer(.05)) if x.area>2 and x.distance(LA)<60 and x.length/2>3]
    for x in w: I.append(dict(name='old %d'%i,kind=KN[i],source='survey',sheet=False,flat=False,ring=[[round(float(a),3),round(float(b_),3)] for a,b_ in np.asarray(shapely.geometry.polygon.orient(Polygon(x.exterior).simplify(.03),1.).exterior.coords)[:-1]])); print('  old island %d stays past the leg: %.0f sq m'%(i,x.area))
sys.argv=A_[:1]; sys.path.insert(0,'C:/Users/mcgee/PSXWork/medians145/cs'); import ipl; sys.argv=A_; base=max(h[0] for h,_,_ in REC)+1; tmp=ow.WD+'_isl_new.bytes'; z=[]
for s in np.arange(s0,s1,5.): c,d=ow.xy([(s,7.5),(s+1,7.5)]); u=(d-c)/np.hypot(*(d-c)); z.append((*c,9.5,*u))
for l in LEGS:
    if l.get('short'): continue
    P=np.array(l['P'])
    for t in np.arange(6.,l.get('to',l['row']),5.): M_,N_=LG.frame(P,t); z.append((*M_[0].tolist(),9.5,float(N_[0,1]),float(-N_[0,0])))
ipl.write(tmp,z,I); n=open(tmp,'rb').read(); _,nz2,np2,ns2=struct.unpack_from('<iiii',n,4); p=20; Z2=n[p:p+20*nz2]; p+=20*nz2; R2=[]
for _ in range(np2):
    a=p; h=struct.unpack_from('<ihhBBBH',n,p); p+=13
    for j in range(h[6]): p+=10+(20 if n[p]&2 else 12)
    R2.append(struct.pack('<i',h[0]+base)+n[a+4:p])
S2=[n[p+28*i:p+28*i+28] for i in range(ns2)]; keep=[r for h,r,_ in REC if h[0] not in hit]; gone=shapely.union_all([O[i] for i in hit]+[hull]).buffer(3); K=[s for s in SG if not gone.contains(Point(struct.unpack_from('<2f',s,0)))]
open(A_[2],'wb').write(b'IPLN'+struct.pack('<iiii',v,nz+nz2,len(keep)+np2,len(K)+ns2)+Z+Z2+b''.join(keep)+b''.join(R2)+b''.join(K)+b''.join(S2)); print('pieces',n_p,'->',len(keep)+np2,'signs',ns,'->',len(K)+ns2,'zones',nz,'->',nz+nz2)

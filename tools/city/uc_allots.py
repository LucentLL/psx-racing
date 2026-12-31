# uc/owlots.py DATA IN_LOTPLAN OUT_LOTPLAN own x0,z0,x1,z1 : the county's paved lots beside a road laid as one surface, joined to its driveway mouths (survey_lots.py lays only lots on streets of class 0 to 3; the big roads' lots are all missing)
import os,sys,struct,json,numpy as np,shapely,importlib.util as iu; sys.path[:0]=['uc','.','D:/Claude Code/wt/ground/tools/city']; import lots9 as L,olblock as O,survey_lots as SL; from shapely.geometry import Polygon,LineString,box; from shapely.ops import unary_union
D,I,Q=sys.argv[1:4]; own={int(v) for v in sys.argv[4].split(',')}; bx=[float(v) for v in sys.argv[5].split(',')]; pl=lambda g:[p for p in getattr(g,'geoms',[g]) if p.geom_type=='Polygon']
_s=iu.spec_from_file_location('sv152','C:/Users/mcgee/PSXWork/ground/j145/uc/svx.py'); SV=iu.module_from_spec(_s); _s.loader.exec_module(SV)
h,P,rest=L.read(open(I,'rb').read()); XS=[b for b in O.read(D+'/CityPlan/charlotte_outlines.bytes')[1] if b['own'] in own]; RS=[np.array(x['ring'],float) for x in XS]; S=unary_union([Polygon(R).buffer(0) for R in RS]).buffer(2.6,join_style='mitre').buffer(-2.6,join_style='mitre'); road=S.buffer(-6.5).buffer(6.5); ends=unary_union([LineString([R[i],R[(i+1)%len(R)]]) for x,R in zip(XS,RS) for i in range(len(R)) if x['flag'][i]])
DV=json.load(open(sys.argv[6])) if len(sys.argv)>6 else []; EX=json.load(open(sys.argv[7])) if len(sys.argv)>7 else []   # driveways with a dropped curb (owdrv.py), and lots traced from the photo (city meters)
if DV: ends=unary_union([ends]+[LineString(d['back']) for d in DV]); AP=unary_union([Polygon(list(d['back'])+[[2*d['foot'][j]-(d['back'][0][j]+d['back'][1][j])/2+(d['back'][q][j]-(d['back'][0][j]+d['back'][1][j])/2) for j in(0,1)] for q in(1,0)]).buffer(0) for d in DV]).buffer(.1)
near=lambda k,R0:R0[:,0].max()>bx[0]-60 and R0[:,0].min()<bx[2]+60 and R0[:,1].max()>bx[1]-60 and R0[:,1].min()<bx[3]+60
for r in EX:   # a lot traced from the photo that the plan already has with other holes: its ring is filled in place, its ways stay
    T_=Polygon(r).buffer(0)
    for i,(k_,R_,t_) in enumerate(P):
        if not near(k_,R_[0]) or len(R_[0])<3: continue
        g_=shapely.make_valid(Polygon(R_[0],[q for q in R_[1:] if len(q)>2])).buffer(0)
        if g_.intersection(T_).area<.3*T_.area or T_.difference(g_).area<8: continue
        q_=unary_union([g_,T_]).buffer(.6,join_style='mitre').buffer(-.6,join_style='mitre').difference(S.buffer(.02)); q_=q_.difference(AP) if DV else q_; q_=shapely.geometry.polygon.orient(max(pl(q_),key=lambda q:q.area).simplify(.1),1.)
        P[i]=(k_,[np.array(v.coords)[:-1] for v in [q_.exterior]+[u for u in q_.interiors if Polygon(u).area>3]],t_); print('  lot %d filled to the photo, %.0f -> %.0f m2'%(i,g_.area,q_.area))
have=[shapely.make_valid(Polygon(r[0],[q for q in r[1:] if len(q)>2])) for k,r,t in P if near(k,r[0])]
osm=SL.read_lots(D+'/Assets/PSXRacing/Resources/charlotte_city.bytes'); n0,=struct.unpack_from('<i',rest,0); p=4+n0*struct.calcsize('<iifbffffB'); pt0=p; nt,=struct.unpack_from('<i',rest,p); p+=4; tr={}; raw={}
for _ in range(nt):
    pr=p; li,m=struct.unpack_from('<iH',rest,p); p+=6; G=[]
    for _ in range(m):
        nr,=struct.unpack_from('<H',rest,p); p+=2; rr=[]
        for _ in range(nr): c,=struct.unpack_from('<H',rest,p); rr.append(np.frombuffer(rest,'<f4',2*c,p+2).reshape(-1,2)); p+=2+8*c
        G.append(Polygon(rr[0],[q for q in rr[1:] if len(q)>2]))
    tr[li]=unary_union(G)
    raw[li]=rest[pr:p]
pt1=p
com=[(g,t) for g,t in SV.load('C:/Users/mcgee/PSXWork/dd/county_impervious_2026-12-20/commercial/unzipped/Impervious_Commercial.gpkg','Impervious_Commercial',*bx,('subtheme',))]; CP=[g for g,t in com if t=='Paved']; CB=unary_union([g for g,t in com if t=='Building']); CU=unary_union(CP); gone={}   # (12-31) the map's own lots along the road give way to the survey's, which have their islands, lawns and ends as on the photo
for i,g in enumerate(osm):
    if g is None or not g.intersects(box(*bx)) or g.distance(S)>25: continue
    q=tr.get(i,g).buffer(0); f=q.difference(CB)
    if f.area>1 and f.intersection(CU).area>.4*f.area: gone[i]=q
GF=os.path.join(os.path.dirname(sys.argv[6]),'al_gone_lots.json') if len(sys.argv)>6 else ''   # map lots the photo does not have (a field: Tryon S 5,685 to 5,727)
for i in (json.load(open(GF)) if os.path.exists(GF) else []): gone[i]=tr.get(i,osm[i]).buffer(0)
cut_={}   # a scrap a trim left beside the road, by itself on the grass, goes; the lot stays
for i,g in enumerate(osm):
    if g is None or i in gone or i not in tr or g.distance(S)>25 or not g.intersects(box(*bx)): continue
    q=pl(tr[i].buffer(0)); r_=[p_ for p_ in q if p_.area>=80 or p_.distance(S)>12 or p_.area<4]
    if r_ and len(r_)<len(q): cut_[i]=unary_union(r_); tr[i]=cut_[i]; print('  map lot',i,'scraps beside the road left out',[round(p_.area) for p_ in q if p_ not in r_])
def trec(i,g):
    o=struct.pack('<iH',i,len(pl(g)))
    for p_ in pl(g):
        R=[np.array(p_.exterior.coords)[:-1]]+[np.array(c.coords)[:-1] for c in p_.interiors]; o+=struct.pack('<H',len(R))+b''.join(struct.pack('<H',len(r))+r.astype('<f4').tobytes() for r in R)
    return o
GU=unary_union(list(gone.values())); print('map lots given up for the survey',len(gone),'of',sum(1 for g in osm if g is not None and g.intersects(box(*bx)) and g.distance(S)<=25),'%.0f m2'%GU.area)
print(nt,"trims"); mine=[tr.get(i,g) for i,g in enumerate(osm) if g is not None and i not in gone and g.intersects(box(*bx))]; H=unary_union([g.buffer(0) for g in have+mine]); print(len(have),'lots there from the survey,',len(mine),'of the map')
TR=unary_union([Polygon(r).buffer(0) for r in EX]); sv=[(g,t) for g,t in SV.load('C:/Users/mcgee/PSXWork/dd/county_impervious_2026-12-20/commercial/unzipped/Impervious_Commercial.gpkg','Impervious_Commercial',*bx,('subtheme',))]; bld=unary_union([g for g,t in sv if t=='Building']); add=[]
wayin=ends.buffer(7,cap_style='flat')
from bldsee import bld as _bld   # a building the game does not have leaves no hole in the lot round it
GB=unary_union([Polygon(q).buffer(0) for q,h_,hid,st in _bld('D:/Claude Code/wt/ground/Assets/PSXRacing/Resources/charlotte_bld.bytes') if len(q)>2 and not hid and q[:,0].min()<bx[2] and q[:,0].max()>bx[0] and q[:,1].min()<bx[3] and q[:,1].max()>bx[1]]); NB=[g for g,t in sv if t=='Building' and g.intersection(GB).area<.15*g.area and not any(g.distance(Polygon(r))<25 for r in (json.load(open(sys.argv[8])) if len(sys.argv)>8 else [])[:1])]   # (a building site stays bare ground)
for i,(g,t) in enumerate(sv):
    if g.distance(S)>14 and not g.intersects(GU): continue
    m=[q for q in NB if q.distance(g)<1.5] if t=='Paved' else []
    if m: print('  %d missing building(s) filled in the lot at (%.0f,%.0f)'%(len(m),g.centroid.x,g.centroid.y)); sv[i]=(max(pl(unary_union([g]+m).buffer(.8,join_style='mitre').buffer(-.8,join_style='mitre')),key=lambda q:q.area),t)
for g in [q for g,t in sv if t=='Paved' and (g.distance(S)<14 or g.intersects(GU)) for q in SL.clean(g,SL.KIND_COM) if q.distance(S)<14 or q.intersection(GU).area>20]:
    ov=g.intersection(H).area/g.area
    if ov>.3 : A=g; g=g.difference(H.buffer(.05)); g=unary_union([q for q in pl(g) if q.distance(ends)<1. and q.area>2]); print('  lot already there: only what is missing at a mouth, %.0f m2'%g.area)
    if g.is_empty: continue
    # the grass and walk between lot and curb, but asphalt right up to every mouth
    j=unary_union([g,S]).buffer(4,join_style='mitre').buffer(-4,join_style='mitre').intersection(wayin); q=unary_union([g.difference(road.buffer(4.2)),g.intersection(wayin),j]).difference(S.buffer(.02)).difference(H.buffer(.02))
    if EX and g.intersects(TR): q=unary_union([q,TR]).buffer(.6,join_style='mitre').buffer(-.6,join_style='mitre').difference(S.buffer(.02)).difference(H.buffer(.02))
    if DV: q=q.difference(AP)
    q=q.difference(q.difference(q.buffer(-1.7).buffer(1.8)).intersection(S.buffer(4)).difference(wayin.buffer(.3)))   # no thin strip of lot beside a lane that leads into it
    add+=[z for z in SL.clean(q.buffer(.02),SL.KIND_COM) if z.area>4]
if H.distance(ends)<8:   # a lot of the map's own that stops short of its mouth
    j=unary_union([H.intersection(ends.buffer(25)),S]).buffer(4,join_style='mitre').buffer(-4,join_style='mitre').intersection(ends.buffer(7,cap_style='flat')).difference(S.buffer(.02)).difference(unary_union([H]+add).buffer(.02)); j=j.difference(AP) if DV else j; add+=[z for z in pl(j) if z.area>4 and z.distance(H)<.2]
add=[max(pl(a.difference(unary_union(add[:i]).buffer(.02))),key=lambda q:q.area) if i else a for i,a in enumerate(add)]
HB=[q.representative_point() for q in pl(GB.buffer(-1.5)) if q.area>40]; HT=shapely.STRtree(HB)
def hide(g): c=HB[int(HT.nearest(g.representative_point()))]; return np.array([[c.x,c.y],[c.x+1,c.y],[c.x,c.y+1]],'<f4').tobytes()   # a lot given up: a square yard under the nearest building
EXS=json.load(open(sys.argv[8])) if len(sys.argv)>8 else []
add=[a for a in add if not a.is_empty and a.area>4]
if DV:
    BK=unary_union([LineString(d['back']).buffer(1.2,cap_style='flat') for d in DV]); add=[a if a.area>25 or a.intersection(BK).area<1 else max(pl(a.intersection(BK)),key=lambda q:q.area) for a in add]   # what joins lot and apron stays at the apron
out=[a for a in add if (a.area<400 and a.distance(ends)>3 or a.area<25 and a.distance(ends)>.5) and not any(a.distance(Polygon(r))<.1 for r in EXS)]; add=[a for a in add if not((a.area<400 and a.distance(ends)>3 or a.area<25 and a.distance(ends)>.5) and not any(a.distance(Polygon(r))<.1 for r in EXS))]   # (12-31) paths and patios beside a house are no parking lot, and no splinters
print('  left out, no lot:',[(round(a.area),round(a.centroid.x),round(a.centroid.y)) for a in out])
for r in EXS: add+=[z for z in pl(Polygon(r).difference(S.buffer(.02)).difference(AP).difference(H.buffer(.02))) if z.area>4]
add=[max(pl(a.difference(unary_union(add[:i]).buffer(.02))),key=lambda q:q.area) if i else a for i,a in enumerate(add)]
for a in add: a=shapely.geometry.polygon.orient(a.simplify(.1),1.); P.append((1,[np.array(r.coords)[:-1] for r in [a.exterior]+[q for q in a.interiors if Polygon(q).area>3]],b'\0')); print('  new %.0f m2 at (%.0f,%.0f), to the mouths %.2f m'%(a.area,a.centroid.x,a.centroid.y,a.distance(ends)))
if DV:   # their records: lot, street piece, place, side, half width, reach from the street's line to the apron's back
    import streetfile as F; from streetfile import at; k=F.Kit(D); ids=sorted({e for x in XS for e in [a[0] for a in x['arms']]+list(x['inside'])}); n0,=struct.unpack_from('<i',rest,0); f='<iifbffffB'; z=struct.calcsize(f); M=b''; old_=[(i,shapely.make_valid(Polygon(r[0]))) for i,(kk,r,t) in enumerate(P[:len(P)-len(add)]) if near(kk,r[0])]; new=[(len(P)-len(add)+i,a) for i,a in enumerate(add)]
    for d in DV:
        c=np.array(d['foot']); b=np.array(d['back']).mean(0); best=None
        for e in ids:
            if k.E[e][3]!=(4 if os.environ.get('OWROAD','albemarle')=='albemarle' else 3): continue
            Pe=k.P[e]; L_=LineString(Pe); s_=L_.project(shapely.Point(c)); 
            if s_<1 or s_>L_.length-1:
                s_=min(max(s_,1.),L_.length-1.)
                if np.hypot(*(c-np.array(at(Pe,s_))))>12: continue
            v=np.array(at(Pe,s_)); t=np.array(at(Pe,min(s_+1,L_.length)))-np.array(at(Pe,max(s_-1,0))); w=c-v; r=np.hypot(*w)
            if best is None or r<best[0]: best=(r,e,s_,1 if t[0]*w[1]-t[1]*w[0]>0 else -1)
        r,e,s_,sd=best; dep=np.hypot(*(b-c)); lot=min(new+old_,key=lambda q:q[1].distance(shapely.Point(b))+(.01 if q in old_ else 0))
        nv=(b-c)/dep; av=np.array([-nv[1],nv[0]]); gap=0.   # (12-31) where the lot begins a little behind the apron, on any of three lines, the apron reaches it
        for q_ in(-.8,0,.8):
            z_=next((g_ for g_ in np.arange(0,2.05,.1) if lot[1].covers(shapely.Point(b+av*q_*d['half']+nv*(g_+.05)))),0.); gap=max(gap,float(z_))
        dep+=gap; gaps_=globals().setdefault('gaps_',[]); gaps_.append(round(gap,1))
        M+=struct.pack(f,lot[0],e,s_,sd,d['half'],r+dep,s_-d['half'],s_+d['half'],0); print('  driveway',d['name'],'piece',e,'s %.1f side %d half %.1f reach %.1f (curb %.1f, apron %.1f)'%(s_,sd,d['half'],r+dep,r,dep),'lot',lot[0],'%.1f m away'%lot[1].distance(shapely.Point(b)))   # (the slab runs into the lot by itself: SurveyMouthIntoM)
    R_=[trec(k,cut_[k]) if k in cut_ else v for k,v in raw.items() if k not in gone]+[struct.pack('<iHHH',k,1,1,3)+hide(gone[k]) for k in sorted(gone)]
    import ow; dv_=[struct.unpack_from(f,M,i*z) for i in range(len(DV))]; keep_=b''; lost={}; nk=0   # (12-31) the old ways in along the traced street go: the photo's driveways are its ways in; on a side street only one that lies on a new one goes
    for i in range(n0):
        q=rest[4+i*z:4+i*z+z]; r_=struct.unpack(f,q); e=r_[1]
        st_=ow.sy([at(k.P[e],min(max(r_[2],0.),LineString(k.P[e]).length))])[0][0] if e in ids else 0; rg_=[float(v) for v in os.environ.get('OWRANGE','-1e9,1e9').split(',')]
        if e in ids and rg_[0]<=st_<=rg_[1] and (str(k.names[k.E[e][2]]).startswith(ow.MAIN) and k.E[e][3]==ow.CLS or any(d[1]==e and d[3]==r_[3] and abs(d[2]-r_[2])<3 for d in dv_)): lost.setdefault(r_[0],[]).append((e,round(r_[2],1),r_[3])); continue
        keep_+=q; nk+=1
    left_={struct.unpack_from(f,keep_,i*z)[0] for i in range(nk)}|{d[0] for d in dv_}; no_=[l for l in lost if l not in left_]; print('  old ways in dropped',n0-nk,'of',len(lost),'lots; without a way in now:',[(l,lost[l]) for l in no_])
    rest=struct.pack('<i',nk+len(DV))+rest[4:4+n0*z][:0]+keep_+M+struct.pack('<i',len(R_))+b''.join(R_)+rest[pt1:]
open(Q,'wb').write(L.write(h,P,rest)); print('  aprons made longer (m)',sorted(x for x in globals().get('gaps_',[]) if x)); print(len(add),'added,',len(P),'polygons')

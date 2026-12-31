# uc/alisl.py IN.bytes OUT.bytes s0 s1 : the island plan with MEDIANS' traced medians between two stations of the chain in place of what is there; uc/ow117/al_isl.json = the rings for the outline solver
import sys,struct,json,numpy as np,shapely; sys.dont_write_bytecode=True; A_=sys.argv; sys.path[:0]=['uc','.','C:/Users/mcgee/PSXWork/medians145/cs']; import ow; from shapely.geometry import Polygon,LineString,Point
s0,s1=float(A_[3]),float(A_[4]); MB='C:/Users/mcgee/PSXWork/batch1/from_medians/albemarle/'; pl=lambda g:[x for x in getattr(g,'geoms',[g]) if x.geom_type=='Polygon' and x.area>.05]
S=np.arange(s0-80,s1+80,1.); X=ow.xy(np.c_[S,np.full(len(S),7.5)]); mid=LineString(X); band=shapely.union_all([LineString(X[max(0,i):i+6]).buffer(11,cap_style='flat') for i in range(80,80+int(s1-s0),5)]).buffer(.1)
b=open(A_[1],'rb').read(); v,nz,n_p,ns=struct.unpack_from('<iiii',b,4); p=20; Z=b[p:p+20*nz]; p+=20*nz; REC=[]
for _ in range(n_p):
    a=p; h=struct.unpack_from('<ihhBBBH',b,p); p+=13; q=[]
    for j in range(h[6]): g=b[p]; q.append(struct.unpack_from('<2f',b,p+1)); p+=10+(20 if g&2 else 12)
    REC.append((h,b[a:p],q))
SG=[b[p+28*i:p+28*i+28] for i in range(ns)]
st=lambda x,z:mid.project(Point(x,z))+s0-80   # station of a place
def rng(P): c=np.asarray(P.exterior.coords); c=c[::max(1,len(c)//60)]; t=[st(*q) for q in c]; return min(t),max(t)
across=lambda s:LineString([ow.xy((s,-15))[0],ow.xy((s,30))[0]])
I=[]
for q in json.load(open(MB+'medians.json')):
    g=Polygon(q['ring']).buffer(0)
    if not g.intersects(band.buffer(45)): continue
    a,z=rng(g)
    if a>s1-3 or z<s0+3: continue
    if z>s1+6: g=max(pl(g.difference(across(s1+6).buffer(.01)).buffer(0)),key=lambda x:x.distance(Point(ow.xy((s1+40,7.5))[0])) if x.area>5 else -1); z=s1+6; print('  cut at the east end:',q['name'],round(g.area))
    P=[Polygon(r).buffer(0) for r in (q.get('planted') or [])]; parts=[]
    if q['kind']=='concrete' or not P: parts=[('concrete',g)]
    elif q['kind']=='planted': parts=[('grass',g)]
    else:   # the bed with its own curb, the rest concrete: cut straight across at the bed's ends
        cut=[]
        for x in P: u,w=rng(x); cut+=[t for t in(u-.4,w+.4) if a+1.5<t<z-1.5]
        h=g.difference(shapely.union_all([across(t).buffer(.002,cap_style='flat') for t in cut])) if cut else g
        parts=[('grass' if any(x.intersection(y).area>.3*y.area for x in P) else 'concrete',y) for y in pl(h)]
    for i,(kd,y) in enumerate(parts):
        r=np.asarray(shapely.geometry.polygon.orient(Polygon(y.exterior).simplify(.03),1.).exterior.coords)[:-1]
        if Polygon(r).area>.6: I.append(dict(name=q['name']+('' if len(parts)==1 else ' %d'%i),kind=kd,source='eye',sheet=True,flat=bool(q.get('flat')),ring=[[round(float(a),3),round(float(b),3)] for a,b in r])); print('%-34s %-8s %5.0f sq m  s %.0f to %.0f'%(I[-1]['name'],kd,Polygon(r).area,*rng(Polygon(r))))
json.dump(I,open('uc/ow117/al_isl.json','w')); hull=shapely.union_all([Polygon(q['ring']).buffer(0) for q in I]); old={}
for h,r,q in REC:
    if len(q)>2: old.setdefault(h[0],[]).append(Polygon(q).buffer(.004))
O={i:shapely.union_all(g) for i,g in old.items() if any(x.distance(band)<5 for x in g)}; hit={i for i,g in O.items() if g.intersects(band) and g.intersection(band).area>.3*g.area or g.intersects(hull)}; print('old islands out',{i:(round(O[i].area),[round(t) for t in rng(max(pl(O[i]),key=lambda x:x.area))]) for i in hit})
sys.argv=A_[:1]; sys.path.insert(0,'C:/Users/mcgee/PSXWork/medians145/cs'); import ipl; sys.argv=A_; base=max(h[0] for h,_,_ in REC)+1; tmp='uc/ow117/_isl_new.bytes'; z=[]
for s in np.arange(s0,s1,5.): c,d=ow.xy([(s,7.5),(s+1,7.5)]); u=(d-c)/np.hypot(*(d-c)); z.append((*c,9.5,*u))
ipl.write(tmp,z,I); n=open(tmp,'rb').read(); _,nz2,np2,ns2=struct.unpack_from('<iiii',n,4); p=20; Z2=n[p:p+20*nz2]; p+=20*nz2; R2=[]
for _ in range(np2):
    a=p; h=struct.unpack_from('<ihhBBBH',n,p); p+=13
    for j in range(h[6]): p+=10+(20 if n[p]&2 else 12)
    R2.append(struct.pack('<i',h[0]+base)+n[a+4:p])
S2=[n[p+28*i:p+28*i+28] for i in range(ns2)]; keep=[r for h,r,_ in REC if h[0] not in hit]; gone=shapely.union_all([O[i] for i in hit]+[hull]).buffer(3); K=[s for s in SG if not gone.contains(Point(struct.unpack_from('<2f',s,0)))]
open(A_[2],'wb').write(b'IPLN'+struct.pack('<iiii',v,nz+nz2,len(keep)+np2,len(K)+ns2)+Z+Z2+b''.join(keep)+b''.join(R2)+b''.join(K)+b''.join(S2)); print('pieces',n_p,'->',len(keep)+np2,'signs',ns,'->',len(K)+ns2,'zones',nz,'->',nz+nz2)

# curbpark.py CITY LANEPLAN ISLANDPLAN PARKING.txt OUT.bytes OUT.tsv : curb parking -> the game's file (CPRK v1: closed strips as polygons, parked cars) and a list for checks.
# Each car is measured against the curb that is built (outlines and islands): moved in up to 0.6 m where it would stand over the curb, left out where even that does not do.
import sys,struct,os; CT,LP,IP,SRC,OUT,TSV=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'.')
from street import *; import isl
c=City(CT); HL,HW=2.35,.9
def pt(i,s,v): Q=c.P[i]; p=at(Q,[s])[0]; t=tan(Q,s); return p+v*np.array([-t[1],t[0]]),t
import json; from shapely.geometry import Polygon,LineString,Point; from shapely.ops import unary_union
G=os.environ.get('OUTJ','C:/Users/mcgee/PSXWork/batch1/from_ground/outlines20/outlines145.json'); J=json.load(open(G)); O=[(Polygon(j['outline']).buffer(0),unary_union([LineString([r['left'],r['right']]).buffer(.6) for r in j['rows']]) if j['rows'] else Point(0,0)) for j in J]; PL=Lanes(LP)
CT_={}   # the curbs traced on the photo (charlotte_curbtrace.bytes, what the game builds): (piece, 0 left 1 right) -> stretches
if os.environ.get("CTR"):
    B=open(os.environ["CTR"],"rb").read(); q_=12
    for _ in range(struct.unpack_from("<i",B,8)[0]): e_,s_,n_=struct.unpack_from("<iBH",B,q_); q_+=7; CT_.setdefault((e_,s_),[]).append(np.frombuffer(B,"<f4",2*n_,q_).reshape(-1,2).astype(float)); q_+=8*n_
def curb(i,s,p,t,v):   # how far the built curb lies outside the car's outer side
    side=1 if v>0 else -1; n=side*np.array([-t[1],t[0]]); d=99.
    for q in (-2.2,0,2.2):
        z=pt(i,s+q,v)[0]; K=PL.get(i,cum(c.P[i])[-1]); y=K[:,1 if v>0 else 2]; g=y==y; e=float(np.interp(s+q,K[g,0],y[g]))-abs(v)-HW if g.any() else 99.
        for Q,rw in O:
            if Q.distance(Point(z))>3: continue
            cut=LineString([z-n*3,z+n*8]).intersection(Q.boundary.difference(rw)); g=[u for u in (cut.geoms if hasattr(cut,'geoms') else [cut]) if not u.is_empty]
            if g: e=min((np.array(u.coords[0])-z)@n for u in g)-HW
        for a in CT_.get((i,0 if v>0 else 1),[]):
            if a[0,0]-.3<=s+q<=a[-1,0]+.3: e=float(np.interp(s+q,a[:,0],a[:,1]))-abs(v)-HW
        d=min(d,e)
    return d
rows=[];cars=[]
for l in open(SRC):
    w=l.split('#')[0].split()
    if not w: continue
    i=int(w[1]); L=cum(c.P[i])[-1]
    if w[0]=='ROW':
        k=np.array(list(map(float,w[2:]))).reshape(-1,3); k[:,0]=np.clip(k[:,0],0,L); ss=np.unique(np.r_[np.arange(k[0,0],k[-1,0],4.),k[-1,0]])
        a=[pt(i,s,np.interp(s,k[:,0],k[:,1]))[0] for s in ss]; b=[pt(i,s,np.interp(s,k[:,0],k[:,2]))[0] for s in ss]
        rows.append((i,k[0,0],k[-1,0],k[0,1],np.array(a+b[::-1]),len(ss)))
    else:
        v=float(w[2])
        for s in map(float,w[3:]):
            p,t=pt(i,s,v); e=curb(i,s,p,t,v); V=v
            if e<.12:
                m=.12-e
                if m>.65: print('left out, no pavement: %d %s s %.1f v %.1f, curb %.2f'%(i,c.E[i]['name'],s,v,e)); continue
                V=v-m*np.sign(v); p,t=pt(i,s,V)
            d=t if v<0 or c.E[i]['oneway'] else -t; cars.append([i,s,V,p,d,w[0]=='CAR*'])
print(len(rows),'strips',len(cars),'cars')
for n,(i,s,v,p,d,_) in enumerate(cars):
    if not any(r[0]==i and r[1]-.5<=s<=r[2]+.5 and r[3]*v>0 for r in rows): print('car outside its strip',i,s,v)
    for m in cars[:n]:
        if np.hypot(*(m[3]-p))<5.0: print('cars %.1f m apart'%np.hypot(*(m[3]-p)),i,s,m[0],m[1])
with open(OUT,'wb') as f:
    f.write(struct.pack('<Iii',0x4B525043,1,len(rows)))
    for r in rows: f.write(struct.pack('<ii',r[5],len(r[4]))); f.write(r[4].astype('<f4').tobytes())
    f.write(struct.pack('<i',len(cars)))
    for n,(i,s,v,p,d,e) in enumerate(cars): f.write(struct.pack('<fff',p[0],p[1],np.degrees(np.arctan2(d[0],d[1])))+bytes([(n*37+i)%48]))
with open(TSV,'w') as f:
    f.write('piece\tname\tside\tfrom\tto\tmiddle_from_line\theading\tcar\tphoto\tx\tz\n')
    for i,s,v,p,d,e in cars: f.write('%d\t%s\t%s\t%.1f\t%.1f\t%.2f\t%.1f\tyes\t%s\t%.2f\t%.2f\n'%(i,c.E[i]['name'],'left' if v>0 else 'right',s-HL,s+HL,v,np.degrees(np.arctan2(d[0],d[1]))%360,'empty marked place' if e else 'car on the photo',*p))
    for i,a,b,v,P,_ in rows: f.write('%d\t%s\t%s\t%.1f\t%.1f\t%.2f\t\tstrip\tclosed to traffic\t\t\n'%(i,c.E[i]['name'],'left' if v>0 else 'right',a,b,v))

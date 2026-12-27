# pits and ditches in what one sees from above (new pieces, old side roads, race road, ground): how far a place lies under the surface a 3 m wide body would rest on
import sys,re,json,numpy as np,shapely
from soup import read,up,Top
from scipy import ndimage
from shapely.geometry import LineString,Point
G=read('ground_b12.txt'); GRT=np.concatenate([v[up(v)] for k,v in G.items() if k[0].startswith('GroundN')]); GR=Top(GRT); OLD=np.concatenate([v[up(v)] for k,v in G.items() if re.match(r'SideRoad_\d|Road|Kerb',k[0])]); wp=np.array(json.load(open('wp.json'))); L=LineString(wp[1935:2364][:,[0,2]])
def mine(f):
    d=json.load(open(f)); T=[]
    for p in d['parts']:
        if p['m'] in('white','yellow','ramp') or not p['t']: continue
        v=np.array(p['v'],float).reshape(-1,3).copy()
        if p['w']: w=np.array(p['w']); y,_=GR.at(v[:,[0,2]]); m=(w>0)&(y>-1e8); v[m,1]+=(y[m]-.07-v[m,1])*w[m]
        T.append(v[np.array(p['t']).reshape(-1,3)])
    T=np.concatenate(T); return T[up(T)]
S=.5; b=L.buffer(95).bounds; xs=np.arange(b[0],b[2],S); zs=np.arange(b[1],b[3],S); X,Z=np.meshgrid(xs,zs); P=np.c_[X.ravel(),Z.ravel()]; ln=shapely.distance(L,shapely.points(P)); k=ln<90; P_=P[k]
r=6; yy,xx=np.mgrid[-r:r+1,-r:r+1]; foot=(yy**2+xx**2)<=r*r
def field(T): t=Top(T); y,_=t.at(P_); H=np.full(len(P),np.nan); H[k]=np.where(y<-1e8,np.nan,y); return H.reshape(X.shape)
def depth(H): F=np.where(np.isnan(H),-1e3,H); return np.where(np.isnan(H),0,ndimage.grey_closing(F,footprint=foot)-F)
g=field(np.concatenate([GRT,OLD])); D0=depth(g); out={}
for f in sys.argv[1:]: H=np.fmax(g,field(mine(f))); D=depth(H); out[f]=(H,D)
for f,(H,D) in out.items():
    lay=(D>.45)&(ndimage.maximum_filter(H-g>.02,5)); lab,n=ndimage.label(lay); print(f,'places deeper than 0.45 m beside or on my pieces:',n); R=[]
    for i,sl in enumerate(ndimage.find_objects(lab)):
        m=lab[sl]==i+1; a=m.sum()*S*S; dd=np.where(m,D[sl],0); j=np.unravel_index(dd.argmax(),dd.shape); x,z=xs[sl[1].start+j[1]],zs[sl[0].start+j[0]]
        if a>=1: R.append((dd.max()*np.sqrt(a),dd.max(),a,4*(1935+int(np.hypot(*(wp[1935:2364][:,[0,2]]-[x,z]).T).argmin())),L.distance(Point(x,z)),x,z,D0[sl[0].start+j[0],sl[1].start+j[1]]))
    for q in sorted(R,reverse=True)[:14]: print('   %.2f m deep, %.1f m2, at %d m, %.0f m beside (%.1f %.1f); the ground alone there %.2f'%q[1:])
if len(sys.argv)>2:
    A,B=out[sys.argv[1]][0],out[sys.argv[-1]][0]; d=np.nan_to_num(A-B); lab,n=ndimage.label(d>.3); print('sunk by more than 0.3 m from first to last:',n)
    for i,sl in enumerate(ndimage.find_objects(lab)):
        m=lab[sl]==i+1; dd=np.where(m,d[sl],0); j=np.unravel_index(dd.argmax(),dd.shape); x,z=xs[sl[1].start+j[1]],zs[sl[0].start+j[0]]
        if m.sum()>3: print('   %.2f m, %.1f m2 at %d m, %.0f m beside (%.1f %.1f)'%(dd.max(),m.sum()*S*S,4*(1935+int(np.hypot(*(wp[1935:2364][:,[0,2]]-[x,z]).T).argmin())),L.distance(Point(x,z)),x,z))

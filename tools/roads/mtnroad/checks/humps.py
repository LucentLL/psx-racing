# humps.py <json> : small round humps in the laid land (bushes, hedges and cars the survey took for ground): higher than 2 ft over the ground around them, no wider than about 40 ft
import sys,json,numpy as np; from scipy.ndimage import grey_opening,label,maximum_position; from hw import S
d=json.load(open(sys.argv[1])); wp=np.load('waypoints.npy')[:,[0,2]]
P=[]; 
for p in d['parts']:
    if p['m'] in('verge','floor'): P.append(np.array(p['v'],float).reshape(-1,3))
V=np.concatenate(P); x0,z0=V[:,0].min(),V[:,2].min(); h=1.; nx,nz=int((V[:,0].max()-x0)/h)+2,int((V[:,2].max()-z0)/h)+2
import soup; T=np.concatenate([np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3) for p in d['parts'] if p['m'] not in('white','yellow','curbface')]); T=T[soup.up(T)]; X=np.stack(np.meshgrid(x0+np.arange(nx)*h,z0+np.arange(nz)*h,indexing='ij'),-1).reshape(-1,2); Y=soup.Top(T).at(X)[0].reshape(nx,nz); ok=Y>-1e8
F=np.where(ok,Y,1e6); y,x=np.ogrid[-6:7,-6:7]; O=grey_opening(F,footprint=x*x+y*y<=36); from scipy.ndimage import distance_transform_edt as DT; H=np.where(ok&(DT(ok)>6.5)&(O<1e5),Y-O,0); L,n=label(H>.6); R=[]
for k in range(1,n+1):
    a=(L==k).sum(); i=maximum_position(H,L,k); q=np.array([x0+i[0]*h,z0+i[1]*h]); j=np.hypot(*(wp-q).T).argmin(); t=wp[(j+1)%len(wp)]-wp[j-1]; t/=np.hypot(*t); R.append((H[i],a,j*4,float((q-wp[j])@np.array([t[1],-t[0]]))))
R=[r for r in R if r[1]>=4]; print(len(R),'humps'); [print('%6d m %+5.0f m off: %.1f ft high, %d m2'%(r[2],r[3],r[0]*3.28,r[1])) for r in sorted(R,key=lambda r:-r[0]/(1+abs(r[3])/20))[:40]]

# uc/owdrv.py DATA OUTLINES_IN own LIST.json : driveways on a traced road: the outline runs straight past each (its round mouth goes) and the place is written for the lot plan (uc/ow117/drives.json: foot, tangent, half width, end of the apron)
# LIST: [name, side (+1 north), s0, s1, y at the back of the apron]
import sys,json,numpy as np; sys.path[:0]=['uc','.']; import ow,olblock as O; from shapely.geometry import Polygon,LineString,Point
D,IN,own,LS=sys.argv[1:5]; h,B,rest=O.read(IN); x=[b for b in B if b['own']==int(own)][0]; R=np.array(x['ring'],float); F=list(x['flag']); q=ow.sy(R); LI=json.load(open(LS)); ar=lambda r:Polygon(r).area; a0=ar(R)
out=[]
def near(side,lo,hi,s,d):   # the ring point nearest s among those that lie closest to the road (the curb's own line between two mouths)
    k=[i for i in range(len(q)) if lo<=q[i,0]<=hi and (14<q[i,1]<24 if side>0 else -13<q[i,1]<0)]
    if not k: return near(side,lo-12*(d<0),hi+12*(d>0),s,d)
    m=min(side*q[i,1] for i in k); return q[min((i for i in k if side*q[i,1]<m+.15),key=lambda i:abs(q[i,0]-s))]
for nm,side,s0,s1,yb in LI:
    A=near(side,s0-15,s0+.3,s0,-1); E=near(side,s1-.3,s1+15,s1,1)
    ia=int(np.argmin(np.hypot(*(q-A).T))); ie=int(np.argmin(np.hypot(*(q-E).T))); n=len(R)
    f=lambda i,j:(j-i)%n; i,j=(ia,ie) if f(ia,ie)<f(ie,ia) else (ie,ia); gone=[(i+k)%n for k in range(1,f(i,j))]
    print('%-5s'%nm,'curb line from s %.1f y %.2f to s %.1f y %.2f'%(*A,*E),'ring points out',len(gone),'mouth edges out',sum(F[k] for k in gone+[i]))
    P=[xy_ for xy_ in ow.xy([(A[0]+(E[0]-A[0])*w,A[1]+(E[1]-A[1])*w) for w in np.linspace(0,1,max(2,int(abs(E[0]-A[0])/4)+1))[1:-1]])]
    if q[i][0]>q[j][0]: P=P[::-1]
    keep=[(i-k)%n for k in range(n-len(gone))][::-1]   # j .. i in ring order
    R=np.array([R[k] for k in keep]+P); F=[F[k] for k in keep]+[0]*len(P); F[len(keep)-1]=0; q=ow.sy(R)
    m=.5*(s0+s1); y=A[1]+(E[1]-A[1])*(m-A[0])/(E[0]-A[0]); out.append(dict(name=nm,side=side,s=m,half=.5*(s1-s0),foot=ow.xy((m,y))[0].tolist(),back=ow.xy([(s0,yb),(s1,yb)]).tolist(),y=float(y),yb=yb))
p=Polygon(R); print('ring valid',p.is_valid,'area %.0f -> %.0f'%(a0,p.area),'points',len(R),'mouths left',sum(F)); 
for i in range(len(R)):
    if F[i]: print('   open end s %.0f y %.1f to s %.0f y %.1f'%(*q[i],*q[(i+1)%len(R)]))
x['ring']=[tuple(v) for v in R.tolist()]; x['flag']=F; O.write(D+'/CityPlan/charlotte_outlines.bytes',h,B,rest); json.dump(out,open('uc/ow117/drives.json','w'))

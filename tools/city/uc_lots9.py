# lots9.py : the lot plan (charlotte_lotplan.bytes): read(b) -> polygons [(kind, rings, tail)] with everything else kept; write back. find(DATA, x,z,r) lists what lies near a place
import struct,sys,numpy as np
def read(b):
    gw,gh=struct.unpack_from('<ii',b,24); p0=32+(gw*gh+7)//8; n,=struct.unpack_from('<i',b,p0); p=p0+4; P=[]
    for _ in range(n):
        k=b[p]; nr,=struct.unpack_from('<H',b,p+1); p+=3; R=[]
        for _ in range(nr): m,=struct.unpack_from('<H',b,p); R.append(np.frombuffer(b,'<f4',2*m,p+2).reshape(-1,2)); p+=2+8*m
        t=b[p:p+1+17*b[p]]; p+=len(t); P.append((k,R,t))
    return b[:p0],P,b[p:]
def write(h,P,rest):
    o=[h,struct.pack('<i',len(P))]
    for k,R,t in P: o.append(struct.pack('<BH',k,len(R))); o+=[struct.pack('<H',len(r))+np.asarray(r,'<f4').tobytes() for r in R]; o.append(bytes(t))
    return b''.join(o)+bytes(rest)
if __name__=='__main__':
    b=open(sys.argv[1]+'/CityPlan/charlotte_lotplan.bytes','rb').read(); h,P,rest=read(b); assert write(h,P,rest)==b; print(len(P),'polygons, read and written back the same')
    from shapely.geometry import Polygon,Point; import shapely
    for a in sys.argv[2:]:
        x,z=map(float,a.split(',')[:2]); r=float(a.split(',')[2]) if a.count(',')>1 else 3; print(a)
        for i,(k,R,t) in enumerate(P):
            q=R[0]
            if q[:,0].min()>x+r or q[:,0].max()<x-r or q[:,1].min()>z+r or q[:,1].max()<z-r: continue
            g=shapely.make_valid(Polygon(q,[y for y in R[1:] if len(y)>2])); d=g.distance(Point(x,z))
            if d<r: print('   polygon',i,'kind',k,'rings',len(R),'area %.0f'%g.area,'dist %.1f'%d,'bounds',np.round(g.bounds,0).tolist(),'tail',t[0],'records')
        n,=struct.unpack_from('<i',rest,0)
        for i in range(n):
            r_=struct.unpack_from('<iifbffffB',rest,4+30*i)
            if 0: pass

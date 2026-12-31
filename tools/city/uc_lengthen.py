# uc/lengthen.py DATA_IN DATA_OUT : two of the new side streets go on along the photo as far as the photo reaches, with the pieces they have (12-30: their ends could just be made out from the race road)
import sys,json,struct; sys.path[:0]=['uc','.']; import streetfile as F,numpy as np
from streetfile import cum,at,grid; from dem import dem
MORE={25599:[(5934.8,12542.4),(5947.2,12535.0),(5963.3,12524.8),(5979.4,12515.0),(5984.4,12511.8)],   # Hampton Church Road
      25603:[(5438.,12087.3),(5426.2,12092.6),(5412.,12098.),(5398.5,12103.6)]}                      # the street at (5602,12019)
def lengthen(k,e,pts):
    Q=k.P[e]; L0=cum(Q)[-1]; n=k.E[e][1]; assert sum(n in r[:2] for r in k.E)==1,'not an open end'
    P=np.vstack([Q,np.array(pts,float)]).astype('<f4').astype(float); k.P[e]=P; k.E[e][12]=len(P); k.N[n][:2]=[float(v) for v in P[-1]]; L1=k.L(e)
    for q in k.lane: a,_=k.lane[q]; h,kn=k.lrec(a[e],L0); a[e]=k.lput(h,kn,L1,lambda x:min(x,L0))
    w=k.walk[e]; n0,s0=struct.unpack_from('<Hf',w,0); m,z=grid(L1); j=[int(np.clip(round((min(z+10*q,L0)-s0)/10),0,n0-1)) for q in range(m)] if n0 else []
    k.walk[e]=struct.pack('<Hf',len(j),z)+w[6:10]+b''.join(w[10+2*x:12+2*x] for x in j); n1,_,d,pv=k.strip[e]; assert n1==n0; k.strip[e]=(len(j),z,b''.join(d[4*x:4*x+4] for x in j),pv)
    y,mk=k.H[e]; assert not mk; nq=int(round(L1/10))+1; t=np.linspace(0,L1,nq); old=np.interp(t,np.linspace(0,L0,len(y)),y)/100.
    f=np.arange(0,L1+.01,2.); g=np.array([float(dem(*at(P,s))) for s in f]); g=np.convolve(np.pad(g,7,'edge'),np.ones(15)/15,'valid'); g=np.interp(t,f,g); off=y[-1]/100.-np.interp(L0,t,g); new=np.where(t<=L0,old,g+off*np.clip(1-(t-L0)/40,0,1)); k.H[e]=(np.round(100*new).astype(int),[])
    k.log.append('piece %d: %.1f -> %.1f m, height at the old end %.2f (ground %.2f), at the new end %.2f, steepest %.1f %%'%(e,L0,L1,y[-1]/100.,y[-1]/100.-off,new[-1],np.abs(np.diff(new)/np.diff(t)).max()*100))
# Rocky River Road West beside North Tryon: width, center line and double yellow as on the photo (the state raster had it 10 ft too wide, two white lines in the middle)
c1=lambda q:[(5462+x*.04,11646-y*.04) for x,y in q]; c3=lambda q:[(5510+x*.042857,11596-y*.042857) for x,y in q]
RN=c1([(250,110),(330,230),(430,360),(510,440),(600,550),(720,690),(860,840),(1000,1000),(1160,1170)])+c3([(30,0),(210,200),(450,440),(650,650),(960,940),(1200,1100)])
RS=c1([(180,485),(270,580),(360,680),(480,797),(620,940),(700,1045),(780,1140),(900,1268)])+c3([(0,330),(160,530),(330,690),(420,780),(540,880),(720,1040),(900,1185),(1100,1330)])
RY=c1([(440,520),(870,993)])+c3([(0,100),(600,740),(1200,1160)])
def rocky(k):
    from shapely.geometry import LineString
    for e in(16570,16571):
        P=k.P[e]; L=k.L(e)
        for q in k.lane:
            a,_=k.lane[q]; h,kn=k.lrec(a[e],L); s=np.asarray(kn[0],float); v=np.array(kn[1],float); w=v.copy()
            for i,x in enumerate(s):
                p=at(P,np.clip(x,.2,L-.2)); d=at(P,min(L,x+2))-at(P,max(0,x-2)); d/=np.hypot(*d); n=np.array((-d[1],d[0])); r=[]
                for line,sg in((RS,1),(RN,-1),(RY,0)):
                    g=LineString([p-n*14,p+n*14]).intersection(LineString(line)); r.append(None if g.is_empty else (np.array(g.geoms[0].coords[0] if hasattr(g,'geoms') else g.coords[0])-p)@n*100)
                if None in r: continue
                f=1. if e==16570 else np.clip(x/25,0,1); w[i]=v[i]*(1-f)+np.array([r[0],-r[1],r[2]])*f
            if e==16570: w[-1]=w[-2]   # inside the crossing
            a[e]=bytes([0,255,9,1,1,17,0,0])+a[e][len(h):len(h)+6]+np.round(w).astype('<i2').tobytes()
            if q=='laneplan_read': print('piece',e,'knots at',s.round(0).tolist(),'left right shift cm: was',v[[0,-1]].tolist(),'now',w.round().tolist())
if __name__=='__main__':
    k=F.Kit(sys.argv[1]); [lengthen(k,e,p) for e,p in MORE.items()]; rocky(k); k.save(sys.argv[2])

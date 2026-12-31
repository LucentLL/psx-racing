# uc/al3.py DATA NEWDIR s0 s1 : the new outlines put into DATA's file (old ones with the same nodes out, TRCD = all), MEDIANS' asphalt lanes opened with the survey's own corners, driveways: outline straight past them; uc/ow117/al_drives.json, al_own.json
import os,sys,json,struct; os.environ['OWEND']='4300'; A=sys.argv; sys.path[:0]=['uc','.']; import numpy as np,shapely,ow,olblock as O,importlib.util as iu; from shapely.geometry import Polygon,LineString,Point; from olsplit import split
D,ND=A[1:3]; s0,s1=float(A[3]),float(A[4]); FO=D+'/CityPlan/charlotte_outlines.bytes'; MB='C:/Users/mcgee/PSXWork/batch1/from_medians/albemarle/'
b0=open(FO,'rb').read(); b1=open(ND+'/charlotte_outlines.bytes','rb').read(); h,B,rest=O.read(FO); h1,N,_=O.read(ND+'/charlotte_outlines.bytes'); cut_=lambda b:b[:b.rfind(b'TRCD')] if b'TRCD' in b[-400:] else b; C0=split(cut_(b0))[2]; C1=split(cut_(b1))[2]
i=rest.rfind(b'TRCD'); old=list(struct.unpack_from('<%di'%struct.unpack_from('<i',rest,i+4)[0],rest,i+8)) if i>=0 else []; own=[b['own'] for b in N]; mem=set(m for b in N for m in b['members'])
out=[b for b in B if set(b['members'])&mem]; assert not any(b['own']==3108 for b in out); B=[b for b in B if not set(b['members'])&mem]; old=[o for o in old if o not in {b['own'] for b in out}]
drop={a[0] for b in out for a in b['arms']}-{a[0] for b in B for a in b['arms']}
print('old outlines out',[b['own'] for b in out],'curb rows of pieces',sorted(drop))
_s=iu.spec_from_file_location('sv152','C:/Users/mcgee/PSXWork/pc152/trace/survey.py'); SV=iu.module_from_spec(_s); _s.loader.exec_module(SV); X=ow.xy(np.c_[np.arange(s0,s1,20.),np.full(len(np.arange(s0,s1,20.)),7.)]); rw=SV.load('C:/Users/mcgee/PSXWork/county_pavement_2026-11-27/Impervious_RightOfWay.gpkg','Impervious_RightOfWay',*(X.min(0)-60),*(X.max(0)+60),('subtheme',)); PV=[g for g,t in rw if t=='Edge-of-Pavement']; WK=[g for g,t in rw if t=='Sidewalk']; TP,TW=shapely.STRtree(PV),shapely.STRtree(WK)
sta=lambda R:ow.sy(np.asarray(R,float)); DR=json.load(open(MB+'driveways.json')); drives=[]; Q=[]
for r in DR:
    q=sta([r['p0'],r['p1']]); 
    if np.isfinite(q).all() and s0<q[:,0].mean()<s1: Q.append((float(q[:,0].min()),float(q[:,0].max()),1 if r['side']=='north' else -1,'apron' in r['kind']))
Q.sort(); done=set()
def curb(q,side,s):   # the ring's own height at a station, on the road's near line
    y=[]
    for u,v in zip(q,np.roll(q,-1,0)):
        if np.isfinite(u).all() and np.isfinite(v).all() and min(u[0],v[0])<=s<=max(u[0],v[0]) and abs(u[0]-v[0])>1e-6 and abs(u[0]-v[0])<230: w=u[1]+(v[1]-u[1])*(s-u[0])/(v[0]-u[0]); y.append(w)
    y=[w for w in y if (w>10 if side>0 else w<2)]; return min(y,key=abs) if y else None
for b in N:
    R=np.array(b['ring'],float); F=list(b['flag']); a0=Polygon(R).area; q=sta(R); lo,hi=np.nanmin(q[:,0]),np.nanmax(q[:,0])
    for z,(u,v,side,apron) in enumerate(Q):
        m=.5*(u+v)
        if not lo<m<hi or z in done: continue
        q=sta(R); W=[(s,curb(q,side,s)) for s in np.arange(u-14,v+14.1,.5) if lo<s<hi]; W=[w for w in W if w[1] is not None]; sd=lambda w:side*w[1]
        L_=[w for w in W if w[0]<=u-.2]; R_=[w for w in W if w[0]>=v+.2]
        if not L_ or not R_: print('  NO CURB beside',round(m)); continue
        ml,mr=min(map(sd,L_)),min(map(sd,R_)); P0=max((w for w in L_ if sd(w)<ml+.12),key=lambda w:w[0]); P1=min((w for w in R_ if sd(w)<mr+.12),key=lambda w:w[0]); line=lambda s:P0[1]+(P1[1]-P0[1])*(s-P0[0])/(P1[0]-P0[0]); bulge=max(side*(w[1]-line(w[0])) for w in W if P0[0]<=w[0]<=P1[0]); done.add(z)
        fl=[i for i in range(len(R)) if F[i] and P0[0]<sta(R)[i][0]<P1[0]]
        def splice(new,flags):   # the ring between the two places replaced
            global R,F
            ex=LineString(np.vstack([R,R[:1]])); a_,c_=[ow.xy(p)[0] for p in(P0,P1)]; pa,pc=ex.project(Point(a_)),ex.project(Point(c_)); d=np.r_[0,np.cumsum(np.hypot(*np.diff(np.vstack([R,R[:1]]),axis=0).T))]; Lg=d[-1]; fwd=(pc-pa)%Lg<(pa-pc)%Lg; x,y=(pa,pc) if fwd else (pc,pa); keep=[i for i in range(len(R)) if not ((d[i]-x)%Lg<=(y-x)%Lg+1e-6)]
            st=next(j for j in range(len(keep)) if (keep[j]-1)%len(R)!=keep[j-1]) if len(keep)<len(R) else next(j for j in range(len(R)) if (d[j]-y)%Lg==min((d[t]-y)%Lg for t in range(len(R)))); K=keep[st:]+keep[:st]; E_=([a_]+list(new)+[c_]) if fwd else ([c_]+list(new)[::-1]+[a_]); f_=(flags if fwd else flags[::-1]); R=np.array([R[i] for i in K]+E_); F=[F[i] for i in K]+f_+[0]; F[len(K)-1]=0
        if apron:
            if bulge>.15 or fl: splice([],[0]); print('  driveway %.0f %s: outline straightened, it stood %.1f m out, open ends out %d'%(m,'N' if side>0 else 'S',bulge,len(fl)))
            y=line(m); dd=[]
            for s in(u-4,u-2.5,v+2.5,v+4):
                c=ow.xy((s,line(s)))[0]; e=ow.xy((s,line(s)+side*8))[0]; l=LineString([c,e])
                for j in TW.query(l,predicate='intersects'): t=l.intersection(WK[j]); dd+=[Point(c).distance(Point(w)) for g in getattr(t,'geoms',[t]) if g.geom_type=='LineString' and g.length>.8 and g.distance(Point(c))<4.5 for w in g.coords[-1:]] 
            bk=float(np.clip(np.median(dd),2.2,5.5)) if dd else 3.3; yb=y+side*bk; drives.append(dict(own=b['own'],name='%s%.0f'%('N' if side>0 else 'S',m),side=side,s=m,half=.5*(v-u),foot=ow.xy((m,y))[0].tolist(),back=ow.xy([(u,yb),(v,yb)]).tolist(),y=float(y),yb=float(yb),walk=bool(dd)))
        else:   # an asphalt lane: the survey's own corners, 6 m deep, its end open
            if any(abs(sta([z_])[0][0]-m)<12 and side*sta([z_])[0][1]>side*line(m)+2 for a_ in b['arms'] for z_ in(a_[3],a_[4])): print('  asphalt lane %.0f: a street of the map ends here already'%m); continue
            rad,dep=4.6,7.; fl_=lambda s_,sg:[(s_-sg*rad+sg*rad*np.sin(t),line(s_)+side*rad*(1-np.cos(t))) for t in np.linspace(0,np.pi/2,8)]   # (not in the survey: MEDIANS' opening on the photo, round corners of 15 ft, its end open)
            P0=(u-rad,line(u-rad)); P1=(v+rad,line(v+rad)); l=[ow.xy(p)[0] for p in fl_(u,1)[1:]+[(u,line(u)+side*dep)]]; r=[ow.xy(p)[0] for p in [(v,line(v)+side*dep)]+fl_(v,-1)[:0:-1]]; splice(l+r,[0]*len(l)+[1]+[0]*len(r)); print('  asphalt lane %.0f %s: opened, mouth %.1f m at the curb, %.1f m wide inside, %d points'%(m,'N' if side>0 else 'S',P1[0]-P0[0],np.hypot(*(l[-1]-r[0])),len(l)+len(r)))
    P=Polygon(R); 
    if not P.is_valid: print('NOT VALID',b['own'],shapely.is_valid_reason(P))
    if Polygon(R).exterior.is_ccw is False: print('CLOCKWISE',b['own'])
    b['ring']=[tuple(p) for p in R.tolist()]; b['flag']=F; print(b['own'],'area %.0f -> %.0f'%(a0,P.area),'points',len(R),'open ends',sum(F))
cu={e:[tuple(map(float,x)) for x in k] for e,k in C0.items() if e not in drop}
for e,k in C1.items(): k=[tuple(map(float,x)) for x in k]; a=[x for x in cu.get(e,[]) if x[0]<k[0][0]-.4 or x[0]>k[-1][0]+.4]; cu[e]=sorted(a+k)
w=b'CURB'+struct.pack('<i',len(cu))+b''.join(struct.pack('<ii',e,len(cu[e]))+b''.join(struct.pack('<5f',*x) for x in cu[e]) for e in sorted(cu)); tr=sorted(old+own); w+=b'TRCD'+struct.pack('<i%di'%len(tr),len(tr),*tr)
O.write(FO,h,B+N,w); print('outlines',len(B)+len(N),'laid as one surface',tr); json.dump(drives,open('uc/ow117/al_drives.json','w')); json.dump(own,open('uc/ow117/al_own.json','w')); print(len(drives),'driveways, no survey walk beside',[d['name'] for d in drives if not d['walk']]); print('openings not met',[round(.5*(q[0]+q[1])) for i,q in enumerate(Q) if i not in done])

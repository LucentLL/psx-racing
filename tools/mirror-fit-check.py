# MIRROR FIT CHECK (owner 12-22: mirror glass outside its housing). Run before a build: python tools/mirror-fit-check.py <project>; exit 1 = a car that is not in KNOWN fails.
# every shell: does the mirror's glass (the game's own row) sit inside its housing's recess? per mirror, seen square on:
# GATE 2 (12-22, the reviewer: 'Evo in cockpit view, the housing's edge covers 18 and 22 % of the picture'): from the driver's own eye, both
# hands, the share of each live picture that the car's own shell stands in front of. More than EYE_MAX % = fail.
# GATE 1, the ring 2..10 mm outside the glass's outline: is there housing there (cover %), and does it stand nearer the driver than the glass (rim mm)?
import re,glob,os,sys,numpy as np
R=(sys.argv[1] if len(sys.argv)>1 else ".").replace("\\","/")+"/Assets/PSXRacing"
_m=re.search(r"Inset = ([0-9.]+)f",open(R+"/Scripts/DoorMirrors.cs",encoding="utf-8-sig").read()); INSET=float(_m.group(1))*1000 if _m else 0.0
src=open(R+"/Scripts/DoorMirrors.Table.cs",encoding="utf-8-sig").read()
rows={}
for m in re.finditer(r'new Entry\("([^"]+)"(.*?)\}\),?\s*(?=new Entry|\};)',src+"",re.S):
    arrs=[np.array([float(x.rstrip('f')) for x in re.findall(r'-?\d+\.\d+f',a)]) for a in re.findall(r'\{([^}]*)\}?',m.group(2)+'}')]
    rows[m.group(1)]=[a for a in arrs if len(a)]
def obj(f):
    V=[];F=[]
    for l in open(f,encoding='utf-8',errors='ignore'):
        if l.startswith('v '): V.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('f '):
            i=[int(q.split('/')[0]) for q in l.split()[1:]]; i=[k-1 if k>0 else len(V)+k for k in i]
            F+=[(i[0],i[a],i[a+1]) for a in range(1,len(i)-1)]
    V=np.array(V); V[:,0]*=-1; return V,np.array(F)
def raster(tri2,dep,org,shape,px,buf):
    for T,D in zip(tri2,dep):
        q=(T-org)/px; lo=np.maximum(np.floor(q.min(0)).astype(int),0); hi=np.minimum(np.ceil(q.max(0)).astype(int)+1,shape)
        if (hi<=lo).any(): continue
        X,Y=np.meshgrid(np.arange(lo[0],hi[0])+.5,np.arange(lo[1],hi[1])+.5,indexing='ij')
        d=(q[1]-q[0]); e=(q[2]-q[0]); det=d[0]*e[1]-d[1]*e[0]
        if abs(det)<1e-9: continue
        u=((X-q[0,0])*e[1]-(Y-q[0,1])*e[0])/det; v=((Y-q[0,1])*d[0]-(X-q[0,0])*d[1])/det
        ok=(u>=-1e-6)&(v>=-1e-6)&(u+v<=1+1e-6); z=D[0]+u*(D[1]-D[0])+v*(D[2]-D[0])
        s=buf[lo[0]:hi[0],lo[1]:hi[1]]; s[ok]=np.maximum(s[ok],z[ok])
def dil(m,r):
    o=m.copy()
    for dx in range(-r,r+1):
        for dy in range(-r,r+1):
            if dx*dx+dy*dy<=r*r: o|=np.roll(np.roll(m,dx,0),dy,1)
    return o
def filled(m):   # the outline with its inside: an open-backed housing still holds its glass
    o=np.zeros_like(m); o[0,:]=o[-1,:]=o[:,0]=o[:,-1]=True; o&=~m
    while True:
        n=dil(o,1)&~m
        if n.sum()==o.sum(): return ~o
        o=n
out=[]
for key,a in rows.items():
    fs=glob.glob(f"{R}/Art/Car/Models/{key}/{key}.obj")
    if not fs: out.append((key,None)); continue
    V,F=obj(fs[0])
    for s in range(0,len(a)-1,2):
        f,t=a[s],a[s+1].reshape(-1,3,3); C,A,B,N,mn,mx=f[:3],f[3:6],f[6:9],f[9:12],f[12:15],f[15:18]
        A=A/np.linalg.norm(A);B=B/np.linalg.norm(B);N=N/np.linalg.norm(N)
        P=V[F]; box=((P.min(1)>=mn-.004)&(P.max(1)<=mx+.004)).all(1); H=P[box]
        n=np.cross(H[:,1]-H[:,0],H[:,2]-H[:,0]); L=np.linalg.norm(n,axis=1); H=H[L>1e-10]; n=n[L>1e-10]/L[L>1e-10,None]
        pl=lambda X:np.stack([(X-C)@A,(X-C)@B],-1); dz=lambda X:(X-C)@N
        gz=dz(t).mean()
        # the shell's own glass faces: 5 mm (or a pane more) under the row's, parallel to it, inside it
        own=np.zeros(len(H),bool); gc=t.mean(1)
        for i in range(len(H)):
            c=H[i].mean(0); d=gc-c; 
            if (np.linalg.norm(d-np.outer(d@N,N),axis=1)<.0015).any() and abs((n[i]@N))>.6: own[i]=True
        px=.001; org=np.array([-.22,-.16]); shape=np.array([440,320])
        g=np.full(shape,-9.); raster(pl(t),dz(t),org,shape,px,g); gm=g>-8
        face=(n@N)<-.02
        h=np.full(shape,-9.); k=face&~own; raster(pl(H[k]),dz(H[k]),org,shape,px,h)
        cov=gm|(h>-8); clo=~dil(~dil(cov,14),14); gap=clo&~cov
        # only the gap that touches the glass
        seed=dil(gm,2)&gap; 
        for _ in range(40):
            n2=dil(seed,1)&gap
            if n2.sum()==seed.sum(): break
            seed=n2
        ring=dil(gm,8)&~dil(gm,1)&(h>-8); near=(h>gz-.012)
        rr=h[ring&near]; rim=(np.percentile(rr,75)-gz)*1000 if ring.any() and len(rr)>30 else float('nan')
        ow=np.full(shape,-9.); raster(pl(H[own]),dz(H[own]),org,shape,px,ow); lost=(gm&~dil(ow>-8,2)).sum()/max(1,gm.sum())   # a row that no longer lies on the shell's own glass
        al=np.full(shape,-9.); raster(pl(H[~own]),dz(H[~own]),org,shape,px,al); poke=(gm&~filled(dil(al>-8,2))).sum()*px*px*1e4 if (al>-8).sum()>gm.sum()*.8 else 0.   # glass past the housing's outer edge
        over=(gm&~dil(~gm,4)&(h>gz-INSET/1000+.0005)).sum()*px*px*1e4   # cm2 of the picture, 4 mm inside its edge (a lip over the edge is right), with an arm or the housing before it
        out.append((key,'L' if s==0 else 'R',seed.sum()*px*px*1e4,rim,rim+5,gm.sum()*px*px*1e4,lost,poke,over))
# known and open on 12-22: gap (cm2) or glass (mm over the lip) of today; a car may get better, not worse. Take a row out when its mesh is repaired.
KNOWN={"landrover":(11,1),"mustang_67":(1.8,1),"mb_pagoda":(1.5,1),"charger_69":(1.4,1),"daytona_69":(1.4,1),"classic_roadster":(.6,7.5)}
OVER={"ford_transit":2.0}   # its mount block covers the lower corner of the glass
bad=0
for key,side,gap,rim,_,area,lost,poke,over in sorted([o for o in out if o[1]],key=lambda r:-r[2]):
    proud=0 if rim!=rim else max(0,-(rim+INSET)); g,p=KNOWN.get(key,(.6,1.0)); fail=gap>g or proud>p or (lost>.1 and key not in KNOWN) or (poke>1.5 and key not in KNOWN) or (over>OVER.get(key,.6)); bad+=fail
    if fail or key in KNOWN: print('%s %-18s %s  open gap beside the glass %.1f cm2, glass outside the lip %.1f mm, past the housing %.1f cm2, covered by an arm %.1f cm2, row off the shell %.0f%%'%("FAIL " if fail else "known",key,side,gap,proud,poke,over,lost*100))
# ---- GATE 2. The eye as CockpitInterior.Fit3 places it (Scripts/CockpitFit.cs + CockpitFit.Table.cs, the shell's prefab), the cut as CabinClip makes it.
import math
EYE_MAX=10.0
EYE_KNOWN={k:"traffic only, nobody sits in it" for k in("crown_victoria","fullsize_police","fullsize_taxi","fullsize_trooper","ford_transit")}
_s=open(R+"/Scripts/CockpitFit.Table.cs",encoding="utf-8-sig").read(); _c=re.search(r"CalibZ = ([\d.]+)f, CalibY = ([\d.]+)f",_s); CZ,CY=float(_c[1]),float(_c[2])
FITS={k:[float(x.rstrip("f")) for x in v.split(", ")] for k,v in re.findall(r'new Row\("(\w+)", ([^)]*)\)',_s)}   # header z, y, side glass, belt
def see(T,e,w,r,u,px,half,buf,keep=None):
    n=buf.shape[0]
    for t in T-e:
        d=t@w
        if d.min()<.05: continue
        a=((t@r)/d+half)/px; b=((t@u)/d+half)/px; x0,x1,y0,y1=max(0,int(a.min())),min(n,int(a.max())+2),max(0,int(b.min())),min(n,int(b.max())+2)
        det=(a[1]-a[0])*(b[2]-b[0])-(a[2]-a[0])*(b[1]-b[0])
        if x0>=x1 or y0>=y1 or abs(det)<1e-12: continue
        I,J=np.meshgrid(np.arange(x0,x1)+.5,np.arange(y0,y1)+.5,indexing='ij'); p=((I-a[0])*(b[2]-b[0])-(J-b[0])*(a[2]-a[0]))/det; q=((J-b[0])*(a[1]-a[0])-(I-a[0])*(b[1]-b[0]))/det
        ok=(p>=-1e-6)&(q>=-1e-6)&(p+q<=1+1e-6); z=1/((1-p-q)/d[0]+p/d[1]+q/d[2])
        if keep is not None: ok&=keep(e+z[...,None]*(w+(I*px-half)[...,None]*r+(J*px-half)[...,None]*u))
        B=buf[x0:x1,y0:y1]; B[ok]=np.minimum(B[ok],z[ok])
def seat(key,a,rhd):   # the driver's eye, the mesh's frame to the car's, the mirrors, the cabin's cut
    d={m[1]:float(m[2]) for m in re.finditer(r"(?m)^  (bodyYaw|bodyYOffset|bodyZOffset|cowlZ|cowlY): (\S+)",open(f"{R}/Resources/CarModels/{key}.prefab").read())}
    back=-1 if abs(d['bodyYaw']-180)<90 else 1; car=lambda P:P*[back,1,back]+[0,d['bodyYOffset'],d['bodyZOffset']]; hz,hy,side,_=FITS[key]; hy-=.015; M=[(a[i],a[i+1].reshape(-1,3,3)) for i in range(0,len(a)-1,2)]
    Z=np.clip((d['cowlZ']-hz)/.622/CZ,.75,1.05); Y=np.clip((hy-d['cowlY'])/.398/CY,.85,1.12); an=np.clip(Y/Z,1/1.18,1.18); g=math.sqrt(Y*Z); Y,Z=g*math.sqrt(an),g/math.sqrt(an)
    Z=np.clip(max(Z,(d['cowlZ']-min(back*f[2]+d['bodyZOffset'] for f,_ in M)+.30)/1.2178),.75,1.25); A=np.clip((min(min(abs(f[12]),abs(f[15])) for f,_ in M)-.01)/.714,.8,1); A=np.clip(min(A,(side-.015)/.714),.8,1)
    e=np.array([(.405 if rhd else -.405)*A,d['cowlY']+Y*.293,d['cowlZ']-Z*1.2178]); tail=e[2]-Z*1.1167; KB=[np.sort(car(np.array([f[12:15],f[15:18]])),0)+[[-.03],[.03]] for f,_ in M]
    keep=lambda q:~((q[...,2]<d['cowlZ'])&(q[...,2]>tail)&(np.abs(q[...,0])<.714*A+.01))|np.any([((q>=b[0])&(q<=b[1])).all(-1) for b in KB],0)
    return e,car,lambda P:(P-[0,d['bodyYOffset'],d['bodyZOffset']])*[back,1,back],M,keep
def hidden(key,a,rhd):
    e,car,_,M,keep=seat(key,a,rhd)
    V,F=obj(f"{R}/Art/Car/Models/{key}/{key}.obj"); H=V[F][:,::-1]; res=[]
    for f,t in M:
        N=f[9:12]/np.linalg.norm(f[9:12]); own=np.zeros(len(H),bool); gc=t.mean(1); n=np.cross(H[:,1]-H[:,0],H[:,2]-H[:,0]); n/=np.maximum(np.linalg.norm(n,axis=1),1e-12)[:,None]
        for i in np.nonzero((np.abs(H.mean(1)-f[:3])<.3).all(1))[0]:   # the shell's own glass: not drawn under a live picture (DoorMirrors.HideOwnGlass)
            q=gc-H[i].mean(0); own[i]=abs(n[i]@N)>.6 and (np.linalg.norm(q-np.outer(q@N,N),axis=1)<.0015).any()
        Q=car(t-N*INSET/1000); P=car(H[~own]); c=Q.reshape(-1,3).mean(0)-e; D=np.linalg.norm(c); w=c/D; k=(P-e)@w; P=P[(k.max(1)>.05)&(k.min(1)<D+.3)]
        m=np.cross(P[:,1]-P[:,0],P[:,2]-P[:,0]); P=P[((e-P[:,0])*m).sum(1)>0]; r=np.cross([0,1,0],w); r/=np.linalg.norm(r); u=np.cross(w,r); half=.16/D; px=.0008/D; pic=np.full((400,400),np.inf); hou=pic.copy()
        see(Q,e,w,r,u,px,half,pic); see(P,e,w,r,u,px,half,hou,keep); s=np.isfinite(pic); res.append((100*(s&(hou<pic-1e-5)).sum()/max(1,s.sum()),'L' if Q[...,0].mean()<0 else 'R'))
    return res
eyes=0; worst=(0,'')
for key,a in rows.items():
    if key not in FITS or not os.path.exists(f"{R}/Art/Car/Models/{key}/{key}.obj"): continue
    for hand in(False,True):
        for v,side in hidden(key,a,hand):
            if len(a)<4 and (side=='R')!=hand: continue   # one mirror, the driver's (the '70: a left-hand car)
            eyes+=1; f=v>EYE_MAX and key not in EYE_KNOWN; bad+=f
            if key not in EYE_KNOWN: worst=max(worst,(v,f"{key} {'RHD' if hand else 'LHD'} {side}"))
            if v>EYE_MAX: print('%s %-18s %s %s  %.1f %% of the picture hidden from the driver by the car itself%s'%("FAIL " if f else "known",key,'RHD' if hand else 'LHD',side,v,'' if f else ' ('+EYE_KNOWN[key]+')'))
print("MIRROR SEEN FROM THE SEAT: %d pictures, most hidden %.1f %% (%s), limit %.0f %%"%(eyes,worst[0],worst[1],EYE_MAX))
# ---- GATE 3 (12-23, bright dots along the upper edge of the FC's door mirror: the lit wall behind the car, through a slit). From the driver's eye, all
# round the picture's edge: what is neither the picture, nor its turned-back edge (DoorMirrorRig.GlassMesh), nor the housing as the shader draws it (the
# shell's own glass cut out, DoorMirrorRig.Outlines) and lies within 5 mm of the picture is a CRACK. More than CRACK_MAX mm2 = fail.
# A rim of the shell's own glass on view beside the picture (a painted line) counts the same.
CRACK_MAX=1.5
CRACK_KNOWN={"landrover":3.8,"mb_pagoda":3.8,"liftback_95":3.0}   # slits in the shell's own mesh, there without any cut too
RIM_KNOWN={"midship_coupe":3.5}   # its own glass reaches 0.5 mm past the row, 80 mm2 of it on view before 12-23
_d=open(R+"/Scripts/DoorMirrors.cs",encoding="utf-8-sig").read(); _g=lambda n,o:float(m[1]) if (m:=re.search(n+r" = ([0-9.]+)f?;",_d)) else o
STAND=_g("TableStand",.005); CELLS=int(_g("CutCellsIn",0)); BACK=_g("EdgeBack",STAND-INSET/1000+.0005); OUT=_g("EdgeOut",0.); _b=re.search(r"TableStand \+ ([0-9.]+)f\), -\(DoorMirrors\.Inset \+ ([0-9.]+)f\)",_d); DEEP,TOP=STAND+float(_b[1]),INSET/1000+float(_b[2])
def slits(key,a,mm=.4):
    e,car,mesh,M,keep=seat(key,a,False); V,F=obj(f"{R}/Art/Car/Models/{key}/{key}.obj"); H=V[F][:,::-1]; res=[]
    toward=lambda P:P[((e-P[:,0])*np.cross(P[:,1]-P[:,0],P[:,2]-P[:,0])).sum(1)>0]
    for f,t in M:
        C,N=f[:3],f[9:12]/np.linalg.norm(f[9:12]); U=np.stack([f[3:6]/(f[3:6]@f[3:6]),f[6:9]/(f[6:9]@f[6:9])]); W2=np.array([256,128]); cut=np.full(W2,-1.)
        for tr in t:   # the outline: a cell is in when its middle is in a triangle
            q=((tr-C)@U.T*.5+.5)*W2-.5; z=(tr-C)@N; d1,d2=q[1]-q[0],q[2]-q[0]; det=d1[0]*d2[1]-d2[0]*d1[1]; lo=np.maximum(np.ceil(q.min(0)).astype(int),0); hi=np.minimum(np.floor(q.max(0)).astype(int),W2-1)
            if abs(det)<1e-6 or (hi<lo).any(): continue
            X,Y=np.meshgrid(np.arange(lo[0],hi[0]+1),np.arange(lo[1],hi[1]+1),indexing='ij'); s=((X-q[0,0])*d2[1]-d2[0]*(Y-q[0,1]))/det; w=(d1[0]*(Y-q[0,1])-(X-q[0,0])*d1[1])/det
            ok=(s>=-1e-4)&(w>=-1e-4)&(s+w<=1.0001); B=cut[lo[0]:hi[0]+1,lo[1]:hi[1]+1]; B[ok]=(z[0]+s*(z[1]-z[0])+w*(z[2]-z[0]))[ok]
        for _ in range(CELLS):
            n=np.pad(cut>-.9,1); cut=np.where(np.all([n[1+x:257+x,1+y:129+y] for x in(-1,0,1) for y in(-1,0,1)],0),cut,-1.)
        def drawn(P):
            q=mesh(P)-C; u=q@U.T; z=q@N; i=np.clip(((u*.5+.5)*W2).astype(int),0,W2-1); k=cut[i[...,0],i[...,1]]
            return keep(P)&~((np.abs(u)<1).all(-1)&(np.abs(z)<.05)&(z>k-DEEP)&(z<k-TOP))
        T=(t-N*INSET/1000); E=[(T[i,j],T[i,(j+1)%3]) for i in range(len(T)) for j in range(3)]; same=lambda x,y:((x-y)**2).sum()<1e-8
        rim=[(x,y) for x,y in E if not same(x,y) and not any(same(x,v) and same(y,u) for u,v in E)]; mid=T.reshape(-1,3).mean(0)
        def way(at):   # a rim corner's way back: DoorMirrorRig.GlassMesh's Back()
            o=np.zeros(3)
            for x,y in rim:
                if same(x,at) or same(y,at): d=np.cross(y-x,N); d/=np.linalg.norm(d); o+=d if d@((x+y)/2-mid)>=0 else -d
            return N*BACK-o/max(1e-9,np.linalg.norm(o))*OUT
        side=np.array([k for x,y in rim for k in([y,x,x-way(x)],[y,x-way(x),y-way(y)])]).reshape(-1,3,3)
        Q=car(T); c=Q.reshape(-1,3).mean(0)-e; D=np.linalg.norm(c); w=c/D; r=np.cross([0,1,0],w); r/=np.linalg.norm(r); u=np.cross(w,r); half=.14/D; px=mm/1000/D; n=int(280/mm); pic,all_=np.full((n,n),np.inf),np.full((n,n),np.inf)
        turn=1 if ((e-Q[:,0])*np.cross(Q[:,1]-Q[:,0],Q[:,2]-Q[:,0])).sum()>0 else -1; h=H[((H.min(1)>=f[12:15]-.004)&(H.max(1)<=f[15:18]+.004)).all(1)]
        see(toward(Q[:,::turn]),e,w,r,u,px,half,pic); see(toward(car(side)[:,::turn]),e,w,r,u,px,half,all_); see(toward(car(h)),e,w,r,u,px,half,all_,drawn); there=np.isfinite(pic)|np.isfinite(all_); k=round(1.6/mm)
        m=np.cross(h[:,1]-h[:,0],h[:,2]-h[:,0]); m/=np.maximum(np.linalg.norm(m,axis=1),1e-12)[:,None]; g=t.mean(1); own=[abs(m[i]@N)>.6 and (np.linalg.norm((g-h[i].mean(0))-np.outer((g-h[i].mean(0))@N,N),axis=1)<.0015).any() for i in range(len(h))]
        rest=np.full((n,n),np.inf); see(toward(car(h[np.array(own,bool)])),e,w,r,u,px,half,rest,drawn); line=(np.isfinite(rest)&(rest<=np.minimum(pic,all_)+1e-6)).sum()*mm*mm
        res.append(((~dil(~dil(there,k),k)&~there&dil(np.isfinite(pic),round(5/mm))).sum()*mm*mm,line,'L' if Q[...,0].mean()<0 else 'R'))
    return res
crk=0; top=(0,'')
for key,a in rows.items():
    if key not in FITS or not os.path.exists(f"{R}/Art/Car/Models/{key}/{key}.obj"): continue
    for v,own,side in slits(key,a):
        lim=CRACK_KNOWN.get(key,CRACK_MAX); rim=RIM_KNOWN.get(key,CRACK_MAX); crk+=1; bad+=(v>lim)+(own>rim)
        if own>CRACK_MAX: print('%s %-18s %s  the shell\'s own glass on view beside the picture, %.1f mm2'%("FAIL " if own>rim else "known",key,side,own))
        if key not in CRACK_KNOWN: top=max(top,(v,key+" "+side))
        if v>CRACK_MAX: print('%s %-18s %s  slit beside the picture, %.1f mm2 from the driver\'s eye'%("FAIL " if v>lim else "known",key,side,v))
print("MIRROR EDGE FROM THE SEAT: %d mirrors, widest slit %.1f mm2 (%s), limit %.1f mm2"%(crk,top[0],top[1],CRACK_MAX))
# ---- GATE 4 (12-24, a white zigzag across the R33's mirror glass, seen from outside: the road's edge line, mirrored by 16 faces whose normals did not agree).
# The glass is flat or evenly curved: its normals turn linearly across it. More than EVEN_MAX degrees off that = the mirrored world kinks. Cure: `evenGlass` in tools/carmodels/export_models.mjs.
EVEN_MAX=0.5
EVEN_KNOWN={"gtr_99":41.7,"charger_70":43.7,"hatch_76":13.7,"rally_sedan_99":1.3,"midship_coupe":1.0,"flatsix_turbo_96":0.9,"gt_liftback_97":0.9,"bmw_e30":8.0,"ford_transit":59.2}   # measured 12-24, not repaired yet (Charger: one sliver at the rim; the last two: traffic only): a car may get better, not worse
def even(key,a):
    n=[];F=[];V=[]
    for l in open(f"{R}/Art/Car/Models/{key}/{key}.obj",encoding='utf-8',errors='ignore'):
        if l.startswith('v '): V.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('vn '): n.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('f '):
            c=[x.split('/') for x in l.split()[1:]]
            if len(c[0])>2 and c[0][2]: F+=[[(int(x[0])-1,int(x[2])-1) for x in (c[0],c[i],c[i+1])] for i in range(1,len(c)-1)]
    if not F or not n: return []
    V=np.array(V)*[-1,1,1]; n=np.array(n)*[-1,1,1]; F=np.array(F); T=V[F[:,:,0]]; res=[]
    for s in range(0,len(a)-1,2):
        f,t=a[s],a[s+1].reshape(-1,3,3); C,N=f[:3],f[9:12]/np.linalg.norm(f[9:12]); A,B=[x/np.linalg.norm(x) for x in(f[3:6],f[6:9])]; gc=t.mean(1); mid=((gc-C)@N).mean()-STAND; own=[]
        for i in np.nonzero((np.abs(T.mean(1)-C)<.16).all(1)&(np.abs((T-C)@N-mid)<.004).all(1))[0]:
            d=gc-T[i].mean(0)
            if (np.linalg.norm(d-np.outer(d@N,N),axis=1)<.0015).any(): own.append(i)
        if not own: continue
        P=T[own].reshape(-1,3)-C; q=n[F[own][:,:,1]].reshape(-1,3); q=q/np.linalg.norm(q,axis=1)[:,None]; X=np.stack([np.ones(len(P)),P@A,P@B],1); Y=np.stack([q@A,q@B],1)
        res.append((math.degrees(np.linalg.norm(Y-X@np.linalg.lstsq(X,Y,rcond=None)[0],axis=1).max()),'L' if s==0 else 'R'))
    return res
evn=0; most=(0,'')
for key,a in rows.items():
    if not os.path.exists(f"{R}/Art/Car/Models/{key}/{key}.obj"): continue
    for v,side in even(key,a):
        lim=EVEN_KNOWN.get(key,EVEN_MAX); evn+=1; bad+=v>lim
        if key not in EVEN_KNOWN: most=max(most,(v,key+" "+side))
        if v>EVEN_MAX: print('%s %-18s %s  uneven glass: its normals are %.1f degrees off an even curve, a mirrored line kinks'%("FAIL " if v>lim else "known",key,side,v))
print("MIRROR GLASS EVEN: %d mirrors, most uneven %.2f degrees (%s), limit %.1f"%(evn,most[0],most[1],EVEN_MAX))
miss=[o[0] for o in out if o[1] is None]
print("MIRROR FIT %s: %d mirrors measured, %d fail; no mesh of that name: %s"%("FAILED" if bad else "OK",len([o for o in out if o[1]]),bad,miss)); sys.exit(1 if bad else 0)

# MIRROR FIT CHECK (owner 12-22: mirror glass outside its housing). Run before a build: python tools/mirror-fit-check.py <project>; exit 1 = a car that is not in KNOWN fails.
# every shell: does the mirror's glass (the game's own row) sit inside its housing's recess? per mirror, seen square on:
# the ring 2..10 mm outside the glass's outline: is there housing there (cover %), and does it stand nearer the driver than the glass (rim mm)?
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
miss=[o[0] for o in out if o[1] is None]
print("MIRROR FIT %s: %d mirrors measured, %d fail; no mesh of that name: %s"%("FAILED" if bad else "OK",len([o for o in out if o[1]]),bad,miss)); sys.exit(1 if bad else 0)

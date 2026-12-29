# ovl.py ZONE U0 U1 MID HALF OUT K OUTLINES.json ISLANDPLAN [TRACE] : photo strip with the outlines (red, mouths blue), islands (yellow) and car lanes (white) of a package
import sys,json,struct,numpy as np; ZN,U0,U1,MID,HALF,OUT,K,OJ,IP=sys.argv[1:10]; sys.argv=['x']
import strips as S,paintzones as Z,mos,isl; from PIL import Image,ImageDraw
U0,U1,MID,HALF,K=map(float,(U0,U1,MID,HALF,K)); O,d,n=Z.frame(ZN); W,H=int((U1-U0)*K),int(2*HALF*K); c=O+d*(U0+U1)/2+n*MID; M=float(np.hypot(U1-U0,2*HALF))+4; N=int(M*24); im,_=mos.pmos(c[0],c[1],M,N); A=np.asarray(im)
from scipy.ndimage import map_coordinates as mc
uu,vv=np.meshgrid(U0+(np.arange(W)+.5)/K,MID+HALF-(np.arange(H)+.5)/K); X=O[0]+d[0]*uu+n[0]*vv; Y=O[1]+d[1]*uu+n[1]*vv
R=np.stack([mc(A[...,k].astype(float),[N/2-(Y-c[1])*N/M,(X-c[0])*N/M+N/2],order=1) for k in range(3)],-1).clip(0,255).astype(np.uint8); I=Image.fromarray(R); D=ImageDraw.Draw(I)
px=lambda p:(((np.array(p)-O)@d-U0)*K,(MID+HALF-(np.array(p)-O)@n)*K)
for j in json.load(open(OJ)):
    P=j['outline']; D.line([px(p) for p in P+P[:1]],fill=(255,40,40),width=2)
    for r in j['rows']: D.line([px(r['left']),px(r['right'])],fill=(40,120,255),width=3)
b=open(IP,'rb').read(); o=8; nz,npc,ns=struct.unpack_from('<3i',b,o); o+=12+nz*20
for i in range(npc):
    idd,tx,tz,kd,src,fl,m=struct.unpack_from('<ihhBBBH',b,o); o+=13; V=[]
    for k in range(m): fg=b[o]; x,y=struct.unpack_from('<ff',b,o+1); o+=10; o+=20 if fg&2 else 12; V.append((fg,x,y))
    for k in range(m):
        if V[k][0]&1: D.line([px(V[k][1:]),px(V[(k+1)%m][1:])],fill=(255,230,0),width=2)
for l in open(Z.__dict__.get('T',None) or __import__('os').environ['PAINT_ZONES']+'/tracks.txt'):
    if l[0]=='#' or ':' not in l: continue
    f=Z.frame(l.split()[0]); q=[list(map(float,w.split(','))) for w in l.split(':',1)[1].split('#')[0].split()]; D.line([px(f[0]+f[1]*u+f[2]*v) for u,v in q],fill=(255,255,255),width=1)
for u in range(int(np.ceil(U0/5)*5),int(U1)+1,5): D.line([((u-U0)*K,0),((u-U0)*K,H)],fill=(0,110,110)); D.text(((u-U0)*K+2,2),str(u),fill=(255,255,0))
for v in range(int(np.ceil((MID-HALF)/5)*5),int(MID+HALF)+1,5): D.line([(0,(MID+HALF-v)*K),(W,(MID+HALF-v)*K)],fill=(0,110,110)); D.text((2,(MID+HALF-v)*K-10),str(v),fill=(255,255,0))
I.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+OUT,quality=92); print(OUT,I.size)

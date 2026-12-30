# eye.py OUT.jpg PIECE A B [HALF=13] [ALONG=14] [ACROSS=40] [REV] : one stretch of a piece straightened for reading lines by eye: stretched across the road, a ruler in meters from the map line (+ = left of a to b) on both sides and stations below, all OUTSIDE the photo; nothing drawn on it.
import sys,os; AV=sys.argv; sys.argv=['x']; from street import *; import mos,numpy as np
from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates
import streetnum as S; c=S.city(); OUT=AV[1]; i=int(AV[2]); a,b=float(AV[3]),float(AV[4]); V=float(AV[5]) if len(AV)>5 else 13.; ka=float(AV[6]) if len(AV)>6 else 14.; kv=float(AV[7]) if len(AV)>7 else 40.
P=c.P[i]; L=c.L[i]; a=max(a,0); b=min(b,L); st=np.arange(a,b,1/ka); q=np.array(at(P,st)); u=np.arange(a,b,2.); T=np.array([tan(P,min(max(z,.8),L-.8)) for z in u]); t=np.c_[np.interp(st,u,T[:,0]),np.interp(st,u,T[:,1])]; t/=np.hypot(*t.T)[:,None]; nn=np.c_[-t[:,1],t[:,0]]; H=int(2*V*kv); v=V-(np.arange(H)+.5)/kv
X=q[None,:,0]+v[:,None]*nn[None,:,0]; Z=q[None,:,1]+v[:,None]*nn[None,:,1]; A=np.zeros((H,len(st),3))
for x0 in range(0,len(st),int(20*ka)):
    s=slice(x0,min(len(st),x0+int(20*ka))); x,z=X[:,s],Z[:,s]; m=((x.min()+x.max())/2,(z.min()+z.max())/2); M=max(np.ptp(x),np.ptp(z))+4; N=int(min(3600,M*30)); ph=np.array(mos.pmos(m[0],m[1],M,N)[0]).astype(float)
    for j in range(3): A[:,s,j]=map_coordinates(ph[...,j],[((m[1]+M/2)-z)*N/M,(x-(m[0]-M/2))*N/M],order=1)
if os.environ.get('GRAY'):   # local contrast, smoothed along the road: worn paint shows better
    from scipy.ndimage import gaussian_filter as GF; Lm=GF(A.mean(-1),(.04*kv,.35*ka)); mu=GF(Lm,(.5*kv,2*ka)); sd=np.sqrt(GF((Lm-mu)**2,(1.5*kv,5*ka)))+1.5; A=np.repeat(np.clip(120+(Lm-mu)/sd*50,0,255)[...,None],3,-1)
if os.environ.get('CUT'):   # CUT=top,bottom : only this part across, in meters
    top,bot=map(float,os.environ['CUT'].split(',')); A=A[int((V-top)*kv):int((V-bot)*kv)]; H=len(A)
else: top,bot=V,-V
g=(A.clip(0,255)/255)**.75*255; lo,hi=np.percentile(g,[1,99.7]); g=np.clip((g-lo)/(hi-lo)*255,0,255); w=len(st); LM=54; im=Image.new('RGB',(w+2*LM,H+30),(255,255,255)); im.paste(Image.fromarray(g.astype('u1')),(LM,0)); d=ImageDraw.Draw(im); F=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',17); f=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',12)
for z in np.arange(-int(V),int(V)+.01,.5):
    y=(top-z)*kv
    if not 0<=y<H: continue
    n=8 if z%1 else 16; d.line((LM-n,y,LM-1,y),fill=(0,0,0)); d.line((LM+w,y,LM+w+n,y),fill=(0,0,0))
    if z%1==0: d.text((2,y-9),'%+d'%z,fill=(0,0,0),font=F); d.text((LM+w+18,y-9),'%+d'%z,fill=(0,0,0),font=F)
for z in range(int(np.ceil(a/2)*2),int(b)+1,2):
    x=LM+(z-a)*ka; d.line((x,H,x,H+(10 if z%10==0 else 5)),fill=(0,0,0))
    if z%10==0: d.text((x-10,H+11),str(z),fill=(0,0,0),font=F)
im.save(OUT,quality=92); print(i,'L %.1f'%L,'oneway',c.E[i]['oneway'],c.E[i]['name'],im.size)

# strips.py ZONE u|v FROM TO MID HALF out.jpg [px per m] [trace file] : a road strip of the photo in the zone's own numbers, 70 m a row, several rows; u strip: u to the right, v up; v strip: v to the right, u down
import sys; A=sys.argv[:]; sys.argv=['x']
import numpy as np,mos,os
from PIL import Image,ImageDraw,ImageFont,ImageEnhance
import paintzones as Z
f=ImageFont.truetype('arialbd.ttf',15)
def opened(im):
    # shadows opened, colors kept: every place is brought to the same local brightness, then to the same local contrast (partly)
    from scipy.ndimage import gaussian_filter as g
    I=np.asarray(im).astype(float); L=I.mean(2); m=g(L,22); J=I*((128/(m+6))**.92)[...,None]; w=np.clip((70-m)/40,0,1)[...,None]*.75; J=J*(1-w)+J.mean(2)[...,None]*w; L=J.mean(2); m=g(L,30); s=np.sqrt(g((L-m)**2,30))+4; O=m[...,None]+(J-m[...,None])*np.clip(38/s,.7,3.2)[...,None]; return Image.fromarray(np.clip(O,0,255).astype('u1'))
def row(zone,ax,s0,s1,mid,half,k,con=1.25,draw=None,grid=True,plain=False):
    o,d,n=Z.frame(zone); W=int((s1-s0)*k); H=int(2*half*k)
    if ax=='u': c=o+d*(s0+s1)/2+n*mid; r,up=d,n
    else: c=o+n*(s0+s1)/2+d*mid; r,up=n,-d
    M=np.hypot(W,H)/k*1.02; S=int(M*min(k,20)); im,cov=mos.pmos(c[0],c[1],M,S); q=S/M; a=r/k; b=-up/k; c0=-r*(W/2/k)+up*(H/2/k)
    im=im.convert('RGB').transform((W,H),Image.AFFINE,(a[0]*q,b[0]*q,c0[0]*q+S/2,-a[1]*q,-b[1]*q,-c0[1]*q+S/2),Image.BICUBIC); im=im if plain else opened(im); D=ImageDraw.Draw(im,'RGBA')
    px=(lambda u,v:((u-s0)*k,H/2-(v-mid)*k)) if ax=='u' else (lambda u,v:((v-s0)*k,H/2+(u-mid)*k))
    if grid:
        for s in range(int(np.ceil(s0/5))*5,int(s1)+1,5): x=(s-s0)*k; D.line([(x,0),(x,H)],fill=(0,255,255,45 if s%10 else 95)); D.text((x+2,1),str(s),font=f,fill=(255,255,0))
        for t in range(int(np.ceil((mid-half)/2))*2,int(mid+half)+1,2):
            y=px(0,t)[1] if ax=='u' else px(t,0)[1]; D.line([(0,y),(W,y)],fill=(0,255,255,30 if t%10 else 95)); D.text((2,y-8),str(t),font=f,fill=(255,200,0)); D.text((W-26,y-8),str(t),font=f,fill=(255,200,0))
    return im,D,px,k
def sheet(zone,ax,s0,s1,mid,half,out,k=21.,L=70.,trace=None,grid=True):
    n=max(1,int(np.ceil((s1-s0)/L-.05))); R=[]
    for i in range(n):
        a=s0+i*L; im,D,px,_=row(zone,ax,a,min(a+L+2,max(s1,a+20)),mid,half,k,grid=grid)
        if trace: import paintplan; paintplan.draw(trace,zone,D,px,im.size[0]/k)
        R.append(im)
    W=max(i.width for i in R); I=Image.new('RGB',(W,sum(i.height+8 for i in R)),'black'); y=0
    for i in R: I.paste(i,(0,y)); y+=i.height+8
    I.save(out,quality=92); return I.size
if __name__=='__main__': print(A[7],sheet(A[1],A[2],*map(float,A[3:7]),A[7],float(A[8]) if len(A)>8 else 21.,trace=A[9] if len(A)>9 else None))

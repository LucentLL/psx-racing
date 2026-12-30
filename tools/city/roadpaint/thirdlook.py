# thirdlook.py PREFIX "piece:a:b;.." [half=13] : open stretches of the race routes for the third look: straightened, shadows lifted (each place divided by the brightness around it), 3 rows a picture, ruler in meters outside (+ = left of a>b; the arrow runs to the right)
import sys; PRE,L=sys.argv[1:3]; V=float(sys.argv[3]) if len(sys.argv)>3 else 13.; sys.argv=['x']; from street import *; import mos,numpy as np
from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates,gaussian_filter
import streetnum as S; c=S.city(); ka,kv=14,16; W=1540; LM=46; F=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',15); f=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',13); I=[]
for z in L.split(';'):
    i,a,b=z.split(':'); i=int(i); a=max(0,float(a)); b=min(c.L[i],float(b))
    while b-a>.5:
        e=b if b-a<=106 else a+100; st=np.arange(a,e,1/ka); H=int(2*V*kv); P=np.array(at(c.P[i],st)); g=np.r_[np.arange(a,e,2.),e]; t=np.array([tan(c.P[i],q) for q in g]); t=np.c_[np.interp(st,g,t[:,0]),np.interp(st,g,t[:,1])]; t/=np.hypot(*t.T)[:,None]; N=np.c_[-t[:,1],t[:,0]]; vv=V-np.arange(H)/kv; A=np.zeros((H,len(st),3),'f4')
        for q in range(0,len(st),ka*40):
            p,n=P[q:q+ka*40],N[q:q+ka*40]; cx,cz=(p.min(0)+p.max(0))/2; M=max(np.ptp(p[:,0]),np.ptp(p[:,1]))+2*V+6; Z=int(M*14); ph=np.array(mos.pmos(cx,cz,M,Z)[0]).astype('f4'); X=p[None]+n[None]*vv[:,None,None]; xy=[((cz+M/2)-X[...,1])*Z/M,(X[...,0]-(cx-M/2))*Z/M]
            for k in range(3): A[:,q:q+ka*40,k]=map_coordinates(ph[...,k],xy,order=1)
        G=A.mean(2); B=gaussian_filter(G,(3*kv,3*ka)); A=A*(125/np.maximum(B,14))[...,None]**.85; lo,hi=np.percentile(A,[.5,99.8]); A=((A-lo)/(hi-lo)*255).clip(0,255); im=Image.new('RGB',(len(st)+LM+8,H+36),(255,255,255)); im.paste(Image.fromarray(A.astype('u1')),(LM,16)); d=ImageDraw.Draw(im); d.text((LM,0),'%d  %s  %.0f-%.0f of %.0f%s'%(i,c.E[i]['name'],a,e,c.L[i],'  one way' if c.E[i]['oneway'] else ''),fill=(0,0,0),font=F)
        for q in range(-int(V)+1,int(V)): y=16+(V-q)*kv; d.line((LM-(10 if q%5==0 else 5),y,LM-1,y),fill=(0,0,0)); q%2==0 and d.text((4,y-8),'%+d'%q,fill=(0,0,0),font=f)
        for q in range(int(np.ceil(a)),int(e)+1):
            if q%2==0: x=LM+(q-a)*ka; d.line((x,16+H,x,16+H+(9 if q%10==0 else 4)),fill=(0,0,0)); q%10==0 and d.text((x-9,H+23),str(q),fill=(0,0,0),font=f)
        I.append(im); a=e
rows=[]
for im in I:
    if rows and sum(x.width for x in rows[-1])+im.width<=W+60: rows[-1].append(im)
    else: rows.append([im])
for k in range(0,len(rows),3):
    R=rows[k:k+3]; h=R[0][0].height; o=Image.new('RGB',(max(sum(x.width for x in r) for r in R),h*len(R)),(255,255,255))
    for y,r in enumerate(R):
        x=0
        for im in r: o.paste(im,(x,y*h)); x+=im.width
    o.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/%s_%02d.jpg'%(PRE,k//3),quality=88); print(PRE,k//3,o.size,[im_ for im_ in ()])

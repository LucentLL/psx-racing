# doubt.py OUT.jpg : the stretches where the fresh reader counted my number but was not sure: the photo along the road, my lanes numbered on it, his doubt and what answers it
import sys; AV=sys.argv; sys.argv=['x']; from street import *; import mos, numpy as np
from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); k=14.; F=ImageFont.truetype('arialbd.ttf',17); f=ImageFont.truetype('arial.ttf',15)
P=[('1  Albemarle Road, 2010, 900 to 1015 m: 3 lanes both. His doubt: a right turn lane hidden under the trees?',"Answer: behind the trees (16075, 5 to 14 m) the right curb is seen again, just beside the second through lane.",[(2010,950,1020),(16075,0,30)],-8,8,(2010,962,[5.4,1.8,-2.0])),
('2  University City Boulevard, 2880, 246 to 269 m: 4 lanes both. His doubt: the wide left bay could be two lanes.',"Answer: it has no line inside before 285 m; the second left lane is counted from 269 m, where the bay is 6.1 m wide.",[(2880,240,325)],-10,11,(2880,244,[5.3,1.0,-2.6,-5.8])),
('3  South Tryon Street, 13083, 345 to 368 m: 3 lanes both. His doubt: two left turn lanes at the end?',"Answer: no line inside; the second one begins with the next piece (17251), where both have lines.",[(13083,335,368),(17251,0,40)],-6,14,(13083,340,[6.6,2.8,-1.4])),
('4  University City Boulevard, 14881, 0 to 47 m: he counts 4, I had 3 and was wrong. His doubt: the right turn lane is not visible at the start.',"Answer: right arrow at 33 m, stop bar over three lanes right of the hatched strip, the curb line stands 2.7 m off from 1 m on (14913).",[(14913,0,30),(14881,0,58)],-13,9,(14881,24,[6.0,-0.2,-3.7,-7.2])),
('5  Brookshire Boulevard, 12054, 0 to 12 m: 3 lanes both, from 12 m 4 (the machine counts 4 there too). His doubt: turn lane or shoulder at the right?',"Answer: its line begins as dots on 8660 (105 m on) and the stop bar goes over it: a right turn lane.",[(8660,85,129),(12054,0,40)],-10,7,(12054,2,[-0.3,-3.7,-6.9]))]
def strip(i,a,b,V0,V1):
    st=np.arange(a,b,1/k); q=np.array(at(c.P[i],st)); g=np.arange(a,b+1,2.); T=np.array([tan(c.P[i],min(z,b)) for z in g]); t=np.c_[np.interp(st,g,T[:,0]),np.interp(st,g,T[:,1])]; t/=np.hypot(*t.T)[:,None]; n=np.c_[-t[:,1],t[:,0]]
    v=np.arange(V1,V0,-1/k); X=q[None,:,0]+v[:,None]*n[None,:,0]; Z=q[None,:,1]+v[:,None]*n[None,:,1]; m=((X.min()+X.max())/2,(Z.min()+Z.max())/2); M=max(np.ptp(X),np.ptp(Z))+4; N=int(min(3600,M*k)); ph=np.array(mos.pmos(m[0],m[1],M,N)[0]).astype(float)
    A=np.stack([map_coordinates(ph[...,z],[((m[1]+M/2)-Z)*N/M,(X-(m[0]-M/2))*N/M],order=1) for z in range(3)],-1); I=Image.fromarray((255*(A.clip(0,255)/255)**.62).astype('u1')); return I
R=[]
for h,w,S,V0,V1,(pi,ps,Y) in P:
    L=[strip(i,a,b,V0,V1) for i,a,b in S]; W=sum(z.width+6 for z in L); H=L[0].height; O=Image.new('RGB',(max(W,1260),H+66),(255,255,255)); d=ImageDraw.Draw(O); d.text((4,3),h,fill=(0,0,0),font=F); d.text((4,24),w,fill=(0,90,0),font=f); x=0
    for (i,a,b),z in zip(S,L):
        O.paste(z,(x,64)); d.text((x+3,45),'%d'%i,fill=(150,0,0),font=f)
        for s in range(int(np.ceil(a/10)*10),int(b)+1,10): d.text((x+(s-a)*k,45),'     '*(s-a<4)+'%d'%s,fill=(0,0,0),font=f); d.line([(x+(s-a)*k,60),(x+(s-a)*k,66)],fill=(0,0,0))
        if i==pi:
            for n_,y in enumerate(Y): X_=x+(ps-a)*k; y_=64+(V1-y)*k; d.ellipse([X_-10,y_-10,X_+10,y_+10],fill=(255,230,0)); d.text((X_-5,y_-10),str(n_+1),fill=(0,0,0),font=F)
        x+=z.width+6
    R.append(O)
S=Image.new('RGB',(max(r.width for r in R),sum(r.height+10 for r in R)),(255,255,255)); y=0
for r in R: S.paste(r,(0,y)); y+=r.height+10
S.save(AV[1],quality=88); print(S.size)

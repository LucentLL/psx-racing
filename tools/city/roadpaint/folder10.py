# folder10.py OUTDIR "STREET" : a WHOLE street for a second reader who knows nothing of the first reading: every piece, whole length, strips of the photo (12 px a meter, 13 m to each side of the map line), a ruler outside the photo, nothing drawn on it. First line printed: how much of the street the pictures hold.
import sys; AV=sys.argv; sys.argv=['x']; from street import *; import mos, numpy as np, os
from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates,gaussian_filter
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); V=13.; k=12.; MAXM=118.; LM=46; F=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',15); FB=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',17)
E=[e for e in c.E if e['name']==AV[2] and not e['link']]; Ls={e['i']:cum(c.P[e['i']])[-1] for e in E}; E.sort(key=lambda e:-(c.P[e['i']][0][1]+c.P[e['i']][-1][1])); J=[]
for e in E:
    L=Ls[e['i']]; n=max(1,int(np.ceil(L/MAXM)))
    for z in range(n): J.append((e['i'],L*z/n,L*(z+1)/n,z+1,n,e['oneway'],L))
W=1500; H=int(2*V*k); RH=2*H+34; NR=3; rows=[]
for j in J:
    w=int((j[2]-j[1])*k)+LM+20
    if rows and rows[-1][0]+w<=W: rows[-1][1].append((rows[-1][0],j)); rows[-1][0]+=w
    else: rows.append([w,[(0,j)]])
NP=-(-len(rows)//NR); held=0; bad=[]
for p in range(NP):
    S=Image.new('RGB',(W,NR*(RH+10)),(255,255,255)); d=ImageDraw.Draw(S)
    for y,(w,js) in enumerate(rows[NR*p:NR*p+NR]):
        for x0,(i,a,b,z0,n0,ow,L) in js:
            P=c.P[i]; st=np.arange(a,b,1/k); q=np.array(at(P,st)); g=np.arange(max(a,.1),b,2.); T=np.array([tan(P,min(max(z,.8),L-.8)) if L>1.7 else tan(P,L/2) for z in g]); t=np.c_[np.interp(st,g,T[:,0]),np.interp(st,g,T[:,1])]; t/=np.hypot(*t.T)[:,None]; nn=np.c_[-t[:,1],t[:,0]]
            v=np.arange(V,-V,-1/k)[:H]; X=q[None,:,0]+v[:,None]*nn[None,:,0]; Z=q[None,:,1]+v[:,None]*nn[None,:,1]; m=((X.min()+X.max())/2,(Z.min()+Z.max())/2); M=max(np.ptp(X),np.ptp(Z))+4; N=int(min(3600,M*k)); ph=np.array(mos.pmos(m[0],m[1],M,N)[0]).astype(float)
            A=np.stack([map_coordinates(ph[...,u],[((m[1]+M/2)-Z)*N/M,(X-(m[0]-M/2))*N/M],order=1) for u in range(3)],-1); mid=A[int(H*.2):int(H*.8)]; miss=float((abs(mid-[60,0,0]).sum(-1)<6).mean()); held+=(b-a)*(1-miss)
            if miss>.01: bad.append((i,round(a),round(b),round(miss,2)))
            Lm=A.mean(-1); mu=gaussian_filter(Lm,15); sd=np.sqrt(gaussian_filter((Lm-mu)**2,15))+4; Y=y*(RH+10); xx=x0+LM
            S.paste(Image.fromarray((255*(A.clip(0,255)/255)**.7).astype('u1')),(xx,Y+30)); S.paste(Image.fromarray(np.clip(128+(Lm-mu)/sd*45,0,255).astype('u1')).convert('RGB'),(xx,Y+32+H)); d.rectangle((xx,Y,xx+len(st)-1,Y+29),fill=(0,0,0))
            d.text((xx+3,Y+1),'%d'%i+('  part %d of %d'%(z0,n0) if n0>1 else ''),fill=(255,255,255),font=FB) if len(st)>150 else d.text((x0+2,Y+1),'%d'%i,fill=(0,0,0),font=FB)
            for u in range(int(np.ceil(a/5)*5),int(b)+1,5):
                h=xx+(u-a)*k; d.line((h,Y+23 if u%10 else Y+19,h,Y+29),fill=(255,255,0))
                if u%10==0 and (h-xx>150 or len(st)<=150) and h<xx+len(st)-8: d.text((h-8,Y+3),'%d'%u,fill=(255,255,0),font=F)
            for T0 in(Y+30,Y+32+H):   # left margin, outside the photo: arrow on the road's own line, ticks every 2 m
                h=T0+V*k; d.line((x0+8,h,x0+30,h),fill=(200,120,0),width=4); d.polygon([(x0+28,h-7),(x0+41,h),(x0+28,h+7)],fill=(200,120,0))
                for u in range(-12,13,2): d.line((xx-5,T0+(V-u)*k,xx-1,T0+(V-u)*k),fill=(0,0,0))
    S.save('%s/eastway_%02d.jpg'%(AV[1],p+1),quality=90)
tot=sum(Ls.values()); print('street %.0f m, %d pieces | pictures hold %.0f m (%.1f %%)'%(tot,len(E),held,100*held/tot)); print(NP,'pictures; photo missing at:',bad)

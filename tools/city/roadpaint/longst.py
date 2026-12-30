# longst.py PREFIX STREET : every piece of a street that nobody has read, as photo strips (12 px a meter, V 14..-14, up to 125 m a strip, short pieces side by side), three rows a picture; list PREFIX_index.tsv
import sys,csv; AV=sys.argv; sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0]); READ=set(T)
from street import *; import mos, numpy as np
from PIL import Image,ImageDraw; from scipy.ndimage import map_coordinates,gaussian_filter
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes'); V=14.; k=12.; W=1520; J=[]
for e in c.E:
    if e['name']!=AV[2] or e['link'] or e['i'] in READ: continue
    L=sum(np.hypot(b[0]-a[0],b[1]-a[1]) for a,b in zip(c.P[e['i']],c.P[e['i']][1:])); n=max(1,int(np.ceil(L/125)))
    for z in range(n): J.append((c.P[e['i']][0][1],e['i'],L*z/n,L*(z+1)/n,e['oneway'],L))
J.sort(key=lambda j:(-j[0],j[1],j[2])); rows=[]
for j in J:
    w=int((j[3]-j[2])*k)+14
    for r in rows[-3:]:
        if r[0]+w<=W: r[1].append((r[0],j)); r[0]+=w; break
    else: rows.append([w,[(0,j)]])
ix=open(AV[1]+'_index.tsv','w'); H=int(2*V*k); NR=3
for p in range(0,len(rows),NR):
    S=Image.new('RGB',(W,NR*(2*H+30)),(255,255,255))
    for y,(w,js) in enumerate(rows[p:p+NR]):
        for x0,(_,i,a,b,ow,L) in js:
            P=c.P[i]; st=np.arange(a,b,1/k); q=np.array(at(P,st)); g=np.arange(a,b+1,2.); TT=np.array([tan(P,min(z,b)) for z in g]); t=np.c_[np.interp(st,g,TT[:,0]),np.interp(st,g,TT[:,1])]; t/=np.hypot(*t.T)[:,None]; n=np.c_[-t[:,1],t[:,0]]
            v=np.arange(V,-V,-1/k)[:H]; X=q[None,:,0]+v[:,None]*n[None,:,0]; Z=q[None,:,1]+v[:,None]*n[None,:,1]; m=((X.min()+X.max())/2,(Z.min()+Z.max())/2); M=max(np.ptp(X),np.ptp(Z))+4; N=int(min(3600,M*k)); ph=np.array(mos.pmos(m[0],m[1],M,N)[0]).astype(float)
            A=np.stack([map_coordinates(ph[...,z],[((m[1]+M/2)-Z)*N/M,(X-(m[0]-M/2))*N/M],order=1) for z in range(3)],-1); Lm=A.mean(-1); mu=gaussian_filter(Lm,15); sd=np.sqrt(gaussian_filter((Lm-mu)**2,15))+4
            Y=y*(2*H+30); S.paste(Image.fromarray((255*(A.clip(0,255)/255)**.7).astype('u1')),(x0,Y+18)); S.paste(Image.fromarray(np.clip(128+(Lm-mu)/sd*45,0,255).astype('u1')).convert('RGB'),(x0,Y+20+H)); d=ImageDraw.Draw(S); d.rectangle((x0,Y,x0+len(st),Y+17),fill=(0,0,0))
            d.text((x0+2,Y+3),'%d%s'%(i,'' if ow else ' TWO'),fill=(255,120,120))
            for z in range(int(np.ceil(a/10)*10),int(b)+1,10):
                xx=x0+(z-a)*k
                if xx-x0>60: d.text((xx,Y+3),str(z),fill=(255,255,0))
                d.line((xx,Y+18,xx,Y+24),fill=(255,255,0))
            for z in range(-12,13,4): d.text((x0,Y+18+(V-z)*k-6),str(z),fill=(0,255,255))
            ix.write('%d\t%d\t%.1f\t%.1f\t%d\t%.1f\n'%(p//NR,i,a,b,ow,L)); ix.flush()
    S.save('%s_%02d.jpg'%(AV[1],p//NR),quality=88); print(p//NR,flush=True)
print(len(J),'strips',len(rows),'rows')

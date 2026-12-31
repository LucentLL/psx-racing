# linkmap.py CITY OUT PX link.. : photo along each link with its street line (blue), its lane as today (+-6 ft, cyan) and the main street's sides from the new plan (red, orange)
import sys,collections; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,street as St,numpy as np; from PIL import Image,ImageDraw
c=St.City(A[0]); R,_=St.rules(St.Lanes(__import__('os').environ.get('PLAN','tmp/alb_a3.bytes'))); D=collections.defaultdict(lambda:collections.defaultdict(list)); [D[q[0]][q[1],q[2]].append((q[4],q[5])) for q in R if q[3]==38]; px=float(A[2]); I=[]
for i in map(int,A[3:]):
    P=np.array(c.P[i],float)[:,:2]; lo,hi=P.min(0)-14,P.max(0)+14; w,h=((hi-lo)*px).astype(int); X=np.stack(np.meshgrid(lo[0]+(np.arange(w)+.5)/px,hi[1]-(np.arange(h)+.5)/px),-1); a=Image.fromarray(V.photo(X)); d=ImageDraw.Draw(a); T=lambda Z:[((x-lo[0])*px,(hi[1]-z)*px) for x,z in Z]
    K=St.cum(P); s=np.linspace(0,K[-1],60); p=St.at(P,s); t=np.array([St.tan(P,min(max(q,.05),K[-1]-.05)) for q in s]); n=np.c_[-t[:,1],t[:,0]]
    for j in D:
        Q=np.array(c.P[j],float)[:,:2]
        if (Q.max(0)<lo).any() or (Q.min(0)>hi).any(): continue
        L=St.cum(Q)[-1]; G=D[j]; ks=sorted(G)
        for k in(ks[0],ks[-1]):
            v=np.array(sorted(G[k])); u=np.clip(v[:,0],.05,L-.05); q=St.at(Q,u); tt=np.array([St.tan(Q,x) for x in u]); d.line(T(q+np.c_[-tt[:,1],tt[:,0]]*v[:,1:2]),fill=(255,150,0) if k[1]==0 else (255,40,40),width=1)
    d.line(T(p),fill=(60,120,255),width=2); [d.line(T(p+n*y),fill=(0,255,255),width=1) for y in(-1.83,1.83)]; x,y=T(p[:1])[0]; d.ellipse((x-4,y-4,x+4,y+4),outline=(255,255,0)); d.text((3,3),'%d  %.0f m'%(i,K[-1]),fill=(255,255,0)); I.append(a)
W=1500; o=Image.new('RGB',(W,4000)); x=y=hh=0
for a in I:
    if x+a.width>W: x=0; y+=hh+4; hh=0
    o.paste(a,(x,y)); x+=a.width+4; hh=max(hh,a.height)
o.crop((0,0,W,y+hh)).save(A[1],quality=90); print(W,y+hh)

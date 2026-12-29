# legw.py : outer curbs of the ten along every frame (MEDIANS' rows on the chains of the map lines): v left / v right every 10 m
import os,sys,re; os.environ['PAINT_ZONES']='C:/Users/mcgee/PSXWork/lanes145/paint/b1'; AV=sys.argv[:]; sys.argv=['x']
import strips as SS, paintzones as P; from street import *; from shapely.geometry import LineString
c=City('C:/Users/mcgee/PSXWork/lanes145/gate/root9/Assets/PSXRacing/Resources/charlotte_city.bytes'); M='C:/Users/mcgee/PSXWork/batch1/from_medians/'
CH={}
for l in open(M+'chains_ten.txt'):
    w=l.split(); ids=[int(x) for x in w[2:]]; pts=None
    for k,i in enumerate(ids):
        q=np.array(c.P[i])
        if pts is None:
            nx=np.array(c.P[ids[1]]) if len(ids)>1 else None; e=c.E[i]
            if nx is not None: q=q if min(np.hypot(*(q[-1]-nx[0])),np.hypot(*(q[-1]-nx[-1])))<.6 else q[::-1]
            else:
                a=w[0][:2]; o=P.frame(a)[0] if a not in('TR','BC') else q[0]; q=q if np.hypot(*(q[0]-o))<np.hypot(*(q[-1]-o)) else q[::-1]
            pts=q
        else: q=q if np.hypot(*(q[0]-pts[-1]))<np.hypot(*(q[-1]-pts[-1])) else q[::-1]; pts=np.vstack([pts,q[1:]])
    CH[w[0]]=pts
G=[]
for l in open(M+'curbs_ten.txt'):
    w=l.split('#')[0].split()
    if len(w)<3: continue
    Q=CH[w[0]]; kv=[tuple(map(float,x.split(','))) for x in w[2:]]; s=np.arange(kv[0][0],kv[-1][0],1.); v=np.interp(s,[a for a,_ in kv],[b for _,b in kv]); T=at(Q,s); D=at(Q,np.minimum(s+.5,cum(Q)[-1]))-at(Q,np.maximum(s-.5,0)); D/=np.hypot(*D.T)[:,None]; N=np.c_[-D[:,1],D[:,0]]; G.append(LineString(T+N*(v if w[1]=='L' else -v)[:,None]))

# legc.py FRAME u0 u1 v half out.jpg [k] : the soft (shadow) reading and the plain photo of a strip with MEDIANS' curb rows drawn in (red, dotted)
from PIL import Image,ImageDraw; from scipy.ndimage import gaussian_filter as g
z,u0,u1,v,h=AV[1],*map(float,AV[2:6]); K=float(AV[7]) if len(AV)>7 else 24
im,D,px,_=SS.row(z,'u',u0,u1,v,h,K,plain=True,grid=False); L=g(np.asarray(im.convert('RGB')).astype(float).mean(2),(.14*K,.6*K)); m=g(L,1.5*K); sd=np.sqrt(g((L-m)**2,3*K))+.6; J=Image.fromarray(np.clip(105+(L-m)/sd*48,0,255).astype('u1')).convert('RGB')
im2,_,_,_=SS.row(z,'u',u0,u1,v,h,K); O,d,n=P.frame(z); out=Image.new('RGB',(J.width,J.height*2+8))
for I in (J,im2):
    D=ImageDraw.Draw(I)
    for u in range(int(np.ceil(u0/5))*5,int(u1)+1,5): D.text((px(u,0)[0],1),str(u),fill=(255,255,0),font=SS.f); D.line([px(u,v+h),px(u,v-h)],fill=(0,110,110))
    for t in range(int(np.ceil((v-h)/2))*2,int(v+h)+1,2): D.text((2,px(0,t)[1]-8),str(t),fill=(255,200,0),font=SS.f)
    for q in G:
        X=np.array(q.coords)-O; pt=[px(a@d,a@n) for a in X]
        for a,b in list(zip(pt[:-1],pt[1:]))[::2]: D.line([a,b],fill=(255,40,40),width=2)
out.paste(J,(0,0)); out.paste(im2,(0,J.height+8)); out.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+AV[6],quality=92); print(out.size)

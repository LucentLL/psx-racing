# rd3.py ZONE U0 U1 OUT [mid=-1 half=10.5 k=24 L=62 rows=curbs file chains=chains file] : reading sheet: per L meters the opened photo and under it the shadow picture (soft.py), with the curbs of MEDIANS' rows (red) and the street pieces' lines (white, number, > = direction)
import sys,os; kw=dict(a.split('=') for a in sys.argv[1:] if '=' in a); A=[a for a in sys.argv[1:] if '=' not in a]; sys.argv=['x']; sys.path.insert(0,'.')
import numpy as np,strips as S,paintzones as Z,chain6 as C; from scipy.ndimage import gaussian_filter as g; from PIL import Image,ImageDraw
z,u0,u1,out=A[0],float(A[1]),float(A[2]),A[3]; mid=float(kw.get('mid',-1)); half=float(kw.get('half',10.5)); K=float(kw.get('k',24)); L=float(kw.get('L',62)); M='C:/Users/mcgee/PSXWork/batch1/from_medians/'
CH=C.chains(kw.get('chains',M+'chains_ten3.txt')); RW=[]; O,d,n=Z.frame(z); uv=lambda P:np.c_[(P-O)@d,(P-O)@n]
for nm,sd,q in C.curbs(kw.get('rows',M+'curbs_ten3.txt')):
    ln=C.Line(C.chain(CH[nm][1])[1]); s=np.unique(np.r_[np.arange(q[0,0],q[-1,0],1.),q[:,0]]); RW.append(uv(ln.world(s,np.interp(s,q[:,0],q[:,1])*(1 if sd=='L' else -1))))
PC=[(i,uv(np.asarray(e['pts'],float)[:,:2]),e['oneway']) for i,e in enumerate(C.E) if np.hypot(*(np.asarray(e['pts'],float)[:,:2]-O).T).min()<170]
def marks(D,px,a,b,H,soft):
    for q in RW:
        for p,r in zip(q[:-1],q[1:]):
            if max(p[0],r[0])>a and min(p[0],r[0])<b: D.line([px(*p),px(*r)],fill=(255,40,40),width=1)
    if soft: return
    for i,q,ow in PC:
        for p,r in zip(q[:-1],q[1:]):
            if max(p[0],r[0])>a and min(p[0],r[0])<b: D.line([px(*p),px(*r)],fill=(255,255,255,70),width=1)
        for x in np.arange(np.ceil(a/20)*20+7,b,20):
            for p,r in zip(q[:-1],q[1:]):
                if min(p[0],r[0])<=x<max(p[0],r[0]) and abs(r[0]-p[0])>.5*abs(r[1]-p[1]): v=p[1]+(r[1]-p[1])*(x-p[0])/(r[0]-p[0]); X,Y=px(x,v); D.text((X,Y-8),'%d%s'%(i,('>' if r[0]>p[0] else '<') if ow else ''),font=S.f,fill=(255,255,255,190)); break
R=[]; a=u0
while a<u1-3:
    b=min(a+L,u1); im,D,px,_=S.row(z,'u',a,b,mid,half,K); marks(D,px,a,b,im.height,0); R.append(im)
    im,D,px,_=S.row(z,'u',a,b,mid,half,K,plain=True,grid=False); I=np.asarray(im.convert('RGB')).astype(float); s=.12; F=g(I.mean(2),(s*K,2*s*K)); m=g(F,1.2*K); sd=np.sqrt(g((F-m)**2,2.5*K))+.6
    J=Image.fromarray(np.clip(105+(F-m)/sd*48,0,255).astype('u1')).convert('RGB'); D=ImageDraw.Draw(J)
    for u in range(int(np.ceil(a/5))*5,int(b)+1,5): D.line([(px(u,0)[0],0),(px(u,0)[0],J.height)],fill=(0,95,95)); D.text((px(u,0)[0]+2,1),str(u),fill=(255,255,0),font=S.f)
    for t in range(int(np.ceil((mid-half)/2))*2,int(mid+half)+1,2): y=px(0,t)[1]; D.line([(0,y),(J.width,y)],fill=(0,80,80)); D.text((2,y-8),str(t),fill=(255,200,0),font=S.f)
    marks(D,px,a,b,J.height,1); R.append(J); a=b
W=max(i.width for i in R); I=Image.new('RGB',(W,sum(i.height+6 for i in R))); y=0
for i in R: I.paste(i,(0,y)); y+=i.height+6
I.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+out,quality=90); print(out,I.size)

# paintlook.py OUT.jpg SCENE : MY OWN drawing of the road shader's paint (PSXLit.shader road base + PSXAsphalt.cginc, ported by hand; without cracks, cuts and film grade), driver's eye 1.12 m, to choose the wear of arrows, letters and bars. Not the game.
import sys,io,math,numpy as np
from PIL import Image,ImageDraw
R='D:/Claude Code/wt/lanes1224/Assets/PSXRacing/'; E='C:/Users/mcgee/OneDrive/Documents/Game Development/PSX Assets/PSX Racing/Environment_HD/Release/HD_02_Charlotte/city_road_base_'
lin=lambda b:np.where(b<.04045,b/12.92,((b+.055)/1.055)**2.4); srgb=lambda l:np.where(l<.0031308,l*12.92,1.055*np.maximum(l,1e-6)**(1/2.4)-.055)
class Tex:
    def __init__(s,a):
        a=a.astype(np.float32); s.m=[a]
        while min(a.shape[:2])>1: a=(a[0::2,0::2]+a[1::2,0::2]+a[0::2,1::2]+a[1::2,1::2])/4; s.m.append(a)
    def lv(s,L,u,v):
        a=s.m[L]; h,w=a.shape[:2]; x=u*w-.5; y=v*h-.5; x0=np.floor(x).astype(np.int64); y0=np.floor(y).astype(np.int64); fx=(x-x0)[...,None].astype(np.float32); fy=(y-y0)[...,None].astype(np.float32)
        g=lambda i,j:a[(y0+j)%h,(x0+i)%w]; return (g(0,0)*(1-fx)+g(1,0)*fx)*(1-fy)+(g(0,1)*(1-fx)+g(1,1)*fx)*fy
    def at(s,u,v,px):   # px = the pixel's footprint in this texture (the smaller side: anisotropic filter), in texture units
        L=np.clip(np.log2(np.maximum(px*s.m[0].shape[1],1e-6)),0,len(s.m)-1); o=0
        for k in range(len(s.m)):
            w=np.clip(1-np.abs(L-k),0,1)
            z=np.where(w>0)[0]
            if len(z):
                if isinstance(o,int): o=np.zeros((len(u),s.m[0].shape[2]),np.float32)
                o[z]+=s.lv(k,u[z],v[z])*w[z][:,None].astype(np.float32)
        return o
png=lambda f:np.array(Image.open(f)).astype(np.float32)/255
NO=Tex(np.array(Image.open(io.BytesIO(open(R+'Resources/AsphaltNoise.bytes','rb').read()))).astype(np.float32)/255)
AS=Tex(lin(png(E+'asphalt_old_overhaul1_hd.png')[...,:3])); AN=Tex(png(E+'asphalt_old_overhaul1_hd_normal.png')[...,:3]*2-1); CO=Tex(np.repeat(lin(png(E+'concrete_old_overhaul1_hd.png')[...,:3]).mean(2,keepdims=True)*1.0,3,2))
LANE=3.6576; NL=3; W=NL*LANE+.6; PW=np.array([.578,.578,.552]); TONE={0:(.056,.0568,.0585),1:(.0965,.0975,.0985),2:(.1355,.136,.1345)}
TH=math.radians(27); Tw=np.array([math.sin(TH),math.cos(TH)]); Rw=np.array([math.cos(TH),-math.sin(TH)]); O=np.array([6181.3,13414.2]); ss=lambda a,b,x:(lambda t:t*t*(3-2*t))(np.clip((x-a)/(b-a),0,1))
def poly_mask(lat,s,polys):
    M=np.zeros(lat.shape,bool)
    for p in polys:
        q=np.array(p); 
        z=(lat>=q[:,0].min())&(lat<=q[:,0].max())&(s>=q[:,1].min())&(s<=q[:,1].max())
        if not z.any(): continue
        a=lat[z]; b=s[z]; r=np.zeros(a.shape,bool); n=len(q)
        for i in range(n):
            x0,y0=q[i]; x1,y1=q[(i+1)%n]; c=((y0>b)!=(y1>b)); 
            with np.errstate(all='ignore'): r^=c&(a<(x1-x0)*(b-y0)/((y1-y0) if y1!=y0 else 1e-9)+x0)
        M[z]|=r
    return M
def frac_streak(wp,T,st,px):   # tire tracks: the noise sheet drawn out along the nearest two of 16 fixed directions, blended (so a wobble of T moves a weight, never the pattern)
    a=math.atan2(T[1],T[0])/(math.pi/16); k=math.floor(a); f=a-k; o=0
    for i,w in((k,1-f),(k+1,f)):
        d=np.array([math.cos(i*math.pi/16),math.sin(i*math.pi/16)]); al=wp@d; pe=wp@np.array([-d[1],d[0]]); o=o+w*NO.at(pe/st[0]+.17*(i%16),al/st[1]+.31*(i%16),px/st[0])
    return o
def render(marks,yel,mode,age,eye_s,eye_lat,wh=(960,540),fov=55,pitch=-5.,S=2,mix=None):
    w,h=wh[0]*S,wh[1]*S; y,x=np.mgrid[0:h,0:w]; f=.5*h/math.tan(math.radians(fov)/2); dx=(x+.5-w/2)/f; dy=-(y+.5-h/2)/f; p=math.radians(pitch); fw=math.cos(p)-dy*math.sin(p); up=math.sin(p)+dy*math.cos(p); H=1.12
    z=up<-.004; t=np.where(z,H/np.maximum(-up,1e-4),0); lat=eye_lat+dx*t; s=eye_s+fw*t; img=np.zeros((h,w,3)); img[:]=(.42,.55,.72)
    z&=(s-eye_s<120)&(lat>-9)&(lat<W+9); la=lat[z]; sv=s[z]; tt=t[z]; px=tt/f; wp=O+np.outer(sv,Tw)+np.outer(la,Rw)
    n=NO.at((wp[:,0]*.9231-wp[:,1]*.3846)/96,(wp[:,0]*.3846+wp[:,1]*.9231)/96,px/96); m=NO.at((wp[:,0]*.9701+wp[:,1]*.2425)/11.7+.37,(-wp[:,0]*.2425+wp[:,1]*.9701)/11.7+.37,px/11.7); k=NO.at(la/7.3+sv/320,sv/61,px/7.3)
    worn={0:.35,1:.85,2:1.}[age]; tone=1+worn*(.3*(n[:,3]-.5)+.34*(n[:,0]-.5)+.26*(k[:,0]-.5)+.19*(k[:,1]-.5)+.12*(m[:,1]-.5)); lc=(la-.3)/LANE; f_=lc-np.floor(lc); inL=(lc>=0)&(lc<=NL); xx=(f_-.5)*LANE+(n[:,0]-.5)*.7; ax=np.abs(xx)-.8
    path=np.exp(-ax*ax*8)*inL*(.72+.56*k[:,0]); oil=np.exp(-xx*xx*5.6)*inL*(.66+.68*k[:,1]); mk=poly_mask(la,sv,marks); yk=poly_mask(la,sv,yel) if yel else np.zeros(la.shape,bool); mk|=yk
    path=np.where(mk,0,path); oil=np.where(mk,0,oil); tone=tone*(1+path*(.1 if age==0 else .15))*(1-oil*(.07 if age==0 else .18 if age==2 else .16))
    g=AS.at(wp[:,0]/1.63,wp[:,1]/1.63,px/1.63); mu=AS.lv(7,wp[:,0]/1.63,wp[:,1]/1.63); gk=({0:.66,1:.6,2:.56}[age]*(1-.22*path))[:,None]; gr=np.maximum(g/np.maximum(mu,1e-3),.02)**gk*1.024; alb=np.array(TONE[age])*tone[:,None]*gr
    nm=AN.at(wp[:,0]/1.63,wp[:,1]/1.63,px/1.63); rag=(m[:,2]-.5)*(.4 if age==0 else 1); wear=np.clip({0:.05,1:.22,2:.36}[age]*ss(.5,.8,m[:,1]),0,1)
    # the lines of the texture: solid edges, broken lane lines (3 m in 12), a texel's edge ragged by 0.16
    tx=W/256; cov=np.zeros(la.shape); 
    def line(at,half,dash=False):
        d=half+rag*.16*tx-np.abs(la-at); c=np.clip(d/np.maximum(px,1e-4)+.5,0,1)
        if dash: c*=np.repeat(1,len(c))*((sv/12.192%1)<.25)
        return c
    hf=max(.06,1.01*tx); cov=np.maximum(cov,line(.36,hf)); cov=np.maximum(cov,line(W-.36,hf)); 
    for i in range(1,NL): cov=np.maximum(cov,line(.3+i*LANE,hf,True))
    if mix and mix.get('solid') is not None: cov=np.maximum(cov,line(.3+mix['solid']*LANE,hf)*(sv>mix['from']))
    lines=cov.copy(); cov=np.where(mk,1.,cov)*(1-wear); rb=alb.copy(); gut=(1-ss(.62,.8,np.minimum(la,W-la)))*((la>0)&(la<W)); con=CO.at(sv/4,np.minimum(la,W-la),px/4); con=con*.21/con.mean()
    gut=np.where(mk,1. if mode=='old' else 0.,gut); rb=rb*(1-gut[:,None])+con*gut[:,None]; paint=np.where(yk[:,None],np.array([.552,.352,.021]),PW); film=np.ones(la.shape); fl=.7*np.ones(la.shape)
    if mode!='old':
        A={0:.30,1:.62,2:1.}[age]; C=mix or {}; mo,mb,fs=C.get('share',(.10,.26,.62)); r2=lambda c,s:(c*wp[:,0]-s*wp[:,1],s*wp[:,0]+c*wp[:,1])
        P=NO.at(wp[:,0]/5.3+.11,wp[:,1]/5.3+.53,px/5.3); ST=frac_streak(wp,Tw,(3.1,34.),px); u,v=r2(.8,.6); F=NO.at(u/fs,v/fs,px/fs); u,v=r2(.6,-.8); F2=NO.at(u/(fs*.37),v/(fs*.37),px/(fs*.37)); low=np.clip(.5+1.6*(.55*(P[:,0]-.5)+.45*(ST[:,0]-.5)),0,1)
        share=A*(mo+mb*low); fine=.5+C.get('gain',1.5)*(.55*(F[:,1]-.5)+.30*(F2[:,0]-.5)+.12*np.clip(gr[:,1]-1,-1,1)); sharp=np.clip(1.5-px/.012,0,1); flake=ss(-.07,.07,fine-(1-share)); wm=share*(1-sharp)+flake*sharp
        film=1-.10*A*ss(.42,.75,ST[:,1]*.65+P[:,2]*.35)-.05*A*(F[:,2]-.5); cov=np.where(mk,cov*(1-wm),cov); film=np.where(mk,film,1.)
    N=nm.copy(); N[:,:2]*=(1-.7*np.where(mk|(lines>.5),cov,0))[:,None]; N/=np.linalg.norm(N,axis=1,keepdims=True); L=np.array([.55,.35,.76]); li=.42+.95*np.clip(N@L,0,1)
    col=(rb*(1-cov[:,None])+paint*film[:,None]*cov[:,None])*li[:,None]; ug=np.array([.10,.13,.05])*(1+.5*(m[:,:1]-.5)); col=np.where(((la<-.15)|(la>W+.15))[:,None],ug*li[:,None],col); kb=((la<=0)&(la>=-.15))|((la>=W)&(la<=W+.15)); col=np.where(kb[:,None],.33*li[:,None],col)
    img[z]=col; img=img.reshape(h//S,S,w//S,S,3).mean((1,3)); e=img*1.55; return Image.fromarray((np.clip(srgb(e/(1+.18*e)),0,1)*255).astype(np.uint8))
# ---- the glyphs (x to the driver's right, y forward)
def rect(x0,x1,y0,y1): return [(x0,y0),(x1,y0),(x1,y1),(x0,y1)]
def only_old():
    H=2.44; w=.55; t=.14; g=.15; o=[]; x=-(4*w+3*g)/2
    o+=[rect(x,x+t,0,H),rect(x+w-t,x+w,0,H),rect(x+t,x+w-t,0,t),rect(x+t,x+w-t,H-t,H)]; x+=w+g; o+=[rect(x,x+t,0,H),rect(x+w-t,x+w,0,H),[(x+t,H),(x+t+.12,H),(x+w-t,0),(x+w-t-.12,0)]]; x+=w+g; o+=[rect(x,x+t,0,H),rect(x+t,x+w,0,t)]; x+=w+g; c=x+w/2; y=H*.45
    return o+[rect(c-t/2,c+t/2,0,y),[(c-t/2,y),(c,y),(x+t,H),(x,H)],[(c,y),(c+t/2,y),(x+w,H),(x+w-t,H)]]
def arrow_old(g): H=3.66; a=H-1; b=H-.7; m=(a+b)/2; return [[(g*x,y) for x,y in q] for q in(rect(.4,.65,0,a),rect(-.05,.65,a,b),[(-.05,m-.5),(-.05,m+.5),(-.65,m)])]
def only_new(w=.41,v=.11,l=.30,g=.17,H=2.44):   # measured on 26 painted words (onlyfit.py)
    o=[]; x=-(4*w+3*g)/2; c=x+w/2; q=lambda y0,h0,y1,h1:[(c-h0,y0),(c+h0,y0),(c+h1,y1),(c-h1,y1)]; W2=w/2; I=W2-v
    cap=[(0,.32*W2),(.06,.66*W2),(.16,.89*W2),(l,W2)]; lo=[q(*cap[k],*cap[k+1]) for k in range(3)]; sd=[]
    for s in(-1,1): sd+=[[(c+s*W2,l),(c+s*.47*I,l),(c+s*I,l+.12),(c+s*W2,l+.12)]]
    o+=lo+sd+[[(p,H-y) for p,y in z] for z in lo+sd]; o+=[rect(c-W2,c-I,l+.12,H-l-.12),rect(c+I,c+W2,l+.12,H-l-.12)]; x+=w+g
    o+=[rect(x,x+v,0,H),rect(x+w-v,x+w,0,H),[(x+v,H),(x+v+.06,H),(x+w-v,0),(x+w-v-.06,0)]]; x+=w+g
    o+=[rect(x,x+v,0,H),rect(x+v,x+w,0,l)]; x+=w+g; c=x+W2; ym=.45*H; a=.125
    return o+[rect(c-v/2,c+v/2,0,ym),[(c-v/2,ym),(c,ym),(x+a,H),(x,H)],[(c,ym),(c+v/2,ym),(x+w,H),(x+w-a,H)]]
def photo_view(i,s,off,back,wh,fov,pitch):   # the overhead photo seen from the driver's eye: piece, station of the word, its lane's middle left of the map line, metres back
    import streetnum as SN,mos; from street import at,tan; from scipy.ndimage import map_coordinates; from PIL import ImageFilter
    global CC
    try: CC
    except NameError: CC=SN.city()
    P=CC.P[i]; L=CC.L[i]; o=at(P,np.array([float(s)]))[0]; t=tan(P,min(max(float(s),1),L-1)); w,h=wh; y,x=np.mgrid[0:h,0:w]; f=.5*h/math.tan(math.radians(fov)/2); dx=(x+.5-w/2)/f; dy=-(y+.5-h/2)/f; p=math.radians(pitch); fw=math.cos(p)-dy*math.sin(p); up=math.sin(p)+dy*math.cos(p)
    z=up<-.004; T=np.where(z,1.12/np.maximum(-up,1e-4),0); al=fw*T-back; la=dx*T-off; X=al*t[0]+la*t[1]; Z=al*t[1]-la*t[0]; M=110; N=2640; ph=np.array(mos.pmos(o[0]+t[0]*38,o[1]+t[1]*38,M,N)[0]).astype('f4'); u=(X-t[0]*38+M/2)*N/M; v=(M/2-(Z-t[1]*38))*N/M
    im=np.stack([map_coordinates(ph[...,j],[v,u],order=1,mode='nearest') for j in range(3)],-1); im[~z|(T>95)]=(168,196,224); return Image.fromarray(np.clip(im,0,255).astype('u1'))
AT=[[0,-.93,.66,-.915,.66,-.615,0,-.63],[.66,-.915,1.1,-.8,1.1,-.48,.66,-.615],[1.1,-.8,1.45,-.585,1.45,.17,1.1,-.48],[1.45,-.585,1.66,-.3,1.66,.17,1.45,.17],[1.66,-.3,1.81,.17,1.66,.17],[.66,.17,2.56,.17,1.66,1.05]]
def arrow_new(sd): y=.5*(3.66-2.56); return [[(sd*p[k+1],y+p[k]) for k in range(0,len(p),2)] for p in AT]
def put(polys,lat,s): return [[(lat+x,s+y) for x,y in q] for q in polys]
if __name__=='__main__':
    pass

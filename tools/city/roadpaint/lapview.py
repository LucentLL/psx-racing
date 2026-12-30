# lapview.py ROADNAME FROM TO YLO YHI OUT [ov] : one stretch laid straight along the roadway's smooth line, three pictures one below the other: photo | game today (finished tiles) | new profile. Left of the road is up; driving to the right. ov = the new lines also on the photo
import sys,os; A=sys.argv[1:]; sys.path.insert(0,'.'); os.environ.setdefault('KITP','D:/Claude Code/scratch_1224/batch1/root40'); os.environ.setdefault('PAINT_ZONES',os.environ['KITP']+'/traces')
K='C:/Users/mcgee/PSXWork/medians145/cs/'; TL=os.environ.get('TILES','C:/Users/mcgee/PSXWork/tiles144f')
import mos  # before the tile reader changes the search path
import numpy as np, lap7, roadline as RL, profile as PF
from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates
F=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',18); PX=float(os.environ.get('PX','8'))
def tiles():
    s=open(K+'paintcnt10.py',encoding='utf-8').read().split('from scipy import ndimage as nd')[0]; s=s[:s.index('import os; TH=')]; here=os.getcwd(); a=sys.argv; os.chdir(K); sys.path.insert(0,K); sys.argv=['x',TL,'out/paintcols.tsv']; g={}; exec(s,g); os.chdir(here); sys.argv=a; return g
def frame(r,s0,s1,y0,y1):
    s=np.arange(s0,s1,1/PX); y=np.arange(y1,y0,-1/PX); k=np.clip(s,0,r.L); i=np.interp(k,r.g,np.arange(len(r.g))); M=np.c_[tuple(np.interp(i,np.arange(len(r.g)),r.B.M[:,q]) for q in(0,1))]; N=np.c_[tuple(np.interp(i,np.arange(len(r.g)),r.B.N[:,q]) for q in(0,1))]; N/=np.hypot(*N.T)[:,None]
    e=s-k; T=np.c_[N[:,1],-N[:,0]]; M=M+T*e[:,None]; return s,y,M[None]+N[None]*y[:,None,None]
def photo(X):
    import mos
    O=np.zeros(X.shape[:2]+(3,),'f4'); b=int(50*PX)
    for a in range(0,X.shape[1],b):
        q=X[:,a:a+b]; cx,cz=(q.reshape(-1,2).min(0)+q.reshape(-1,2).max(0))/2; M=max(np.ptp(q[...,0]),np.ptp(q[...,1]))+4; Z=int(M*10); ph=np.array(mos.pmos(cx,cz,M,Z)[0]).astype('f4'); xy=[((cz+M/2)-q[...,1])*Z/M,(q[...,0]-(cx-M/2))*Z/M]
        for c in range(3): O[:,a:a+b,c]=map_coordinates(ph[...,c],xy,order=1)
    return O.clip(0,255).astype('u1')
def game(X,s,g):
    O=np.zeros(X.shape[:2]+(3,),'u1'); b=int(50*PX)
    for a in range(0,X.shape[1],b):
        q=X[:,a:a+b]; Q=q.reshape(-1,2); H,M,S,U=g['top'](Q,(Q[:,0].min(),Q[:,1].min(),Q[:,0].max()+.01,Q[:,1].max()+.01)); C=g['color'](M,S,U); I=np.zeros((len(Q),3),'u1'); I[:]=(96,128,74); I[M==1]=(66,66,70); I[M==3]=(165,165,158); I[M==-1]=(20,20,20)
        dash=np.zeros(len(Q),bool); ln=np.zeros(len(Q),int)-1
        for z in set(S[M==1].tolist()):
            for row in COLS.get(z,()): k=(M==1)&(S==z)&(U>=row[1])&(U<=row[2]); ln[k]=row[3]
        st=np.tile(s[a:a+b],X.shape[0]); C[(ln>=3)&((st%12.19)>3.05)]=-1; I[C==0]=(255,255,255); I[C==1]=(255,196,0); O[:,a:a+b]=I.reshape(q.shape[:2]+(3,))
    return O
COLS={}
for l in open(K+'out/paintcols.tsv'):
    w=l.split('\t')
    if w[0]=='c': COLS.setdefault(int(w[1]),[]).append((int(w[2]),float(w[3]),float(w[4]),int(w[5])))
def outline(r,step=1):   # pavement of a roadway as polygon pieces, broken where nothing is known
    return r.xy(r.EL),r.xy(r.ER)
def proj(r,pts):   # world -> (s,y) of the frame road
    d2=((pts[:,None]-r.B.M[None,::4])**2).sum(2); j=d2.argmin(1)*4; e=pts-r.B.M[j]; T=r.B.T[j]; ds=(e*T).sum(1); N=r.B.N[j]; return np.c_[r.g[j]+ds,(e*N).sum(1)]
def lines(R): return [(R.xy(y,a,b),col,ds,.12,(a,b)) for y,a,b,col,ds in R.lines()]
PAIR=(('Harris out','Harris back'),('University west','University east'),('Tryon north','Tryon south'))
ROAD=(66,66,70); SIDE=(84,84,88); GRASS=(96,128,74); MED=(120,146,92); CURB=(196,196,190)
def new(O,r,s,y,X,c):
    from paintlook import arrow_new
    I=Image.new('RGB',(X.shape[1]*2,X.shape[0]*2),GRASS); D=ImageDraw.Draw(I); f=lambda p:[((a-s[0])*PX*2,(y[0]-b)*PX*2) for a,b in p]
    near=lambda P:(P[:,0]>s[0]-40)&(P[:,0]<s[-1]+40)&(P[:,1]>y[-1]-40)&(P[:,1]<y[0]+40); own={i for R in O.values() for i,_ in R.ch}; ctr=r.xy(np.zeros(len(r.g)))[int(np.clip((s[0]+s[-1])/2,0,r.L))]; rad=(s[-1]-s[0])/2+60
    for i,p in enumerate(c.P):   # streets without a profile yet: their pavement as a plain strip
        if i in own or len(p)<2: continue
        p=np.array(p,float)[:,:2]
        if np.hypot(*(p-ctr).T).min()>rad: continue
        cu=RL.cum(p); q=np.linspace(0,cu[-1],max(3,int(cu[-1]/3)+1)); m=RL.at(p,cu,q); t=np.gradient(m,axis=0); t/=np.maximum(1e-6,np.hypot(*t.T))[:,None]; n=np.c_[-t[:,1],t[:,0]]; w=c.E[i]['width']/2; z=proj(r,np.r_[m+n*w,(m-n*w)[::-1]]); k=near(z)
        if k.any(): D.polygon(f(z),fill=SIDE)
    PJ=[]; M=[]; MD={p:PF.median(O[p[0]],O[p[1]]) for p in PAIR}
    for R in O.values():
        a=proj(r,R.xy(R.EL)); b=proj(r,R.xy(R.ER)); k=(near(a)|near(b))&np.isfinite(a).all(1)&np.isfinite(b).all(1)
        if not k.any(): continue
        PJ.append(R)
        for a0,b0,x in PF.runs(list(k)):
            if x and b0-a0>1: D.polygon(f(np.r_[a[a0:b0],b[a0:b0][::-1]]),fill=ROAD)
    for A_,B_ in PAIR:
        if O[A_] not in PJ and O[B_] not in PJ: continue
        op,yb,P,no=MD[A_,B_]; Ra=O[A_]; M+=[(A_,n) for n in no]
        for a0,b0,x in PF.runs(list(np.isfinite(yb)&np.isfinite(Ra.EL))):
            if x and b0-a0>1:
                a=proj(r,Ra.xy(Ra.EL-.3,a0,b0)); b=proj(r,Ra.xy(yb+.3,a0,b0))
                if near(a).any(): D.polygon(f(np.r_[a,b[::-1]]),fill=ROAD)
        for w,gp in P:
            z=proj(r,w)
            if near(z).any(): D.polygon(f(z),fill=MED if gp>2.5 else CURB); D.line(f(z),fill=CURB,width=5)
    for R in PJ:
        for p,col,ds,wd,_ in lines(R):
            q=proj(r,p); k=near(q)
            if k.sum()<2: continue
            c_={'w':(255,255,255),'y':(255,196,0)}[col]; q=q[k]
            if ds==0: D.line(f(q),fill=c_,width=3)
            else:
                pr,on=(12.19,3.05) if ds==1 else (3.66,.91); t=RL.cum(q)
                for x in np.arange(0,t[-1],pr): z=np.linspace(x,min(x+on,t[-1]),3); D.line(f(RL.at(q,t,z)),fill=c_,width=3)
        T=R.B.T; N=R.B.N; M0=R.B.M
        for t,ym,sd in R.arrows():
            j=int(t); 
            for poly in arrow_new(-1 if sd=='L' else 1): z=proj(r,np.array([M0[j]+N[j]*(ym-x)+T[j]*u for x,u in poly])); near(z).any() and D.polygon(f(z),fill=(255,255,255))
        for t,a,b in R.bars():
            if not np.isfinite(a+b): continue
            j=int(t); z=proj(r,np.array([M0[j]+N[j]*a+T[j]*u if e else M0[j]+N[j]*b+T[j]*u for e,u in((1,-1.),(1,-.4),(0,-.4),(0,-1.))])); near(z).any() and D.polygon(f(z),fill=(255,255,255))
    return I.resize((X.shape[1],X.shape[0]),Image.LANCZOS)
def stack(P,labels,s,out,note=''):
    w=P[0].width; h=26; O=Image.new('RGB',(w,sum(p.height+h for p in P)+4),(0,0,0)); D=ImageDraw.Draw(O); y=0
    for p,l in zip(P,labels):
        D.text((6,y+3),l,fill=(255,255,255),font=F)
        for q in range(int(np.ceil(s[0]/25))*25,int(s[-1])+1,25): D.text(((q-s[0])*PX-12,y+5),'%d'%q,fill=(255,170,60),font=F) if (q-s[0])*PX>560 else None; D.line([((q-s[0])*PX,y+h-4),((q-s[0])*PX,y+h)],fill=(255,170,60),width=2)
        O.paste(p,(0,y+h)); y+=p.height+h
    O.save(out,quality=90); print(out,O.size)
if __name__=='__main__':
    nm,a,b,y0,y1,out=A[0],float(A[1]),float(A[2]),float(A[3]),float(A[4]),A[5]; O,c=lap7.roads(False); r=O[nm]; s,y,X=frame(r,a,b,y0,y1); ph=Image.fromarray(photo(X)); P=[ph]; L=['PHOTO  %s'%nm]
    n=new(O,r,s,y,X,c)
    if 'notiles' not in A: P.append(Image.fromarray(game(X,s,tiles()))); L.append('GAME TODAY (PC148)')
    P.append(n); L.append('NEW PROFILE')
    if 'ov' in A:
        ov=ph.copy(); D=ImageDraw.Draw(ov)
        for R in O.values():
            for p,col,ds,wd,_ in lines(R):
                q=proj(r,p); k=(q[:,0]>s[0])&(q[:,0]<s[-1])&(q[:,1]>y0)&(q[:,1]<y1)
                if k.sum()>1: D.line([((u-s[0])*PX,(y[0]-v)*PX) for u,v in q[k]],fill=(0,255,255) if col=='w' else (255,0,255),width=1)
        P.append(ov); L.append('NEW LINES ON THE PHOTO')
    stack(P,L,s,out)

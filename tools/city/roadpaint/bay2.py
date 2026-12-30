# bay2.py BAKE OUT.jpg piece:a-b[+piece:a-b..] ... : one row per argument: the photo along the road (above) and the finished tile from above (below), 10 px a meter, driving direction to the right; white = solid paint, light blue = the texture's broken lane line (its gaps drawn at a guess, not in their true place); labels piece:station. BAKE = folder with tNN_NN.bin
import sys,os; AV=sys.argv; sys.path.insert(0,'.'); os.environ.setdefault('KITP','D:/Claude Code/scratch_1224/batch1/root40'); K='C:/Users/mcgee/PSXWork/medians145/cs/'
sys.argv=['x']; from street import *; import mos
c=City('D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/charlotte_city.bytes')
s=open(K+'paintcnt10.py',encoding='utf-8').read().split('from scipy import ndimage as nd')[0]; s=s[:s.index('import os; TH=')]; here=os.getcwd(); os.chdir(K); sys.path.insert(0,K); sys.argv=['x',AV[1],K+'out/paintcols.tsv']; G={}; exec(s,G); os.chdir(here)
import numpy as np; from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates
H=float(os.environ.get('H','11')); k=10.; F=ImageFont.truetype('arialbd.ttf',15); rows=[]; KD={}
for l in open(K+'out/paintcols.tsv'):
    w=l.split('\t')
    if w[0]=='c' and w[5] in('3','4'): KD.setdefault(int(w[1]),[]).append((int(w[5]),float(w[3]),float(w[4])))
for spec in AV[3:]:
    P=[];lab=[];u0=0.
    for w in spec.split('+'):
        i,ab=w.split(':'); i=int(i); a,b=map(float,ab.split('-')); st=np.arange(a,b,1/k); p=np.array(at(c.P[i],st)); t=np.array([tan(c.P[i],z) for z in np.arange(a,b,2.)]); t=np.c_[np.interp(st,np.arange(a,b,2.),t[:,0]),np.interp(st,np.arange(a,b,2.),t[:,1])]; P+=[(q,z) for q,z in zip(p,t)]
        lab+=[(int((u0+z-a)*k),'%d:%d'%(i,z)) for z in np.arange(np.ceil(a/10)*10,b,10)]; u0+=b-a
    q=np.array([z[0] for z in P]); t=np.array([z[1] for z in P]); t/=np.hypot(*t.T)[:,None]; n=np.c_[-t[:,1],t[:,0]]; v=np.arange(H,-H,-1/k); X=q[None,:,0]+v[:,None]*n[None,:,0]; Z=q[None,:,1]+v[:,None]*n[None,:,1]
    m=(q.min(0)+q.max(0))/2; M=max(np.ptp(X),np.ptp(Z))+6; N=min(4000,int(M*k)); ph=np.array(mos.pmos(m[0],m[1],M,N)[0]); y=((m[1]+M/2)-Z)*N/M; x=(X-(m[0]-M/2))*N/M
    A=np.stack([map_coordinates(ph[...,z].astype(float),[y,x],order=1) for z in range(3)],-1).clip(0,255).astype('u1')
    Q=np.c_[X.ravel(),Z.ravel()]; R=G['top'](Q,(X.min(),Z.min(),X.max(),Z.max())); h,ms,sl,uu=R; C=G['color'](ms,sl,uu).reshape(X.shape); I=np.zeros(X.shape+(3,),'u1'); I[...]=(80,80,80); I[ms.reshape(X.shape)!=1]=(70,110,70); I[ms.reshape(X.shape)<0]=(120,0,120); I[C==0]=(255,255,255); I[C==1]=(255,190,0)
    for sl_ in set(sl.tolist()):      # a line of the texture with gaps in it (kind 4 white, 3 yellow): blue / brown, cut into 3 m and 9 m along the row
        for kd,a,b in KD.get(sl_,()): z=((ms==1)&(sl==sl_)&(uu>=a)&(uu<=b)).reshape(X.shape); gap=(np.arange(X.shape[1])/k%12.2>3.05)[None,:]; I[z&gap]=(80,80,80); I[z&~gap]=(120,220,255) if kd==4 else (190,120,0)
    O=Image.new('RGB',(X.shape[1],2*X.shape[0]+20),(0,0,0)); O.paste(Image.fromarray(A),(0,0)); O.paste(Image.fromarray(I),(0,X.shape[0]+20)); d=ImageDraw.Draw(O)
    for x_,s_ in lab: d.text((x_,X.shape[0]+2),s_,fill=(255,255,0),font=F)
    rows.append(O)
W=max(r.width for r in rows); S=Image.new('RGB',(W,sum(r.height+10 for r in rows)),(255,255,255)); y=0
for r in rows: S.paste(r,(0,y)); y+=r.height+10
S.save(AV[2],quality=90); print(S.size)

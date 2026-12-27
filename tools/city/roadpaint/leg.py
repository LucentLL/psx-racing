# leg.py out DUMPDIR EDGE[:s0:s1] [EDGE..] : the photo leveled along a street (s to the right, offset from the map line up = left), built road edge cyan, curb of curbs6.txt red; H=half width (13), Q=px/m (24), BRIGHT=1
import sys,glob,os; A=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'D:/Claude Code/wt/lanes1224/tools/city')
import numpy as np, lanes_census as LC, mos
from PIL import Image,ImageDraw,ImageFont
from scipy.ndimage import map_coordinates as mc
E=LC.read_city('C:/Users/mcgee/PSXWork/lanes145/gate/root6/Assets/PSXRacing/Resources/charlotte_city.bytes')[1]
h=float(os.environ.get('H',13)); q=int(os.environ.get('Q',24)); LEN=float(os.environ.get('LEN',56)); T=np.concatenate([np.fromfile(f,'<f4').reshape(-1,3,3)[:,:,[0,2]].astype(float) for f in glob.glob(A[1]+'/rd*.f32')])
def at(P,S,s,o):
    b=np.diff(P,axis=0); k=np.clip(np.searchsorted(S,s,'right')-1,0,len(b)-1); t=b/np.hypot(*b.T)[:,None]
    # smooth direction over 4 m so that a kink in the map line does not tear the strip
    p=lambda x:(lambda j:P[j]+t[j]*(x-S[j])[...,None])(np.clip(np.searchsorted(S,x,'right')-1,0,len(b)-1))
    c=p(s); return c,t[k]
import chain6 as K; CH=K.chains(); CU=K.curbs() if os.path.exists('curbs6.txt') else []
import struct
def islands(fn):
    b=open(fn,'rb').read(); p=8; nz,npc,ns=struct.unpack_from('<iii',b,p); p+=12+nz*20; out=[]
    for _ in range(npc):
        p+=8; kind=b[p]; p+=3; n=struct.unpack_from('<H',b,p)[0]; p+=2; V=[]
        for _ in range(n):
            f=b[p]; p+=1; V.append(struct.unpack_from('<ff',b,p)); p+=8+1+(20 if f&2 else 12)
        if kind!=3: out.append(np.array(V))
    return out
IS=islands('C:/Users/mcgee/PSXWork/lanes145/gate/root6/CityPlan/charlotte_islandplan.bytes')
rows=[]; ft=ImageFont.truetype('arialbd.ttf',13); f2=ImageFont.truetype('arialbd.ttf',10)
for a in A[2:]:
    w=a.split(':'); i,_,ow=w[0].partition('@'); lo,hi=(map(float,ow.split(',')) if ow else (-h,h)); o,P=K.chain(CH[i][1] if i in CH else [int(i)]); S=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; s0,s1=(float(w[1]),min(float(w[2]),S[-1])) if len(w)>2 else (0,S[-1])
    for a0 in np.arange(s0,s1-4,LEN):
        a1=min(a0+LEN,s1); W,H=int((a1-a0)*q),int((hi-lo)*q); ss=a0+(np.arange(W)+.5)/q; oo=hi-(np.arange(H)+.5)/q; c,t=at(P,S,ss,0); nn=np.stack([-t[:,1],t[:,0]],1)
        X=c[None]+oo[:,None,None]*nn[None]; m=(X.reshape(-1,2).max(0)+X.reshape(-1,2).min(0))/2; sz=float(np.ptp(X.reshape(-1,2),axis=0).max())+3; N=int(sz*20); im,_=mos.pmos(m[0],m[1],sz,N); I=np.asarray(im.convert('RGB'))
        cx,cy=(X[...,0]-m[0])*20+N/2-.5,N/2-(X[...,1]-m[1])*20-.5; Z=np.stack([mc(I[:,:,k],[cy,cx],order=1,mode='constant') for k in range(3)],-1).astype(float)
        if os.environ.get('BRIGHT'): y=Z.mean(-1); v=np.clip((95-y)/25,0,1)[...,None]; Z=Z*(1-v)+np.clip(Z/255/.42,0,1)**.7*255*v
        n2=int(sz*q); M=Image.new('L',(n2,n2)); G=ImageDraw.Draw(M); Y=(T-m)*np.array([q,-q])+n2/2; k=(Y.max(1)>0).all(1)&(Y.min(1)<n2).all(1)
        for y in Y[k]: G.polygon([tuple(p) for p in y],fill=255,outline=255)
        R=mc(np.asarray(M).astype(np.uint8),[n2/2-(X[...,1]-m[1])*q,(X[...,0]-m[0])*q+n2/2],order=0)>0; ed=(R!=np.roll(R,1,0))|(R!=np.roll(R,1,1)); ed[:2]=0; ed[:,:2]=0; ed[:,np.arange(W)%8>4]=0
        if os.environ.get('GAM'):
            y=Z.mean(-1,keepdims=True); g_=float(os.environ['GAM']); Z=Z*np.clip((np.clip(y,1,255)/255)**g_*255/np.clip(y,1,255),0,6); Z=np.clip(Z,0,255)
        if os.environ.get('CON'):
            from scipy.ndimage import gaussian_filter as gf
            m_=gf(Z.mean(-1),(q*3,q*6)); Z=np.clip(128+(Z-m_[...,None])*float(os.environ['CON']),0,255)
        M=Image.new('L',(n2,n2)); G=ImageDraw.Draw(M)
        for v in IS:
            y=(v-m)*np.array([q,-q])+n2/2
            if (y.max(0)>0).all() and (y.min(0)<n2).all(): G.polygon([tuple(p) for p in y],fill=255)
        R=mc(np.asarray(M).astype(np.uint8),[n2/2-(X[...,1]-m[1])*q,(X[...,0]-m[0])*q+n2/2],order=0)>0; ei=(R!=np.roll(R,1,0))|(R!=np.roll(R,1,1)); ei[:2]=0; ei[:,:2]=0
        Z[ei]=(255,0,255); Z[ed]=(0,255,255); im=Image.fromarray(Z.astype('uint8')); G=ImageDraw.Draw(im)
        for g in np.arange(np.ceil(a0/10)*10,a1,10): x=(g-a0)*q; G.line([(x,0),(x,H)],fill=(255,255,0),width=1); G.text((x+2,1),'%d'%g,font=ft,fill=(255,255,0),stroke_width=2,stroke_fill=(0,0,0))
        for g in range(int(np.ceil(lo)),int(hi)+1):
            y=(hi-g)*q
            for k,z in enumerate(np.arange(np.ceil(a0/10)*10,a1,10)):
                x=(z-a0)*q; G.line([(x-5,y),(x+5,y)],fill=(255,255,0))
                if k%2==0 and lo+.3<g<hi-.3: G.text((x+7,y-6),'%s%d'%('L' if g>0 else 'R',abs(g)),font=f2,fill=(255,255,0),stroke_width=1,stroke_fill=(0,0,0))
            if g==0: G.line([(0,y),(W,y)],fill=(255,255,0))
        for e0,ff,sa,sb,_ in o:
            if a0<=sb and sa<=a1: x=(max(sa,a0)-a0)*q; G.line([(x,H-24),(x,H)],fill=(255,120,255)); G.text((x+3,H-18),'%d%s'%(e0,'>' if ff else '<'),font=ft,fill=(255,120,255),stroke_width=2,stroke_fill=(0,0,0))
        for sd,c2 in [(b,c) for n_,b,c in CU if n_==i]: G.line([((x-a0)*q,(hi-(o if sd[0]=='L' else -o))*q) for x,o in c2],fill=(255,0,0),width=1)
        G.text((W//2-60,2),str(i),font=ft,fill=(255,120,255),stroke_width=2,stroke_fill=(0,0,0)); rows.append(im)
W=max(r.width for r in rows); H=sum(r.height+6 for r in rows); O=Image.new('RGB',(W,H)); y=0
for r in rows: O.paste(r,(0,y)); y+=r.height+6
O.save(A[0],quality=90); print(O.size)

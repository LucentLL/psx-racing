# builtover.py BAKE_DIR WAYS OUT_PREFIX "x,z,size[,name];.." [px/m=18] : photo square (north up), beside it the same photo with what the bake paints: yellow stripes red, white stripes blue, middle of the car lanes green dots with piece:lane. Reads the baked tiles.
import sys,os; A=sys.argv[1:]; C='C:/Users/mcgee/PSXWork/medians145/cs'; HERE=os.getcwd(); import numpy as np
BD,WY,OUT,PL=A[:4]; K=float(A[4]) if len(A)>4 else 18.
os.chdir(C); sys.path[:0]=[C+'/bw',C,'C:/Users/mcgee/PSXWork/dd/wt/lanes1224/tools/city']; src=open('yelstep.py').read(); src=src[:src.index('fs=[f for f in os.listdir(D)')]; sys.argv=['yelstep.py',BD]; exec(src); YC=dict(col); D0=D; WC={}
for l in open('out/paintcols.tsv'):
    w=l.rstrip('\n').split('\t')
    if w[0]=='c' and w[2]=='0': WC.setdefault(int(w[1]),[]).append((float(w[3])+float(w[4]))/2)
os.chdir(HERE); sys.path.insert(0,HERE); sys.argv=['x']; import isl,mos
from PIL import Image,ImageDraw,ImageFont
F=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',15); W=[(k,np.array(P,float)) for t,k,_,P in isl.ways(WY if ':' in WY else HERE+'/'+WY) if t=='L']
for n,q in enumerate(PL.split(';')):
    q=q.split(','); x,z,m=map(float,q[:3]); Z=int(m*K); ph=mos.pmos(x,z,m,Z)[0]; ph=ph if isinstance(ph,Image.Image) else Image.fromarray(np.array(ph).astype('u1')); ph=ph.convert('RGB'); b=ph.copy(); d=ImageDraw.Draw(b); X=lambda p:((p[0]-(x-m/2))*K,((z+m/2)-p[1])*K)
    for w,c in((1,(30,90,255)),(0,(235,0,0))):
        col=(YC,WC)[w]
        for a in(-1,0,1):
            for e in(-1,0,1):
                k=(int(x//256)+a,int(z//256)+e); f='%s/t%d_%d.bin'%(D0,*k)
                if abs((k[0]+.5)*256-x)>128+m or abs((k[1]+.5)*256-z)>128+m or not os.path.exists(f): continue
                for s in stripes(f):
                    if max(abs(s[0]-x),abs(s[2]-z))<m/2+3: d.line([X((s[0],s[2])),X((s[3],s[5]))],fill=c,width=3)
    seen=set()
    for k,P in W:
        P=P[:,:2]
        if np.abs(P-[x,z]).max(1).min()>m/2+20: continue
        l=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; t=np.arange(0,l[-1],1.5); G=np.c_[np.interp(t,l,P[:,0]),np.interp(t,l,P[:,1])]; G=G[np.abs(G-[x,z]).max(1)<m/2]
        for p in G: u=X(p); d.ellipse([u[0]-2,u[1]-2,u[0]+2,u[1]+2],fill=(0,220,60))
        if len(G): u=X(G[len(G)//2]); d.text((u[0]+4,u[1]-8),'%d:%d'%(k[0],k[2]),fill=(255,255,0),font=F,stroke_width=2,stroke_fill=(0,0,0))
    o=Image.new('RGB',(2*Z+8,Z+22),(255,255,255)); o.paste(ph,(0,22)); o.paste(b,(Z+8,22)); ImageDraw.Draw(o).text((6,2),'%s  %.0f,%.0f  %.0f m square, north up | photo | photo with built paint: red = yellow, blue = white, green = lane middles'%(' '.join(q[3:]),x,z,m),fill=(0,0,0),font=F); f='%s_%d.jpg'%(OUT,n); o.save(f,quality=90); print(f,o.size)

# tilepaint.py BAKE COLS OUT.png x,z .. : the paint in the finished tiles round the points (12 m squares), with the areas of the plan (blue rim) and the traces (red)
import sys,os,re; AV=sys.argv; av=AV; K='C:/Users/mcgee/PSXWork/medians145/cs/'; s=open(K+'paintcnt10.py',encoding='utf-8').read().split('from scipy import ndimage as nd')[0]
s=s[:s.index('import os; TH=')]; os.environ.setdefault('KITP','D:/Claude Code/scratch_1224/batch1/root12'); os.environ.setdefault('PAINT_ZONES',os.environ['KITP']+'/traces')
here=os.getcwd(); os.chdir(K); sys.path.insert(0,K); sys.argv=['x',av[1],av[2]]; exec(s); import numpy as np; from PIL import Image,ImageDraw
import paintplan as pp,glob
IT=[pp.smooth(it['xy'],1.,it.get('lam')) for f in glob.glob(os.environ['KITP']+'/traces/??.txt') for it in pp.load(f) if it['kind'] in('Y2','W1','Y1','WB')]
R=[]; h=float(os.environ.get("H","7")); st=h/175
for w in AV[4:]:
    x=np.array(list(map(float,w.split(',')))); a=np.arange(-h,h,st); X,Y=np.meshgrid(x[0]+a,x[1]-a); Q=np.c_[X.ravel(),Y.ravel()]; H,M,S,U=top(Q,(x[0]-h,x[1]-h,x[0]+h,x[1]+h)); C=color(M,S,U).reshape(X.shape); I=np.zeros(X.shape+(3,),'u1'); I[...]=(70,70,70); I[(M.reshape(X.shape)!=1)]=(60,110,60); I[C==0]=(255,255,255); I[C==1]=(255,190,0)
    J=Image.fromarray(I); D=ImageDraw.Draw(J); g=lambda p:((p[0]-x[0]+h)/st,(x[1]+h-p[1])/st)
    for q in Z:
        if np.hypot(*(q.mean(0)-x))<150: D.polygon([g(p) for p in q],outline=(80,120,255))
    for P_ in IT:
        if np.hypot(*(P_-x).T).min()<h*1.3: D.line([g(p) for p in P_],fill=(255,0,0))
    D.text((4,4),w,fill=(255,255,255)); R.append(J)
n=4; W=R[0].width+6; O=Image.new('RGB',(W*n,W*((len(R)+n-1)//n)))
for i,j in enumerate(R): O.paste(j,(i%n*W,i//n*W))
O.save(AV[3]); print(O.size)

# photo with north up + today's streets (cyan) : cnview.py OUT cx cz M
import sys,os; A=sys.argv[1:]; sys.path[:0]=['.']; os.environ.setdefault('KITP','D:/Claude Code/scratch_1224/batch1/root40')
import mos; sys.argv=['x']
import numpy as np, streetnum as S
from PIL import Image,ImageDraw,ImageFont
c=S.city(); F=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',16)
for k in range(0,len(A)-3,4):
    out,cx,cz,M=A[k],float(A[k+1]),float(A[k+2]),float(A[k+3]); Z=1500; I=mos.pmos(cx,cz,M,Z)[0].convert('RGB'); D=ImageDraw.Draw(I); f=lambda p:((p[0]-cx+M/2)*Z/M,(cz+M/2-p[1])*Z/M)
    for i,p in enumerate(c.P):
        if len(p)<2: continue
        q=np.array(p,float)[:,:2]
        if np.abs(q-(cx,cz)).max(1).min()>M/2: continue
        z=[f(a) for a in q]; D.line(z,fill=(0,220,255),width=1); m=[a for a in z if 20<a[0]<Z-40 and 20<a[1]<Z-20]
        if m: D.text(m[len(m)//2],str(i),font=F,fill=(255,255,0))
    for g in np.arange(np.ceil((cx-M/2)/20)*20,cx+M/2,20): x=f((g,0))[0]; D.line([(x,0),(x,8)],fill=(255,0,0)); D.text((x,8),'%d'%g,font=F,fill=(255,80,80))
    for g in np.arange(np.ceil((cz-M/2)/20)*20,cz+M/2,20): y=f((0,g))[1]; D.line([(0,y),(8,y)],fill=(255,0,0)); D.text((10,y-8),'%d'%g,font=F,fill=(255,80,80))
    I.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+out,quality=90); print(out)

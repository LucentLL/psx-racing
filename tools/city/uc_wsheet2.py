# uc/wsheet2.py (SPEC="NE:20,36 DEP:18,28" picks the stations)
#  DATA OUT [S1 S2] : cross-sections of the lap's new streets on the photo, turned so that the street runs up (away from the race road), with a ruler in feet and our planned edges in magenta (for reading the width by eye)
import sys,os,json,numpy as np; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']
from photo_to_city import city_to_photo; import ph,streetfile as F; from PIL import Image,ImageDraw,ImageFont
D,O=sys.argv[1:3]; SS=[float(v) for v in sys.argv[3:5]] or [28.,55.]; k=F.Kit(D); S=json.load(open('uc/set9b.json'))['streets']; f=ImageFont.truetype('arialbd.ttf',17); W,H=600,150; FT=.3048; HALF=12.; C=[]
SP=dict((a.split(':')[0],[float(q) for q in a.split(':')[1].split(',')]) for a in os.environ['SPEC'].split())
for n,v in S.items():
    if n not in SP: continue
    SS=SP[n]
    e=v['piece']; P=k.P[e]; c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; h,kn=k.lrec(k.lane['laneplan'][0][e],c[-1])
    for s in SS:
        s=min(s,c[-1]-4) if s==SS[0] else s
        if s>c[-1]-3: continue
        at=lambda t:np.array([np.interp(t,c,P[:,0]),np.interp(t,c,P[:,1])]); p=at(s); u=at(min(s+2,c[-1]))-at(max(s-2,0)); u/=np.hypot(*u); r=np.array([u[1],-u[0]])   # r = right hand
        im,_=ph.crop(*city_to_photo(*p),20.,1200); a=np.asarray(im.convert('RGB')); X,Y=np.meshgrid((np.arange(W)+.5)/W*2*HALF-HALF,(H/2-np.arange(H)-.5)/W*2*HALF); q=np.stack([r[0]*X+u[0]*Y,r[1]*X+u[1]*Y],-1)
        i=np.clip(((q[...,0]+20)/40*1200).astype(int),0,1199); j=np.clip(((20-q[...,1])/40*1200).astype(int),0,1199); g=Image.fromarray(a[j,i]); d=ImageDraw.Draw(g); px=lambda m:(m+HALF)/(2*HALF)*W
        L,R=(float(np.interp(s,kn[0],np.abs(kn[1][:,q_])))/100 for q_ in(0,1))
        for m in(-L,R): d.line([px(m),0,px(m),60],fill=(255,0,220),width=2)
        for t in range(-38,40,2): x=px(t*FT); d.line([x,H,x,H-(26 if t%10==0 else 14)],fill='yellow',width=2); (t%10==0) and d.text((x-8,H-48),str(t),fill='yellow',font=f,stroke_width=2,stroke_fill='black')
        d.text((5,3),'%s %d at %.0f m   ours %.0f ft'%(n,e,s,(L+R)/FT),fill='white',font=f,stroke_width=2,stroke_fill='black'); C.append(g)
for z in range(0,len(C),30):
    o=Image.new('RGB',(3*W+12,10*H+60)); [o.paste(g,((i%3)*(W+6),(i//3)*(H+6))) for i,g in enumerate(C[z:z+30])]; o.save('%s_%d.jpg'%(O,z//30),quality=88)
print(len(C),'cuts')

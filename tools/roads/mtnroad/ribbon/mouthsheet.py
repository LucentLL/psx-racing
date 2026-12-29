# mouthsheet.py <folder today or -> <folder new> <out.jpg> [rows...] : photo from above with the eye and where it looks | today | new, from the same place
import sys,os; AR=sys.argv[:]; from yframe import *; from PIL import ImageFont
F=lambda n,b=0: ImageFont.truetype('arialbd.ttf' if b else 'arial.ttf',n); wp=np.load('wp_gap.npy')[:,[0,2]]; OLD,NEW,OUTF=AR[1:4]; pick=AR[4:]
def pt(s,l): i=int(s//4); f=s/4-i; a=wp[i]*(1-f)+wp[i+1]*f; g=wp[i+1]-wp[i]; g/=np.linalg.norm(g); return a+l*np.array([g[1],-g[0]])
NAME={'down':'Down the hill in the inner lane (4,122 m)','side1':'Gravel track on the left (4,459 m)','side2':'Drive on the right (5,232 m)','side3':'Drive on the right (5,274 m)','side4':'Gravel track on the left (5,329 m)','side5':'Four Wheel Drive, on the right (5,419 m)','pull1':'Truck pull-off 1 (3,858 to 3,995 m)','pull2':'Truck pull-off 2 (4,950 to 5,095 m)','sand':'Sand bed for runaway trucks (from 4,003 m)'}
for k in list(NAME): NAME[k.replace('side','back').replace('pull','pullback') if k!='sand' else k]=NAME[k]
R=[]; VW,VH=960,540; PH=300
for l in open('../cams_gap3.txt'):
    f=l.split(); 
    if pick and f[0] not in pick: continue
    e=toY(pt(float(f[1]),float(f[2]))[None]); q=toY(pt(float(f[4]),float(f[5]))[None]); et,ev,qt,qv=float(e[0][0]),float(e[1][0]),float(q[0][0]),float(q[1][0]); up=qt>et; mid=(et+qt)/2; V0,V1=-26.,22.; h=(V1-V0)*VH/PH/2; a,b=mid-h,mid+h; pp=PH*2/(V1-V0)
    ph=ystrip(a,b,V0,V1,pp).convert('RGB'); d=ImageDraw.Draw(ph); E=((ev-V0)*pp,(b-et)*pp); Q=((qv-V0)*pp,(b-qt)*pp); d.line([E,Q],fill=(255,40,40),width=5); d.ellipse([E[0]-10,E[1]-10,E[0]+10,E[1]+10],fill=(255,40,40)); g=np.array(Q)-np.array(E); g/=np.linalg.norm(g); n=np.array([-g[1],g[0]]); d.polygon([tuple(np.array(Q)+g*14),tuple(np.array(Q)-g*8+n*11),tuple(np.array(Q)-g*8-n*11)],fill=(255,40,40))
    if not up: ph=ph.rotate(180)
    ph=ph.resize((PH,VH),Image.LANCZOS); R.append((NAME[f[0]]+(', up the lap' if up else ', down the lap'),ph,[None if D=='-' else f'{D}/cam_{f[0]}.png' for D in (OLD,NEW)]))
cols=[1] if OLD=='-' else [0,1]; W=PH+8+len(cols)*(VW+8)+8; o=Image.new('RGB',(W,len(R)*(VH+44)+10),(16,16,16)); d=ImageDraw.Draw(o); y=6
for nm,ph,fs in R:
    d.text((8,y+4),nm,fill=(255,210,90),font=F(24,1)); x=8+PH+8
    for c in cols: d.text((x+c*0+(VW-150 if len(cols)==1 else VW-190),y+6),('today (PC146)','new')[c],fill=((255,170,120),(140,230,140))[c],font=F(24,1)); x+=VW+8
    y+=38; o.paste(ph,(8,y)); x=8+PH+8
    for c in cols:
        if fs[c] and os.path.exists(fs[c]): o.paste(Image.open(fs[c]).convert('RGB').resize((VW,VH),Image.LANCZOS),(x,y))
        x+=VW+8
    y+=VH+6
o.save(OUTF,quality=88); print(o.size)

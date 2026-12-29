# townsheet.py <folder today or -> <folder new> <out.jpg> [views...] : photo from above, turned the way one drives, with the eye and where it looks | today | new
import sys,os; AR=sys.argv[:]; sys.path.insert(0,__import__('os').path.dirname(__file__)); from yframe import *; from PIL import ImageFont
F=lambda n,b=0: ImageFont.truetype('arialbd.ttf' if b else 'arial.ttf',n); wp=np.load(__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/waypoints.npy')[:,[0,2]]; OLD,NEW,OUTF=AR[1:4]; pick=AR[4:]
def pt(s,l): i=int(s//4); f=s/4-i; a=wp[i]*(1-f)+wp[i+1]*f; g=wp[i+1]-wp[i]; g/=np.linalg.norm(g); return a+l*np.array([g[1],-g[0]]),g
NAME={'start':'Start of the new road (6,208 m)','street6321':'Side street on the left (6,330 m)','clark':'Clark Street, right (6,584 m)','green':'Green Street, left, looking back (6,650 m)','morningside':'Morningside Drive, left (6,756 m)','junction':'Junction, Main Street leaves to the right (6,852 m)','junction_back':'The same junction from the other side','bays':'Parking bays on the right (6,879 m)','lots7050':'Lots on both sides (7,064 m)','hill':'Hill Street (7,127 m)','lot7233':'Lot on the right (7,247 m)','ransom':'Ransom Street, looking back (7,335 m)','cornish':'West Cornish Road, right (7,394 m)','drive7505':'Drive on the left (7,517 m)','walk7600':'Walk on the left (7,650 m)','joint':'On into Valley Boulevard (7,773 m)','drive8466':'Drive on the right, Valley Boulevard (8,466 m)','drive8254':'Drive on the right, Valley Boulevard (8,254 m)'}
R=[]; VW,VH=960,540; PH=300; SPAN=48.
for l in open(__import__('os').environ.get('PSX_MTN_WORK','').rstrip('/')+'/cams_main.txt'):
    f=l.split()
    if not f or pick and f[0] not in pick: continue
    e,g=pt(float(f[1]),float(f[2])); q,_=pt(float(f[4]),float(f[5])); u=g if (q-e)@g>0 else -g; r=np.array([u[1],-u[0]]); m=(e+q)/2; pp=PH/SPAN; hv=VH/pp; yy=(hv/2-(np.arange(VH)+.5)/pp)[:,None]; xx=((np.arange(PH)+.5)/pp-SPAN/2)[None]; X=m[0]+u[0]*yy+r[0]*xx+SHF[0]; Z=m[1]+u[1]*yy+r[1]*xx+SHF[1]; ph=Image.fromarray(ST.sample(st,X,Z,12).astype(np.uint8)).convert('RGB'); d=ImageDraw.Draw(ph); px=lambda p: ((((p-m)@r)+SPAN/2)*pp,(hv/2-(p-m)@u)*pp); E,Q=px(e),px(q)
    d.line([E,Q],fill=(255,40,40),width=3); d.ellipse([E[0]-6,E[1]-6,E[0]+6,E[1]+6],fill=(255,40,40)); a=np.array(Q)-np.array(E); a/=np.linalg.norm(a); n=np.array([-a[1],a[0]]); d.polygon([tuple(np.array(Q)+a*9),tuple(np.array(Q)-a*6+n*7),tuple(np.array(Q)-a*6-n*7)],fill=(255,40,40))
    R.append((NAME.get(f[0],f[0]+' (%s m)'%f[4]),ph,[None if D=='-' else f'{D}/cam_{f[0]}.png' for D in (OLD,NEW)]))
cols=[1] if OLD=='-' else [0,1]; W=PH+8+len(cols)*(VW+8)+8; o=Image.new('RGB',(W,len(R)*(VH+44)+10),(16,16,16)); d=ImageDraw.Draw(o); y=6
for nm,ph,fs in R:
    d.text((8,y+4),nm,fill=(255,210,90),font=F(24,1)); x=8+PH+8
    for c in cols: d.text((x+VW-190,y+6),('today (PC146)','new')[c],fill=((255,170,120),(140,230,140))[c],font=F(24,1)); x+=VW+8
    y+=38; o.paste(ph,(8,y)); x=8+PH+8
    for c in cols:
        if fs[c] and os.path.exists(fs[c]): o.paste(Image.open(fs[c]).convert('RGB').resize((VW,VH),Image.LANCZOS),(x,y))
        x+=VW+8
    y+=VH+6
o.save(OUTF,quality=88); print(o.size)

# gapsheet.py <wide.json> <built_all.png> <out.jpg> [folder with today's pictures] [folder with the new ones] : photo | laid outline on it | built from above for the whole climb, then the driver's views
import sys,os; OUTF_=sys.argv[3]; ARGV_=sys.argv[:]; sys.argv=['over.py',ARGV_[1],'x','0','0']
src=open('over.py').read(); exec(src[:src.index('print(shee')])
from PIL import ImageFont
F=lambda n,b=0: ImageFont.truetype('arialbd.ttf' if b else 'arial.ttf',n)
im=Image.open(ARGV_[2]).convert('RGB'); TA,TB=float(YT[0]),float(YT[-1]); V0,V1=-20.,18.; PP=14; T0,T1=3283.,5481.; N=14; L=(T1-T0)/N; S=.62
def trip(a,b):
    ph=ystrip(a,b,V0,V1,PP); rd=ph.copy(); draw(ImageDraw.Draw(rd),a,b,V0,PP); bu=im.crop((0,int((TB-b)*PP),int((V1-V0)*PP),int((TB-b)*PP)+ph.height)); d=ImageDraw.Draw(ph)
    for s in range(int(a//20*20+20),int(b)+1,20): d.text((4,(b-s)*PP-10),str(s),fill=(255,255,0),font=F(24,1))
    o=[x.resize((int(x.width*S*.5),int(x.height*S*.5)),Image.LANCZOS) for x in (ph,rd,bu)]; w=sum(x.width+3 for x in o); s_=Image.new('RGB',(w,o[0].height),(16,16,16)); x=0
    for g in o: s_.paste(g,(x,0)); x+=g.width+3
    return s_
T=[trip(T0+k*L,T0+(k+1)*L) for k in range(N)]; w,h=T[0].size; cols=5; rows_=-(-N//cols); PW=cols*(w+12)+8
views=[]; old,new=(ARGV_[4],ARGV_[5]) if len(ARGV_)>5 else (None,None)
if new: views=[l.split()[0] for l in open('../cams_gap.txt') if os.path.exists(f"{new}/cam_{l.split()[0]}.png")]
vw=(PW-24)//4 if old!='-' else (PW-16)//3; vh=int(vw*9/16); per=2 if old!='-' else 3
STILL=[x for x in open('gap_still.txt',encoding='utf-8').read().splitlines() if x.strip()]; TXT=[x for x in open('gap_text.txt',encoding='utf-8').read().splitlines() if x.strip()]
H=70+30*len(TXT)+rows_*(h+34)+(-(-len(views)//per))*(vh+36)+60+30*len(STILL)+30; o=Image.new('RGB',(PW,H),(16,16,16)); d=ImageDraw.Draw(o); y=10
d.text((10,y),'GILLESPIE GAP, THE CLIMB (NC 226), 3,290 to 5,500 m of the lap',fill=(255,255,255),font=F(36,1)); y+=54
for t in TXT: d.text((10,y),t,fill=(215,215,215),font=F(23)); y+=30
y+=8
for k,s in enumerate(T):
    c=k%cols; x=8+c*(w+12)
    if c==0 and k: y+=h+34
    d.text((x,y),f'{T0+k*L:,.0f} to {T0+(k+1)*L:,.0f} m: photo | laid outline on it | built',fill=(255,210,90),font=F(19,1)); o.paste(s,(x,y+26))
y+=h+40
for k,v in enumerate(views):
    c=k%per
    if c==0 and k: y+=vh+36
    x=8+c*((vw*2+8) if old!='-' else (vw+4)); d.text((x,y),v[3:].replace('_',' ')+('' if old=='-' else ':  today (PC146)  |  new'),fill=(140,230,140),font=F(20,1))
    for j,D_ in enumerate((old,new) if old!='-' else (new,)):
        f=f'{D_}/cam_{v}.png'
        if os.path.exists(f): o.paste(Image.open(f).convert('RGB').resize((vw,vh),Image.LANCZOS),(x+j*(vw+2),y+28))
if views: y+=vh+40
d.text((10,y),'Still different:',fill=(255,140,120),font=F(27,1)); y+=40
for t in STILL: d.text((10,y),'-  '+t,fill=(235,235,235),font=F(23)); y+=30
o=o.crop((0,0,PW,y+12)); o.save(OUTF_,quality=88); print(o.size)

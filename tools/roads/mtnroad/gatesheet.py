# the gate sheet: driver's views new beside today, then photo | read | built from above over the whole length
import sys
from gate import *
from regions import LINES          # the lines between the piece's two ends
from ends import game as lapm      # station of the traced line -> metres of the game's lap
NEW,OLD='shots/new/','shots/today2/'; TN=Tiles('shots/top_new'); PW=2100
_TR=None
def trace_union():
    global _TR
    if _TR is None:
        from regions import PG,polys,ISL as I2; from shapely.ops import unary_union; from shapely.geometry import Polygon
        t=unary_union([PG(p) for p in polys]).buffer(.05).buffer(-.05).difference(unary_union([PG(p) for k,p in I2])); _TR=[Polygon(g.exterior,[i for i in g.interiors if Polygon(i).area>1.5]) for g in getattr(t,'geoms',[t])]
    return _TR
def read(s0,s1,v0,v1,ppm):
    im=ST.strip(S,s0,s1,v0,v1,ppm,12); d=ImageDraw.Draw(im); ss=np.arange(s0-40,s1+40,1.); Q,r=ST.frame(S,ss); from scipy.spatial import cKDTree; T=cKDTree(Q)
    def f(P): P=np.atleast_2d(np.asarray(P)); dd,i=T.query(P); D=P-Q[i]; t=np.stack([-r[i][:,1],r[i][:,0]],1); return [(((D[k]@r[i[k]])-v0)*ppm,(s1-ss[i[k]]-D[k]@t[k])*ppm) for k in range(len(P))]
    def ln(p,c,w):
        p=np.asarray(p); q=[]
        for a,b in zip(p[:-1],p[1:]): n=max(1,int(np.hypot(*(b-a))/2)); q+=[a+(b-a)*k/n for k in range(n)]
        q=f(q+[p[-1]])
        for a,b in zip(q[:-1],q[1:]):
            if abs(a[0]-b[0])+abs(a[1]-b[1])<12*ppm: d.line([a,b],fill=c,width=w)
    for g in trace_union():
        ln(g.exterior.coords,(255,40,40),3)
        for i in g.interiors: ln(i.coords,(60,255,60),3)
    for c,w,da,p in LINES: ln(p,(60,200,255) if c=='w' else (255,230,0),2 if da is None else 1)
    for p in BARS: ln(p,(30,90,255),4)
    return im
F=lambda n,b=0: ImageFont.truetype('arialbd.ttf' if b else 'arial.ttf',n)
def supers(f,s0,s1,v0,v1,ppm): im=f(s0,s1,v0,v1,ppm*2); return im.resize((im.width//2,im.height//2),Image.BOX)
def make(out,texts,still,spots):
    V0,V1,ppm=-40,24,5.; edges=[7746,8166,8586,9006,9426]; hh=int((V1-V0)*ppm); vw=(PW-8)//2; vh=int(vw*1027/1916)
    H=70+len(texts)*30+20+len(spots)*(vh+40)+len(edges[:-1])*(3*(hh+4)+42)+60+28*len(still)+40
    o=Image.new('RGB',(PW,H),(16,16,16)); d=ImageDraw.Draw(o); y=10
    d.text((10,y),'BLOWING ROCK, VALLEY BOULEVARD (US 321), 7,750 to 9,420 m of the lap: four lanes into two, made from the photo',fill=(255,255,255),font=F(36,1)); y+=52
    for t in texts: d.text((10,y),t,fill=(215,215,215),font=F(23)); y+=30
    y+=14
    for f,nm in spots:
        d.text((10,y),nm+'   TODAY (PC145)',fill=(255,210,90),font=F(24,1)); d.text((vw+18,y),'NEW, same spot, same light',fill=(140,230,140),font=F(24,1)); y+=32
        for k,dd in enumerate((OLD,NEW)): o.paste(Image.open(dd+f).convert('RGB').resize((vw,vh),Image.LANCZOS),(k*(vw+8),y))
        y+=vh+8
    for a,b in zip(edges[:-1],edges[1:]):
        d.text((10,y+4),f'{lapm(a):,.0f} to {lapm(b):,.0f} m, the race runs left to right.  1 photo   2 what was read from it (red: pavement edge, green: islands, blue and yellow: lines)   3 the game, built, from above. All at 5 pixels a metre.',fill=(255,255,255),font=F(22)); y+=36
        ph=flat(supers(lambda *q: ST.strip(S,*q,12),a,b,V0,V1,ppm)); rd=flat(supers(read,a,b,V0,V1,ppm)); gm=flat(supers(lambda *q: game(TN,*q),a,b,V0,V1,ppm))
        for im in (ph,rd,gm): o.paste(im,(0,y)); y+=hh+4
    d.text((10,y+8),'Still different:',fill=(255,140,120),font=F(26,1)); y+=44
    for t in still: d.text((10,y),'-  '+t,fill=(235,235,235),font=F(22)); y+=28
    o=o.crop((0,0,PW,y+14)); o.save(out,quality=88); print(o.size)

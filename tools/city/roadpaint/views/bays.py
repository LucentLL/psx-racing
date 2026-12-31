# every turn lane of the lap with its outer line laid straight: 0 = the lane's outer line of the profile, + = away from the lane; read where the photo's curb or line lies
import sys,os; sys.path[:0]=['.']; OUT,SD=sys.argv[1],sys.argv[2]; ONLY=sys.argv[3:]; sys.argv=['x']; os.environ.setdefault('PX','22')
import numpy as np,lapview as V; from PIL import Image,ImageDraw,ImageFont
from profile import runs
O=V.lap7.final()[0]; F=ImageFont.truetype('arial.ttf',13); P=22; H=(-4.6,2.8) ; I=[]
for nm,r in O.items():
    if ONLY and nm not in ONLY: continue
    g=r.g; n=len(g); J=np.zeros(n,bool)
    for a,b in r.J: J[int(a):int(b)+1]=True
    TL=np.zeros(n,bool)
    for z in r.slots:
        if z.kind==SD: TL|=(g>=z.o0)&(g<=z.c0+4)
    ln=r.hi if SD=='L' else r.lo; sg=1. if SD=='L' else -1.; ed=r.EL if SD=='L' else r.ER
    for a,b,x in runs(list(TL&~J&np.isfinite(ln))):
        if not x or b-a<8: continue
        while a<b-3:
            e=min(a+50,b); st=np.arange(a,e-1,1/P); L=np.interp(st,g,ln); M=np.c_[np.interp(st,g,r.B.M[:,0]),np.interp(st,g,r.B.M[:,1])]; N=np.c_[np.interp(st,g,r.B.N[:,0]),np.interp(st,g,r.B.N[:,1])]
            v=np.arange(H[1],H[0],-1/P); X=M[None]+N[None]*(L[None]+sg*v[:,None])[...,None]
            ph=Image.fromarray(V.photo(X)); d=ImageDraw.Draw(ph); y0=lambda q:(H[1]-q)*P
            for u in range(int(np.ceil(a/5))*5,int(e),5):
                x_=(u-a)*P; d.line((x_-3,y0(0),x_+3,y0(0)),fill=(255,230,0)); q=sg*(ed[u]-ln[u]) if u<n else np.nan
                if np.isfinite(q): d.line((x_-3,y0(q),x_+3,y0(q)),fill=(255,60,60))
            o=Image.new('RGB',(50*P+34,ph.height+18)); o.paste(ph,(34,16)); d=ImageDraw.Draw(o)
            for u in range(int(np.ceil(a/5))*5,int(e),5): x_=34+(u-a)*P; d.text((x_+2,0),str(u),fill=(255,255,0),font=F); d.line((x_,12,x_,16),fill=(255,255,0))
            for t in range(-4,3): d.text((8,16+y0(t)-8),str(t),fill=(255,255,0),font=F); d.line((26,16+y0(t),34,16+y0(t)),fill=(255,255,0)); [d.point((34+k*P,16+y0(t)),fill=(255,0,255)) for k in range(50)]
            d.text((420,0),'%s %s'%(nm,SD),fill=(255,120,255),font=F); I.append(o); a=e-1
for k in range(0,len(I),9):
    G=I[k:k+9]; o=Image.new('RGB',(G[0].width,sum(i.height+3 for i in G))); y=0
    for i in G: o.paste(i,(0,y)); y+=i.height+3
    o.save(OUT%(k//9),quality=88); print(OUT%(k//9),o.size,flush=True)

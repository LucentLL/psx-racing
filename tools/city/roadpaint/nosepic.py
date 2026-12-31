# nosepic.py OUT.jpg OLD:NEW .. : at every yellow end that got longer the bare photo and the photo with the lines (old end = red dot, added tip = green)
import sys,os,json,math; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.']; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); os.environ.setdefault('SHOP','1')
import lapview as V,numpy as np; from PIL import Image,ImageDraw,ImageFont; PX=22.; V.PX=PX; F=ImageFont.truetype('arialbd.ttf',12); N=264; T=[]
for a in A[1:]:
    o,n=[json.load(open(f)) for f in a.split('|')]; assert len(o)==len(n)
    for i,(p,q) in enumerate(zip(o,n)):
        if p['pts']==q['pts']: continue
        for e in(0,-1):
            if p['pts'][e]==q['pts'][e]: continue
            c=np.array(p['pts'][e],float); d=np.array(p['pts'][min(5,len(p['pts'])-1)] if e==0 else p['pts'][-min(6,len(p['pts']))],float)-c; d/=np.hypot(*d); nn=np.array([-d[1],d[0]]); g=(np.arange(N)+.5)/PX-6
            X=c+g[None,:,None]*d+(-g)[:,None,None]*nn; R=Image.fromarray(np.asarray(V.photo(X)).astype(float)[...,:3].clip(0,255).astype(np.uint8)); L=np.asarray(R).astype(float); m,s=L.mean(),L.std(); R=Image.fromarray(np.clip(120+(L-m)*45/max(s,8),0,255).astype(np.uint8)) if m<70 else R
            I=R.copy(); D=ImageDraw.Draw(I); pr=lambda P:[tuple(((np.array(z)-c)@np.array([d,-nn]).T+6)*PX) for z in P]
            for k in n:
                if k['col']=='y' and len(k['pts'])>1:
                    z=np.array(k['pts'],float)
                    if np.hypot(*(z-c).T).min()<40: D.line(pr(z),fill=(255,170,0),width=2)
            P=q['pts'] if e==0 else q['pts'][::-1]; j=P.index(p['pts'][e]) if p['pts'][e] in P else 1; D.line(pr(P[:j+1]),fill=(0,255,0),width=3); x,y=pr([c])[0]; D.ellipse((x-3,y-3,x+3,y+3),fill=(255,0,0))
            W=Image.new('RGB',(2*N+4,N+16)); W.paste(R,(0,16)); W.paste(I,(N+2,16)); ImageDraw.Draw(W).text((2,1),'%s %d-%d +%.2f m'%(p['road'][-40:],p['from_m'],p['to_m'],sum(math.dist(u,v) for u,v in zip(P[:j+1],P[1:j+1]))),fill=(255,255,0),font=F); T.append(W)
O=Image.new('RGB',(3*(2*N+8),((len(T)+2)//3)*(N+20)))
for k,W in enumerate(T): O.paste(W,((k%3)*(2*N+8),(k//3)*(N+20)))
O.save(A[0],quality=90); print(len(T),O.size)

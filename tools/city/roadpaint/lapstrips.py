# lapstrips.py LAP PREFIX ROW_M PX YHALF ROAD[:from-to] .. : a lap's profiles laid over the photo in long strips, 3 rows a picture (above with lines, below the photo alone), a station scale and the piece borders; lines straight from the profiles, before a plan is written
import sys,os; A=sys.argv[1:]; os.environ['LAP']=A[0]; os.environ['PX']=A[3]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np; from PIL import Image,ImageDraw,ImageFont
O=V.lap7.final()[0]; RW,P,H=float(A[2]),V.PX,float(A[4]); F=ImageFont.truetype('arial.ttf',13); I=[]; W=[]
for q in (A[5:] or [n for n in O if not n.endswith(' <')]):
    nm=q.split(':')[0]
    if nm not in O: print('no road',nm,list(O)); continue
    r=O[nm]; a,e=0.,float(r.L)
    if ':' in q: a,e=map(float,q.split(':')[1].split('-')); e=min(e,float(r.L))
    LL=[(R.xy(np.asarray(l[0],float))[int(max(0,l[1])):int(l[2])],l[3],l[4]) for R in O.values() for l in R.lines()]
    while a<e-3:
        b=min(a+RW,e); s,y,X=V.frame(r,a,b,-H,H); ph=Image.fromarray(V.photo(X)); on=ph.copy(); d=ImageDraw.Draw(on); lo,hi=X.reshape(-1,2).min(0)-2,X.reshape(-1,2).max(0)+2
        for M,col,ds in LL:
            M=M[np.isfinite(M).all(1)]
            if len(M)<2: continue
            k=((M>lo)&(M<hi)).all(1)
            if not k.any(): continue
            w=V.proj(r,M[k]); 
            for n_,(u,v) in enumerate(w):
                if a<=u<=b and -H<v<H and not(ds==1 and n_%6>2) and not(ds==2 and n_%3>0): x_,y_=(u-a)*P,(H-v)*P; d.rectangle((x_-1,y_-1,x_+1,y_+1),fill=(255,230,0) if col=='y' else (0,240,255))
        for v in(r.EL,r.ER): [d.point(((g-a)*P,(H-t)*P),fill=(255,0,0)) for g,t in zip(r.g[::2],v[::2]) if a<=g<=b and np.isfinite(t) and abs(t)<H]
        o=Image.new('RGB',(int(RW*P)+30,2*ph.height+22)); o.paste(on,(30,18)); o.paste(ph,(30,ph.height+20)); d=ImageDraw.Draw(o); d.text((2,2),nm,fill=(255,255,255),font=F)
        for g in range(int(np.ceil(a/10))*10,int(b)+1,10): x=30+(g-a)*P; d.line((x,14 if g%50 else 10,x,18),fill=(255,255,0)); (d.text((x+2,3),str(g),fill=(255,255,0),font=F) if g%50==0 else None)
        for t in range(int(-H)+2,int(H),4): yy=(H-t)*P; [d.text((4,yy+q_-7),str(t),fill=(255,255,0),font=F) for q_ in(18,ph.height+20)]
        for (i,f),s0 in zip(r.ch,r.s0):
            if a<=s0<b: x=30+(s0-a)*P; d.line((x,18,x,o.height),fill=(255,0,255)); d.text((x+3,20),str(i),fill=(255,120,255),font=F)
        I.append(o); a=b
for k in range(0,len(I),3):
    g=I[k:k+3]; o=Image.new('RGB',(max(i.width for i in g),sum(i.height+4 for i in g))); y=0
    for i in g: o.paste(i,(0,y)); y+=i.height+4
    f='C:/Users/mcgee/PSXWork/lanes145/paint/v/%s%02d.jpg'%(A[1],k//3); o.save(f,quality=90); print(f,o.size,flush=True)

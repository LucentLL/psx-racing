# roadview.py OUT PX YHALF ROW_M ROAD:from-to .. : the photo in the frame of a finished road, to read lines from (station, metres to the left); the present lines only as small marks every 5 m
import sys,os; A=sys.argv[1:]; os.environ['PX']=A[1]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,numpy as np; from PIL import Image,ImageDraw,ImageFont
O=V.lap7.final()[0]; P,H,RW=V.PX,float(A[2]),float(A[3]); F=ImageFont.truetype('arial.ttf',14); I=[]
import json
RG=[np.array(i['ring']+i['ring'][:1],float) for i in json.load(open('C:/Users/mcgee/PSXWork/batch1/from_medians/islands_photo.json'))['islands']]; RG=[np.concatenate([np.linspace(p_,q_,max(2,int(np.hypot(*(q_-p_))/3)+1)) for p_,q_ in zip(M,M[1:])]) for M in RG]
for q in A[4:]:
    nm,ab=q.rsplit(':',1); r=O[nm]; a,e=map(float,ab.split('-')); e=min(e,float(r.L)); LL=[(R.xy(np.asarray(l[0],float))[int(max(0,l[1])):int(l[2])],l[3]) for R in O.values() for l in R.lines()]
    while a<e-2:
        b=min(a+RW,e); s,y,X=V.frame(r,a,b,-H,H); ph=Image.fromarray(V.photo(X)); d=ImageDraw.Draw(ph); lo,hi=X.reshape(-1,2).min(0)-2,X.reshape(-1,2).max(0)+2
        for M,col in LL:
            M=M[np.isfinite(M).all(1)]
            if len(M)<2: continue
            k=((M>lo)&(M<hi)).all(1)
            if k.any():
                for u,v in V.proj(r,M[k]):
                    if a<=u<=b and -H<v<H and round(u)%5==0: x,z=(u-a)*P,(H-v)*P; d.line((x-3,z,x+3,z),fill=(255,230,0) if col=='y' else (0,240,255))
        for M in RG:
            if (M.min(0)>hi).any() or (M.max(0)<lo).any(): continue
            Q=[((u-a)*P,(H-v)*P) for u,v in V.proj(r,M)]
            for z0,z1 in zip(Q,Q[1:]):
                if all(-30<z[0]<ph.width+30 and -30<z[1]<ph.height+30 for z in(z0,z1)): d.line((*z0,*z1),fill=(60,255,60),width=1)
        o=Image.new('RGB',(int(RW*P)+34,ph.height+20)); o.paste(ph,(34,18)); d=ImageDraw.Draw(o)
        for g in range(int(np.ceil(a/5))*5,int(b)+1,5): x=34+(g-a)*P; d.line((x,12,x,18),fill=(255,255,0)); d.text((x+2,1),str(g),fill=(255,255,0),font=F)
        for t in range(int(-H)+1,int(H)+1): yy=18+(H-t)*P; (d.text((3,yy-8),str(t),fill=(255,255,0),font=F) if t%2==0 else None); d.line((28,yy,34,yy),fill=(255,255,0)); [d.point((34+(g-a)*P,yy),fill=(255,0,255)) for g in np.arange(np.ceil(a),b,1.)]
        d.text((40,20),nm,fill=(255,120,255),font=F); I.append(o); a=b
n=int(os.environ.get('PER','4'))
for k in range(0,len(I),n):
    g=I[k:k+n]; o=Image.new('RGB',(max(i.width for i in g),sum(i.height+4 for i in g))); y=0
    for i in g: o.paste(i,(0,y)); y+=i.height+4
    f=A[0]%(k//n); o.save(f,quality=90); print(f,o.size,flush=True)

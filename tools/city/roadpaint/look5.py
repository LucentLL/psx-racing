# look5.py OUT WAYS1[,WAYS2] cx,cz,M ... : photo with the game's lanes (cyan = first dump, magenta = second) and the profile's lines (white/yellow)
import sys,os; sys.path.insert(0,'.'); a=sys.argv[1:]; os.environ.setdefault('KITP','D:/Claude Code/scratch_1224/batch1/root40')
import mos,numpy as np; from PIL import Image,ImageDraw,ImageFont; import lap7,isl
F=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',18); O,c=lap7.roads(False); T=[]; own={i for r in O.values() for i,_ in r.ch}
W=[[(k,np.array(P,float)[:,:2]) for t,k,_,P in isl.ways(w) if t=='L'] for w in a[1].split(',')]; W[0]=[q for q in W[0] if q[0][0] not in own]
for q in a[2:]:
    cx,cz,M=map(float,q.split(',')[:3]); Z=1100; I=Image.fromarray(np.array(mos.pmos(cx,cz,M,Z)[0]).astype('u1')).convert('RGB'); D=ImageDraw.Draw(I); f=lambda v:((v[0]-cx+M/2)*Z/M,(cz+M/2-v[1])*Z/M)
    for ws,col in zip(W,((0,255,255),(255,0,255))):
        for k,p in ws:
            if np.abs(p-[cx,cz]).max(1).min()>M/2: continue
            w=[f(v) for v in p]; D.line(w,fill=col,width=2); u=[v for v in w if 0<v[0]<Z and 0<v[1]<Z]
            if u and k[2]==0: D.text(u[len(u)//2],str(k[0]),fill=(255,255,0),font=F,stroke_width=2,stroke_fill=(0,0,0))
    for r in O.values():
        for y,s0,s1,co,ds in r.lines():
            p=r.xy(y,s0,s1); p=p[np.isfinite(p).all(1)]
            if len(p)>1 and np.abs(p-[cx,cz]).max(1).min()<M/2: D.line([f(v) for v in p],fill=(255,190,0) if co=='y' or co==1 or co==(255,196,0) else (255,255,255),width=2)
    T.append(I)
n=len(T); X=Image.new('RGB',(1100*min(2,n),1100*((n+1)//2)))
for j,I in enumerate(T): X.paste(I,(1100*(j%2),1100*(j//2)))
X.save(a[0],quality=88); print(X.size)

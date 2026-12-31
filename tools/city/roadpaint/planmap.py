# planmap.py PLAN CITY OUT.jpg PX x z HALF [x z HALF ..] : photo | the same photo with the rows of the lane plan on it, north up. White = lines between lanes and edge lines (kind 36: solid, broken, dots), orange = left side of the lanes (kind 38 line 0, where the yellow lies), red = right side of the lanes, green = arrow with its code (kind 30). Knows nothing of the program that wrote the plan.
import sys,os,collections; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,street as St,numpy as np; from PIL import Image,ImageDraw,ImageFont
c=St.City(A[1]); l=St.Lanes(A[0]); R,_=St.rules(l); PX=float(A[3]); F=ImageFont.truetype('arialbd.ttf',14); D=collections.defaultdict(list); AR=collections.defaultdict(list)
for q in R:
    if q[3] in(36,38): D[q[0]].append(((q[3],q[2],q[1]),q[4],q[5]))
    elif q[3]==30: AR[q[0]].append(q)
def run(i):
    P=np.array(c.P[i],float)[:,:2]; L=St.cum(P)[-1]; G=collections.defaultdict(list); [G[k].append((s,y)) for k,s,y in D[i]]; O=[]
    for k,v in G.items():
        v=sorted(v); X=[]
        for s,y in v: s=min(max(s,0),L); t=np.array(St.tan(P,min(max(s,.05),L-.05))); X.append(St.at(P,[s])[0]+np.array([-t[1],t[0]])*y)
        O.append((k,np.array(X)))
    return O,L
I=[]
for k in range(4,len(A)-2,3):
    x,z,h=map(float,A[k:k+3]); n=int(2*h*PX); Y=np.stack(np.meshgrid(x-h+(np.arange(n)+.5)/PX,z+h-(np.arange(n)+.5)/PX),-1); a=Image.fromarray(V.photo(Y)); b=a.copy(); d=ImageDraw.Draw(b); w=lambda p:((p[0]-x+h)*PX,(z+h-p[1])*PX)
    for i in D:
        p=np.array(c.P[i],float)[:,:2]
        if p[:,0].max()<x-h-15 or p[:,0].min()>x+h+15 or p[:,1].max()<z-h-15 or p[:,1].min()>z+h+15: continue
        O,L=run(i); m=max((k_[1] for k_,_ in O if k_[0]==38),default=0)
        for (kd,no,sty),X in O:
            if len(X)<2: continue
            if kd==38 and no not in(0,m): continue
            col=(255,255,255) if kd==36 else (255,150,0) if no==0 else (255,40,40); s=np.r_[0,np.cumsum(np.hypot(*np.diff(X,axis=0).T))]; g=(0,s[-1],s[-1]+1) if kd==38 or sty==0 else (3.05,12.19) if sty==1 else (.61,3.66); q=[(0,s[-1])] if len(g)==3 else [(u,min(u+g[0],s[-1])) for u in np.arange(0,s[-1],g[1])]
            for u,v in q: T=np.arange(u,v+.01,.5); d.line([w((np.interp(t,s,X[:,0]),np.interp(t,s,X[:,1]))) for t in np.r_[T,v]],fill=col,width=2 if kd==36 else 1)
        for q in AR.get(i,()):
            if q[5]<=0: continue
            P=np.array(c.P[i],float)[:,:2]; at=lambda no:(lambda v:np.interp(q[4],[u for u,_ in v],[y for _,y in v]) if v else None)(sorted((u,y) for (k3,sd_,dr),u,y in D[i] if k3==38 and dr==q[1] and sd_==no)); y0,y1=at(q[2]),at(q[2]+1)
            if y0 is None or y1 is None: continue
            t=np.array(St.tan(P,min(max(q[4],.05),L-.05))); e=w(St.at(P,[min(max(q[4],0),L)])[0]+np.array([-t[1],t[0]])*(y0+y1)/2); d.ellipse((e[0]-7,e[1]-7,e[0]+7,e[1]+7),outline=(0,255,0),width=2); d.text((e[0]+8,e[1]-8),'%g'%q[5],font=F,fill=(0,255,0))
    d.text((6,4),'%.0f, %.0f'%(x,z),font=F,fill=(255,255,0)); o=Image.new('RGB',(2*n+6,n)); o.paste(a,(0,0)); o.paste(b,(n+6,0)); I.append(o)
o=Image.new('RGB',(max(i.width for i in I),sum(i.height+4 for i in I))); y=0
for i in I: o.paste(i,(0,y)); y+=i.height+4
o.save(A[2],quality=91); print(o.size)

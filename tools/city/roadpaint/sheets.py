# sheets.py CITY PLAN OUTDIR ROW_M PX [ROAD[:FROM-TO] ..] : every road of the lap laid over the photograph, end to end, in the order one drives: per ROW_M metres one picture, below the photo alone, above it with the lines of the lane plan as delivered
import sys,os; CITY,PLAN,OUT,RW,PXM=sys.argv[1:6]; WANT=sys.argv[6:]; os.environ['PX']=PXM; sys.path[:0]=['.','D:/Claude Code/scratch_1224/lanes']; sys.argv=['x']; RW=float(RW)
import lapview as V,numpy as np,collections,street as St; lap7=V.lap7; from PIL import Image,ImageDraw,ImageFont; from scipy.spatial import cKDTree
O,c=lap7.final()[:2]; P=V.PX; CT=St.City(CITY); L=St.Lanes(PLAN); R,_=St.rules(L); D=collections.defaultdict(list); PH={}
for q in R:
    if q[3]==36: D[q[0],q[1],q[2]].append((q[4],q[5]))
    if q[3]==37: PH[q[0]]=q[4]
LI=[]; SD=collections.defaultdict(list); AR=[]; GL={1:'L',2:'T',3:'LT',4:'R',5:'LR',6:'TR',7:'LTR'}
for q in R:
    if q[3]==38: SD[q[0],q[1],q[2]].append((q[4],q[5]))
for q in R:   # the arrows: the middle of their lane at their station
    if q[3]==30 and q[5]>0 and q[0]<len(CT.P):
        k=(q[0],q[1]); n=q[2]&15; u,v=sorted(SD.get(k+(n,),[])),sorted(SD.get(k+(n+1,),[]))
        if not u or not v: continue
        p=np.array(CT.P[q[0]],float)[:,:2]; y=(np.interp(q[4],*zip(*u))+np.interp(q[4],*zip(*v)))/2; t=np.array(St.tan(p,q[4])); AR.append((St.at(p,[q[4]])[0]+np.array([-t[1],t[0]])*y,GL.get(int(q[5]),'?')+('*' if q[2]>15 else '')))
for (i,sty,n),v in D.items():   # every line of the plan as world points, 0.25 m apart where paint lies
    p=np.array(CT.P[i],float)[:,:2]; v=sorted(v); X=[]
    for s,y in v: t=St.tan(p,s); X.append(St.at(p,[s])[0]+np.array([-t[1],t[0]])*y)
    X=np.array(X); sv=np.array([a for a,_ in v]); g=np.arange(sv[0],sv[-1],.25) if sv[-1]-sv[0]>1 else np.linspace(sv[0],sv[-1],12)
    if sty in(1,4): g=g[(g+PH.get(i,0))%12.192<3.048]
    if sty==2: g=g[(g+PH.get(i,0))%3.6576<.9144]
    if len(g): LI.append((sty,np.c_[np.interp(g,sv,X[:,0]),np.interp(g,sv,X[:,1])]))
for nm,r in O.items():   # the yellow line of a roadway with a median: the profile's own (MEDIANS paints it from profile_c7.tsv)
    for l in r.lines():
        if (l[3] if len(l)>3 else 'w')!='y' or getattr(r,'two',None): continue
        M=r.xy(np.asarray(l[0],float))[int(l[1]):int(l[2])]; M=M[np.isfinite(M).all(1)]
        if len(M)>1: g=np.arange(0,len(M)-1,.25); LI.append((3,np.c_[np.interp(g,np.arange(len(M)),M[:,0]),np.interp(g,np.arange(len(M)),M[:,1])]))
ORDER=['Harris out','Ramp Harris SE','Link out','Link right','Slip link to University west','University west','Slip University to link','Slip University to Tryon','University east','Ramp in','Link back','Harris back','Ramp Harris NE','Slip Harris to University','Tryon south','Slip Tryon to University','Tryon north']; ORDER+=[k for k in O if not k.endswith((' >',' <')) and k not in ORDER]+[k for k in O if k.endswith((' >',' <'))]
F=ImageFont.truetype('arial.ttf',15); os.makedirs(OUT,exist_ok=True); no=0; ALL=np.concatenate([x for _,x in LI]); ST=np.concatenate([np.full(len(x),s) for s,x in LI]); T=cKDTree(ALL)
for k,nm in enumerate([n for n in ORDER if n in O]):
    r=O[nm]
    if nm.endswith(' <'): continue
    for w in ([q for q in WANT if q.split(':')[0]==nm] if WANT else [None]):
        a,e=0.,float(len(r.g)-1)
        if w and ':' in w: a,e=map(float,w.split(':')[1].split('-')); e=min(e,float(len(r.g)-1))
        y0,y1=(-14,14)
        if nm.endswith(' >'): y0,y1=(-16,16)
        while a<e-2:
            b=min(a+RW,e); s,y,X=V.frame(r,a,b,y0,y1); ph=Image.fromarray(V.photo(X)); im=ph.copy(); d=ImageDraw.Draw(im); H,Wd=X.shape[:2]
            KT=cKDTree(X[::4,::4].reshape(-1,2)); I=T.query_ball_point(X[H//2,::max(1,Wd//20)],float(y1-y0)); I=np.unique(np.concatenate([np.array(q,int) for q in I]))
            if len(I):
                dd,j=KT.query(ALL[I]); ok=dd<.6; hh=len(range(0,H,4)); ww=len(range(0,Wd,4)); rr,cc=np.divmod(j,ww)
                for i,u,v,z in zip(I[ok],cc[ok],rr[ok],ALL[I[ok]]):   # finer than 4 pixels: along the picture's own axes there
                    u,v=u*4,v*4; u1,v1=min(Wd-1,u+4),min(H-1,v+4); u0,v0=u1-4,v1-4; ex,ey=X[v0,u1]-X[v0,u0],X[v1,u0]-X[v0,u0]; q=z-X[v0,u0]; det=ex[0]*ey[1]-ex[1]*ey[0]
                    if abs(det)<1e-12: continue
                    fu=(q[0]*ey[1]-q[1]*ey[0])/det*4; fv=(ex[0]*q[1]-ex[1]*q[0])/det*4; x_,y_=u0+fu,v0+fv; sty=ST[i]; col=(255,235,0) if sty in(3,4,6) else (0,255,255) if sty!=5 else (255,120,255); d.rectangle((x_-1,y_-1,x_,y_),fill=col)
            if AR:
                Az=np.array([z for z,_ in AR]); dd,j=KT.query(Az)
                for k_ in np.flatnonzero(dd<.6): cy,cx=divmod(int(j[k_]),len(range(0,Wd,4))); d.text((cx*4-8,cy*4-9),AR[k_][1],fill=(255,90,255),font=F)
            for q in ([r] if not getattr(r,'two',None) else [r,O[nm.replace(' >',' <')]]):   # the edge of our pavement
                for E in ((q.EL,q.ER) if q is not r or not getattr(r,'two',None) else (q.ER,)) if not getattr(r,'two',None) else (q.ER,):
                    Z=q.xy(E); st,yy=[],[]
                    for z in Z[::2]:
                        if not np.isfinite(z).all(): continue
                        if q is r: j=int(np.hypot(*(r.B.M-z).T).argmin()); u,v=r.g[j],float((z-r.B.M[j])@r.B.N[j])
                        else: u,v=r.sy(z)
                        if a<=u<b: x_,y_=(u-s[0])*P,(y[0]-v)*P; d.ellipse((x_-1,y_-1,x_+1,y_+1),fill=(255,70,50))
            o=Image.new('RGB',(Wd,2*H+26),(0,0,0)); o.paste(im,(0,22)); o.paste(ph,(0,H+26)); d=ImageDraw.Draw(o); d.text((4,2),'%s, %d to %d ft (%d to %d m) | above: with the lines of the plan (white lines light blue, red dots = edge of our pavement, pink letters = arrows: L left, T straight, R right), below: the photo alone | driving to the right'%(nm.replace(' >',' (both directions)'),a/.3048,b/.3048,a,b),fill=(255,255,255),font=F)
            for v in range(int(np.ceil(a/20))*20,int(b),20): d.text(((v-s[0])*P+2,24),str(v),fill=(255,255,0),font=F)
            no+=1; o.save('%s/%02d_%s_%04d.jpg'%(OUT,k+1,nm.replace(' >','').replace(' ','_'),a),quality=88); a+=RW
print(no,'pictures in',OUT)

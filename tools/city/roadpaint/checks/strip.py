# strip.py PLAN CITY OUT CHAINFIRST FROM TO [PXM] [HALF]: a street along its own axis in rows of 400 m: photo above, photo with the plan's rows below (white = lines, orange/red = outer sides of the lanes, cyan = pavement edges of the record, green dots = arrows)
import sys,os,collections; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']
import lapview as V,street as St,numpy as np,roadline as RL; from PIL import Image,ImageDraw,ImageFont
c=St.City(A[1]); l=St.Lanes(A[0]); R,_=St.rules(l); f0,g0,g1=int(A[3]),float(A[4]),float(A[5]); PX=float(A[6]) if len(A)>6 else 4.; H=float(A[7]) if len(A)>7 else 16.; ROW=1600./PX
CH,P=RL.chains(c); h=next(h for h in CH if h[0][0]==f0); Q,s0=RL.line(P,h); K=RL.cum(Q); F=ImageFont.truetype('arialbd.ttf',13); D=collections.defaultdict(lambda:collections.defaultdict(list)); AR=[]
nb={i for i in P if True}; X0,X1=Q.min(0)-60,Q.max(0)+60
for q in R:
    if q[3] in(36,38) and q[0] in P: D[q[0]][q[3],q[2],q[1]].append((q[4],q[5]))
    elif q[3]==30 and q[0] in P and q[5]>0: AR.append(q)
rows=[]; g=g0
while g<g1-5:
    n=int(ROW*PX); st=np.clip(g+(np.arange(n)+.5)/PX,0,K[-1]); M=RL.at(Q,K,st); T=RL.at(Q,K,np.clip(st+6,0,K[-1]))-RL.at(Q,K,np.clip(st-6,0,K[-1])); T/=np.hypot(*T.T)[:,None]+1e-9; N=np.c_[-T[:,1],T[:,0]]; m=int(2*H*PX); y=H-(np.arange(m)+.5)/PX
    a=Image.fromarray(V.photo(M[None]+N[None]*y[:,None,None])); b=a.copy(); d=ImageDraw.Draw(b)
    def w(p):
        j=int(np.hypot(*(M-p).T).argmin()); e=p-M[j]; return (j+float(e@T[j])*PX,(H-float(e@N[j]))*PX)
    lo,hi=M.min(0)-25,M.max(0)+25
    for i,G in D.items():
        p=np.array(c.P[i],float)[:,:2]
        if (p.max(0)<lo).any() or (p.min(0)>hi).any(): continue
        L=St.cum(p)[-1]; fr=lambda s:(St.at(p,[min(max(s,0),L)])[0],(lambda t:np.array([-t[1],t[0]]))(np.array(St.tan(p,min(max(s,.05),L-.05))))); mx=max((k[1] for k in G if k[0]==38),default=0)
        def Z(v): o=[]; [o.append(w(o_+n_*yy)) for s,yy in v for o_,n_ in[fr(s)]]; return o
        for (kd,no,sty),v in G.items():
            if kd==38 and no not in(0,mx): continue
            v=sorted(v); ss=np.arange(v[0][0],v[-1][0]+.01,3.); vv=[(s,float(np.interp(s,[q[0] for q in v],[q[1] for q in v]))) for s in np.r_[ss,v[-1][0]]]; z=[u for u in Z(vv)]; z=[u for u in z if 2<u[0]<n-2 and 0<=u[1]<m]
            if len(z)>1:
                if kd==36 and sty in(1,2): [d.line(z[q:q+2],fill=(255,255,255),width=2) for q in range(0,len(z)-1,2 if sty==2 else 4)]
                else: d.line(z,fill=(255,255,255) if kd==36 else (255,150,0) if no==0 else (255,60,60),width=2 if kd==36 else 1)
        if len(l.r[i])>12 and G:
            v=np.array(l.get(i,L))
            for col,sg in((1,1),(2,-1)):
                z=[w(fr(s)[0]+fr(s)[1]*sg*yy) for s,yy in zip(v[:,0],v[:,col]) if np.isfinite(yy)]; z=[u for u in z if 2<u[0]<n-2 and 0<=u[1]<m]
                if len(z)>1: d.line(z,fill=(0,230,255),width=1)
    for q in AR:
        p=np.array(c.P[q[0]],float)[:,:2]
        if (p.max(0)<lo).any() or (p.min(0)>hi).any(): continue
        G=D[q[0]]; at=lambda no:(lambda v:np.interp(q[4],[u for u,_ in v],[yy for _,yy in v]) if v else None)(sorted(next((v for k,v in G.items() if k[0]==38 and k[1]==no),[]))); y0,y1=at(q[2]&15),at((q[2]&15)+1)
        if y0 is None or y1 is None: continue
        L=St.cum(p)[-1]; s=min(max(q[4],.05),L-.05); t=np.array(St.tan(p,s)); u=w(St.at(p,[s])[0]+np.array([-t[1],t[0]])*(y0+y1)/2)
        if 0<=u[0]<n and 0<=u[1]<m: d.ellipse((u[0]-4,u[1]-4,u[0]+4,u[1]+4),outline=(0,255,0),width=2); d.text((u[0]+5,u[1]-7),str(int(q[5])),fill=(0,255,0),font=F)
    o=Image.new('RGB',(n,2*m+18),(0,0,0)); o.paste(a,(0,16)); o.paste(b,(0,16+m+2)); e=ImageDraw.Draw(o); e.text((4,1),'%s  %d to %d m   above: photo, below: plan'%(c.E[f0]['name'],g,min(g1,g+ROW)),fill=(255,255,0),font=F); [e.text(((t-g)*PX,1),'%d'%t,fill=(255,255,0),font=F) for t in range(int(g//50+1)*50,int(g+ROW),50) if t-g>90]; rows.append(o); g+=ROW
O=Image.new('RGB',(rows[0].width,sum(r.height+4 for r in rows))); y=0
for r in rows: O.paste(r,(0,y)); y+=r.height+4
O.save(A[2],quality=88); print(O.size)

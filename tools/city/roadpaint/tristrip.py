# tristrip.py TILES_NEW CITY OUT CHAINFIRST FROM TO [PXM 3] [LOW -14] [HIGH 34] : a street along its own axis, rows of 1600/PXM m: photo, today's finished tiles, the new finished tiles; HIGH/LOW = metres left/right of the chain's line, so that both directions stand in one row
import sys,os; A=sys.argv[1:]; sys.path[:0]=['.']; sys.argv=['x']; os.environ['TILES']='C:/Users/mcgee/PSXWork/tiles144f'
import lapview as V,street as St,numpy as np,roadline as RL; from PIL import Image,ImageDraw,ImageFont
g0=V.tiles(); V.TL=A[0]; g1=V.tiles(); c=St.City(A[1]); PX=float(A[6]) if len(A)>6 else 3.; LO=float(A[7]) if len(A)>7 else -14.; HI=float(A[8]) if len(A)>8 else 34.; V.PX=PX; ROW=1600./PX
CH,P=RL.chains(c); h=next(h for h in CH if any(i==int(A[3]) for i,_ in h)); Q,s0=RL.line(P,h); Q=RL.smooth(np.asarray(Q,float),RL.cum(Q)[-1]/max(1,len(Q)-1),120.) if False else Q; K=RL.cum(Q); F=ImageFont.truetype('arialbd.ttf',13); rows=[]; g=float(A[4]); g2=float(A[5])
def sharp(M,N,y,t):   # the game's picture at three times the size, then reduced so that a thin line stays a line (any painted point colors its dot)
    Z=3; n,m=len(M),len(y); d=(np.arange(Z)-(Z-1)/2)/(Z*PX); Tn=np.c_[N[:,1],-N[:,0]]; X=(M[:,None]+Tn[:,None]*d[None,:,None]).reshape(-1,2); N3=np.repeat(N,Z,0); y3=(y[:,None]-d[None]).ravel(); I=V.game(X[None]+N3[None]*y3[:,None,None],np.ones(n*Z),t).astype(int)
    B=I.reshape(m,Z,n,Z,3).transpose(0,2,1,3,4).reshape(m,n,Z*Z,3); w=(B.min(-1)>170); ye=(B[...,0]>190)&(B[...,2]<120); r=B.mean(2); r[w.any(-1)]=(255,255,255); r[ye.any(-1)&~w.any(-1)]=(255,190,0); return r.astype(np.uint8)
while g<g2-5:
    n=int(ROW*PX); st=np.clip(g+(np.arange(n)+.5)/PX,0,K[-1]); M=RL.at(Q,K,st); T=RL.at(Q,K,np.clip(st+15,0,K[-1]))-RL.at(Q,K,np.clip(st-15,0,K[-1])); T/=np.hypot(*T.T)[:,None]+1e-9; N=np.c_[-T[:,1],T[:,0]]; m=int((HI-LO)*PX); y=HI-(np.arange(m)+.5)/PX; X=M[None]+N[None]*y[:,None,None]; o=Image.new('RGB',(n,3*m+20),(0,0,0)); s1=np.zeros(n)+1.
    for q,I in enumerate((V.photo(X),sharp(M,N,y,g0),sharp(M,N,y,g1))): o.paste(Image.fromarray(I),(0,16+q*(m+2)))
    e=ImageDraw.Draw(o); e.text((4,1),'%s  %d to %d m   photo | today | new'%(c.E[h[0][0]]['name'],g,min(g2,g+ROW)),fill=(255,255,0),font=F); [e.text(((t-g)*PX,1),'%d'%t,fill=(255,255,0),font=F) for t in range(int(g//50+1)*50,int(g+ROW),50) if t-g>110]; rows.append(o); g+=ROW
O=Image.new('RGB',(rows[0].width,sum(r.height+4 for r in rows))); y=0
for r in rows: O.paste(r,(0,y)); y+=r.height+4
O.save(A[2],quality=87); print(O.size)

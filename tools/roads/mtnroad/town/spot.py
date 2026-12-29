# spot.py <dump> <t0> <t1> <v0> <v1> <out.jpg> [ppm] : photo | photo with the reading on it | built, uppermost face, same frame
import sys; AR=sys.argv[:]; sys.path.insert(0,__import__('os').path.dirname(__file__)); sys.path.insert(0,__import__('os').path.dirname(__file__)); from yframe import *; import soup,trace_main as D
from built_colours import colour
t0,t1,v0,v1=map(float,AR[2:6]); pp=float(AR[7]) if len(AR)>7 else 14; ph=ystrip(t0,t1,v0,v1,pp).convert('RGB'); X=lambda t,v:((v-v0)*pp,(t1-t)*pp); rd=ph.copy(); d=ImageDraw.Draw(rd)
for nm,c in (('CL',(0,255,120)),('PR',(0,255,120)),('WL',(90,200,255)),('EL',(255,60,60)),('ER',(255,60,60))): d.line([X(a,b) for a,b in zip(np.arange(t0,t1,1),np.interp(np.arange(t0,t1,1),*np.array(getattr(D,nm),float).T))],fill=c,width=2)
for k,(s,p) in D.ARMS.items(): d.line([X(*q) for q in p],fill=(255,170,0),width=2)
G=soup.read(AR[1]); T=[];C=[]
for (n,m),t in G.items():
    t=t[soup.up(t)]
    if not len(t): continue
    a,b=toY(t.mean(1)[:,[0,2]]); s=(a>t0-8)&(a<t1+8)&(b>v0-8)&(b<v1+8); s&=(np.hypot(*(np.ptp(t[:,:,[0,2]],axis=1)).T)<60); T.append(t[s]); C+=[colour(n,m)]*int(s.sum())
T=np.concatenate(T); C=np.array(C); S=soup.Top(T); w,h=ph.size; tt=t1-(np.arange(h)+.5)/pp; vv=v0+(np.arange(w)+.5)/pp; P=np.concatenate([Yf(np.full(w,a),vv) for a in tt]) if False else (np.stack([np.interp(tt,YT,YL[:,k]) for k in(0,1)],1)[:,None]+np.stack([np.interp(tt,YT,YN[:,k]) for k in(0,1)],1)[:,None]*vv[None,:,None]).reshape(-1,2)
y,i=S.at(P); im=np.where((y>-1e8)[:,None],C[np.maximum(i,0)],(60,50,40)).astype(np.uint8).reshape(h,w,3); bu=Image.fromarray(im)
o=Image.new('RGB',(w*3+12,h),(16,16,16)); [o.paste(x,(k*(w+6),0)) for k,x in enumerate((ph,rd,bu))]; o.save(AR[6],quality=90); print(o.size)

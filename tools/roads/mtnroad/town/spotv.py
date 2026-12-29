# spotv.py <dump> <s0> <s1> <v0> <v1> <out> [ppm] : along Valley's own frame: photo | built from above
import sys; AR=sys.argv[:]; sys.path.insert(0,__import__('os').path.dirname(__file__)); sys.path.insert(0,__import__('os').path.dirname(__file__)); from yframe import *; import soup; from built_colours import colour; from hw import S
s0,s1,v0,v1=map(float,AR[2:6]); pp=float(AR[7]) if len(AR)>7 else 12; h=int((s1-s0)*pp); w=int((v1-v0)*pp); ss=s1-(np.arange(h)+.5)/pp; vv=v0+(np.arange(w)+.5)/pp; C=S.at(ss); R=S.right(ss); X=C[:,None,0]+R[:,None,0]*vv; Z=C[:,None,1]+R[:,None,1]*vv; ph=Image.fromarray(ST.sample(st,X+SHF[0],Z+SHF[1],12).astype(np.uint8)).convert('RGB')
T=[];K=[]; m=np.array([X.min()-5,Z.min()-5]); M=np.array([X.max()+5,Z.max()+5])
for (n,k),t in soup.read(AR[1]).items():
    t=t[soup.up(t)]
    if not len(t): continue
    c=t.mean(1)[:,[0,2]]; s=((c>m)&(c<M)).all(1); T.append(t[s]); K+=[colour(n,k)]*int(s.sum())
T=np.concatenate(T); K=np.array(K); y,i=soup.Top(T).at(np.stack([X.ravel(),Z.ravel()],1)); im=np.where((y>-1e8)[:,None],K[np.maximum(i,0)],(60,50,40)).astype(np.uint8).reshape(h,w,3); g=np.gradient(np.where(y>-1e8,y,np.nan).reshape(h,w)); sh=np.nan_to_num(np.clip(1+(g[1]-g[0])*pp*.5,.55,1.4),nan=1.); im=np.clip(im*sh[:,:,None],0,255).astype(np.uint8)
o=Image.new('RGB',(w*2+6,h),(16,16,16)); o.paste(ph,(0,0)); o.paste(Image.fromarray(im),(w+6,0)); d=ImageDraw.Draw(o)
for s in range(int(s0//10*10)+10,int(s1),10): d.text((4,(s1-s)*pp-5),str(s),fill=(255,255,0))
o.save(AR[6],quality=90); print(o.size)

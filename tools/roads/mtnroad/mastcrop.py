import sys; sys.path.insert(0,'.')
from gatesheet import *
import numpy as np, json
from ends import game
J=json.load(open('mesh/brock_wide.json')); i0=J['i0']; ims=[]
def sv(P,a,b):
    ss=np.arange(a-60,b+60,.25); T=np.array([S.at(s) for s in ss]); R=np.array([S.right(s) for s in ss]); out=[]
    for p in P: i=int(np.hypot(*(T-p).T).argmin()); out.append((ss[i],float((p-T[i])@R[i])))
    return np.array(out)
for a,b,v0,v1 in ((7876,7966,-34,26),(8215,8300,-40,20)):
    ppm=9; im=flat(ST.strip(S,a,b,v0,v1,ppm,12)); d=ImageDraw.Draw(im); im2=Image.new('RGB',im.size,(60,90,50)); d2=ImageDraw.Draw(im2); xy=lambda q:[((s-a)*ppm,(v-v0)*ppm) for s,v in q]
    col={'asphalt':(70,70,74),'gutter':(150,150,150),'curb':(230,230,230),'ramp':(230,160,90),'walk':(200,190,170),'median':(110,150,80),'concrete':(180,180,185),'white':(255,255,255),'yellow':(255,200,0)}
    for nm in ('asphalt','gutter','walk','median','concrete','ramp','curb','white','yellow'):
        for p in J['parts']:
            if p['m']!=nm: continue
            V=np.array(p['v']).reshape(-1,3)[:,[0,2]]; c0=S.at((a+b)/2); T=np.array(p['t']).reshape(-1,3); near=np.hypot(*(V-c0).T)<75; T=T[near[T].all(1)]
            if len(T)==0: continue
            u=np.unique(T); Q=np.zeros((len(V),2)); Q[u]=sv(V[u],a,b)
            for t in T: d2.polygon(xy(Q[t]),fill=col[nm])
    for m in J['masts']:
        f,e=(np.array([m[k][0],m[k][-1]]) for k in ('foot','end'))
        if np.hypot(*(f-S.at((a+b)/2)))>75: continue
        q=xy(sv([f,e],a,b))
        for D in (d,d2): D.line(q,fill=(255,0,0),width=2); x,y=q[0]; D.ellipse([x-5,y-5,x+5,y+5],outline=(255,0,0),width=3)
    for nm,c in (('lb',(255,0,255)),('lf',(0,255,255))):
        q=[]
        for i in range(i0,i0+len(J['lb'])):
            v=J[nm][i-i0]+(1.6 if nm=='lf' else -1.6); s=S0+(i*4-game(S0)) if 0 else None
            ss=np.interp(i*4,[game(x) for x in np.arange(a-20,b+20,2.)],np.arange(a-20,b+20,2.))
            if a<ss<b: q.append(((ss-a)*ppm,(v-v0)*ppm))
        d.line(q,fill=c,width=1); d2.line(q,fill=c,width=2)
    W=Image.new('RGB',(im.width,im.height*2+6)); W.paste(im,(0,0)); W.paste(im2,(0,im.height+6)); ims.append(W); print(W.size)
for i,w in enumerate(ims): w.save('photos/mast%d.jpg'%i,quality=88)

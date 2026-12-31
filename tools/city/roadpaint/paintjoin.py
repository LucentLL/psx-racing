import os,sys,json,pickle; os.environ['TILES']='C:/Users/mcgee/PSXWork/tiles144f'; sys.path[:0]=['.']; sys.argv=['x']
import numpy as np,lapview as V; from PIL import Image,ImageDraw
D={d['name']:d for d in pickle.load(open('tmp/alb_paint.pkl','rb'))}; d=next(v for k,v in D.items() if '5930' in k); S=json.load(open('tmp/alb_strips.json'))
g=V.tiles(); px=8; s=np.arange(13040,13160,1/px); y=np.arange(29,-15,-1/px); M=np.stack([np.interp(s-2,np.arange(len(d['M'])),d['M'][:,j]) for j in(0,1)],-1); N=np.stack([np.interp(s-2,np.arange(len(d['M'])),d['N'][:,j]) for j in(0,1)],-1)
X=M[None]+N[None]*y[:,None,None]; C=np.asarray(V.game(X,s,g)).astype(np.uint8); im=Image.fromarray(C); raw=im.copy(); dr=ImageDraw.Draw(im)
def sy(q):
    k=np.array([np.argmin(np.hypot(*(d['M']-p).T)) for p in q]); return [((kk+2-13040+(p-d['M'][kk])@d['T'][kk])*px,(29-(p-d['M'][kk])@d['N'][kk])*px) for kk,p in zip(k,q)]
c=d['M'][13096]
for o in S:
    q=np.array(o['pts']); q=q[np.hypot(*(q-c).T)<75]
    if len(q)>1: dr.line(sy(q),fill=(255,0,0) if o['kind']!='stop bar' else (60,120,255),width=2)
W=Image.new('RGB',(im.width,im.height*2+6)); W.paste(raw,(0,0)); W.paste(im,(0,im.height+6)); W.save('v/rt50.jpg',quality=90); print(W.size)
A=C.astype(int); wh=(A.min(-1)>200); col=(s>13060)&(s<13098)
for lo,hi,nm in((12,20,'west'),(-3,4,'east')):
    r=(y>lo)&(y<hi); q=np.argwhere(wh&r[:,None]&col[None]); Y=y[q[:,0]]; SS=s[q[:,1]]
    print(nm,'game line at',[(round(a),round(float(np.median(Y[(SS>=a)&(SS<a+13)])),2)) for a in(13060,13073,13085) if ((SS>=a)&(SS<a+13)).any()])
pv=(np.abs(A-A[100,20]).sum(-1)<12)|wh
for o in S:
    q=np.array(o['pts'])
    if o['kind']=='lane line' and np.hypot(*(q-c).T).min()<30:
        z=np.array(sy(q[np.hypot(*(q-c).T)<60])); o_=np.argsort(z[:,0]); print(o['road'],'mine at',[(a,round(float(29-np.interp((a-13040)*px,z[o_,0],z[o_,1])/px),2)) for a in(13066,13079,13091,13097)])
for a in(13040,13060,13080,13096):
    k=int((a-13040)*px); v=np.flatnonzero(np.diff((A[:,k,1]>A[:,k,0]+20).astype(int))); print(a,'game edges',np.round(y[v],1))
Z=pickle.load(open('tmp/alb_survey.pkl','rb')); kk=next(k for k in Z['cut'] if '5930' in k); yl,yr,_=Z['cut'][kk]; print('survey east half',[(a,round(float(yl[a-2]),1),round(float(yr[a-2]),1)) for a in(13040,13060,13080,13096)])

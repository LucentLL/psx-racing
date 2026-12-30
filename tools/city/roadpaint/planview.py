# planview.py CITY PLAN OUT.jpg M x,z[,label] ... : photo squares of M metres with the lines of the written plan as the game lays them (white = white solid, cyan = broken, orange = dots, yellow, red = bars), 3 in a row; nodes green
import sys; AV=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']
import mos,street as St,numpy as np,collections; from PIL import Image,ImageDraw
c=St.City(AV[0]); l=St.Lanes(AV[1]); R,_=St.rules(l); D=collections.defaultdict(list); m=float(AV[3]); H=int(__import__('os').environ.get('H','620'))
for r in R:
    if r[3]==36: D[r[0],r[1],r[2]].append((r[4],r[5]))
W=[]
for (i,s,n),K in D.items():
    K=np.array(sorted(K)); P=np.array(c.P[i],float)[:,:2]; p=St.at(P,K[:,0]); t=np.array([St.tan(P,q) for q in K[:,0]]); W.append((i,s,n,p+np.c_[-t[:,1],t[:,0]]*K[:,1:2]))
import isl,os; WY=[np.array(P,float)[:,:2] for ty,k,_,P in isl.ways(os.environ['WAYS']) if ty=='L'] if os.environ.get('WAYS') else []   # the lanes the cars drive (a lane dump), green dots
S=[]
for a in AV[4:]:
    q=a.split(','); x,z=float(q[0]),float(q[1]); r=mos.pmos(x,z,m,H); im=r[0] if isinstance(r,tuple) else r; im=im.convert('RGB'); d=ImageDraw.Draw(im); f=lambda p:((p[0]-x)*H/m+H/2,H/2-(p[1]-z)*H/m)
    for i,s,n,X in W:
        if np.abs(X-[x,z]).max(1).min()>m and np.abs(X.mean(0)-[x,z]).max()>400: continue
        k=[f(p) for p in X]; col=[(255,60,255),(0,255,255),(255,140,0),(255,255,0),(255,220,120),(255,0,0),(255,90,0)][s]; d.line(k,fill=col,width=2 if s!=5 else 3); [d.rectangle((a_-2,b_-2,a_+2,b_+2),outline=col) for a_,b_ in (k[0],k[-1])]
    for P in WY:
        q=P[np.abs(P-[x,z]).max(1)<m/2]
        for p in q[::2]: u,v=f(p); d.ellipse((u-1,v-1,u+1,v+1),fill=(80,255,80))
    for e in c.E:
        for p in (c.P[e['i']][0],c.P[e['i']][-1]):
            if abs(p[0]-x)<m/2 and abs(p[1]-z)<m/2: u,v=f(p); d.ellipse((u-3,v-3,u+3,v+3),outline=(0,255,0)); 
        p=np.array(c.P[e['i']],float)[:,:2]; j=np.flatnonzero(np.abs(p-[x,z]).max(1)<m/2-4)
        if len(j): u,v=f(p[j[len(j)//2]]); d.text((u,v),str(e['i']),fill=(120,255,120))
    d.text((4,4),a,fill=(255,255,0)); S.append(im)
w=min(3,len(S)); O=Image.new('RGB',(w*(H+6),((len(S)+w-1)//w)*(H+6))); [O.paste(s,((k%w)*(H+6),(k//w)*(H+6))) for k,s in enumerate(S)]; O.save('C:/Users/mcgee/PSXWork/lanes145/paint/v/'+AV[2],quality=90); print(O.size)

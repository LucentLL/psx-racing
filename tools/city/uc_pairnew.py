# uc/pairnew.py DATA(new street file) OLD_TILES NEWS.json OUT HALF x,z ... : photo above, our map below with the new streets drawn in (gray = pavement, green edge). 3 frames a sheet.
import sys,os,math,json,numpy as np; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']
from photo_to_city import city_to_photo; import seat,ph,streetfile as F; from PIL import Image,ImageDraw,ImageFont
K,D,NJ,O,H=sys.argv[1],sys.argv[2],json.load(open(sys.argv[3])),sys.argv[4],float(sys.argv[5]); k=F.Kit(K); Z=820; fo=ImageFont.truetype('arialbd.ttf',22); col=[]
NAME={'CLARK':'Clark Bv','EXEC':'University Executive Park Dr','HAMP':'Hampton Church Rd'}
def band(e):
    q=np.asarray(k.P[e],float); h,(S_,a_)=k.lrec(k.lane['laneplan'][0][e],k.L(e)); c_=F.cum(q); ss=np.arange(0,c_[-1],1.); X=np.array([F.at(q,t) for t in ss]); d_=np.gradient(X,axis=0); d_/=np.hypot(*d_.T)[:,None]; nn=np.c_[-d_[:,1],d_[:,0]]
    return X,X+nn*np.interp(ss,S_,a_[:,0]/100.)[:,None],X+nn*np.interp(ss,S_,a_[:,1]/100.)[:,None]
for q in sys.argv[6:]:
    x,z=map(float,q.split(',')); im,_=ph.crop(*city_to_photo(x,z),H,Z); im=im.convert('RGB'); T,C,M,U,X,n=seat.scene([D],x,z,H+10); w=(M!=6)&(M!=20)&(M!=21)&(M!=8)|((M==20)&(C[:,0]>150)); y=seat.ground_y(T,M,x,z)
    b=seat.view(T[w],C[w],M[w],U[w],X[w],n,np.array([x,y+600.,z-.01]),np.array([x,y,z]),Z,Z,2*math.degrees(math.atan(H/600.))).convert('RGB'); px=lambda p:((p[0]-x+H)/(2*H)*Z,(H-(p[1]-z))/(2*H)*Z); d=ImageDraw.Draw(b); d1=ImageDraw.Draw(im)
    for nm,v in NJ['streets'].items():
        m,l,r=band(v['piece']); 
        if min(np.hypot(*(m-(x,z)).T))>H*1.4: continue
        j=7; pol=[px(c) for c in l[j:]]+[px(c) for c in r[j:][::-1]]; d.polygon(pol,fill=(118,118,122)); d.line([px(c) for c in l[j:]],fill=(0,255,90),width=3); d.line([px(c) for c in r[j:]],fill=(0,255,90),width=3)
        s=[c for c in m[14:] if abs(c[0]-x)<H-22 and abs(c[1]-z)<H-6]
        if s and nm in NAME: c=px(s[0]); t=NAME[nm]; tw=d.textlength(t,font=fo); X0=min(max(6,c[0]-tw/2),Z-tw-6); [g.text((X0,c[1]+30),t,fill='yellow',font=fo,stroke_width=3,stroke_fill='black') for g in(d,d1)]
    col.append((im,b,(x,z)))
W=Image.new('RGB',(len(col)*(Z+8)-8,2*Z+8+34),'white'); d=ImageDraw.Draw(W); d.text((6,5),'top: photo of 2023      bottom: our map today with the new streets drawn in (gray, green edge)',fill='black',font=fo)
for i,(a,b,p) in enumerate(col): W.paste(a,(i*(Z+8),34)); W.paste(b,(i*(Z+8),34+Z+8))
W.save(O,quality=90); print(W.size)

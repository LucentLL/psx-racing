# pileview.py : strips of a street for people who count lanes: the photo straightened, across 12 px a meter, along only 5 px a meter (a long worn line stands out), ruler above, driving arrow at the left, the survey's curb as a thin dotted magenta line, nothing of ours drawn in
import sys,os,csv,collections; AV=sys.argv; sys.argv=['x']; import streetnum as S,mos,numpy as np; from street import at,tan
from PIL import Image,ImageDraw,ImageFont; from scipy.ndimage import map_coordinates,gaussian_filter
sys.argv=AV; KX,KY=5.,12.; F12=ImageFont.truetype('C:/Windows/Fonts/arial.ttf',14); FB=ImageFont.truetype('C:/Windows/Fonts/arialbd.ttf',16); LM=34; c=S.city(); CB=collections.defaultdict(list)
def curbs(ids):
    I=set(ids)
    for l in open('C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb/outer_curb_v3.tsv',encoding='utf-8'):
        q=l.split('\t')
        if q[0].isdigit() and int(q[0]) in I and q[4] in('take','read','in') and q[3] and float(q[3])<16: CB[int(q[0]),q[1]].append((float(q[2]),float(q[3])))
def photo(i,a,b,Vl,Vr):   # (rows across, columns along, 3), plus share without photo
    P=c.P[i]; L=c.L[i]; n=max(1,int(round((b-a)*KX))); sub=3; st=a+(np.arange(n*sub)+.5)/(KX*sub); q=np.array(at(P,st)); u=np.arange(max(a,.1),b,2.) if b-max(a,.1)>.2 else np.array([(a+b)/2]); T=np.array([tan(P,min(max(z,.8),L-.8)) if L>1.7 else tan(P,L/2) for z in u]); t=np.c_[np.interp(st,u,T[:,0]),np.interp(st,u,T[:,1])]; t/=np.hypot(*t.T)[:,None]; nn=np.c_[-t[:,1],t[:,0]]
    H=int((Vl+Vr)*KY); v=Vl-(np.arange(H)+.5)/KY; O=np.zeros((H,n*sub,3)); step=int(60*KX*sub)
    for z in range(0,n*sub,step):
        p,m=q[z:z+step],nn[z:z+step]; X=p[None,:,0]+v[:,None]*m[None,:,0]; Z=p[None,:,1]+v[:,None]*m[None,:,1]; o=((X.min()+X.max())/2,(Z.min()+Z.max())/2); M=max(np.ptp(X),np.ptp(Z))+4; N=int(min(3600,M*12)); ph=np.array(mos.pmos(o[0],o[1],M,N)[0]).astype('f4')
        for j in range(3): O[:,z:z+step,j]=map_coordinates(ph[...,j],[((o[1]+M/2)-Z)*N/M,(X-(o[0]-M/2))*N/M],order=1)
    miss=float((np.abs(O[int((Vl-5)*KY):int((Vl+5)*KY)]-[60,0,0]).sum(-1)<6).mean()); return O.reshape(H,n,sub,3).mean(2),miss
def look(A):   # brightness evened out over 6 m, so that deep shade and bright concrete both show their paint; color kept
    Lm=A.mean(-1); sg=(3*KY,6*KX); mu=gaussian_filter(Lm,sg); sd=np.sqrt(gaussian_filter((Lm-mu)**2,sg)); t=np.clip(105+(Lm-mu)*np.clip(26/(sd+3),.7,3.2),0,255); return np.clip(A*(t/np.maximum(Lm,12))[...,None]*.85+t[...,None]*.15,0,255)
def room(i,a,b):   # how far the picture reaches to the left and right of the map line
    o=[]
    for sd in 'LR': w=[v for s,v in CB.get((i,sd),()) if a-9<=s<=b+9]; o.append(min(14.,max(7.,max(w)+2.5)) if w else 11. if c.E[i]['oneway'] else 13.)
    return o
def row(i,a,b,label):
    Vl,Vr=room(i,a,b); A,miss=photo(i,a,b,Vl,Vr); H,n=A.shape[:2]; I=Image.new('RGB',(LM+n,H+26),(255,255,255)); I.paste(Image.fromarray(look(A).astype('u1')),(LM,26)); d=ImageDraw.Draw(I); d.rectangle((LM,0,LM+n-1,25),fill=(0,0,0)); y0=26+Vl*KY
    for sd,g in(('L',1),('R',-1)):
        w=[z for z in CB.get((i,sd),()) if a<=z[0]<=b]
        for (s0,v0),(s1,v1) in zip(w,w[1:]):
            if s1-s0<9 and min(y0-g*v0*KY,y0-g*v1*KY)>27: d.line((LM+(s0-a)*KX,y0-g*v0*KY,LM+(s0-a+(s1-s0)*.45)*KX,y0-g*(v0+(v1-v0)*.45)*KY),fill=(255,0,220),width=1)
    tw=0
    if n>=70: d.text((LM+3,3),label,fill=(255,255,255),font=FB); tw=d.textlength(label,font=FB)+10
    else: d.text((1,3),label,fill=(0,0,0) if n<70 else (255,255,255),font=F12)
    for z in range(int(np.ceil(a/5)*5),int(b)+1,5):
        h=LM+(z-a)*KX; d.line((h,21 if z%10 else 17,h,25),fill=(255,255,0))
        if z%(20 if n>420 else 10)==0 and h-LM>tw+8 and h<LM+n-12: d.text((h-10,2),'%d'%z,fill=(255,255,0),font=F12)
    h=y0; d.line((4,h,20,h),fill=(200,120,0),width=4); d.polygon([(18,h-6),(30,h),(18,h+6)],fill=(200,120,0))
    for z in range(-int(Vr)+1,int(Vl)): 
        if z%2==0: d.line((LM-5,h-z*KY,LM-1,h-z*KY),fill=(0,0,0))
    return I,miss
def page(rows,out,W=1500):   # rows: lists of images, one list per line
    H=sum(max(im.height for im in r)+8 for r in rows); P=Image.new('RGB',(W,H),(255,255,255)); y=0
    for r in rows:
        x=0
        for im in r: P.paste(im,(x,y)); x+=im.width+10
        y+=max(im.height for im in r)+8
    P.save(out,quality=88); return P.size
if __name__=='__main__' and len(sys.argv)>2:   # OUT piece:from:to ...
    J=[(int(z.split(':')[0]),*map(float,z.split(':')[1:])) for z in sys.argv[2:]]; curbs([j[0] for j in J]); R=[]; x=9999
    for i,a,b in J:
        im,m=row(i,a,min(b,c.L[i]),'%d'%i)
        if x+im.width>1500: R.append([]); x=0
        R[-1].append(im); x+=im.width+10
    print(page(R,sys.argv[1]))

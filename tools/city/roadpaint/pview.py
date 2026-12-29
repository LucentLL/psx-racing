# pview.py CITY OUT.jpg K HALF PIECE[:s0:s1] .. : photo strips along street pieces (a -> b to the right), traced car lanes green (with the piece) / orange (against), parking marks magenta, 10 m ticks
import sys,os,json; CT,OUT,K,HF,*I=sys.argv[1:]; K=float(K); HF=float(HF); sys.path.insert(0,'.'); D=os.environ['PAINT_ZONES']; sys.argv=['x']
from street import *; import mos,paintzones as Z; from PIL import Image,ImageDraw
c=City(CT); MK=json.load(open('marks.json')) if os.path.exists('marks.json') else []; TR=[]
for q in open(D+'/tracks.txt'):
    if q[0]=='#' or ':' not in q: continue
    h,w=q.split(':',1); O,d,nn=Z.frame(h.split()[0]); w=np.array([list(map(float,x.split(','))) for x in w.split('#')[0].split()]); TR.append((h.strip(),O+w[:,:1]*d+w[:,1:]*nn))
rows=[]
for a in I:
    v=a.split(':'); i=int(v[0]); Q=c.P[i]; L=cum(Q)[-1]; s0=float(v[1]) if len(v)>1 else 0; s1=float(v[2]) if len(v)>2 else L; w=int((s1-s0)*K); h=int(2*HF*K); im=Image.new('RGB',(w,h))
    for b in np.arange(s0,s1,40.):   # by 40 m windows
        e=min(b+40,s1); m=at(Q,[(b+e)/2])[0]; M=(e-b)+2*HF+12; H=int(M*14); S=mos.pmos(float(m[0]),float(m[1]),M,H); S=S[0] if isinstance(S,tuple) else S; A=np.asarray(S)
        sx=np.arange(b,e,1/K); ly=np.arange(HF,-HF,-1/K)[:h]; P=at(Q,np.clip(sx,0,L)); T=np.array([tan(Q,float(x)) for x in sx])
        X_=P[None,:,0]-T[None,:,1]*ly[:,None]; Z_=P[None,:,1]+T[None,:,0]*ly[:,None]; u=((X_-(m[0]-M/2))*H/M).astype(int).clip(0,H-1); y=(((m[1]+M/2)-Z_)*H/M).astype(int).clip(0,H-1); im.paste(Image.fromarray(A[y,u]),(int((b-s0)*K),0))
    d=ImageDraw.Draw(im); pt=lambda p:((near(Q,p)-s0)*K,(HF-off(Q,p))*K)
    for n,P in TR:
        P=np.array([q for q in at(P,np.arange(0,cum(P)[-1],3.)) if abs(off(Q,q))<HF and .2<near(Q,q)<L-.2])
        if len(P)>1:
            z=[pt(p) for p in P]; f=z[-1][0]>z[0][0]; d.line(z,fill=(60,255,60) if f else (255,160,40),width=2); d.text((z[0][0]+3,z[0][1]-12),n,fill=(255,255,255))
    for z,p,ln,arm,X in MK:
        X=np.array(X)
        if np.hypot(*(at(Q,[near(Q,X)])[0]-X))<HF and .2<near(Q,X)<L-.2: x,y=pt(X); d.ellipse([x-5,y-5,x+5,y+5],outline=(255,0,255),width=2)
    if os.environ.get('CP'):
        import struct; b=open(os.environ['CP'],'rb').read(); p=12
        def poly(V,col):
            z=[pt(v) for v in V]
            if min(np.hypot(*(np.array(v)-at(Q,[near(Q,np.array(v))])[0])) for v in V)<HF+2: d.line(z+[z[0]],fill=col,width=2)
        for _ in range(struct.unpack_from('<i',b,8)[0]): n0,n=struct.unpack_from('<ii',b,p); p+=8; poly(np.frombuffer(b,'<f4',2*n,p).reshape(-1,2).astype(float),(0,230,255)); p+=8*n
        m,=struct.unpack_from('<i',b,p); p+=4
        for _ in range(m):
            q0,q1,yw=struct.unpack_from('<fff',b,p); p+=13; f=np.array([np.sin(np.radians(yw)),np.cos(np.radians(yw))]); r=np.array([f[1],-f[0]]); C=np.array([q0,q1]); poly([C+f*2.35-r*.9,C+f*2.35+r*.9,C-f*2.35+r*.9,C-f*2.35-r*.9,C+f*2.0,C+f*2.35+r*.9],(255,60,60))
    for x in range(int(s0//10*10),int(s1)+1,10): d.line([((x-s0)*K,0),((x-s0)*K,8)],fill=(255,255,0)); d.text(((x-s0)*K+2,8),str(x),fill=(255,255,0))
    d.text((4,h-14),'%d %s'%(i,c.E[i]['name']),fill=(255,255,0)); rows.append(im)
W=Image.new('RGB',(max(r.width for r in rows),sum(r.height+6 for r in rows))); y=0
for r in rows: W.paste(r,(0,y)); y+=r.height+6
W.save(OUT,quality=90); print(OUT,W.size)

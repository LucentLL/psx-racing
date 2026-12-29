# mapview.py <stage> <out.jpg> <lap metre | x,z> <w> <h> <ppm> [grid=20] : the photo north up round a place, moved onto the map, with grid, the lap's line (red, metres every 20) and the game's side roads (cyan)
import sys; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..')); from stages import *; import strip as ST
from sheets import SHIFT
pre=sys.argv[1]; st=Stage(pre); SH=SHIFT.get(pre,(-.5,1.5)); c=sys.argv[3]; c=np.array(list(map(float,c.split(',')))) if ',' in c else st.at(np.array([float(c)]))[0]; w,h,P=map(float,sys.argv[4:7]); G=int(sys.argv[7]) if len(sys.argv)>7 else 20
x0=c[0]-w/2; z1=c[1]+h/2; X,Z=np.meshgrid(np.arange(x0,x0+w,1/P),np.arange(z1,z1-h,-1/P)); im=Image.fromarray(ST.sample(st,X+SH[0],Z+SH[1],12)); d=ImageDraw.Draw(im,'RGBA'); f=ImageFont.truetype('arial.ttf',14)
p=lambda q:((q[0]-x0)*P,(z1-q[1])*P)
for a in range(math.ceil(x0/G)*G,int(x0+w)+1,G): d.line([p((a,z1)),p((a,z1-h))],fill=(255,255,0,60)); d.text((p((a,z1))[0]+2,1),str(a),fill=(255,255,0),font=f)
for a in range(math.ceil((z1-h)/G)*G,int(z1)+1,G): d.line([p((x0,a)),p((x0+w,a))],fill=(255,255,0,60)); d.text((1,p((x0,a))[1]+1),str(a),fill=(255,255,0),font=f)
s=np.arange(0,float(st.s[-1]),2.); L=st.at(s); m=(np.abs(L-c)<np.array([w,h])/2+5).all(1)
for i in np.flatnonzero(m)[:-1]:
    if i+1<len(L): d.line([p(L[i]),p(L[i+1])],fill=(255,0,0,150),width=1)
    if int(s[i])%20==0: q=p(L[i]); d.ellipse([q[0]-3,q[1]-3,q[0]+3,q[1]+3],fill=(255,0,0,255)); d.text((q[0]+5,q[1]-7),'%d'%s[i],fill=(255,120,120),font=f)
for r in json.load(open(R+f'Assets/PSXRacing/Art/{ART[pre]}/{pre}_side.json'))['roads']:
    q=np.array(r['xz'],float).reshape(-1,2)
    if (np.abs(q-c)<np.array([w,h])/2).all(1).any(): d.line([p(a) for a in q],fill=(0,255,255,170),width=2)
im.save(sys.argv[2],quality=88); print(im.size,'photos',sum(1 for _ in open(W+'photos/COUNT.txt')))

# uc/curbsee.py CURB.tsv OUT.jpg HALF N SEED [x,z ..] : the curb file on the photo at N places by lot that have a photo (green curb, cyan median, yellow bay, orange driveway/opening, magenta corner, blue = street line, white tick = crossing box)
import sys,csv,random,os,numpy as np; os.environ['SIG']='1'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r"D:\Claude Code\scratch_1224\ground\x144",'C:/Users/mcgee/PSXWork/ground']
from photo_to_city import city_to_photo; import ph,collections; from PIL import Image,ImageDraw
f,out,H,n,seed=sys.argv[1:6]; H=float(H); G=collections.defaultdict(list); F=lambda v:float(v) if v else np.nan
for r in csv.DictReader(open(f,encoding='utf-8'),delimiter='\t'): G[int(r['piece'])].append(r)
C={'curb':(0,255,0),'median':(0,255,255),'bay':(255,255,0),'driveway':(255,140,0),'opening':(255,60,0),'corner':(255,0,255)}; Q=[]
for i,l in G.items():
    P=np.array([[float(r['x']),float(r['z'])] for r in l]); U=np.gradient(P,axis=0) if len(P)>1 else np.zeros_like(P); U/=np.hypot(*U.T)[:,None]+1e-9; NL=np.column_stack([-U[:,1],U[:,0]])
    for z,r in enumerate(l): Q.append((P[z],NL[z],F(r['left_m']),r['left_kind'],F(r['right_m']),r['right_kind'],r['crossing'],i,r['s_m'],r['left_bay_depth_m'],r['right_bay_depth_m']))
A=np.array([q[0] for q in Q]); random.seed(int(seed)); pl=[tuple(map(float,a.split(','))) for a in sys.argv[6:]]; Z=900; S=[]
tr=0
while len(S)<(len(pl) or int(n)) and tr<400:
    p=pl[len(S)] if pl else tuple(A[random.randrange(len(A))]); tr+=1; im,_=ph.crop(*city_to_photo(*p),H,Z); im=im.convert('RGB')
    if not pl and (np.asarray(im).max(2)<8).mean()>.15: continue
    d=ImageDraw.Draw(im); T=lambda q:((q[0]-p[0]+H)*Z/2/H,(p[1]+H-q[1])*Z/2/H)
    for c,NL,l,lk,r,rk,x,i,s,_,_ in Q:
        if abs(c[0]-p[0])>H or abs(c[1]-p[1])>H: continue
        u,v=T(c); d.ellipse((u-1,v-1,u+1,v+1),fill=(60,90,255))
        for w,k,sg in((l,lk,1),(r,rk,-1)):
            if w==w: u,v=T(c+NL*sg*w); d.ellipse((u-2,v-2,u+2,v+2),fill=C.get(k,(255,255,255)))
        if x=='1': u,v=T(c); d.point((u,v),fill=(255,255,255)); d.line((u-3,v,u+3,v),fill=(255,255,255))
    d.text((6,6),'%d  (%.0f,%.0f)'%(len(S)+1,*p),fill=(255,255,0)); S.append((p,im))
w=4 if len(S)>4 else len(S); h=-(-len(S)//w); K=600; o=Image.new('RGB',(w*(K+8),h*(K+8))); [o.paste(im.resize((K,K)),((j%w)*(K+8),(j//w)*(K+8))) for j,(_,im) in enumerate(S)]; o.save(out,quality=90); print([tuple(round(v) for v in p) for p,_ in S],tr,'tries',o.size)

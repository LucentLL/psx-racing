# uc/treecheck.py LIST.tsv TILES [OUT.tsv] : what each tree of the list stands on in finished tiles (highest surface); on a walk, a slab or asphalt it moves straight away from the road (or, in a median, sideways) up to 3.5 m until a trunk has 0.7 m of grass round it; what finds none is left out and named
import sys,os,numpy as np,shapely; os.environ['OWEND']='4300'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat,ow
R=[[float(v) for v in l.split('\t')[:4]] for l in open(sys.argv[1]) if l.strip() and l[0]!='#']; TL=sys.argv[2]; P=ow.xy([r[:2] for r in R]); T=[];K=[]; ts=set()
for x,z in P: ts|={(int(x//256)+a,int(z//256)+b) for a in(-2,-1,0,1,2) for b in(-1,0,1)}
for tx,tz in sorted(ts):
    f=os.path.join(TL,'t%d_%d.bin'%(tx,tz))
    if not os.path.exists(f): continue
    M,sl=seat.tile(f)
    for mi in(0,1,3,5,6,10):
        if M[mi] is None: continue
        t,s=M[mi][:2]; T.append(t); K+=['grass' if mi==0 and sl[0][q]==0 else 'building' if mi==6 else 'hard' for q in s]
T=np.concatenate(T); K=np.array(K); a=np.abs((T[:,1,0]-T[:,0,0])*(T[:,2,2]-T[:,0,2])-(T[:,2,0]-T[:,0,0])*(T[:,1,2]-T[:,0,2])); T,K=T[a>1e-5],K[a>1e-5]; tr=shapely.STRtree(shapely.box(T[:,:,0].min(1),T[:,:,2].min(1),T[:,:,0].max(1),T[:,:,2].max(1)))
def top(x,z):
    b=(-1e9,'nothing')
    for i in tr.query(shapely.Point(x,z)):
        p,q,r=T[i]; d=(q[0]-p[0])*(r[2]-p[2])-(r[0]-p[0])*(q[2]-p[2]); u=((x-p[0])*(r[2]-p[2])-(r[0]-p[0])*(z-p[2]))/d; w=((q[0]-p[0])*(z-p[2])-(x-p[0])*(q[2]-p[2]))/d
        if u>=0 and w>=0 and u+w<=1:
            if K[i]=='building': return 'building'
            h=p[1]+u*(q[1]-p[1])+w*(r[1]-p[1]); b=max(b,(h,K[i]))
    return b[1]
def ok(s,y,m=.7):
    for ds,dy in((0,0),(m,0),(-m,0),(0,m),(0,-m)):
        x,z=ow.xy([(s+ds,y+dy)])[0]
        if top(x,z)!='grass': return False
    return True
O=[]; mv=0; out=[]
for s,y,c,k in R:
    if ok(s,y): O.append((s,y,c,k)); continue
    way=1 if y>12 else -1 if y<0 else 0; got=None
    for d in np.arange(.4,3.6,.4):
        for e in((way*d,) if way else (d,-d)):
            if ok(s,y+e): got=y+e; break
        if got is not None: break
    if got is None and way: 
        for d in np.arange(.4,2.1,.4):
            if ok(s,y-way*d): got=y-way*d; break
    if got is None: out.append((s,y,top(*ow.xy([(s,y)])[0])))
    else: mv+=1; O.append((s,round(got,1),c,k))
print(len(R),'trees,',mv,'moved,',len(out),'left out:',out)
if len(sys.argv)>3: open(sys.argv[3],'w').write('# s	y	crown_m	kind(0 leaf 1 evergreen) : after uc/treecheck.py\n'+''.join('%.1f\t%.1f\t%.1f\t%d\n'%tuple(o) for o in O))

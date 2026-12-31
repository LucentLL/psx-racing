# uc/mouthgap.py TILES DRIVES.json : behind each dropped curb: what lies on the way from the curb into the lot (top surface each 0.2 m on three lines, to 9 m behind the curb); grass, bare holes or a step over 3 cm on the way = fault
import sys,os,json,numpy as np,shapely; os.environ['OWEND']='4300'; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground',r'D:\Claude Code\scratch_1224\ground\x144']; import seat,ow
TL,DF=sys.argv[1:3]; DV=json.load(open(DF)); C={}
def tile(tx,tz):
    if (tx,tz) in C: return C[tx,tz]
    f=os.path.join(TL,'t%d_%d.bin'%(tx,tz)); T=[];K=[]
    if os.path.exists(f):
        M,sl=seat.tile(f)
        for mi in(0,1,3,5):
            if M[mi] is None: continue
            t,s=M[mi][:2]; T.append(t); K+=[('g' if sl[0][q]==0 else 'c' if sl[0][q] in(3,96) else 'a' if 12<=sl[0][q]<=95 else 'o') if mi==0 else 'a' if mi==1 else 'c' for q in s]
    if not T: C[tx,tz]=None; return None
    T=np.concatenate(T); K=np.array(K); a=np.abs((T[:,1,0]-T[:,0,0])*(T[:,2,2]-T[:,0,2])-(T[:,2,0]-T[:,0,0])*(T[:,1,2]-T[:,0,2])); T,K=T[a>1e-5],K[a>1e-5]
    C[tx,tz]=(T,K,shapely.STRtree(shapely.box(T[:,:,0].min(1),T[:,:,2].min(1),T[:,:,0].max(1),T[:,:,2].max(1)))); return C[tx,tz]
def top(x,z):
    b=None; tx0,tz0=int(x//256),int(z//256)
    for tx in(tx0-1,tx0,tx0+1):
        for tz in(tz0-1,tz0,tz0+1):
            q=tile(tx,tz)
            if not q: continue
            T,K,tr=q
            for i in tr.query(shapely.Point(x,z)):
                p,q_,r=T[i]; d=(q_[0]-p[0])*(r[2]-p[2])-(r[0]-p[0])*(q_[2]-p[2]); u=((x-p[0])*(r[2]-p[2])-(r[0]-p[0])*(z-p[2]))/d; w=((q_[0]-p[0])*(z-p[2])-(x-p[0])*(q_[2]-p[2]))/d
                if u>=-1e-6 and w>=-1e-6 and u+w<=1.000001:
                    h=p[1]+u*(q_[1]-p[1])+w*(r[1]-p[1])
                    if b is None or h>b[0]: b=(h,K[i])
    return b
bad=0
for d in DV:
    c=np.array(d['foot'],float); bk=np.array(d['back'],float).mean(0); n=bk-c; n/=np.hypot(*n); t=np.array([-n[1],n[0]]); st=ow.sy(c[None])[0]; dep=float(np.hypot(*(np.array(d['back'],float).mean(0)-c))); res=[]
    for off in(-.5,0,.5):
        s=''; ys=[]
        for q in np.arange(-.6,dep+6,.2): p=c+t*off*d['half']+n*q; b=top(*p); s+=b[1] if b else '.'; ys.append(b[0] if b else np.nan)
        res.append((s,np.nanmax(np.abs(np.diff(ys)))))
    g=max(max((len(x) for x in __import__('re').findall(r'(?<=[ac])[g.o]+(?=a)',s)),default=0) for s,_ in res)*.2; end=sum(s[-10:].count('a')==0 for s,_ in res); step=max(x for _,x in res)
    fl=(['grass on the way %.1f m'%g] if g>=.2 else [])+(['no lot behind'] if end==3 else [])+(['step %.2f m'%step] if step>.12 else [])
    if fl: bad+=1; print(d['name'],'s %.0f y %.1f'%(st[0],st[1]),'half %.1f'%d['half'],'apron %.1f'%dep,'; '.join(fl),res[1][0])
print(len(DV),'driveways,',bad,'with a fault')

# straightened views along a route: strip(st, s0,s1,v0,v1,ppm): station runs UP, v (metres right of the route) to the right
from lib import *
def TL(ppm): return 250. if ppm==12 else 675.
_t={}
def tile(st,i,j,ppm=12):
    k=(st.pre,i,j,ppm)
    if k not in _t:
        os.makedirs(W+'photos/'+st.pre,exist_ok=True); f=W+f'photos/{st.pre}/t{ppm}_{i}_{j}.jpg'; L=TL(ppm); b=(i*L,j*L,(i+1)*L,(j+1)*L); fetch(st,*b,ppm,f); _t[k]=np.asarray(Image.open(f).convert('RGB'))
    return _t[k]
def sample(st,X,Z,ppm=12):
    L=TL(ppm); I=np.floor(X/L).astype(int); J=np.floor(Z/L).astype(int); out=np.zeros(X.shape+(3,),np.uint8)
    for i,j in sorted(set(zip(I.ravel(),J.ravel()))):
        m=(I==i)&(J==j); a=tile(st,i,j,ppm); px=((X[m]-i*L)*ppm).clip(0,a.shape[1]-1).astype(int); py=(((j+1)*L-Z[m])*ppm).clip(0,a.shape[0]-1).astype(int); out[m]=a[py,px]
    return out
def frame(st,ss,smooth=3.):
    P=st.at(ss); a=st.at(ss-smooth); b=st.at(ss+smooth); t=b-a; t/=np.linalg.norm(t,axis=1,keepdims=True); return P,np.stack([t[:,1],-t[:,0]],1)
def strip(st,s0,s1,v0,v1,ppm,src=12,shift=(0,0)):
    ss=np.arange(s1,s0,-1/ppm); vv=np.arange(v0,v1,1/ppm); P,r=frame(st,ss)
    X=P[:,None,0]+r[:,None,0]*vv[None]+shift[0]; Z=P[:,None,1]+r[:,None,1]*vv[None]+shift[1]
    return Image.fromarray(sample(st,X,Z,src))
if __name__=='__main__':
    import sys
    st=Stage(sys.argv[1]); s0,s1,v0,v1,ppm=[float(x) for x in sys.argv[2:7]]; n=int(sys.argv[7]) if len(sys.argv)>8 else 1; src=int(sys.argv[9]) if len(sys.argv)>9 else 12
    ims=[]; d=(s1-s0)/n
    for k in range(n): im=strip(st,s0+k*d,s0+(k+1)*d,v0,v1,ppm,src); ims.append(grid(im,s0+k*d,s0+(k+1)*d,v0,v1,ppm,du=5 if ppm>4 else 10,dv=2 if ppm>4 else 5))
    W0=sum(i.width+8 for i in ims); o=Image.new('RGB',(W0,max(i.height for i in ims)),(255,0,255)); x=0
    for i in ims: o.paste(i,(x,0)); x+=i.width+8
    o.save(sys.argv[8],quality=90); print(o.size)

# the climb's own frame: the yellow line as the smoothest curve through the traced points (third differences held down), station t along it (t = lap station at the start), v metres right of it
import sys; sys.path.insert(0,__import__('os').path.join(__import__('os').path.dirname(__file__),'..'))
from stages import *; import strip as ST
from scipy.ndimage import gaussian_filter1d,median_filter
from scipy.sparse import diags,identity,csc_matrix
from scipy.sparse.linalg import spsolve
from scipy.spatial import cKDTree
st=Stage('gap'); SHF=(-.69,1.30); A0,A1=3264.,5480.
z=np.load(W+'gap_lines.npz'); s=z['s']
def world(q,v): P,r=ST.frame(st,np.atleast_1d(np.asarray(q,float))); return P+r*np.broadcast_to(np.atleast_1d(v),(len(P),))[:,None]
FIX=[]     # (lap station from, to, v): corrections read off the photo
def fitcurve(Q,H=2.,lam=1500.,it=4):
    n=len(Q); w=np.ones(n); D=diags([-1,3,-3,1],[0,1,2,3],shape=(n-3,n)); R=D.T@D*lam
    for _ in range(it): X=np.stack([spsolve(csc_matrix(diags(w)+R),w*Q[:,k]) for k in (0,1)],1); r=np.hypot(*(X-Q).T); w=1/(1+(r/.8)**2)
    return X,r
def resample(P,h): d=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(P,axis=0).T))]); u=np.arange(0,d[-1]+1e-9,h); return np.stack([np.interp(u,d,P[:,k]) for k in (0,1)],1)
m=(s>=A0-10)&(s<=A1+10); Y0=resample(world(s[m],median_filter(z['yellow'],7)[m]),2.); YL,res=fitcurve(Y0)
from scipy.interpolate import CubicSpline as _CS
_d=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(YL,axis=0).T))]); _c=_CS(_d,YL); _u=np.arange(0,_d[-1],.5); YL=_c(_u); _t=_c(_u,1); _a=_c(_u,2); K=(_t[:,0]*_a[:,1]-_t[:,1]*_a[:,0])/np.hypot(*_t.T)**3
YN=np.stack([_t[:,1],-_t[:,0]],1); YN/=np.linalg.norm(YN,axis=1,keepdims=True); YT=A0-10+np.arange(len(YL))*.5
def Yf(t,v): t=np.asarray(t,float); return np.stack([np.interp(t,YT,YL[:,k])+np.interp(t,YT,YN[:,k])*v for k in (0,1)],-1)
_YK=cKDTree(YL)
def toY(P): P=np.asarray(P,float); d,i=_YK.query(P); q=P-YL[i]; return YT[i]+(q*np.stack([-YN[i][:,1],YN[i][:,0]],1)).sum(1),(q*YN[i]).sum(1)
def ystrip(t0,t1,v0,v1,ppm,src=12):
    tt=np.arange(t1,t0,-1/ppm); vv=np.arange(v0,v1,1/ppm); C=Yf(tt,0.); N=np.stack([np.interp(tt,YT,YN[:,k]) for k in (0,1)],1)
    X=C[:,None,0]+N[:,None,0]*vv[None]+SHF[0]; Z=C[:,None,1]+N[:,None,1]*vv[None]+SHF[1]; return Image.fromarray(ST.sample(st,X,Z,src))
_lp=np.arange(3230.,5530.,.5); _LP,_LR=ST.frame(st,_lp); _tl,_vl=toY(_LP)      # the race line in this frame: station, metres right of the yellow
def lap_t(sl): return np.interp(sl,_lp,_tl)
def sheet(t0,t1,n,v0,v1,ppm,out,draw=None,src=12):
    ims=[]; L=(t1-t0)/n
    for k in range(n):
        a,b=t0+k*L,t0+(k+1)*L; im=ystrip(a,b,v0,v1,ppm,src); im=grid(im,a,b,v0,v1,ppm,du=5,dv=2); d=ImageDraw.Draw(im)
        if draw: draw(d,a,b,v0,ppm)
        q=(_tl>a-1)&(_tl<b+1); d.line([((v-v0)*ppm,(b-t)*ppm) for t,v in zip(_tl[q],_vl[q])],fill=(0,140,255),width=1); ims.append(im)
    o=Image.new('RGB',(sum(i.width+6 for i in ims),max(i.height for i in ims)),(255,0,255)); x=0
    for i in ims: o.paste(i,(x,0)); x+=i.width+6
    o.save(out,quality=88); return o.size
if __name__=='__main__':
    print('fit: points off the curve 50 %% %.2f 95 %% %.2f most %.2f at %.0f'%(*np.percentile(res,[50,95,100]),A0-10+2*res.argmax())); i=np.abs(K[40:-40]).argmax()+40; print('length %.0f, least radius %.0f m at %.0f'%(YT[-1]-YT[0],1/abs(K[i]),YT[i]))
    for a,b in [(q,q+80) for q in range(3260,5480,80)]: k=(YT>=a)&(YT<b); print(a,'least radius %.0f'%(1/np.abs(K[k]).max()),end=' | ')
    print()
    for k in range(9): print(sheet(3270+k*245,3270+(k+1)*245,4,-20,18,14,W+f'climb/y{k}.jpg'))

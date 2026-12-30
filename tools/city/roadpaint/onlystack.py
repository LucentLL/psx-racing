# onlystack.py OUT.png : the photographed ONLY words laid over each other (position, turn, both reading directions), averaged; prints the sizes that explain the average best
import sys; OUTN=sys.argv[1]; AV=sys.argv; sys.argv=['onlysheet']; exec(open('onlysheet.py').read().split("if __name__=='__main__'")[0]); AV0=["",OUTN]
from scipy.ndimage import gaussian_filter,rotate,zoom; from scipy.signal import fftconvolve; from scipy.optimize import minimize
K=24; L=sorted(((best(i,s),i,s) for (i,s) in Q),reverse=True); C=[]
for r,i,s in L:
    if r<6: continue
    o=at(c.P[i],np.array([float(s)]))[0]; t=tan(c.P[i],min(max(float(s),1),c.L[i]-1)); W,H=18.,10.; ph=np.array(mos.pmos(o[0],o[1],26,26*K)[0]).astype('f4').mean(-1); y,x=np.mgrid[0:int(H*K),0:int(W*K)]; a=(x+.5)/K-W/2; b=H/2-(y+.5)/K
    X=a*t[1]+b*t[0]; Z=-a*t[0]+b*t[1]; C.append((i,s,map_coordinates(ph,[(13-Z)*K,(X+13)*K],order=1)))
def oval(X,Y,cx,w,h,st,sq):   # an O: a tall rounded box, stroke st at the sides
    p=lambda hw,hh:(np.abs((X-cx)/hw)**sq+np.abs((Y-h/2)/hh)**sq)<1
    return p(w/2,h/2)&~p(w/2-st,h/2-st*1.25)
def word(p,S=60,W=3.4,H=3.4):   # height, letter widths O N L Y, stroke, gap -> picture at S px a meter, middle in the middle
    h,wo,wn,wl,wy,st,g=p; n=int(W*S); y,x=np.mgrid[0:int(H*S),0:n]; T=wo+wn+wl+wy+3*g; X=(x+.5)/S-W/2+T/2; Y=H/2-(y+.5)/S+h/2; M=oval(X,Y,wo/2,wo,h,st,2.6); u=wo+g; iny=(Y>0)&(Y<h)
    M|=iny&(((X>u)&(X<u+st))|((X>u+wn-st)&(X<u+wn))|((np.abs(X-(u+st*.55+(wn-st*1.1)*(1-Y/h)))<st*.55)&(X>u)&(X<u+wn))); u+=wn+g; M|=iny&(X>u)&(X<u+wl)&((X<u+st)|(Y<st*1.1)); u+=wl+g; ym=.42*h
    M|=iny&(((np.abs(X-u-wy/2)<st/2)&(Y<ym+.05))|((Y>=ym)&(np.abs(np.abs(X-u-wy/2)-(Y-ym)/(h-ym)*(wy-st)/2)<st*.52))); return M.astype('f4')
def small(M,bl): z=zoom(gaussian_filter(M,bl*60),K/60.,order=1); return z
TP=small(word((2.44,.45,.45,.42,.48,.11,.11)),.09); TP=TP-TP.mean()
def norm(I): J=I-gaussian_filter(I,K*1.2); return np.clip(J/ (np.percentile(J,99.5)+1e-3),-1,1.2)
def lay(TP,first):
    O=[]
    for i,s,I in C:
        J0=norm(I); bestv=None
        for fl in(0,1):
            J1=J0[::-1,::-1] if fl else J0
            for an in((-6,-3,0,3,6) if first else (-6,-4.5,-3,-1.5,0,1.5,3,4.5,6)):
                J=rotate(J1,an,reshape=False,order=1); e=fftconvolve(J**2,np.ones(TP.shape),mode='valid'); v=fftconvolve(J,TP[::-1,::-1],mode='valid')/np.sqrt(np.maximum(e,1e-3)*(TP**2).sum()); k=np.unravel_index(np.argmax(v),v.shape)
                if bestv is None or v[k]>bestv[0]: bestv=(v[k],J[k[0]:k[0]+TP.shape[0],k[1]:k[1]+TP.shape[1]],fl,an)
        O.append((bestv[0],i,s,bestv[2],bestv[3],bestv[1]))
    O.sort(key=lambda t:-t[0]); return O
for it in range(3):
    O=lay(TP,it==0); G=[o for o in O if o[0]>.55][:26]; A=np.mean([o[5] for o in G],0); TP=A-A.mean()
print(len(C),'words,',len(G),'used, likeness',[round(float(o[0]),2) for o in O][::4]); sh=A.shape
def fit(q):
    if min(q[:7])<.04: return 9
    M=small(word(q[:7]),q[7])[:sh[0],:sh[1]]; M=M-M.mean(); B=A-A.mean(); return 1-(M*B).sum()/np.sqrt((M**2).sum()*(B**2).sum())
best_=None
for g0 in(.08,.12,.16):
    r=minimize(fit,[2.44,.42,.42,.38,.46,.11,g0,.09],method='Nelder-Mead',options=dict(maxiter=420,initial_simplex=None)); 
    if best_ is None or r.fun<best_.fun: best_=r
p=best_.x; print('likeness %.3f'%(1-best_.fun),dict(zip(('height','O','N','L','Y','stroke','gap','blur'),[round(float(z),3) for z in p])),'whole word %.2f m wide'%(sum(p[1:5])+3*p[6])); np.save('tmp/only_avg.npy',A); np.save('tmp/only_fit.npy',p)
g=lambda M:Image.fromarray(np.clip((M-M.min())/(M.max()-M.min())*255,0,255).astype('u1')).resize((M.shape[1]*5,M.shape[0]*5),Image.BICUBIC); F=[g(A),g(small(word(p[:7]),p[7])),g(small(word(p[:7]),.004))]+[g(o[5]) for o in G[:3]]; w,h=F[0].size; OO=Image.new('L',(w*3+20,h*2+10)); [OO.paste(z,((w+10)*(n%3),(h+10)*(n//3))) for n,z in enumerate(F)]; OO.save(AV0[1]); print(OO.size)

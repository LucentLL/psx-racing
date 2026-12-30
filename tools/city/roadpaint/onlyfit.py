# onlyfit.py OUT.png : sizes of the averaged word (tmp/only_avg.npy) with the lying strokes free: height, widths O N L Y, upright stroke, lying stroke, gap, where the arms of the Y meet, slant stroke, blur, shift
import sys,numpy as np; from PIL import Image; from scipy.ndimage import gaussian_filter,zoom,shift; from scipy.optimize import minimize
A=np.load('tmp/only_avg.npy'); K=24; S=60; n=int(3.4*S); y,x=np.mgrid[0:n,0:n]; H=np.hanning(A.shape[0])[:,None]**.25*np.hanning(A.shape[1])[None]**.25
def word(p):
    h,wo,wn,wl,wy,st,ly,g,ym,sl=p; T=wo+wn+wl+wy+3*g; X=(x+.5)/S-1.7+T/2; Y=1.7-(y+.5)/S+h/2; e=3.
    o=(np.abs((X-wo/2)/(wo/2))**e+np.abs((Y-h/2)/(h/2))**4)<1; i=(np.abs((X-wo/2)/(wo/2-st))**e+np.abs((Y-h/2)/(h/2-ly))**4)<1; M=o&~i; u=wo+g; iny=(Y>0)&(Y<h)
    M|=iny&(((X>u)&(X<u+st))|((X>u+wn-st)&(X<u+wn))|((np.abs(X-(u+sl/2+(wn-sl)*(1-Y/h)))<sl/2)&(X>u)&(X<u+wn))); u+=wn+g; M|=iny&(X>u)&(X<u+wl)&((X<u+st)|(Y<ly)); u+=wl+g
    M|=iny&(((np.abs(X-u-wy/2)<st/2)&(Y<ym*h+.05))|((Y>=ym*h)&(np.abs(np.abs(X-u-wy/2)-(Y-ym*h)/(h-ym*h)*(wy-st)/2)<st*.52))); return M.astype('f4')
def pic(p): return zoom(gaussian_filter(word(p[:10]),p[10]*S),K/S,order=1)
def fit(p):
    if min(p[:10])<.03 or p[10]<.04 or p[5]>.2 or p[6]>.5 or p[9]>.3: return 9
    M=shift(pic(p),(p[11],p[12]),order=1)[:A.shape[0],:A.shape[1]]; M=M-gaussian_filter(M,K*1.2); B=A; q=H; m=(M*q).sum()/q.sum(); b=(B*q).sum()/q.sum(); return 1-((M-m)*(B-b)*q).sum()/np.sqrt((((M-m)**2)*q).sum()*(((B-b)**2)*q).sum())
R=[]
for h0,w0,l0 in((2.44,.42,.25),(2.5,.45,.3),(2.44,.40,.2)):
    s=np.array([h0,w0,w0,w0*.9,w0*1.05,.11,l0,.10,.45,.13,.11,0,0]); sx=np.vstack([s]+[s+d for d in np.diag([.1,.06,.06,.06,.06,.03,.08,.05,.1,.04,.03,2,2])]); R.append(minimize(fit,s,method='Nelder-Mead',options=dict(maxiter=1600,maxfev=1600,initial_simplex=sx,fatol=1e-6,xatol=1e-4)))
for r in R: print('likeness %.4f'%(1-r.fun),dict(zip('height O N L Y upright lying gap Yjoint slant blur'.split(),[round(float(z),3) for z in r.x])),'word %.2f'%(sum(r.x[1:5])+3*r.x[7]))
r=min(R,key=lambda r:r.fun); np.save('tmp/only_fit2.npy',r.x); g=lambda M:Image.fromarray(np.clip((M-M.min())/(M.max()-M.min())*255,0,255).astype('u1')).resize((400,400),Image.BICUBIC); M=shift(pic(r.x),(r.x[11],r.x[12]),order=1); F=[g(A),g(M-gaussian_filter(M,K*1.2)),g(word(r.x[:10]))]; O=Image.new('L',(1220,400)); [O.paste(z,(410*n_,0)) for n_,z in enumerate(F)]; O.save(sys.argv[1])

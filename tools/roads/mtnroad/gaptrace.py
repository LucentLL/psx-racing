# lines of NC 226 (gap) from the photo, by a least-cost path per line; frame: station of the lap, metres right of the race line
import sys
from gapread import *
from scipy.ndimage import uniform_filter1d,gaussian_filter1d
PPM=10.; V0,V1=-24.,16.
def feats(s0,s1):
    im=np.asarray(ST.strip(st,s0,s1,V0,V1,PPM,12,SHF)).astype(float)[::-1]     # row = station upwards
    R_,G_,B_=im[...,0],im[...,1],im[...,2]; Y=R_-B_-0.4*np.abs(R_-G_); L=im.min(2)
    def hat(a,w=3,o=7): return gaussian_filter1d(a,1.0,axis=1)-0.5*(np.roll(gaussian_filter1d(a,1.0,axis=1),o,1)+np.roll(gaussian_filter1d(a,1.0,axis=1),-o,1))
    y=uniform_filter1d(hat(Y),20,axis=0); w=uniform_filter1d(hat(L)-0.7*np.maximum(hat(Y),0),25,axis=0); return im,y,w
def path(cost,lo,hi,step=5,pen=0.6):     # cost[row,col] low = good; lo/hi per row: allowed columns
    n=cost.shape[0]//step; C=np.array([cost[k*step:(k+1)*step].mean(0) for k in range(n)]); m=C.shape[1]; cols=np.arange(m); INF=1e6
    for k in range(n): r=k*step; C[k][(cols<lo[r])|(cols>hi[r])]=INF
    D=C[0].copy(); back=np.zeros((n,m),int)
    for k in range(1,n):
        best=D.copy(); arg=np.arange(m)
        for d in range(1,4):
            for sg in (-1,1):
                q=np.full(m,INF); 
                if sg>0: q[d:]=D[:-d]
                else: q[:-d]=D[d:]
                q=q+pen*d*d; b=q<best; best=np.where(b,q,best); arg=np.where(b,cols-sg*d,arg)
        D=best+C[k]; back[k]=arg
    o=np.zeros(n,int); o[-1]=int(D.argmin())
    for k in range(n-1,0,-1): o[k-1]=back[k][o[k]]
    return np.arange(n)*step+step/2,o
GY=[(3250,-.5),(3300,-.3),(3320,1.4),(3340,1.6),(3360,-.9),(3380,-1),(3400,.8),(3420,-.1),(3440,-1),(3460,-1),(3500,-.4),(3520,-1.5),(3540,-2.6),(3550,-2.5),(3580,-.6),(3600,-.6),(3620,-1.6),(3640,-3.1),(3660,-4),(3680,-4.9),(3700,-5.8),(3740,-5.3),(3780,-3.9),(3800,-2.6),(3820,-1.4),(3840,-.5),(3880,-.6),(3900,-.1),(3920,.9),(3940,1.4),(3960,.9),(3980,.1),(4000,0),(4150,0),(4200,-.3),(4220,-.8),(4240,-1.5),(4260,-2.6),(4280,-2.9),(4300,-2),(4340,-.9),(4380,.1),(4400,.7),(4420,.4),(4440,-.5),(4500,-1.2),(4540,-2),(4560,-3),(4580,-4.5),(4600,-5.2),(4640,-4.1),(4660,-4),(4700,-4.8),(4750,-5.2),(4780,-4),(4820,-2.8),(4840,-3.1),(4860,-4),(4880,-4.6),(4900,-5),(4940,-4.2),(4960,-2.9),(4980,-2.8),(5000,-3.4),(5020,-4),(5040,-3.6),(5050,-2.8),(5100,-3),(5140,-3.5),(5180,-3.6),(5200,-3.1),(5240,-1.6),(5280,-.8),(5300,-1),(5340,-1.6),(5350,-1),(5380,2.1),(5400,2.4),(5420,0),(5440,-2.5),(5460,-2.5),(5480,-1.6),(5500,-.2)]
A,B=3250,5500
def run():
    im,y,w=feats(A,B); n=im.shape[0]; s=A+(np.arange(n)+.5)/PPM; g=np.interp(s,*zip(*GY)); c=lambda v:((v-V0)*PPM)
    ny=-y/25.; nw=-w/25.; o={}
    r,q=path(ny,c(g-1.8),c(g+1.8)); Yv=gaussian_filter1d(V0+(q+.5)/PPM,3); sr=s[r.astype(int)]; o['s']=sr; o['yellow']=Yv; Y=np.interp(s,sr,Yv)
    for k,(a,b) in dict(left=(-5.2,-2.9),right=(2.9,9.2),dash=(2.7,4.6)).items():
        if k=='right': lo=np.interp(s,[3250,3310,3380,3420,5110,5200,5270,5500],[2.6,2.8,4.5,6.0,6.0,4.2,2.8,2.8]); hi=np.interp(s,[3250,3310,3380,3420,5110,5200,5270,5500],[5.,6.,8.8,8.8,8.6,8.,5.2,5.]); a,b=lo,hi
        if k=='left': a=np.interp(s,[3250,3310,3340,3390,3410,3590,3610,3680,3700,4560,4580,4640,4660,5500],[-5.6,-7,-8,-7.6,-5.4,-5.4,-7.8,-7.0,-5.4,-5.4,-6.5,-6.5,-5.6,-5.6]); b=np.interp(s,[3250,3310,3340,3380,3400,3595,3612,3660,3690,5500],[-3.6,-4,-5,-5,-3,-3,-5,-4.6,-3,-3])
        r,q=path(nw,c(Y+a),c(Y+b)); o[k]=gaussian_filter1d(V0+(q+.5)/PPM,3)
    # the outer line of the pull-off lanes on the left
    lo=np.interp(s,[3250,3850,3860,3900,3950,3990,4000,4120,4125,4200,4260,4285,4295,4955,4965,5010,5050,5100,5110,5500],[-5.2,-5.2,-7,-17,-17,-8,-5.2,-5.2,-16,-15.5,-15.5,-9,-5.2,-5.2,-9,-15.5,-13,-6,-5.2,-5.2])
    return im,s,o,lo
if __name__=='__main__':
    im,s,o,lo=run(); np.savez(W+'gap_lines.npz',**o); L=150; ims=[]
    for k in range(int((B-A)/L)):
        a,b=k*L*10,(k+1)*L*10; p=Image.fromarray(im[a:b][::-1].astype(np.uint8)); d=ImageDraw.Draw(p); m=(o['s']>=A+k*L)&(o['s']<A+(k+1)*L)
        for nm,cc in dict(yellow=(255,0,255),left=(255,40,40),right=(255,40,40),dash=(0,220,255)).items(): d.line([((v-V0)*PPM,(A+(k+1)*L-q)*PPM) for q,v in zip(o['s'][m],o[nm][m])],fill=cc,width=1)
        ims.append(p.resize((320,1200),Image.LANCZOS))
    for j in range(3):
        g=ims[j*5:j*5+5]; q=Image.new('RGB',(328*5,1200),(255,0,255)); [q.paste(i,(328*k,0)) for k,i in enumerate(g)]; q.save(W+f'photos/gl{j}.jpg',quality=90)
    for q in range(3260,5500,60): i=np.abs(o['s']-q).argmin(); print(q,' '.join('%s %.1f'%(k,o[k][i]) for k in ('left','yellow','dash','right')))

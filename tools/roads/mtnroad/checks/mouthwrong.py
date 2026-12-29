# mouthwrong.py <file> [stage name] [-v station ...] : how far the game's habit of counting every step of a drive as 2 m moves the drive's surface up or down, against the same function (WideMouthY, WideMouthRows) in real metres;
# places outside the laid pavement, the first 44 m, seven lines across. Nothing is built for it
import sys,json,numpy as np,shapely,soup
MY=sys.argv[:]; d=json.load(open(MY[1])); name=MY[2] if len(MY)>2 else MY[1]; V=[float(a) for a in MY[4:]] if '-v' in MY else []
tri=lambda p:np.array(p['v'],float).reshape(-1,3)[np.array(p['t'])].reshape(-1,3,3); T=np.concatenate([tri(p) for p in d['parts'] if p['m'] not in('white','yellow','verge','floor','median')]); T=T[soup.up(T)]; H=soup.Top(T)
gx=np.array(d['gx']); gz=np.array(d['gz']); x0,z0=gx.min(),gz.min(); F={}
for k in('sd','ry'):
    if k in d: F[k]=np.full((gx.max()-x0+1,gz.max()-z0+1),np.nan); F[k][gx-x0,gz-z0]=d[k]
def field(k,X):
    f=np.asarray(X,float).reshape(-1,2)*.5; c=np.floor(f).astype(int); u=f-c; o=np.zeros(len(f)); A=F[k]
    for i in(0,1):
        for j in(0,1): a=c[:,0]+i-x0; b=c[:,1]+j-z0; ok=(a>=0)&(b>=0)&(a<A.shape[0])&(b<A.shape[1]); v=np.full(len(f),np.nan); v[ok]=A[a[ok],b[ok]]; o+=v*np.where(i,u[:,0],1-u[:,0])*np.where(j,u[:,1],1-u[:,1])
    return o
def line(r):      # the game's own points: Catmull-Rom between two data points, round(distance/2) steps, at least one
    p=np.c_[np.array(r['xz'],float).reshape(-1,2),np.array(r['y'],float)]; o=[]
    for i in range(len(p)-1):
        a,b,c,e=p[max(0,i-1)],p[i],p[i+1],p[min(len(p)-1,i+2)]; k=max(1,int(np.round(np.hypot(*(c-b)[:2])/2)))
        for q in range(k): t=q/k; o.append(.5*(2*b+(c-a)*t+(2*a-5*b+4*c-e)*t*t+(3*b-a-3*c+e)*t**3))
    return np.array(o+[p[-1]])
ss=lambda w:(lambda z:z*z*(3-2*z))(np.clip(w,0,1))
class Drive:
    def __init__(s,r):
        s.r=r; s.c=line(r); s.real=np.r_[0,np.hypot(*np.diff(s.c[:,:2],axis=0).T).cumsum()]; n=len(s.c); s.false=np.arange(n)*2.; g=s.c[np.minimum(np.arange(n)+1,n-1),:2]-s.c[np.maximum(np.arange(n)-1,0),:2]; g/=np.maximum(np.hypot(*g.T),1e-9)[:,None]; s.n=np.c_[g[:,1],-g[:,0]]; s.w0=max(r.get('w0',r['w']),.1)
    def pos(s,at):
        at=np.asarray(at,float); i=np.clip(np.floor(at).astype(int),0,len(s.c)-2); t=(at-i)[:,None]; n=s.n[i]*(1-t)+s.n[i+1]*t; return s.c[i]*(1-t)+s.c[i+1]*t,n/np.maximum(np.hypot(*n.T),1e-9)[:,None]
    def rows(s,M):      # WideMouthRows with M = metres of every point
        e=np.zeros(9); m=np.zeros(9); hit=np.zeros(9,bool); q=np.arange(-.5,min(16.,M[-1])+1e-6,.125); at=np.interp(np.maximum(q,0),M,np.arange(len(M))); C,N=s.pos(at); B=np.c_[N[:,1],-N[:,0]]*np.where(q<0,-q,0)[:,None]
        for k in range(9):
            lat=s.w0*(k/8-.5); X=C[:,:2]+B+N*lat; own=C[:,2]+.132-.015*min(abs(lat),s.r['w']/2); y=H.at(X)[0]; on=np.abs(y-own)<1.5; none=0
            for a,h,z,o in zip(q,on,y,own):
                if h: e[k]=max(a,0); m[k]=z-o; hit[k]=True; none=0
                elif hit[k]:
                    none+=1
                    if none>=4: break
        for k in range(9):
            if not hit[k]:
                for o in range(1,9):
                    j=k-o if k-o>=0 and hit[k-o] else k+o if k+o<9 and hit[k+o] else -1
                    if j>=0: m[k]=m[j]; e[k]=e[j]; break
        return e,m
    def height(s,at,lat,M,E):
        C,N=s.pos(at); X=C[:,:2]+N*lat[:,None]; own=C[:,2]+.132-.015*np.minimum(np.abs(lat),s.r['w']/2); q=np.interp(at,np.arange(len(M)),M); e,m=E; f=np.clip(lat/s.w0+.5,0,1)*8; O=np.interp(f,np.arange(9),e); y=H.at(X)[0]; on=np.abs(y-own)<1.5
        if not d.get('wild'): return np.where(q>26,own,np.where(on,y-.02,own+np.interp(f,np.arange(9),m)*(1-ss((q-O)/10)))),on,X
        sd=field('sd',X); ry=field('ry',X); ry0=field('ry',s.c[:1,:2])[0]; ok=np.isfinite(sd)&(sd<=10)&np.isfinite(ry)&np.isfinite(ry0); w=ss((np.maximum(sd,q-O)-.4)/9.6); Q=ry+(s.c[0,2]-ry0)+.135-.04*np.clip(-sd/.25,0,1); return np.where(ok,Q+(own-Q)*np.where(ok,w,1),own),on,X
out=[]
for r in d['roads']:
    if r.get('cont')!=3: continue
    D=Drive(r); Ef,Er=D.rows(D.false),D.rows(D.real); q=np.arange(.25,min(D.real[-1],44),.5); at=np.interp(q,D.real,np.arange(len(D.real))); A,L=np.meshgrid(at,np.linspace(-.45,.45,7)*r['w'],indexing='ij'); a,l=A.ravel(),L.ravel()
    f,on,X=D.height(a,l,D.false,Ef); h,_,_=D.height(a,l,D.real,Er); z=np.where(on,0,(f-h)*39.37); i=np.abs(z).argmax(); hw=r['w']/2; wd=lambda M:D.w0+(r['w']-D.w0)*ss(np.interp(at,np.arange(len(M)),M)/16); dw=np.abs(wd(D.false)-wd(D.real)).max()*3.281
    out.append((abs(z[i]),z[i],r['name'] or r['cls'],r['st'],q[i//7],dw,(np.abs(z)>4).reshape(-1,7).any(1).sum()*.5))
    if any(abs(r['st']-v)<1 for v in V):
        print('  ',r['name'] or r['cls'],round(r['st']))
        for w in (2.5,4,5.5,7,8.5,10,11.5): la=np.linspace(-.42,.42,5)*r['w']; b=np.full(5,np.interp(w,D.real,np.arange(len(D.real)))); print('   %5.1f m  game - real metres:'%w,' '.join('%+5.1f'%v for v in (D.height(b,la,D.false,Ef)[0]-D.height(b,la,D.real,Er)[0])*39.37))
b=[o for o in out if o[0]>4]; print(f"{name}: {len(b)} of {len(out)} mouths more than 4 in wrong, {sum(o[0]>12 for o in out)} more than 12 in, worst {max([o[0] for o in out] or [0]):.0f} in; mouth more than 1 ft too wide or narrow somewhere: {sum(o[5]>1 for o in out)}")
for o in sorted(b,key=lambda o:-o[0])[:60 if '-a' in MY else 4]: print('    %-28s %6.0f m: %+5.1f in at %.1f m out, over 4 in for %.1f m of its length'%(o[2][:28],o[3],o[1],o[4],o[6]))

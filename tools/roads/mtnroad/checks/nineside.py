# nineside.py [reach] : on all nine stages: how many side roads run on beside a piece of the lap whose roadside the builder does NOT open for them (cause 1 of climb 18), today (switch off) and with the newest laid files.
# "hill over it": the survey's 12 m heights stand over the drive there, so a cut slope of the lap can come to lie on it. Named by the stage's own side file; no build needed
import sys,json,os,numpy as np; from scipy.spatial import cKDTree
A=__import__('os').environ.get('PSX_MTN_SANDBOX','')+'/Assets/PSXRacing/Art/'; REACH=float(sys.argv[1]) if len(sys.argv)>1 else 28.; HALF=3.4
ST=[('gap','Gillespie','mesh/gap20.json'),('brock','BlowingRock','main/mesh/joined20.json'),('swiss','Switzerland','swj/mesh/swiss5.json'),('brp','BRP','jn/brp1.json'),('mtm','MtMitchell','jn/mtm1.json'),('swa','Swiss226A','jn/swa2.json'),('chimney','ChimneyRock','jn/chimney1.json'),('beech','BeechGap','jn/beech1.json'),('lure','LakeLure','jn/lure3.json')]
def dem(p):
    m=json.load(open(p+'_dem_meta.json'))['near']; g=np.fromfile(p+'_dem_near.bytes','<i2').astype(float).reshape(m['rows'],m['cols'])
    def at(X):
        fx=(X[:,0]-m['originX'])/m['cell']; fz=(X[:,1]-m['originZ'])/m['cell']; c=np.clip(np.floor(fx).astype(int),0,m['cols']-2); r=np.clip(np.floor(fz).astype(int),0,m['rows']-2); u=np.clip(fx-c,0,1); v=np.clip(fz-r,0,1)
        return ((g[r,c]*(1-u)+g[r,c+1]*u)*(1-v)+(g[r+1,c]*(1-u)+g[r+1,c+1]*u)*v)*.1
    return at
def rows(r):
    p=np.array(r['xz']).reshape(-1,2); c=np.r_[0,np.hypot(*np.diff(p,axis=0).T).cumsum()]; M=np.arange(0,min(c[-1],250),1.); q=np.stack([np.interp(M,c,p[:,k]) for k in(0,1)],1); u=np.gradient(q,axis=0) if len(q)>1 else np.array([[1.,0]]); u/=np.hypot(*u.T)[:,None]+1e-9; n=np.stack([u[:,1],-u[:,0]],1); return M,q,n,np.interp(M,c,r['y'][:len(c)])
def look(roads,wp,at,openw,conts):
    K=cKDTree(wp[:,[0,2]]); N=len(wp); op=np.zeros((2,N),bool); T=np.gradient(wp[:,[0,2]],axis=0); T/=np.hypot(*T.T)[:,None]; side=lambda X,j: (((X-wp[j][:,[0,2]])*np.stack([T[j,1],-T[j,0]],1)).sum(1)>0).astype(int)
    if openw is not None: op[:,openw]=True
    P=[rows(r) for r in roads]
    for r,(M,q,n,y) in zip(roads,P):
        if r.get('cont',0)!=0: continue
        for o in(-1,-.5,0,.5,1):
            X=q+n*o*(r['w']/2+1.6); e,j=K.query(X); s=side(X,j); m=(e<HALF+12)&(e>HALF-.5)
            for d in(0,1): op[s[m],np.clip(j[m]+d,0,N-1)]=True
    out=[]
    for r,(M,q,n,y) in zip(roads,P):
        if r.get('cont',0) not in conts: continue
        e,j=K.query(q); s=side(q,j); near=(e<REACH)&(e>HALF+1)&(j>0)&(j<N-1)&~op[s,j]; hill=np.max([at(q+n*o*r['w']/2) for o in(-.8,0,.8)],0)-y; up=near&(hill>.15)
        if near.sum()>=4: out.append((r,int(near.sum()),int(up.sum()),float(hill[near].max()),M[near][0],int(j[near][0]*4),int(j[near][-1]*4)))
    return out,sum(r.get('cont',0) in conts for r in roads)
tot={}
for pre,art,wf in ST:
    b=A+art+'/'+pre; wp=np.load(f'wp/{pre}.npy'); at=dem(b); S=json.load(open(b+'_side.json')); base=S.get('baseM',0); f=at
    t=at(wp[:,[0,2]])-wp[:,1]; off=0 if abs(np.median(t))<30 else np.median(t); g=lambda X,at=at,off=off: at(X)-off
    for tag,roads,op,conts in(('today, own side roads',S['roads'],None,(0,)),('today, road on past the lap\'s end',S['roads'],None,(1,2)),):
        o,n=look(roads,wp,g,op,conts); u=[x for x in o if x[2]>=3]; k=tot.setdefault(tag,[0,0,0]); k[0]+=n; k[1]+=len(o); k[2]+=len(u)
        print('%-8s %-34s %3d roads, %2d beside an unopened piece, hill over it at %d: %s'%(pre,tag,n,len(o),len(u),'; '.join('%s %.0f %s (%d m, up to %.1f m)'%(x[0].get('name') or x[0]['cls'],x[0]['st'],'R' if x[0]['side']>0 else 'L',x[2],x[3]) for x in u)))
    d=json.load(open(wf)); W=[r for r in S['roads'] if not any(abs(q-r['st'])<1 for q in d['drop'])]; L=[dict(r,cont=3) for r in d['roads']]; R=d.get('rest') or []; R=[(int(round(R[k]/4)),int(round(R[k+1]/4))) for k in range(0,len(R),2)]; I0,I1=int(round(d['from']/4)),int(round(d['to']/4)); opw=np.array([I0<=i<=I1 and not any(a+1<=i<=c-1 for a,c in R) for i in range(len(wp))])
    tag='newest laid file, its side roads'; o,n=look(W+L,wp,g,opw,(3,)); u=[x for x in o if x[2]>=3]; k=tot.setdefault(tag,[0,0,0]); k[0]+=n; k[1]+=len(o); k[2]+=len(u)
    print('%-8s %-34s %3d roads, %2d beside an unopened piece, hill over it at %d: %s'%(pre,tag,n,len(o),len(u),'; '.join('%s %.0f %s (%d m, up to %.1f m)'%(x[0].get('name') or x[0]['cls'],x[0]['st'],'R' if x[0]['side']>0 else 'L',x[2],x[3]) for x in u)))
for k,v in tot.items(): print('ALL NINE %-34s %d roads, %d beside an unopened piece, hill over it at %d'%(k,*v))

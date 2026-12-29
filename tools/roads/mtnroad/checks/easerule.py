# easerule.py <wide.json>... : the height of a side road in its mouth, on paper (WideMouthY of wild files): the rule of climb 18 (the ease counted from the road's first point) beside
# the cured one (counted from where the row leaves the pavement): step at the pavement's edge, how far the road lies under the land beside it, the greatest lean across
import sys,json,numpy as np
ss=lambda t:(lambda t:t*t*(3-2*t))(np.clip(t,0,1)); LIFT=.13; tot=np.zeros(5,int)
for f in sys.argv[1:]:
    d=json.load(open(f))
    if not d.get('wild'): print(f,"is a town file: another rule (rows from the pavement's edge already)"); continue
    I={(a,b):i for i,(a,b) in enumerate(zip(d['gx'],d['gz']))}; Z=np.stack([d['sd'],d['ry'],d['gy']],1)
    def at(x,z):
        fx,fz=x/2,z/2; cx,cz=int(np.floor(fx)),int(np.floor(fz)); u,w=fx-cx,fz-cz; o=np.zeros(3)
        for k in range(4):
            i=I.get((cx+(k&1),cz+(k>>1)))
            if i is None: return None
            o+=Z[i]*((1-u) if k&1==0 else u)*((1-w) if k>>1==0 else w)
        return o
    for r in d['roads']:
        p=np.array(r['xz']).reshape(-1,2); c=np.r_[0,np.hypot(*np.diff(p,axis=0).T).cumsum()]; f0=at(*p[0]); O=np.linspace(-1,1,9)*r['w']/2; S=np.arange(0,min(c[-1],26),.25)
        if f0 is None or f0[0]>5 or len(S)<8: continue
        q=np.stack([np.interp(S,c,p[:,k]) for k in(0,1)],1); u=np.stack([np.interp(S+.5,c,p[:,k])-np.interp(S-.5,c,p[:,k]) for k in(0,1)],1); u/=np.hypot(*u.T)[:,None]+1e-9; n=np.stack([u[:,1],-u[:,0]],1)
        A=np.array([[x if x is not None else (99.,np.nan,np.nan) for x in (at(*(q[i]+n[i]*o)) for o in O)] for i in range(len(S))])
        own=np.interp(S,c,r['y'])[:,None]+LIFT; R=A[:,:,1]+(r['y'][0]-f0[1])+LIFT; e=np.array([max([S[i] for i in range(len(S)) if S[i]<=16 and A[i,j,0]<0],default=0.) for j in range(9)]); out=[]
        for new in(0,1):
            s=S[:,None]-(e[None] if new else 0); w=ss((np.maximum(A[:,:,0],s)-.4)/9.6); y=np.where(A[:,:,0]>10,own,np.nan_to_num(R)*(1-w)+own*w); near=np.abs(A[:,:,0])<.3
            out+=[np.nanmax(np.where(near,np.abs(y-R),0))*39.4,np.nanmax(np.where((A[:,:,0]>.3)&(A[:,:,0]<9)&(S[:,None]>1),A[:,:,2]-y,-9))*39.4,np.nanmax(np.abs(y[4:,-1]-y[4:,0]))/r['w']*100,np.nanmax(np.abs(np.diff(y[:,4])))/.25*100]
        tot+=[1,out[0]>1,out[4]>1,out[1]>1,out[5]>1]
        if out[0]>1 or out[4]>1 or abs(out[2]-out[6])>4: print('%-11s %-22s %6.0f m: step at the edge %4.1f | %4.1f in, land over it %4.1f | %4.1f in, lean %2.0f | %2.0f %%, steepest %2.0f | %2.0f %%'%(f.split('/')[-1][:-5],(r['name'] or r['cls'])[:22],r['st'],out[0],out[4],max(out[1],0),max(out[5],0),out[2],out[6],out[3],out[7]))
print("%d side roads; step over 1 in at the edge: %d | %d; land more than 1 in over them: %d | %d  (climb 18's rule | cured)"%tuple(tot))

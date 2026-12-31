# uc/rampjoin.py NEW.bytes OLD.bytes TILELIST OUT.bytes : ramp profile file of ONE lap: inside the lap's tiles the new values, in all other tiles today's; a ramp that leaves the tiles goes over to its old edges in the last 80 m before the border
import sys,struct,numpy as np; sys.path[:0]=['uc','.','D:/Claude Code/scratch_1224/ground']; NEW,OLD,TL,OUT=sys.argv[1:5]; import chainsee as c; k=c.k
def rd(f):
    b=open(f,'rb').read(); p=12; R={}
    for _ in range(struct.unpack_from('<i',b,8)[0]): e,w,n=struct.unpack_from('<iBH',b,p); p+=7; R.setdefault((e,w),[]).append(np.frombuffer(b,'<f4',2*n,p).reshape(-1,2).astype(float)); p+=8*n
    return R
A,B=rd(NEW),rd(OLD); T={tuple(map(int,l.split(','))) for l in open(TL) if ',' in l}; O={}; full=part=0
def old(e,w,s):
    h=k.E[e][5]*1.8288; v=np.full(len(s),0. if w==2 else h+1.2192)
    for c_ in B.get((e,w),[]): z=(s>=c_[0,0]-.01)&(s<=c_[-1,0]+.01); v[z]=np.interp(s[z],c_[:,0],c_[:,1])
    return v
for (e,w),v in B.items(): O[e,w]=v
for e in sorted({e for e,_ in A}):
    p=np.asarray(k.P[e],float); d=np.r_[0,np.cumsum(np.hypot(*np.diff(p,axis=0).T))]; L=d[-1]; t=np.unique(np.r_[np.arange(0,L,2.),L]); q=np.floor(np.c_[np.interp(t,d,p[:,0]),np.interp(t,d,p[:,1])]/256).astype(int); z=np.array([tuple(a) in T for a in q])
    if not z.any(): continue
    if z.all():
        full+=1
        for w in(0,1,2):
            O.pop((e,w),None)
            if (e,w) in A: O[e,w]=A[e,w]
        continue
    part+=1; far=np.array([np.abs(t[~z]-a).min() for a in t]); f=np.where(z,np.clip((far-12)/80,0,1),0); f=f*f*(3-2*f)
    for w in(0,1,2):
        if (e,w) not in A: continue
        a=A[e,w][0]; m=(t>=a[0,0]-.01)&(t<=a[-1,0]+.01)&(f>0); 
        if m.sum()<2: continue
        i=np.flatnonzero(m); i=np.r_[max(i[0]-1,0),i] if f[i[0]]<.9 else i; i=np.r_[i,min(i[-1]+1,len(t)-1)] if f[i[-1]]<.9 else i; i=np.unique(i); o=old(e,w,t); n=np.interp(t,a[:,0],a[:,1]); new=np.c_[t[i],(o+(n-o)*f)[i]]
        keep=[]
        for c_ in B.get((e,w),[]):
            for x in (c_[c_[:,0]<new[0,0]-.01],c_[c_[:,0]>new[-1,0]+.01]):
                if len(x)>1: keep.append(x)
        O[e,w]=sorted(keep+[new],key=lambda x:x[0,0])
R=[(e,w,x) for (e,w),v in sorted(O.items()) for x in v]; b=struct.pack('<Iii',0x524D5057,1,len(R))
for e,w,x in R: b+=struct.pack('<iBH',e,w,len(x))+x.astype('<f4').tobytes()
open(OUT,'wb').write(b); print(full,'ramp pieces new,',part,'go over to their old edges before the border;',len(R),'stretches,',len(b),'bytes')

# missing.py STRIPS CHAIN FROM TO : bright narrow lines of the photo that no strip of mine covers (10 m windows, at least 3 in a row)
import sys,os,json; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.']; sys.argv=['x']
import snapline as SL,street as St,numpy as np,roadline as RL; from scipy.spatial import cKDTree
c=St.City('C:/Users/mcgee/PSXWork/batch1/from_ground/uc_set10e/Assets/PSXRacing/Resources/charlotte_city.bytes'); CH,P=RL.chains(c); h=next(h for h in CH if h[0][0]==int(A[1])); Q,_=RL.line(P,h); K=RL.cum(Q); gg=np.arange(0,K[-1]+1e-6,1.); MM=RL.at(Q,K,gg); TT=RL.at(Q,K,np.clip(gg+15,0,K[-1]))-RL.at(Q,K,np.clip(gg-15,0,K[-1])); TT/=np.hypot(*TT.T)[:,None]+1e-9; NN=np.c_[-TT[:,1],TT[:,0]]; f=lambda s,Z:np.c_[np.interp(s,gg,Z[:,0]),np.interp(s,gg,Z[:,1])]
pts=[]
for o in json.load(open(A[0])):
    p=np.array(o['pts'],float)
    if len(p)>1: k=RL.cum(p); pts.append(RL.at(p,k,np.arange(0,k[-1],.2)))
tr=cKDTree(np.concatenate(pts)); y=np.arange(-14,14.01,.05); T=[]
for a in np.arange(float(A[2]),float(A[3])-9,10.):
    s=np.arange(a,a+10,.2); C=SL.photo(f(s,MM)[:,None]+f(s,NN)[:,None]*y[None,:,None]); C=C/np.median(C.mean(-1),1)[:,None,None]; R=np.median(C,0); m=R.mean(-1); new=[]
    for i in range(14,len(y)-14):
        if m[i]!=m[i-6:i+7].max(): continue
        ht=m[i]-max(m[i-13:i-6].mean(),m[i+7:i+14].mean())
        if ht<.13: continue
        w=f(np.array([a+5]),MM)[0]+f(np.array([a+5]),NN)[0]*y[i]
        if tr.query(w)[0]<.6: continue
        new.append((y[i],ht,(R[i,0]/R[i,2])/(np.r_[R[i-13:i-6],R[i+7:i+14]].mean(0)[0]/np.r_[R[i-13:i-6],R[i+7:i+14]].mean(0)[2])))
    for v in new:
        for t in T:
            if t[-1][0]>=a-11 and abs(t[-1][1]-v[0])<.5: t.append((a,)+v); break
        else: T.append([(a,)+v])
for t in T:
    if len(t)>=3: print('%4d-%4d  %d pieces  '%(t[0][0],t[-1][0]+10,len(t)),' '.join('%d:%.1f'%(q[0]+5,q[1]) for q in t[::max(1,len(t)//6)]),' bright %d%% yellow %.3f'%(100*np.mean([q[2] for q in t]),np.mean([q[3] for q in t])))

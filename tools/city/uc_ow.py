# uc/ow.py : the owner's stretch of Albemarle Road, 267 to 800 m of LANES' chain 5930: (s,y) meters <-> city meters, and the coordinator's trace (pc152\trace\eye.py) as lists
import sys,os,re,pickle,numpy as np
# which road (OWROAD): its reference line, name, class, traces, paint, work folder, and where its curbs lie across the line (HI/LO: a curb is beyond these; NN/SS the same for the paint's band; HALF: the other roadway of a divided stretch)
RD=os.environ.get('OWROAD','albemarle'); PB_='C:/Users/mcgee/PSXWork/batch1/'
CF=dict(albemarle=dict(C='uc/ow_chain.npy',MAIN='Albemarle',CLS=4,WD='uc/ow117/',MB=PB_+'from_medians/albemarle/',LB=PB_+'from_lanes/albemarle_paint/albemarle_strips.json',LL=PB_+'from_lanes/albemarle_paint/albemarle_legs.json',HI=10.,LO=2.,NN=17.5,SS=-2.8,HALF=8.,BAR=(-14.,28.),BASE={25574:14.8},APART=('Farm Pond Lane',),JM=48,MAXL=250,NOCUT=[(2812,2852),(3248,3292),(3364,3408),(3482,3518),(3652,3692),(3928,3978)]),
        tryon=dict(C='uc/ow_chain_tryon.npy',MAIN='North Tryon',CLS=3,WD='uc/tr/',MB=PB_+'from_medians/tryon/',LB=PB_+'from_lanes/tryon_paint/tryon_strips.json',LL=PB_+'from_lanes/tryon_paint/tryon_legs.json',HI=9.5,LO=5.5,NN=10.2,SS=4.8,HALF=13.,BAR=(-8.,24.),BASE={},APART=(),NOCUT=[(5012,5172),(5622,5716)],SPAN=(4250.,5920.),JM=32,MAXL=280),
        # (12-31) the rest of the route, 0 to 4,316: its own bridge over I-277 (pieces 1115, 14177: 772 to 894) stays the game's strip
        tryonw=dict(C='uc/ow_chain_tryonw.npy',MAIN=('South Tryon','North Tryon'),CLS=3,WD='uc/tw/',MB='uc/tw/med/',LB=PB_+'from_lanes/tryon_paint/tryon_strips.json',LL='uc/tw/legs_lanes.json',HI=9.5,LO=5.5,NN=10.2,SS=4.8,HALF=17.,BAR=(-14.,29.),BASE={},APART=(),NOCUT=[],SPAN=(-190.,4470.),JM=32,MAXL=280))[RD]
globals().update({k_:v_ for k_,v_ in CF.items() if k_!='C'}); C=CF['C']; side_n=lambda r: r['side'].startswith(('north','left'))   # (left of the way = north)
def chain():
    if os.path.exists(C): return np.load(C)
    import subprocess; code="import sys;sys.dont_write_bytecode=True;sys.path[:0]=['.'];sys.argv=['x'];import street as St,roadline as RL,numpy as np;c=St.City('C:/Users/mcgee/PSXLab/Assets/PSXRacing/Resources/charlotte_city.bytes');CH,P=RL.chains(c);h=next(h for h in CH if any(i==5930 for i,_ in h));Q,s0=RL.line(P,h);np.save(r'%s',np.asarray(Q))"%os.path.abspath(C)
    subprocess.run([sys.executable,'-c',code],cwd='D:/Claude Code/scratch_1224/lanes',check=True); return np.load(C)
Q=chain(); K=np.r_[0,np.cumsum(np.hypot(*np.diff(Q[:,:2],axis=0).T))] if Q.shape[1]<3 else Q[:,2]   # (a third column = the station itself: Tryon's is the race route's meter)
at=lambda s:np.c_[np.interp(s,K,Q[:,0]),np.interp(s,K,Q[:,1])]
def frame(s):
    s=np.atleast_1d(np.asarray(s,float)); T=at(np.clip(s+15,K[0],K[-1]))-at(np.clip(s-15,K[0],K[-1])); T/=np.hypot(*T.T)[:,None]+1e-9; return at(s),T,np.c_[-T[:,1],T[:,0]]
def xy(p):
    p=np.asarray(p,float).reshape(-1,2); M,T,N=frame(p[:,0]); return M+N*p[:,1:2]
_S=np.arange(150,float(os.environ.get('OWEND','950')),.5) if RD=='albemarle' else np.arange(*CF['SPAN'],.5); _M,_T,_N=frame(_S)
def sy(q):   # the station whose cross line holds the point
    q=np.asarray(q,float).reshape(-1,2); o=[]
    for p in q:
        d=p-_M; t=(d*_T).sum(1); y=(d*_N).sum(1); i=np.where((t[:-1]>=0)&(t[1:]<0)&(abs(y[:-1])<150))[0]
        if not len(i): o.append((np.nan,np.nan)); continue
        i=i[np.argmin(abs(y[i]))]; f=t[i]/(t[i]-t[i+1]); o.append((_S[i]+.5*f,y[i]+(y[i+1]-y[i])*f))
    return np.array(o)
def trace():
    src=open('C:/Users/mcgee/PSXWork/pc152/trace/eye.py').read(); a=src.index('def rnd('); b=src.index('def paint('); G={}; exec(src[a:b],G); return {k:v for k,v in G.items() if k in('M1','M2a','M2b','SLIP','SIDE','SIDES','STR','NC','SC','DRV','DASH','SOL','DOT','rnd')}

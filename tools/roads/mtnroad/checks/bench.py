# bench.py <stage> <station> ... : does a lane the photo hides exist? Survey heights (1 m) across the old side road's way, 9 m to each side: a lane in a hillside is a bench, 3 m or more that lie level where the hill beside it is steep
import sys,json,subprocess,numpy as np; A=sys.argv[1:]; sys.argv=['x']
import lib; from stages import *
st=lib.Stage(A[0]); S=json.load(open(sidefile(A[0],'side'))); v=np.arange(-9,9.1,1.)
for a in map(float,A[1:]):
    r=min(S['roads'],key=lambda r:abs(r['st']-a)); q=np.array(r['xz'],float).reshape(-1,2); d=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]; D=[x for x in(6,12,20,30,40,55,70,90,110,130) if x<d[-1]-2]; P=[]
    for x in D:
        p=np.array([np.interp(x,d,q[:,k]) for k in(0,1)]); b=np.array([np.interp(x+1,d,q[:,k]) for k in(0,1)]); t=(b-p)/np.hypot(*(b-p)); P+=[p+np.array([t[1],-t[0]])*w for w in v]
    json.dump([list(st.ll(*p))[::-1] for p in P],open('_l.json','w')); subprocess.run(['node','lidar.mjs','_l.json','_lo.json','net'],stdout=subprocess.DEVNULL)
    h=np.array(json.load(open('_lo.json'))).reshape(-1,19); hill=np.median(np.abs(h[:,18]-h[:,0]))/18; mid=np.array([min(np.ptp(r_[i:i+4]) for i in range(5,11)) for r_ in h])
    n=int(((mid<.35)&(np.abs(h[:,18]-h[:,0])>2.5)).sum()); m=int((np.abs(h[:,18]-h[:,0])>2.5).sum())
    print(f"{A[0]} {r['st']:.0f} {'R' if r['side']>0 else 'L'} {r['name'] or 'no name'}: hill across it {hill*100:.0f} %, level bench (3 m within 0.35 m) at {n} of {m} sections on a slope")
    if '-v' in sys.argv or len(A)<4:
        for x,y in zip(D,h): print(f'{x:4d} {y[9]:7.1f}',' '.join(f'{z-y[9]:5.1f}' for z in y))

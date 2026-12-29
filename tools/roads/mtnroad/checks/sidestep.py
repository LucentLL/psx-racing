# sidestep.py <file> ... : the line of every drive of a laid piece with a point exactly every 2 m (the last step takes the rest), in place. The game divides the line between two data points into round(distance / 2 m) steps, at least one, and counts each as 2 m:
# with points 1.35 m apart the 10 m ease of a mouth was over after 6.8 m, with 2.9 m it took 14 (12-29: the drive as built lay 2 to 8 in lower than the land was shaped for; drawnvsbuilt.py)
import sys,json,numpy as np; from scipy.interpolate import PchipInterpolator as PC
for f in sys.argv[1:]:
    d=json.load(open(f)); n=0
    for r in d['roads']:
        if r.get('cont')!=3: continue
        p=np.array(r['xz'],float).reshape(-1,2); y=np.array(r['y'],float); c=np.r_[0,np.hypot(*np.diff(p,axis=0).T).cumsum()]; k=np.r_[True,np.diff(c)>1e-4]; p,y,c=p[k],y[k],c[k]
        fine=np.arange(0,c[-1],.25); q=np.stack([PC(c,p[:,j])(np.r_[fine,c[-1]]) for j in(0,1)],1); yy=PC(c,y)(np.r_[fine,c[-1]]); s=np.r_[0,np.hypot(*np.diff(q,axis=0).T).cumsum()]; m=max(3,int(round(s[-1]/2.))); t=np.linspace(0,s[-1],m+1) if abs(s[-1]/m-2)<.05 else np.r_[np.arange(0,s[-1]-1.,2.),s[-1]]
        X=np.stack([np.interp(t,s,q[:,j]) for j in(0,1)],1); Y=np.interp(t,s,yy); g=np.hypot(*np.diff(X,axis=0).T); n+=1; r['xz']=[round(float(v),3) for v in X.ravel()]; r['y']=[round(float(v),3) for v in Y]; r['lenM']=round(float(g.sum()),1)
        if abs(g[:20]-2).max()>.12: print('  ',r['name'] or r['cls'],round(r['st']),'steps',g[:20].min().round(2),'to',g[:20].max().round(2))
    import safejson; safejson.save(d,f); print(f,n,'drives with a point every 2 m')

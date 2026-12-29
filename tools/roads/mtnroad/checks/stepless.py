# stepless.py <in.json> <out.json> : a side road lowered under the laid mouth came back to its own height in one step of 1 to 5 ft, 12 to 20 m out (flush.py until 12-29 07:35): it now climbs back 6 % steeper than it runs by itself
import sys,json,numpy as np
d=json.load(open(sys.argv[1])); n=0
for r in d['roads']:
    if r.get('cont')!=3: continue
    P=np.array(r['xz'],float).reshape(-1,2); y=np.array(r['y'],float); c=np.r_[0,np.cumsum(np.hypot(*np.diff(P,axis=0).T))]; e=min(c[-1],70.); q=np.arange(0,e+.01,1.); h=np.interp(q,c,y); g=np.diff(h)
    if len(g)<6: continue
    b=np.array([np.median(g[max(0,k-4):k+5]) for k in range(len(g))]); o=h.copy()
    for k in range(1,len(h)):
        if o[k-1]<h[k-1]-1e-3 or g[k-1]>b[k-1]+.12: o[k]=min(h[k],o[k-1]+max(b[k-1],0)+.06)
    m=(h-o).max()
    if m<.02: continue
    k=int(np.abs(h-o).argmax()); last=int(np.nonzero(h-o>.01)[0].max()); j=c>e+.5; X=np.stack([np.interp(q,c,P[:,i]) for i in(0,1)],1); r['xz']=[round(float(v),2) for v in np.vstack([X,P[j]]).ravel()]; r['y']=[round(float(v),3) for v in np.r_[o,y[j]]]; n+=1; print('  %s at %.0f: step of %.1f ft at %d m out, climbs back until %d m'%(r['name'] or r['cls'],r['st'],m*3.28,k,last))
json.dump(d,open(sys.argv[2],'w'),separators=(',',':'),allow_nan=False); print('steps taken out of',n,'of',len(d['roads']))

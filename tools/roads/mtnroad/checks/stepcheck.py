# stepcheck.py <file> ... : every drive of a laid piece has a point every 2 m in its first 40 m, because the game counts each step as 2 m (12-29: 1.4 to 2.9 m steps put a drive 2 to 8 in off the land made for it). FAIL lists the drives more than 6 % off
import sys,json,numpy as np
bad=0
for f in sys.argv[1:]:
    o=[]; n=0
    for r in json.load(open(f))['roads']:
        if r.get('cont')!=3: continue
        n+=1; p=np.array(r['xz'],float).reshape(-1,2); g=np.hypot(*np.diff(p,axis=0).T); k=np.maximum(1,np.round(g/2)); s=g/k; c=np.r_[0,g.cumsum()][:-1]; w=s[c<40]
        j=r.get('st2',-1)>=0 or r.get('meet')==1; m=max(1,round(g.sum()/2))
        if j and abs(w-g.sum()/m).max()<.06: continue      # it meets another road at its far end: its length stands, even steps are the best there is (up to 1 m over the whole drive)
        if abs(w-2).max()>.12: o.append((r['name'] or r['cls'],round(r['st']),round(float(w.min()),2),round(float(w.max()),2)))
    bad+=len(o)>0; print('FAIL' if o else 'ok  ',f.split('/')[-1],f'{len(o)} of {n} drives with uneven steps',o[:6])
sys.exit(1 if bad else 0)

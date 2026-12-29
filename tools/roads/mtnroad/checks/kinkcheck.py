# kinkcheck.py <wide.json> : CHECK: no own side road turns sharper than its inner edge allows (radius of the middle line under half the width + 1.5 m) in its first 60 m
import sys,json,numpy as np
from scipy.ndimage import gaussian_filter1d
d=json.load(open(sys.argv[1])); bad=0
for r in d['roads']:
    if r.get('cont')!=3: continue
    q=np.array(r['xz']).reshape(-1,2); c=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]; s=np.arange(0,min(60,c[-1]),.5); P=np.stack([np.interp(s,c,q[:,k]) for k in(0,1)],1)
    if len(P)<8: continue
    A=np.diff(P,axis=0); h=np.unwrap(np.arctan2(A[:,1],A[:,0])); k=4; t=np.abs(h[k:]-h[:-k])/(k*.5); i=t.argmax(); R=1/max(t[i],1e-3); w=np.interp(s[i],[0,16],[r['w0'],r['w']]); b=R<w/2+1.5; bad+=b
    if b: print('KINK %-18s at %d m: turns %.0f deg within 2 m, %.0f m out (radius %.1f m, %.1f wide); all turning in 60 m %.0f deg'%(r['name'] or r['cls'],r['st'],np.degrees(t[i]*2),s[i],R,w,np.degrees(np.abs(np.diff(h)).sum())))
print('FAIL' if bad else 'ok  ','side roads that turn too sharply:',bad)

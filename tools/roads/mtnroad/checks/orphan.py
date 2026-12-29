# orphan.py <stage>=<wide.json> ... : old side roads a laid file leaves out (drop) with no new road or laid surface where they went: each must be looked at, and bench.py asked
import sys,json,numpy as np; A=sys.argv[1:]; sys.argv=['x']
import lib; from stages import *
for a in A:
    pre,f=a.split('='); J=json.load(open(f)); S=json.load(open(sidefile(pre,'side'))); st=lib.Stage(pre); P=np.array(st.P); P=P[:,:2] if P.shape[1]==2 else P[:,[0,2]]
    N=[np.array(r['xz'],float).reshape(-1,2) for r in J['roads']]; L=[np.array(p['v'],float).reshape(-1,3)[:,[0,2]] for p in J['parts'] if p['m'] in('asphalt','gravel')]; L=np.concatenate(L) if L else np.zeros((1,2)); bad=[]
    for r in S['roads']:
        if not any(abs(r['st']-d)<.3 for d in J.get('drop',[])): continue
        q=np.array(r['xz'],float).reshape(-1,2); d=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]; far=[]
        for x in np.arange(12,min(d[-1],60),8):
            p=np.array([np.interp(x,d,q[:,k]) for k in(0,1)]); g=min([np.hypot(*(n-p).T).min() for n in N]+[np.hypot(*(L-p).T).min()]); far.append(g)
        if far and np.median(far)>8 and not (r['name'] and any(n['name']==r['name'] and np.hypot(*(np.array(n['xz'],float).reshape(-1,2)-q[0]).T).min()<60 for n in J['roads'])): bad.append(f"{r['st']:.1f} {'R' if r['side']>0 else 'L'} {r['name'] or 'no name'} ({np.median(far):.0f} m from anything new)")
    print(('FAIL ' if bad else 'ok   ')+f"{pre}: {len(J.get('drop',[]))} old side roads left out, without a new one in their place: {len(bad)}",bad)

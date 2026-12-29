# benchoff.py [stage ...] : do the old side roads that still stand lie where the real ones lie? Without a photo, from the 1 m survey: across the old way every 5 m, 10 m to each side: where is the level strip (2.5 m within 0.3 m) nearest to the way? "off" = its middle beside the way's middle (+ right, metres), over the sections on a slope of 14 % and more
import sys,json,subprocess,os,numpy as np; A=sys.argv[1:]; sys.argv=['x']
from open_rows import F,W,Stage,sidefile
v=np.arange(-10,10.1,1.)
for k in (A or list(F)):
    st=Stage(k); S=json.load(open(sidefile(k,'side'))); S=S if isinstance(S,list) else S['roads']; J=json.load(open(W+F[k])); G=[float(x) for x in J['drop']]; rows=[]; P=[]
    for r in S:
        if any(abs(r['st']-g)<.06 for g in G): continue
        q=np.array(r['xz'],float).reshape(-1,2); d=np.r_[0,np.cumsum(np.hypot(*np.diff(q,axis=0).T))]; D=np.arange(7.,min(d[-1]-2,75.),5.); rows.append((r,D))
        for x in D:
            p=np.array([np.interp(x,d,q[:,c]) for c in(0,1)]); b=np.array([np.interp(x+1,d,q[:,c]) for c in(0,1)]); t=(b-p)/np.hypot(*(b-p)); P+=[p+np.array([t[1],-t[0]])*w for w in v]
    if not P: print(k,'none left'); continue
    json.dump([list(st.ll(*p))[::-1] for p in P],open('_l.json','w')); subprocess.run(['node','lidar.mjs','_l.json','_lo.json','net'],stdout=subprocess.DEVNULL); H=np.array(json.load(open('_lo.json')),float).reshape(-1,len(v)); i=0; bad=[]; flat=[]; ok=0
    for r,D in rows:
        h=H[i:i+len(D)]; i+=len(D); o=[]; none=0
        for y in h:
            if abs(y[-1]-y[0])/20<.14: continue
            f=[(abs(v[j]+1.25),v[j]+1.25) for j in range(len(v)-3) if np.ptp(np.interp(np.arange(0,2.6,.5)+v[j],v,y))<.3]
            if f: o.append(min(f)[1]-0.)
            else: none+=1
        n='%g%s %s'%(r['st'],'R' if r['side']>0 else 'L',r['name'] or r['cls'])
        if len(o)+none<4: flat.append(n); continue
        m=float(np.median(o)) if o else 99.; far=float(np.mean(np.abs(o)>2.)) if o else 1.
        if abs(m)>1.5 or none/(len(o)+none)>.4 or far>.35: bad.append(f'{n} (off {m:+.1f} m, {far*100:.0f} % of it over 2 m, no level strip at {none} of {len(o)+none})')
        else: ok+=1
    print(f'{k}: {len(rows)} left as they were, {ok} on the survey\'s strip, {len(flat)} on ground too flat to say, {len(bad)} NOT:'); [print('     ',b) for b in bad]; print('      flat:',', '.join(flat))

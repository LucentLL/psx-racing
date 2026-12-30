# armline.py <file.json> [more files] : where a laid piece hands over to the stage's own side road (cont 3), its yellow line must meet that road's centre line. FAIL = more than 10 in apart (12-29: 4 ft on US 321 at 4,240 m of Blowing Rock; the photo has the line splitting round a painted median there).
import sys,json,numpy as np
for f in sys.argv[1:]:
    d=json.load(open(f)); Y=[np.array(p['v'],float).reshape(-1,3)[:,[0,2]] for p in d['parts'] if p['m']=='yellow' and len(p['v'])]; Y=np.concatenate(Y) if Y else np.zeros((0,2)); bad=[]; n=no=0
    for r in d['roads']:
        if r.get('cont')!=3 or not(r['centre'] or r.get('marks')): continue
        q=np.array(r['xz'],float).reshape(-1,2); t=q[min(3,len(q)-1)]-q[0]; t/=np.hypot(*t); N=np.array([t[1],-t[0]]); a=(Y-q[0])@t; b=(Y-q[0])@N; k=(a>-9)&(a<2)&(np.abs(b)<r['w']/2)
        if not k.any(): no+=1; bad.append((round(r['st']),r['name'] or r['cls'],'no yellow line laid within 30 ft of its end')); continue
        k&=a>a[k].max()-.6; L=np.median(b[k]); C=0.
        if r.get('marks'): C=min((np.interp(0,m['p'][0::2],m['p'][1::2]) for m in r['marks'] if not m['white'] and m['p'][0]<1),key=lambda c:abs(c-L),default=0.)
        n+=1
        if abs(L-C)>.25: bad.append((round(r['st']),r['name'] or r['cls'],'%.0f in apart'%(abs(L-C)*39.4)))
    print('FAIL' if any('apart' in b[2] for b in bad) else 'ok  ',f.split('/')[-1],'%d centre lines meet a laid one,'%n,'of the rest:',bad)

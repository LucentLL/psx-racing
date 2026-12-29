# overends.py <wide.json>... : does pavement meet both ends of every bridge laid over the lap (overs)? The gap between the deck's end and the nearest side road line or laid pavement, and the step there
import sys,json,numpy as np
bad=0
for f in sys.argv[1:]:
    d=json.load(open(f)); F={(a,b):(s,r) for a,b,s,r in zip(d['gx'],d['gz'],d['sd'],d['ry'])}
    for o in d.get('overs') or []:
        p=np.array(o['p']).reshape(-1,3)
        for nm,e,i in(('first',p[0],p[1]),('last',p[-1],p[-2])):
            t=(e-i)[[0,2]]; t/=np.hypot(*t)+1e-9; best=(9e9,'nothing',0.)
            for r in d['roads']:
                q=np.array(r['xz']).reshape(-1,2); v=(q-e[[0,2]]); g=v@t; k=int(np.hypot(*v.T).argmin())
                if k<=2 and np.hypot(*v[0])<best[0]: best=(float(np.hypot(*v[0])),'the road '+(r['name'] or r['cls']),float(r['y'][0]-e[1]),float(v[0]@t))
            n=F.get((round(e[0]/2),round(e[2]/2))); laid=n is not None and n[0]<.3
            ok=laid or (best[0]<30 and best[3]<=.15); bad+=not ok
            print('ok  ' if ok else 'FAIL',f.split('/')[-1],o['name'],nm+' end:','on the laid pavement' if laid else '%s begins %.2f m on (%.2f m past the deck\'s end), %+.2f m in height'%(best[1],best[0],best[3],best[2]) if best[0]<30 else 'no road meets it within 30 m')
print('FAIL' if bad else 'ok  ','bridge ends without pavement: %d'%bad)

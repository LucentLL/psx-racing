# ribbonroad.py <wide.json> <waypoints> : for every side road of a laid file: where its own land's piece ends, how far it runs on beside the PLAIN lap (rest) and how near (its nearer edge to the lap's middle), before any build
import sys,json,numpy as np; from scipy.spatial import cKDTree
d=json.load(open(sys.argv[1])); wp=np.load(sys.argv[2]); R=d.get('rest') or []; R=[(R[k],R[k+1]) for k in range(0,len(R),2)]; T=cKDTree(wp[:,[0,2]]); lim=float(sys.argv[3]) if len(sys.argv)>3 else 30
rest=lambda s: s<d['from'] or s>d['to'] or any(a<s<b for a,b in R); bad=[]
for r in d['roads']:
    p=np.array(r['xz']).reshape(-1,2); c=np.r_[0,np.hypot(*np.diff(p,axis=0).T).cumsum()]; M=np.arange(0,min(c[-1],80),1.); q=np.array([[np.interp(m,c,p[:,k]) for k in(0,1)] for m in M]); e,j=T.query(q); e=e-r['w']/2; k=[i for i in range(len(M)) if rest(float(j[i]*4)) and e[i]<lim]
    if k: bad.append(r); print('%-22s at %5.0f m %s: %2d of %2d m beside the plain lap, from %2.0f to %2.0f m out, lap %d to %d m, nearest %4.1f m from the lap\'s middle'%(r['name'] or r['cls'],r['st'],'R' if r['side']>0 else 'L',len(k),len(M),M[k[0]],M[k[-1]],j[k[0]]*4,j[k[-1]]*4,e[k].min()))
print('%d of %d side roads run on beside the plain lap'%(len(bad),len(d['roads'])))

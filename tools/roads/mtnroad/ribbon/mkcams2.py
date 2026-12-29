import json; from yframe import *
wp=np.load('wp_gap.npy')[:,[0,2]]; tr=cKDTree(wp); d=json.load(open('../mesh/gap10.json'))
def lapof(P): i=tr.query(P)[1]; a=wp[i+1]-wp[i-1]; a/=np.linalg.norm(a); e=P-wp[i]; return 4*i+e@a, e@np.array([a[1],-a[0]])
S=[]
for r in d['roads']:
    if r.get('cont')!=3: continue
    q=np.array(r['xz'],float).reshape(-1,2); c=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(q,axis=0).T))]); P=np.array([np.interp(5,c,q[:,k]) for k in (0,1)]); s0,l0=lapof(q[0]); s1,l1=lapof(P); t,v=toY(q[:1]); S.append((float(s0),float(l0),float(s1),float(l1),r['name'] or r['cls'],float(t[0]),float(v[0]),float(r['y'][0])))
S.sort(); o=[]
for k,(s0,l0,s1,l1,n,t,v,y) in enumerate(S):
    print(n,'mouth lap %.0f lat %.1f | 5 m in: %.0f %.1f | t %.0f v %.1f'%(s0,l0,s1,l1,t,v)); b=13 if l0>0 else 20; o.append(f'side{k+1} {s0-b:.1f} 1.60 1.25 {s1:.1f} {l1*.75:.2f} 0.30 55'); o.append(f'back{k+1} {s0+b:.1f} -1.90 1.25 {s1:.1f} {l1*.75:.2f} 0.30 55')
for k,(a,b) in enumerate(((3858,3995),(4950,5095))): o.append(f'pull{k+1} {a-14:.1f} 1.60 1.25 {a+40:.1f} -3.50 0.60 55'); o.append(f'pullback{k+1} {b+14:.1f} -1.90 1.25 {b-40:.1f} -4.50 0.60 55')
o.append('sand 3985 -1.90 1.6 4030 -7.0 0.3 55')
open('../cams_gap2.txt','w',newline='\n').write('\n'.join(o)+'\n'); print('\n'.join(o)); json.dump([list(x) for x in S],open('mouths.json','w'))

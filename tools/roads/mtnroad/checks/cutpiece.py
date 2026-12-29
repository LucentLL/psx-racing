# cutpiece.py <joined.json> <the accepted single piece.json> <waypoints.npy> <out.json> [station of a side road that keeps the accepted form ...] :
# one piece out of a joined file again, with what was cured in it since (its parts, its land, its side roads), without the other pieces. Everything the cure did not touch comes from the accepted file.
# It prints what differs from the accepted file: that list must hold the cure and nothing else.
import sys,json,copy,numpy as np; from scipy.spatial import cKDTree
J,A=(json.load(open(f)) for f in sys.argv[1:3]); wp=np.load(sys.argv[3]); KEEP=[float(x) for x in sys.argv[5:]]; K=cKDTree(wp[:,[0,2]]); a,b=A['from'],A['to']; o=copy.deepcopy(A); st=lambda X: K.query(np.asarray(X,float))[1]*4.
# parts: whole chunks (k) whose middle lies on the piece
V={}
for p in J['parts']: V.setdefault(p['k'],[]).append(np.array(p['v'],float).reshape(-1,3)[:,[0,2]])
own={k for k,v in V.items() if a-2<=np.median(st(np.concatenate(v)))<=b+4}; k0=min(own); o['parts']=[dict(p,k=p['k']-k0) for p in J['parts'] if p['k'] in own]
cnt=lambda d: {m:sum(len(p['t'])//3 for p in d['parts'] if p['m']==m) for m in sorted({p['m'] for p in d['parts']})}; ca,co=cnt(A),cnt(o)
print('parts',len(A['parts']),'->',len(o['parts']),'| triangles accepted -> now:',{m:(ca.get(m,0),co.get(m,0)) for m in sorted(set(ca)|set(co)) if ca.get(m,0)!=co.get(m,0)} or 'the same')
# the field: the accepted nodes; the land's height from the joined file, but not where the next piece begins (12 m past this one's end)
F={(x,z):(s,r,g) for x,z,s,r,g in zip(J['gx'],J['gz'],J['sd'],J['ry'],J['gy'])}; S=st(np.stack([np.array(A['gx'])*2.,np.array(A['gz'])*2.],1)); n=0; most=0.
# only within reach of the side roads that are cured (banks.py grades to 24 m beside a road): elsewhere the joined file's land differs too (12-29: 10,740 field places over 5 cm, up to 5 m, 30 to 60 m out) and that is no cure
CU=[]
for r in A['roads']:
    q=min(J['roads'],key=lambda q:abs(q['st']-r['st']))
    if json.dumps(q['xz'])!=json.dumps(r['xz']) or json.dumps(q['y'])!=json.dumps(r['y']): CU.append(np.array(q['xz'],float).reshape(-1,2)) if not any(abs(k-r['st'])<20 for k in KEEP) else None
DR=cKDTree(np.concatenate([np.stack([np.interp(np.arange(0,c[-1],1.),c,p[:,k]) for k in(0,1)],1) for p in CU for c in [np.r_[0,np.hypot(*np.diff(p,axis=0).T).cumsum()]]])).query(np.stack([np.array(A['gx'])*2.,np.array(A['gz'])*2.],1))[0]
for i,k in enumerate(zip(A['gx'],A['gz'])):
    q=F.get(k)
    if q is None or not a+4<=S[i]<=b-12: continue
    assert abs(q[1]-A['ry'][i])<.02 or A['sd'][i]>14,('the road itself differs',k,S[i],q,A['ry'][i])
    f=min(1.,max(0.,(28-DR[i])/6)); g=A['gy'][i]+(q[2]-A['gy'][i])*f
    if abs(g-A['gy'][i])>.002: n+=1; most=max(most,abs(g-A['gy'][i])); o['gy'][i]=round(g,2)
print('land heights that differ: %d of %d nodes, most %.2f m'%(n,len(S),most))
# side roads: the joined file's, but the accepted one for the stations named
R=[]
for r in A['roads']:
    q=min(J['roads'],key=lambda q:abs(q['st']-r['st'])); assert abs(q['st']-r['st'])<1,(r['st'],q['st']); keep=any(abs(k-r['st'])<20 for k in KEEP); R.append(r if keep else q)
    print('side road',r['name'] or r['cls'],round(r['st']),'accepted form kept' if keep else 'the same' if json.dumps(q['xz'])==json.dumps(r['xz']) and json.dumps(q['y'])==json.dumps(r['y']) else 'cured form')
o['roads']=R
# rails, masts and the rest: the run of the joined file's list that is this piece's
for k in('fences','masts','map','clear','pave'):
    if not A.get(k): continue
    L=J.get(k) or []; m=len(A[k]); s=[json.dumps(x) for x in A[k]]; t=[json.dumps(x) for x in L]; sc=[sum(x==y for x,y in zip(s,t[i:i+m])) for i in range(len(L)-m+1)]
    if not sc: print(k,'not in the joined file as a run, the accepted one kept'); continue
    i=int(np.argmax(sc)); print(k,m,'entries,',sc[i],'the same'); o[k]=L[i:i+m] if k=='fences' and sc[i]>=m/2 else A[k]
for k in('rest','overs','pastEnd'): o.pop(k,None)
json.dump(o,open(sys.argv[4],'w'),separators=(',',':'),allow_nan=False); print('written',sys.argv[4],'from',o['from'],'to',o['to'],'roads',[round(r['st']) for r in o['roads']],'drop',o.get('drop'))

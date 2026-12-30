# phqueue.py MAX : asks for the fine photos that are missing along the queue's streets (QROWS as in q_pages.py), in the order of the queue, at most MAX; writes them behind ph/REQUESTS.txt
import sys,re; MX=int(sys.argv[1]); sys.argv=['x','none']; exec(open('q_pages.py',encoding='utf-8').read().split("import json; json.dump(rows,open('tmp/ten_rows.json'")[0])
PH='C:/Users/mcgee/PSXWork/lanes145/paint/ph/'; RQ={}
for l in open(PH+'REQUESTS.txt'):
    m=re.match(r'U_(-?\d+)_(-?\d+)\t(\S+)\t',l)
    if m: RQ[(int(m[1]),int(m[2]))]=list(map(float,m[3].split(',')))
K=np.array(list(RQ)); B=np.array([[(v[0]+v[2])/2,(v[1]+v[3])/2] for v in RQ.values()]); H=np.array([[v[2]-v[0],v[3]-v[1]] for v in RQ.values()]).mean(0); A=np.c_[K,np.ones(len(K))]; fb=np.linalg.lstsq(A,B,rcond=None); print('worst deg',abs(A@fb[0]-B).max())
def cov1(p): return any(max(abs(p[0]-x),abs(p[1]-z))<m/2-1 for x,z,m in G.get((int(p[0]//200),int(p[1]//200)),()))
order={r['street']:k for k,r in enumerate(QR)}; want=collections.OrderedDict(); by=collections.Counter()
for i,a,b in sorted(rows,key=lambda r:order[need.get(r[0],c.E[r[0]]['name'])] if need.get(r[0],c.E[r[0]]['name']) in order else 999):
    for s in np.arange(a,b+1,10.):
        q=at(c.P[i],[s])[0]; t=tan(c.P[i],s); n=np.array([-t[1],t[0]]); tw=beside(i,q,t); lat=[-16,-8,0,8,16]+([tw[2]*.5,tw[2],tw[2]+np.sign(tw[2])*10] if tw else [])
        for w in lat:
            p=q+n*w
            if not np.isfinite(p).all() or cov1(p): continue
            k=(int(p[0]//115),int(p[1]//115))
            if k in RQ or k in want: continue
            want[k]=1; by[c.E[i]['name']]+=1
print(len(want),'missing',by.most_common(40)); W=list(want)[:MX]
with open(PH+'REQUESTS.txt','a') as f:
    for k in W: z=np.array([k[0],k[1],1])@fb[0]; a,b=z-H/2; e,g=z+H/2; f.write('U_%d_%d\t%.8f,%.8f,%.8f,%.8f\t1920,1920\n'%(k[0],k[1],a,b,e,g))
print('asked',len(W))

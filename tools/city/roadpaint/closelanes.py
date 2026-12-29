# closelanes.py CITY TRACEDIR PIECE+|PIECE- .. : the outer car lane of a piece in one direction (+ with the piece, - against it) is a parking lane: taken out of tracks.txt where two or more traced lanes run that way
import sys,os; CT,D,*I=sys.argv[1:]; os.environ['PAINT_ZONES']=D; sys.argv=['x']; sys.path.insert(0,'.')
from street import *; import paintzones as Z
c=City(CT); T=[]; head=[]; RAW=[]
for q in open(D+'/tracks.txt'):
    if q[0]=='#' or ':' not in q: head.append(q); continue
    h,w=q.split(':',1); f=Z.frame(h.split()[0]); w=np.array([list(map(float,x.split(','))) for x in w.split('#')[0].split()]); w=at(w,np.r_[np.arange(0,cum(w)[-1]-.5,1.),cum(w)[-1]]); RAW.append(q); T.append([h,w,f[0]+w[:,:1]*f[1]+w[:,1:]*f[2],np.ones(len(w),bool)])
for a in I:
    i=int(a[:-1]); sg=1 if a[-1]=='+' else -1; Q=c.P[i]; L=cum(Q)[-1]; ss=np.arange(0,L+.01,1.); A=at(Q,ss); TT=np.array([tan(Q,float(s)) for s in ss]); rows=[[] for _ in ss]
    for k,(h,w,X,keep) in enumerate(T):
        if len(h.split()[0])==3 and h[2] in 'we': continue
        for m,p in enumerate(X):
            d=np.hypot(*(A-p).T); j=int(d.argmin())
            if d[j]>14: continue
            t=TT[j]; on=(p-A[j])@t
            if abs(on)>1.2: continue
            v=X[min(m+1,len(X)-1)]-X[max(m-1,0)]
            if (v@t)*sg<.7*np.hypot(*v): continue
            rows[j].append((float((p-A[j])@np.array([-t[1],t[0]]))*-sg,k,m))   # larger = nearer to the curb on this direction's right
    n=0
    for r in rows:
        if not r: continue
        ks={}
        for y,k,m in r: ks.setdefault(k,[]).append((y,m))
        ys=[np.mean([y for y,_ in v]) for v in ks.values()]
        if max(ys)-min(ys)<2.2: continue
        out=max(ys)
        for k,v in ks.items():
            if out-np.mean([y for y,_ in v])<1.2:
                for _,m in v: T[k][3][m]=False; n+=1
    print(a,c.E[i]['name'],'meters closed',n)
out=list(head)
for (h,w,X,keep),raw in zip(T,RAW):
    if keep.all(): out.append(raw if raw.endswith('\n') else raw+'\n'); continue
    j=0; part=0
    while j<len(w):
        if not keep[j]: j+=1; continue
        e=j
        while e+1<len(w) and keep[e+1]: e+=1
        if e-j>=8 or keep.all(): part+=1; q=w[j:e+1]; s=sorted({0,len(q)-1,*range(0,len(q)-2,3)}); out.append('%s%s: %s\n'%(h,'' if part==1 else '_%d'%part,' '.join('%.2f,%.2f'%tuple(q[z]) for z in s)))
        j=e+1
open(D+'/tracks.txt','w').writelines(out)

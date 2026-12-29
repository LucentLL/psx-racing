# offchk.py NAMES : every solid line of a trace against the photo every 3 m along: where the photo's line lies beside the trace (m, + = left of the line's direction); runs of 6 m and more that are 0.15 m off are listed
import os,sys; A=sys.argv[1:]; sys.argv=['x']; os.environ.setdefault('PAINT_ZONES','C:/Users/mcgee/PSXWork/lanes145/paint/b1'); sys.path.insert(0,'.')
import numpy as np,paintzones as Z,paintplan as pp; from perp import prof
LIM=float(os.environ.get('LIM','.15'))
for n in A:
    tot=0; bad=0
    for it in pp.load(os.environ['PAINT_ZONES']+'/%s.txt'%n):
        if it['kind'] not in('Y1','Y2','W1','W2') or it['hidden']: continue
        fr=it['frame']; O,d,nn=Z.frame(fr); P=pp.smooth(it['xy'],1.,it.get('lam')); Q=np.c_[(P-O)@d,(P-O)@nn]; s=np.r_[0,np.cumsum(np.hypot(*np.diff(Q,axis=0).T))]
        if s[-1]<7: continue
        g=lambda x:np.array([np.interp(x,s,Q[:,0]),np.interp(x,s,Q[:,1])]); R=[]
        for x in np.arange(2.5,s[-1]-2.4,3.):
            a,b=g(x-2.3),g(x+2.3); w,v=prof(fr,a,b,1.1); m=v.mean(2).mean(0); I=np.abs(w)<=.65; bg=np.median(np.r_[m[w<-.7],m[w>.7]]); pk=m[I].max()-bg; j=np.where(I)[0][m[I].argmax()]; lo=hi=j; h=bg+.5*pk
            while lo>0 and m[lo-1]>h: lo-=1
            while hi<len(m)-1 and m[hi+1]>h: hi+=1
            R.append((x,(w[lo]+w[hi])/2,pk,w[hi]-w[lo]))
        ok=[r for r in R if r[2]>14 and r[3]<.75]; tot+=len(ok); run=[]; out=[]
        for r in R+[(1e9,0,0,0)]:
            if r[2]>14 and r[3]<.75 and abs(r[1])>LIM: run.append(r)
            else:
                if len(run)>=3: out.append(run); bad+=len(run)
                run=[]
        for q in out: a,b=g(q[0][0]),g(q[-1][0]); print(n,fr,'line',it['ln'],it['kind'],'u,v %.0f,%.1f .. %.0f,%.1f'%(*a,*b),'off',' '.join('%+.2f'%r[1] for r in q))
    print(n,'points read',tot,'beside the photo',bad)

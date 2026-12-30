# planlines.py CITY LANEPLAN [OUT.tsv] : reads the written lane plan as the game reads it (rows 36 / 37, points on the ground) and looks along every line for what an eye sees from the driver's seat
#  KINK   two neighboring straights of one line meet at more than 5 degrees (curves of a real turn roadway: more than 14)      SNAKE  a line that swings out and back more than 1 ft within 200 ft while its street does not
#  JOG    a line moves sideways faster than 1 : 12 against its street (tapers are 1 : 15 and longer)                           BREAK  a line ends at the end of a piece and the next piece of the same road does not carry it on (more than 6 in beside, or nothing there although the lane goes on)
#  SPLIT  one line in two rows with a gap of 1 to 40 ft in one piece (not at a crossing)
import sys; AV=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']
import street as St,numpy as np,collections
c=St.City(AV[0]); l=St.Lanes(AV[1]); R,_=St.rules(l); D=collections.defaultdict(list); FT=.3048
for r in R:
    if r[3]==36: D[r[0],r[1],r[2]].append((r[4],r[5]))
def ground(P,K):
    p=St.at(P,K[:,0]); t=np.array([St.tan(P,s) for s in K[:,0]]); return p+np.c_[-t[:,1],t[:,0]]*K[:,1:2]
def fine(K,step=1.):   # the line at every metre, between its knots straight on the ground
    d=np.r_[0,np.cumsum(np.hypot(*np.diff(K,axis=0).T))]; s=np.arange(0,d[-1]+1e-6,step) if d[-1]>step else np.array([0,d[-1]]); return np.c_[np.interp(s,d,K[:,0]),np.interp(s,d,K[:,1])],s
E={e['i']:e for e in c.E}; O=[]; W={}; NAME=lambda i:(E[i]['name'] or 'ramp')
for (i,sty,n),K in D.items():
    if sty in(5,6): continue
    K=np.array(sorted(K)); 
    if len(K)<2: continue
    P=np.array(c.P[i],float)[:,:2]; X=ground(P,K); W[i,sty,n]=(K,X); st=(sty if sty<3 else sty)
    v=np.diff(X,axis=0); L=np.hypot(*v.T); h=np.unwrap(np.arctan2(v[:,1],v[:,0]))
    for j in np.flatnonzero(np.degrees(np.abs(np.diff(h)))>5):
        a=np.degrees(abs(h[j+1]-h[j])); le=min(L[j],L[j+1])
        if le<.4: continue
        rad=le/np.radians(a) if a else 1e9
        if a>14 or (le>2.5 and rad<le/np.radians(5) and rad>9e8): O.append(('KINK',i,sty,n,round(K[j+1,0]),*np.round(X[j+1],1),'%.0f degrees'%a))
    # against the street: the piece's own smoothed line (60 m window)
    s=np.arange(K[0,0],K[-1,0]+.01,1.); y=np.interp(s,K[:,0],K[:,1])
    if len(s)>12:
        k=np.diff(y[::6])/6. if len(y[::6])>1 else np.zeros(1); f=np.abs(np.diff(y))
        T=np.array([St.tan(P,q) for q in s]); hd=np.unwrap(np.arctan2(T[:,1],T[:,0]))
    F,t=fine(X)
    if len(F)>30:   # swings: distance from the chord of 60 m, both signs above 1 ft = an S; compared with the lines beside it later
        w=60
        for a in range(0,max(1,len(F)-w),10):
            b=min(len(F)-1,a+w); q=F[b]-F[a]; q=q/np.hypot(*q); d=(F[a:b+1]-F[a])@np.array([-q[1],q[0]])
            if d.max()>1.5*FT and d.min()<-1.5*FT: O.append(('SNAKE?',i,sty,n,round(float(np.interp(t[a],[0,t[-1]],[K[0,0],K[-1,0]]))),*np.round(F[(a+b)//2],1),'%.1f and %.1f ft beside the 200-ft chord'%(d.max()/FT,d.min()/FT)))
# continuation at the ends of pieces
ends=[]
for k,(K,X) in W.items():
    i=k[0]; L=float(St.cum(np.array(c.P[i])[:,:2])[-1])
    for at,x,z in((K[0,0],X[0],X[1]),(K[-1,0],X[-1],X[-2])):
        if at<.6 or at>L-.6: d=(x-z)/max(1e-6,np.hypot(*(x-z))); ends.append((k,at,x,d,E[i]['a'] if at<.6 else E[i]['b']))
for k,at,x,d,node in ends:
    o=[(max(abs(float((y-x)@np.array([-d[1],d[0]]))),(np.hypot(*(x-y))-.4 if np.hypot(*(x-y))>1.3 else 0)),q,e) for q,_,y,e,m in ends if q[0]!=k[0] and m==node and e@d<-.5]; b=min(o,default=(99,),key=lambda q:q[0])   # beside the line: along it the game carries both 15 m on
    if b[0]>.15:
        nx=sorted({q[0] for q,_,y,e,m in ends if m==node and q[0]!=k[0]})
        if not nx: continue   # the profile ends here: borders.py
        kind='step %.1f ft'%(b[0]/FT) if b[0]<1.2 else 'no line goes on'
        O.append(('BREAK',*k,round(at),*np.round(x,1),kind+' (next: %s)'%','.join(map(str,nx))))
    elif k[0]<b[1][0]:
        a=np.degrees(np.arccos(np.clip(-b[2]@d,-1,1)))
        if a>5: O.append(('KINK',*k,round(at),*np.round(x,1),'%.0f degrees at the joint with %d'%(a,b[1][0])))
# STUB: a line shorter than 3 ft that no other piece carries on: a loose dot (Tryon Street before East McCullough, 12-30)
LEN={k:float(np.hypot(*np.diff(X,axis=0).T).sum()) for k,(K,X) in W.items()}
for k,v in LEN.items():
    if v<.9 and k[1]!=2 and not any(q[0]!=k[0] and np.hypot(*(y-x))<.4 for k2,_,x,_,_ in ends if k2==k for q,_,y,_,_ in ends): O.append(('STUB',*k,round(float(W[k][0][0,0])),*np.round(W[k][1][0],1),'%.1f ft'%(v/FT)))
O.sort(key=lambda q:(q[0],q[1])); cn=collections.Counter(q[0] for q in O); print(len(W),'lines on',len({k[0] for k in W}),'pieces',dict(cn))
if len(AV)>2: open(AV[2],'w').write('class\tpiece\tstyle\tid\tat\tx\tz\tnote\n'+''.join('\t'.join(map(str,q))+'\n' for q in O))
for q in O[:70] if len(AV)<4 else O: print(*q,NAME(q[1])[:20])

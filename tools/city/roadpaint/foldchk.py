# foldchk.py CITY PLAN : lines of the profile (rows 36) that turn back or swing out inside a bend of the piece's own line, because the piece bends tighter than the line lies beside it. path / straight chord > 1.25 and more than .5 m longer
import sys; A=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']; import street as St,numpy as np
from collections import defaultdict
c=St.City(A[0]); l=St.Lanes(A[1]); R,_=St.rules(l); D=defaultdict(list)
for r in R:
    if r[3] in(36,34): D[r[0],r[3],r[1],r[2]].append((r[4],r[5]))
def world(P,cu,s,v): return np.array([St.at(P,[a])[0]+b*np.array([-t[1],t[0]]) for a,b in zip(s,v) for t in [St.tan(P,a)]])
n=0
for (i,k,sty,q),v in sorted(D.items()):
    if sty in(98,) or (k==36 and sty in(5,6)): continue
    P=np.asarray(c.P[i],float)[:,:2]; L=St.cum(P)[-1]
    for (s0,y0),(s1,y1) in zip(v,v[1:]):
        if s1-s0<.3 or (k==34 and s1<=s0): continue
        s=np.linspace(s0,s1,max(3,int((s1-s0)/.5)+1)); w=world(P,None,np.clip(s,0,L),np.interp(s,(s0,s1),(y0,y1))); path=np.hypot(*np.diff(w,axis=0).T).sum(); ch=np.hypot(*(w[-1]-w[0]))
        if path>1.25*ch and path-ch>.5: n+=1; print(i,c.E[i]['name'][:20],'kind',k,'style',sty,'line',q,'%.1f to %.1f m'%(s0,s1),'at (%.1f,%.1f)'%tuple(w.mean(0)),'path %.1f, straight %.1f m'%(path,ch))
print(n,'places')

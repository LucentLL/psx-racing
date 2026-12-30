# chain6.py : chains of streets (chains6.txt: "name ZONE edge edge ..", put end to end) and curbs traced on the leveled photo (curbs6.txt: "name L|R s,off s,off .." = curb face)
import sys,os; sys.path.insert(0,'D:/Claude Code/wt/lanes1224/tools/city')
import numpy as np, lanes_census as LC
E=LC.read_city('C:/Users/mcgee/PSXWork/lanes145/gate/root6/Assets/PSXRacing/Resources/charlotte_city.bytes')[1]
def chain(ids):
    o=[]; at=None; s=0.
    for k,i in enumerate(ids):
        e=E[i]; P=np.asarray(e['pts'],float)[:,:2]; f=True
        if at is None and len(ids)>1: f=e['b'] in (E[ids[1]]['a'],E[ids[1]]['b'])
        elif at is not None: f=e['a']==at; assert f or e['b']==at,(i,at)
        if not f: P=P[::-1]
        at=e['b'] if f else e['a']; L=float(np.hypot(*np.diff(P,axis=0).T).sum()); o.append((i,f,s,s+L,P)); s+=L
    Q=[o[0][4][0]]
    for x in o: Q+=[p for p in x[4][1:]]
    Q=np.array(Q); keep=np.r_[True,np.hypot(*np.diff(Q,axis=0).T)>.05]; Q=Q[keep]; return o,Q
def chains(f='chains6.txt'):
    return {l.split()[0]:(l.split()[1],[int(x) for x in l.split()[2:]]) for l in open(f) if l.strip() and l[0]!='#'}
def curbs(f='curbs6.txt'):
    r=[]
    for l in open(f):
        w=l.split('#')[0].split()
        if len(w)>=4: r.append((w[0],w[1],np.array([list(map(float,x.split(','))) for x in w[2:] if ',' in x])))
    return r
class Line:
    def __init__(s,P): s.P=P; s.b=np.diff(P,axis=0); s.l=np.hypot(*s.b.T); s.S=np.r_[0,np.cumsum(s.l)]; s.t=s.b/s.l[:,None]
    def at(s,x):
        x=np.asarray(x,float); k=np.clip(np.searchsorted(s.S,x,'right')-1,0,len(s.b)-1); return s.P[k]+s.t[k]*(x-s.S[k])[...,None],s.t[k]
    def world(s,x,o): c,t=s.at(x); return c+np.asarray(o)[...,None]*np.stack([-t[...,1],t[...,0]],-1)

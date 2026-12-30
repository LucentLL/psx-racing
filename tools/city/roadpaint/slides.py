# slides.py WAYS CITY OUT.tsv [pieces file] [WAYS_TODAY CITY_TODAY] : car lanes against the street's own smooth line, for whole streets: SLIDE = a lane moves sideways over 2 ft inside a piece while no lane begins or ends there, STEP = the lanes jump over 2 ft at a joint of two pieces.
# The smooth line keeps bends slower than 250 m; a move only counts when it also stands against the line with bends slower than 120 m. First line: how much was judged.
import sys,collections,csv; A=sys.argv[1:]; WY,CT,OUT=A[:3]; IDF=A[3] if len(A)>3 else None; LIM=.61; sys.argv=['x']; sys.path.insert(0,'.')
import numpy as np, street as St, streetnum as S, isl, roadline as RL
c0=S.city()
def load(WY):
    D=collections.defaultdict(dict)
    for t,k,_,P in isl.ways(WY):
        if t=='L': D[k[0],k[1]>0][k[2]]=np.array(P,float)
    return D
def city(CT):
    c=St.City(CT)
    for e in c.E: e['name']=e.get('name') or ''
    return c
def run(WY,CT,ids=None):
    D=load(WY); c=city(CT); CH,P=RL.chains(c); R=[]; judged=0; pcs=set()
    for ch in CH:
        if not any((i,True) in D or (i,False) in D for i,_ in ch): continue
        Q,s0=RL.line(P,ch)
        if s0[-1]<8: continue
        SM=[RL.Smooth(Q,w) for w in(250.,120.)]
        for dr in(1,0):   # with the chain, against it
            last=None
            for k,(i,f) in enumerate(ch):
                L=s0[k+1]-s0[k]; key=(i,f if dr else not f); lanes=D.get(key)
                if not lanes: last=None; continue
                if ids and i not in ids: last=None; continue
                pcs.add(i); g=np.arange(0,L+.01,2.); V=[]
                for w,sm in enumerate(SM):
                    T=np.full((max(lanes)+1,len(g)),np.nan)
                    for m,p in lanes.items():
                        q=RL.cum(p); n=max(2,int(q[-1]/2)+1); p=RL.at(p,q,np.linspace(0,q[-1],n)); base=P[i] if f else P[i][::-1]; bs=RL.cum(base); 
                        # station along the piece: nearest place on the map line
                        d=base[1:]-base[:-1]; l=np.maximum(np.hypot(*d.T),1e-6); st=[]
                        for z in p:
                            t=np.clip(((z-base[:-1])*d).sum(1)/l**2,0,1); j=np.hypot(*(base[:-1]+d*t[:,None]-z).T).argmin(); st.append(bs[j]+t[j]*l[j])
                        st=np.array(st); o=sm.off(p,s0[k]+st)
                        if st[0]>st[-1]: st,o=st[::-1],o[::-1]
                        u=np.r_[True,np.diff(st)>1e-6]; T[m]=np.interp(g,st[u],o[u],left=np.nan,right=np.nan) if st[-1]-st[0]>1 else np.nan
                    raw=sm.off(RL.at(P[i] if f else P[i][::-1],bs,g),s0[k]+g)
                    if np.abs(raw).max()>2.5: T=T-raw   # a real bend, not a wobble: there the map line itself is the road's line
                    V.append(T)
                judged+=L; Z=np.sort(V[0],0); op=[m for m in range(len(V[0])) if np.isfinite(V[0][m]).any() and any(np.nanmin(np.r_[np.abs(V[0][m]-V[0][q]),99])<2.3 for q in range(len(V[0])) if q!=m)]   # lanes that open or close here: they lie on a neighbor for a while
                KP=[]
                for m in op:   # of two that lie on each other the one that moves more is the opening one
                    q=min((q for q in range(len(V[0])) if q!=m),key=lambda q:np.nanmin(np.r_[np.abs(V[0][m]-V[0][q]),99])); KP.append(m) if np.nanmax(V[0][m])-np.nanmin(V[0][m])>=np.nanmax(V[0][q])-np.nanmin(V[0][q]) else None
                for m in KP:
                    for T in V: T[m]=np.nan
                n=np.isfinite(V[0]).sum(0); nx=np.bincount(n).argmax(); 
                # lanes that run through the whole piece: they are the ones that must not move
                full=[m for m in range(len(V[0])) if np.isfinite(V[0][m]).mean()>.9]; mv=0; wh=0
                for m in full:
                    a=[np.nanmax(T[m])-np.nanmin(T[m]) for T in V]
                    if min(a)>abs(mv): mv=min(a); wh=float(g[np.nanargmax(np.abs(V[0][m]-np.nanmedian(V[0][m])))])
                if mv>LIM: R.append((round(mv/.3048,1),'slide','same number of lanes' if n.min()==n.max() and not KP else 'a lane begins or ends in the piece, but the others move too',i,round(wh),c.E[i]['name'],*[round(float(x)) for x in RL.at(P[i],RL.cum(P[i]),np.array([wh if f else L-wh]))[0]],len(full)))
                e0=[sorted(v for v in np.nanmedian(T[:,:2],1) if np.isfinite(v)) for T in V] if len(g)>2 else None; e1=[sorted(v for v in np.nanmedian(T[:,-3:],1) if np.isfinite(v)) for T in V] if len(g)>2 else None
                if last and e0 and e0[0]:
                    st=[]
                    for x,y in zip(last[1],e0):
                        if len(x) and len(y):
                            s,l=(x,y) if len(x)<=len(y) else (y,x); st.append(min(max(abs(a-b) for a,b in zip(s,l[z:])) for z in range(len(l)-len(s)+1)))
                    if st and min(st)>LIM: j=RL.at(P[i],RL.cum(P[i]),np.array([0. if f else L]))[0]; R.append((round(min(st)/.3048,1),'step','same number of lanes' if len(last[1][0])==len(e0[0]) else '%d and %d lanes'%(len(last[1][0]),len(e0[0])),'%d>%d'%(last[0],i),0,c.E[i]['name'],round(float(j[0])),round(float(j[1])),len(e0[0])))
                last=(i,e1) if e1 and e1[0] else None
    return R,judged,pcs
if __name__=='__main__':
    ids=set(int(x) for x in open(IDF).read().split()) if IDF else None
    R,j,p=run(WY,CT,ids); print('judged %.1f km in %d pieces'%(j/1000,len(p))+(', asked for %d, without car lanes in the dump %d'%(len(ids),len(ids-p)) if ids else '')); W=[('feet','kind','lanes','piece','at_m','street','x','z','lanes_through')]+sorted(R,key=lambda r:-r[0])
    csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows(W); k=collections.Counter((r[1],r[2] if 'begins' in r[2] or 'same' in r[2] else 'other number') for r in R); print(dict(k))

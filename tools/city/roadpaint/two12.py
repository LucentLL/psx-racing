# two12.py : the strict machine count. A broken white line has a lane on both sides; a yellow solid line on the left and the surveyed curb on the right end the lanes. -> [lo,hi] per stretch, tmp/two12.tsv
# (two10b let one lane too few or too many pass: with m lines it accepted m-1, m and m+1)
import sys,io,contextlib
with contextlib.redirect_stdout(io.StringIO()): exec(open('two10b.py').read())
S=collections.defaultdict(list); P={i for i in D}
for l in open('C:/Users/mcgee/PSXWork/batch1/from_ground/citycurb/outer_curb_v3.tsv'):
    q=l.rstrip('\n').split('\t')
    if q[1]=='R' and q[0].isdigit() and int(q[0]) in P and q[3] and q[4] in('take','read','in'): S[int(q[0])].append((float(q[2]),float(q[3])))
brk=lambda k:('dash' in k or 'dots' in k) and 'yellow solid' not in k and not k.startswith('yellow')

# the island on the left: MEDIANS' outlines (photo), first edge a ray to the left meets
import json; ISL=collections.defaultdict(list)
for r in json.load(open('tmp/isl_union.json')):
    if r.get('flat'): continue
    P=np.array(r['ring'],float); P=np.vstack([P,P[:1]])
    for p,q in zip(P[:-1],P[1:]):
        for w in{(int(z[0]//30),int(z[1]//30)) for z in(p+(q-p)*f for f in np.linspace(0,1,max(3,int(np.hypot(*(q-p))/8)+2)))}: ISL[w].append((p,q))
def left(i,a,b,off):
    o=[]
    for s in np.arange(a+2,b-1,max(4.,(b-a)/12)):
        q=at(c.P[i],np.array([s]))[0]; t=tan(c.P[i],s); n=np.array([-t[1],t[0]]); q0=q+n*(off-.3); best=None; seen=set()
        for d in(0,8,16):
            z=q0+n*d
            for dx in(-1,0,1):
                for dz in(-1,0,1):
                    w=(int(z[0]//30)+dx,int(z[1]//30)+dz)
                    if w in seen: continue
                    seen.add(w)
                    for p,r in ISL.get(w,()):
                        e=r-p; D_=n[0]*e[1]-n[1]*e[0]
                        if abs(D_)<1e-6: continue
                        v=p-q0; u=(v[0]*e[1]-v[1]*e[0])/D_; m=(v[0]*n[1]-v[1]*n[0])/D_
                        if u>=0 and 0<=m<=1 and u<18 and (best is None or u<best): best=u
        if best is not None: o.append(best+off-.3)
    return float(np.median(o)) if len(o)>=3 else None
def lanes_in(g,soft=False):
    if g<2.35: return 0,0
    if g<2.8: return 0,1
    if soft: return (0,1) if g<4.6 else (0,2)
    if g<4.5: return 1,1
    if g<5.9: return 1,2
    if g<8.0: return 2,2
    return int(g//3.9),int(round(g/3.2))
def best_n(p,w,soft):
    # cheapest way from the island to the curb over the lines seen: a lane is 2.9-4.1 m; a line passed over costs, a line that would have to be there and was not seen costs; at both ends a strip without a lane is allowed
    m=len(p); INF=9e9; T=[dict() for _ in range(m)]; T[0]={0:0.}
    for j in range(m):
        for k,co in list(T[j].items()):
            sk=0.
            for h in range(j+1,m):
                g=p[j]-p[h]; end=j==0 or h==m-1; o=[]
                if end and g<2.9: o.append((0,0. if g<1.3 or soft else .3+.5*max(0,g-2.2)))
                if end and soft and g<4.5: o.append((0,.3))
                for q in range(1,6):
                    e=g/q; d=0. if 2.9<=e<=4.1 else (2.9-e)*2.5 if e<2.9 else (e-4.1)*1.2
                    if d<1.6: o.append((q,d+.8*(q-1)))
                for q,d in o:
                    v=co+sk+d
                    if v<T[h].get(k+q,INF): T[h][k+q]=v
                sk+=w[h] if h<m-1 else 0.
    r=T[-1]
    if not r: return None,None
    b=min(r.values()); ok=[k for k,v in r.items() if v<=b+.45]; return min(ok),max(ok)
# where no island outline stands (grass medians, islands MEDIANS leaves to the game): the county's pavement edge on the left, GROUND's raw stations (piece, s, .., left at 4)
import glob; SL={}
for f in sorted(glob.glob('C:/Users/mcgee/PSXWork/ground/j145/cc/raw_ten3e_?.npz')):
    A_=np.load(f)['arr_0']; A_=A_[np.lexsort((A_[:,1],A_[:,0]))]
    for g_ in np.split(A_,np.nonzero(np.diff(A_[:,0]))[0]+1): SL[int(g_[0,0])]=g_[:,[1,4]]
def sleft(i,a,b):
    r=SL.get(i)
    if r is None: return None
    v=r[(r[:,0]>=a)&(r[:,0]<=b)][:,1]; g=v[~np.isnan(v)]
    if len(g)<3 or len(g)<.6*len(v): return None
    m=float(np.median(g)); return m if 1.<m<18 and np.percentile(abs(g-m),75)<.7 else None
C=collections.Counter(); out=[]; AG=[]
for i in sorted(D):
    if not c.E[i]['oneway'] or i not in R: continue
    for a,b,x,g,n,f in merge(i):
        if x=='J' or '?' in x or '<' in x or b-a<10: continue
        q=cnt(x); lanes=sum(q[:3]); L=[]
        for k,pp in D[i]:
            v=[(o,h) for s,o,h in pp if a+min(3,(b-a)/6)<=s<=b-min(3,(b-a)/6)]
            if len(v)*2>=.5*(b-a) and sum(h for o,h in v)>=.35*len(v): L.append((float(np.median([o for o,h in v])),k))
        tw=twin(i,a,b); w=[v for s,v in S[i] if a<=s<=b]; curb=-float(np.median(w)) if len(w)>=2 else None
        L=sorted([z for z in L if z[0]<WALL.get(i,99) and abs(z[0])<16 and (tw is None or (z[0]<tw/2+.6 if tw>0 else z[0]>tw/2-.6)) and (curb is None or z[0]>curb-.3)],reverse=True)
        isl=left(i,a,b,-1.0 if not L else L[len(L)//2][0])
        sv=sleft(i,a,b); src='island' if isl is not None else ''
        if isl is not None and sv is not None: AG.append(sv-isl)
        if isl is None and sv is not None and not any(z[0]>sv+.6 for z in L): isl=sv; src='survey'
        if isl is not None and src=='survey':   # the yellow edge line inside a paved strip ends the lanes
            y=[z for z in L if z[1].startswith('yellow') and .2<isl-z[0]<3.2]
            if y: isl=min(z[0] for z in y); L=[z for z in L if z[0]<isl-.2]; src='yellow'
        if isl is not None: L=[z for z in L if z[0]<isl+.3]
        u=[]
        for z in L:
            if u and u[-1][0]-z[0]<.8: continue
            u.append(z)
        p=([isl] if isl is not None else [])+[z[0] for z in u]+([curb] if curb is not None else [])
        soft=any(z in('e','b','p') for z in x.split()); lo=hi=None
        if isl is not None and curb is not None:
            lo,hi=best_n(p,[1.]+[1. if brk(z[1]) else .7 for z in u]+[1.],soft)
        CH='open' in n or ' end' in n or 'joins' in n or 'worn away' in n
        k='no island or curb' if lo is None else 'fits, number fixed' if lo==hi==lanes else 'fits' if lo<=lanes<=hi else 'changes inside' if CH and lo-1-('both' in n)<=lanes<=hi+1 else 'too few' if lanes<lo else 'too many'
        C[k]+=b-a; out.append((k,i,c.E[i]['name'],round(a),round(b),x,lo,hi,' '.join('%.1f%s'%(z[0],'-' if brk(z[1]) else 'Y' if z[1].startswith('yellow') else 's') for z in u),'' if curb is None else '%.1f'%curb,n,f,'' if isl is None else '%.1f'%isl,src))
if __name__=='__main__':
    AG=np.array(AG); print('survey left minus island outline: median %.2f, within 0.5 m %d %% of %d'%(np.median(AG),100*np.mean(abs(AG)<.5),len(AG)))
    for k,v in C.items(): print(k,round(v/1000,1),'km',sum(o[0]==k for o in out))
    csv.writer(open('tmp/two12.tsv','w',newline='',encoding='utf-8'),delimiter='\t').writerows(out)

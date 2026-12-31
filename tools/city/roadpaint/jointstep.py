# jointstep.py PLAN CITY OUT.tsv PIECES.txt : every joint these pieces have with a piece that runs on, per direction of travel, one-way or two-way, new or as today: how far each lane's middle steps sideways (feet). Lanes from rows 38, else from the record (S = middle of the whole set, 12 ft lanes or row 31)
import sys,collections,numpy as np; A=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']; import street as St
c=St.City(A[1]); l=St.Lanes(A[0]); R,_=St.rules(l); D=collections.defaultdict(lambda:collections.defaultdict(list)); W31={}
for q in R:
    if q[3]==38: D[q[0]][q[1]&1,q[2]].append((q[4],q[5]))
    elif q[3]==31: W31[q[0]]=q[5]
SETS={0:(1,1,0),1:(1,1,1),2:(2,2,0),3:(2,2,1),4:(3,3,0),5:(1,0,0),6:(2,0,0),7:(3,0,0),8:(4,0,0),9:(1,0,0),10:(2,0,0),11:(3,0,0),12:(2,0,0),13:(3,0,0),14:(4,0,0),15:(2,0,0),16:(3,0,0),17:(4,0,0),18:(5,0,0),19:(6,0,0),20:(3,3,1),21:(5,0,0),22:(5,0,0)}
S=set(map(int,open(A[3]).read().split())); at=collections.defaultdict(list)
for e in c.E: at[e['a']].append(e['i']); at[e['b']].append(e['i'])
def lanes(i,node,out):   # lanes that leave the node over this piece (out) or arrive over it: point, direction of travel, left normal of travel, [middles, + left of travel]
    e=c.E[i]; P=np.array(c.P[i],float)[:,:2]; L=St.cum(P)[-1]; atA=e['a']==node; fwd=atA==out   # does this traffic run a>b?
    if e['oneway'] and not fwd: return None
    s=0. if atA else L; t=np.array(St.tan(P,min(max(s,.05),L-.05))); n=np.array([-t[1],t[0]]); p=St.at(P,[s])[0]; sg=1 if fwd else -1; how='rows'; dr=0 if fwd else 1
    G={k[1]:v for k,v in D[i].items() if k[0]==dr}
    if G:
        E=[float(np.interp(min(max(s,1.),L-1.),*map(np.array,zip(*sorted(G[k]))))) for k in sorted(G)]; M=[(a+b)/2 for a,b in zip(E,E[1:]) if abs(a-b)>1.2]
    else:
        r=l.r[i]; how='record'; w=W31.get(i,3.6576)
        if r[2]&8: f,b,m=r[3],r[4],1 if (r[5]&15)==2 else 0
        else: f,b,m=SETS.get(r[0] if r[1]==255 else r[1],(None,)*3)
        if f is None: return None
        g=np.array(l.get(i,L)); S0=float(np.interp(s,g[:,0],np.nan_to_num(g[:,3]))); N=f+b+m; right=S0-N*w/2
        M=[right+(q+.5)*w for q in range(f)] if fwd else [right+(f+m+q+.5)*w for q in range(b)]
    return p,t*sg,n*sg,sorted([v*sg for v in M],reverse=True),how
O=[]; nodes={n for i in S for n in(c.E[i]['a'],c.E[i]['b'])}
for n in sorted(nodes):
    for i in at[n]:
        x=lanes(i,n,False)
        if not x or not x[3]: continue
        for j in at[n]:
            if j==i or (i not in S and j not in S): continue
            y=lanes(j,n,True)
            if not y or not y[3] or x[1]@y[1]<.93: continue
            X=[x[0]+x[2]*v for v in x[3]]; Y=[y[0]+y[2]*v for v in y[3]]; small,big=(X,Y) if len(X)<=len(Y) else (Y,X); st=min(([float((big[k+q]-a)@x[2]/.3048) for q,a in enumerate(small)] for k in range(len(big)-len(small)+1)),key=lambda v:max(map(abs,v))); far=max(map(abs,st))   # the lanes in their order, the best way to lay the smaller set on the larger
            O.append((round(far,1),i,j,n,round(float(x[0][0])),round(float(x[0][1])),(c.E[i]['name'] or '-')[:28],(c.E[j]['name'] or '-')[:28],len(X),len(Y),x[4],y[4],' '.join('%.1f'%v for v in st),'inside' if i in S and j in S else 'border'))
O.sort(reverse=True); f=open(A[2],'w',encoding='utf-8',newline='\n'); print('largest_step_ft\tfrom\tto\tnode\tx\tz\tname\tname_next\tlanes\tlanes_next\tplace\tplace_next\tstep_of_each_lane_ft\tkind',file=f); [print(*o,sep='\t',file=f) for o in O]
B=[o for o in O if o[-1]=='border']; I=[o for o in O if o[-1]=='inside']; print('inside: %d joints, over 1 ft %d | borders with today: %d, over 1 ft %d'%(len(I),sum(o[0]>1 for o in I),len(B),sum(o[0]>1 for o in B))); [print(*o) for o in O if o[0]>1 or o[-1]=='border']

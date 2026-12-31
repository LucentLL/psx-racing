# borderlist.py PLAN CITY OUT.tsv piece .. : every joint of these pieces with a piece that runs straight on: the step of each lane edge (rows 38, or the record's S and lane width where a piece has no rows) in feet
import sys,collections,numpy as np; A=sys.argv[1:]; sys.argv=['x']; sys.path[:0]=['.']; import street as St
c=St.City(A[1]); l=St.Lanes(A[0]); R,_=St.rules(l); D=collections.defaultdict(lambda:collections.defaultdict(list)); [D[q[0]][q[1],q[2]].append((q[4],q[5])) for q in R if q[3]==38]
PR={5:1,6:2,7:3,8:4,0:2}; OUT=[]
def ends(i,node):
    P=np.array(c.P[i],float)[:,:2]; L=St.cum(P)[-1]; a=c.ab[i][0]==node; s=0. if a else L; t=np.array(St.tan(P,min(max(s,.05),L-.05))); n=np.array([-t[1],t[0]]); p=St.at(P,[s])[0]; V=[]
    if D[i]:
        for k,v in D[i].items(): v=sorted(v); V.append(np.interp(s,[u for u,_ in v],[y for _,y in v]))
        V=sorted(set(np.round(V,2)),reverse=True); how='rows'
    else:
        g=np.array(l.get(i,L)); S=np.interp(s,g[:,0],np.nan_to_num(g[:,3])); m=PR.get(l.r[i][0] if l.r[i][1]==255 else l.r[i][1]); how='record'
        if m is None or not c.E[i]['oneway']: return None
        V=[S+3.6*(m/2-k) for k in range(m+1)]
    return p,t,n,V,how,a
S=set(map(int,A[3:])); seen=set()
for i in S:
    for nd in c.ab[i]:
        for j in range(len(c.E)):
            if j==i or nd not in c.ab[j] or tuple(sorted((i,j))) in seen: continue
            x,y=ends(i,nd),ends(j,nd)
            if not x or not y: continue
            if x[1]@y[1]<.94 or x[5]==y[5]: continue
            seen.add(tuple(sorted((i,j)))); W=[x[0]+x[2]*v for v in x[3]]; d=[]
            for q in y[3]:
                q=y[0]+y[2]*q; d.append(min(((q-w)@x[2]/.3048 for w in W),key=abs))
            OUT.append((i,j,nd,round(float(x[0][0])),round(float(x[0][1])),len(x[3])-1,len(y[3])-1,y[4],' '.join('%.1f'%v for v in d),'new|new' if j in S else 'new|as in uc_set10c'))
with open(A[2],'w') as f: print('piece\tpiece\tnode\tx\tz\tlanes\tlanes_next\tnext_from\tstep_of_each_lane_edge_ft\tkind',file=f); [print(*o,sep='\t',file=f) for o in OUT]
[print(*o) for o in OUT]

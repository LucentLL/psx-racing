# uc/planvscurb.py DATA CURB.tsv OUT.tsv [PLAN.bytes] : the lane plan's road edges against the surveyed curb file, before any bake. Outside crossings, only where the curb is known (curb, bay, median).
# OUT: runs over 6 ft off (60 ft and more), pieces without a record, and joints where an edge steps sideways by more than 1 ft from one piece to the next of the same street
import sys,csv,collections,numpy as np; sys.path[:0]=['uc','.']; import streetfile as F; from streetfile import at
D,CF,OUT=sys.argv[1:4]; k=F.Kit(D); A=k.lane['laneplan_read'][0]
if len(sys.argv)>4: import place_edges as PE; A=[bytes(x) for x in PE.lane_records(open(sys.argv[4],'rb').read())[0]]; assert len(A)==len(k.E),(len(A),len(k.E))
G=collections.defaultdict(list); f=lambda v:float(v) if v else np.nan
for r in csv.DictReader(open(CF,encoding='utf-8'),delimiter='\t'): G[int(r['piece'])].append(r)
FT=3.28084; O=[]; st=collections.defaultdict(lambda:collections.Counter()); ED={}; none=[]
for i,l in G.items():
    L=k.L(i); rec=k.lrec(A[i],L)[1]; s=np.array([f(r['s_m']) for r in l])
    if rec is None: none.append(i); continue
    x=np.array(rec[0]); v=rec[1]; ED[i]=[(float(np.interp(q,x,v[:,0]))/100,float(np.interp(q,x,v[:,1]))/100) for q in(0,L)]
    for c,nm in((0,'left'),(1,'right')):
        d=(np.interp(s,x,v[:,c])/100-np.array([f(r[nm+'_m']) for r in l]))*FT; ok=np.array([r['crossing']=='0' and r[nm+'_kind'] in('curb','bay','median') for r in l])&~np.isnan(d); w=np.gradient(s) if len(s)>1 else np.zeros(1); C=st[nm]; C['known']+=w[ok].sum(); C['2']+=w[ok&(abs(d)<=2)].sum(); C['6']+=w[ok&(abs(d)>6)].sum()
        z=np.nonzero(ok&(abs(d)>6))[0]
        for g in np.split(z,np.nonzero(np.diff(z)>1)[0]+1) if len(z) else []:
            n=(s[g[-1]]-s[g[0]])*FT
            if n>=60: m=g[len(g)//2]; O.append(('over 6 ft',n,i,nm,s[g[0]],s[g[-1]],float(np.median(d[g])),l[m]['x'],l[m]['z']))
ends=collections.defaultdict(list)
for i in ED:
    a,b=k.E[i][:2]; P=k.P[i]
    for n,t,sg in((a,0,1),(b,1,-1)):
        p=np.asarray(P[0] if t==0 else P[-1],float); q=at(P,min(6,k.L(i))) if t==0 else at(P,max(k.L(i)-6,0)); u=(q-p)*sg; u=u/(np.hypot(*u)+1e-9); nl=np.array([-u[1],u[0]]); e=ED[i][t]; ends[n].append((i,p+nl*e[0],p-nl*e[1],u))
J=0
for n,l in ends.items():
    if len(l)!=2 or sum(n in e[:2] for e in k.E if False): continue
    (i,la,ra,u),(j,lb,rb,w)=l
    if u@w<.9: continue
    nl=np.array([-u[1],u[0]]); J+=1
    for nm,p,q in(('left',la,lb),('right',ra,rb)):
        d=abs(float((q-p)@nl))*FT
        if d>1: O.append(('step at a joint',d,i,nm+' to %d'%j,0,0,d,'%.0f'%p[0],'%.0f'%p[1]))
O.sort(key=lambda o:(o[0],-o[1])); open(OUT,'w',encoding='utf-8').write('what\tfeet_long_or_step\tpiece\tside\ts0\ts1\toff_ft\tx\tz\n'+''.join('%s\t%.1f\t%s\t%s\t%.0f\t%.0f\t%+.1f\t%s\t%s\n'%o for o in O)+''.join('no lane record\t\t%d\n'%i for i in none))
for nm,C in st.items(): print(nm,'curb known %.1f mi | within 2 ft %.0f %% | over 6 ft %.1f mi'%(C['known']/1609.34,100*C['2']/max(C['known'],1),C['6']/1609.34))
print(len(G),'pieces,',len(none),'without a record |',collections.Counter(o[0] for o in O),'| joints looked at',J)

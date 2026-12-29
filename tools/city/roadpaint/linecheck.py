# linecheck.py WAYS LINES.tsv OUT.tsv [max rows shown] : lane lines of the cars (dump) against the lines read from the photo (photolines.py), row by row. Only rows with sure = 1 count. First line: how much of the read places is compared.
# state: within 0.3 m | within 0.6 | off | other number of lanes. The largest difference of the row counts.
import sys,csv,collections; WY,TB,OUT=sys.argv[1:4]; MX=int(sys.argv[4]) if len(sys.argv)>4 else 40; sys.argv=['x']; import streetnum as S,isl,numpy as np
c=S.city(); T=[r for r in csv.DictReader(open(TB,encoding='utf-8'),delimiter='\t')]; I={int(r['edge']) for r in T}; LN=collections.defaultdict(list)
def lat(i,P):
    G=np.array(c.P[i]); d=G[1:]-G[:-1]; l=np.maximum(np.hypot(*d.T),1e-6); cu=np.r_[0,np.cumsum(l)]; o=[]
    for p in P:
        t=np.clip(((p-G[:-1])*d).sum(1)/l**2,0,1); q=G[:-1]+d*t[:,None]; k=np.hypot(*(q-p).T).argmin(); o.append((cu[k]+t[k]*l[k],(d[k][0]*(p-q[k])[1]-d[k][1]*(p-q[k])[0])/l[k]))
    o=np.array(o); return o if o[0,0]<=o[-1,0] else o[::-1]
for t,k,_,P in isl.ways(WY):
    if t=='L' and k[0] in I: LN[k[0],k[1]>0].append(lat(k[0],np.array(P,float)))
K=collections.Counter(); R=[]
for r in T:
    K['rows']+=1
    if r['sure']!='1': continue
    i=int(r['edge']); s=float(r['s_from_a_m']); ph=sorted((float(v) for v in r['lines_between_lanes_m'].split()),reverse=True); y=sorted((float(np.interp(s,q[:,0],q[:,1])) for q in LN.get((i,r['direction']=='ab'),[]) if q[0,0]-.6<=s<=q[-1,0]+.6),reverse=True); ln=[(a+b)/2 for a,b in zip(y,y[1:])]; K['sure']+=1
    if not y: K['no lanes']+=1; continue
    if len(ln)!=len(ph): K['other number']+=1; R.append((99,i,s,r['direction'],r['lines_between_lanes_m'],' '.join('%+.2f'%v for v in ln),'other number')); continue
    d=[a-b for a,b in zip(ln,ph)]; m=max(d,key=abs); K['a' if abs(m)<=.3 else 'b' if abs(m)<=.6 else 'c' if abs(m)<=1.2 else 'd']+=1; R.append((abs(m),i,s,r['direction'],r['lines_between_lanes_m'],' '.join('%+.2f'%v for v in ln),'%+.2f'%m))
n=K['a']+K['b']+K['c']+K['d']; print('%s: %d of %d rows are sure; %d compared, %d with another number of lanes, %d without car lanes'%(TB.split('/')[-1],K['sure'],K['rows'],n,K['other number'],K['no lanes'])); print('largest difference of the row: within 0.3 m %.1f %% | 0.3 to 0.6 %.1f %% | 0.6 to 1.2 %.1f %% | more than 1.2 m %.1f %%'%tuple(100*K[k]/max(n,1) for k in 'abcd'))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('largest_m','edge','s','direction','photo','dump','+ = dump further left')]+sorted(R,key=lambda q:(q[1],q[2])))
g=collections.defaultdict(list)
for q in R:
    if q[0]<90: g[q[1]].append(float(q[6]))
W=sorted(((abs(float(np.median(v))),i,len(v),round(float(np.median(v)),2)) for i,v in g.items()),reverse=True); print('pieces by their middle difference (piece: m, rows):',' '.join('%d:%+.1f(%d)'%(i,m,n) for a,i,n,m in W[:MX] if a>.6))

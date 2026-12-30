# linecheck.py WAYS LINES.tsv OUT.tsv [max pieces shown] [OTHER_WAYS] : lane lines the cars drive between (dump) against the lines read from the photo (photolines.py), row by row. Only rows with sure = 1 count.
# The largest difference of the row counts. With OTHER_WAYS (today's game) also: rows more than 0.3 m worse than there. First line: how much of the read places is compared; it stops when pieces of the table have no car lanes at all in the dump.
import sys,csv,collections,dumpin; WY,TB,OUT=sys.argv[1:4]; WY=dumpin.ways(WY); MX=int(sys.argv[4]) if len(sys.argv)>4 else 40; OW=dumpin.ways(sys.argv[5]) if len(sys.argv)>5 else None; sys.argv=['x']; import streetnum as S,isl,numpy as np
c=S.city(); T=[r for r in csv.DictReader(open(TB,encoding='utf-8'),delimiter='\t')]; I={int(r['edge']) for r in T}
def lat(i,P):
    G=np.array(c.P[i]); d=G[1:]-G[:-1]; l=np.maximum(np.hypot(*d.T),1e-6); cu=np.r_[0,np.cumsum(l)]; o=[]
    for p in P:
        t=np.clip(((p-G[:-1])*d).sum(1)/l**2,0,1); q=G[:-1]+d*t[:,None]; k=np.hypot(*(q-p).T).argmin(); o.append((cu[k]+t[k]*l[k],(d[k][0]*(p-q[k])[1]-d[k][1]*(p-q[k])[0])/l[k]))
    o=np.array(o); return o if o[0,0]<=o[-1,0] else o[::-1]
def dump(WY):
    LN=collections.defaultdict(list)
    for t,k,_,P in isl.ways(WY):
        if t=='L' and k[0] in I: LN[k[0],k[1]>0].append(lat(k[0],np.array(P,float)))
    return LN
def lines(LN,r):
    s=float(r['s_from_a_m']); y=sorted((float(np.interp(s,q[:,0],q[:,1])) for q in LN.get((int(r['edge']),r['direction']=='ab'),[]) if q[0,0]-.6<=s<=q[-1,0]+.6),reverse=True); return [(a+b)/2 for a,b in zip(y,y[1:])] if y else None
def diff(ln,ph): return max((a-b for a,b in zip(ln,ph)),key=abs) if ln is not None and len(ln)==len(ph) else None
D=dump(WY); O=dump(OW) if OW else None; K=collections.Counter(); R=[]; none=sorted(i for i in I if not any((i,q) in D for q in(True,False)))
if none: print('ATTENTION: %d of %d pieces have no car lanes in the dump:'%(len(none),len(I)),none[:12])
for r in T:
    K['rows']+=1
    if r['sure']!='1': continue
    K['sure']+=1; ph=sorted((float(v) for v in r['lines_between_lanes_m'].split()),reverse=True); ln=lines(D,r); m=diff(ln,ph); tx=lambda y:' '.join('%+.2f'%v for v in y) if y is not None else 'no lanes'; o=(lambda y:(diff(y,ph),tx(y)))(lines(O,r)) if O else (None,'')
    if m is None: K['no lanes' if ln is None else 'other number']+=1; R.append((99,int(r['edge']),float(r['s_from_a_m']),r['direction'],r['lines_between_lanes_m'],tx(ln),'other number',o[1],'')); continue
    K['a' if abs(m)<=.3 else 'b' if abs(m)<=.6 else 'c' if abs(m)<=1.2 else 'd']+=1; w=o[0] is not None and abs(m)>abs(o[0])+.3; K['both']+=o[0] is not None; K['worse']+=w; K['worse and over 0.6']+=w and abs(m)>.6; R.append((round(abs(m),2),int(r['edge']),float(r['s_from_a_m']),r['direction'],r['lines_between_lanes_m'],tx(ln),'%+.2f'%m,o[1],'WORSE' if w else ''))
n=K['a']+K['b']+K['c']+K['d']; print('%s: %d of %d rows are sure; %d compared, %d with another number of lanes, %d without car lanes'%(TB.split('/')[-1],K['sure'],K['rows'],n,K['other number'],K['no lanes'])); print('largest difference of the row: within 0.3 m %.1f %% | 0.3 to 0.6 %.1f %% | 0.6 to 1.2 %.1f %% | more than 1.2 m %.1f %%'%tuple(100*K[k]/max(n,1) for k in 'abcd'))
if O: print("against today's game: %d rows compared, %d more than 0.3 m worse, %d of them also more than 0.6 m off the photo"%(K['both'],K['worse'],K['worse and over 0.6']))
csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('largest_m','edge','s','direction','photo','dump','+ = dump further left','other dump','')]+sorted(R,key=lambda q:(q[1],q[2])))
g=collections.defaultdict(list)
for q in R:
    if q[0]<90: g[q[1]].append(float(q[6]))
W=sorted(((abs(float(np.median(v))),i,len(v),round(float(np.median(v)),2)) for i,v in g.items()),reverse=True)
if MX: print('pieces by their middle difference (piece: m, rows):',' '.join('%d:%+.1f(%d)'%(i,m,n) for a,i,n,m in W[:MX] if a>.6))

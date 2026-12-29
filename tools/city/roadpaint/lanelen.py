# lanelen.py WAYS PLAN OUT [CITY] : every 5 m along the read one-way pieces with a new set: lanes the cars have there against the lanes read on the photo
import sys,csv,collections; WY,PL,OUT=sys.argv[1:4]; sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
import isl; from street import Lanes
A,B=Lanes('lp40_k.bytes'),Lanes(PL); LN=collections.defaultdict(list)
def proj(P,p):   # s of point p on polyline P
    d=P[1:]-P[:-1]; l=np.maximum(np.hypot(*d.T),1e-6); t=np.clip(((p-P[:-1])*d).sum(1)/l**2,0,1); q=P[:-1]+d*t[:,None]; k=np.hypot(*(q-p).T).argmin(); return np.r_[0,np.cumsum(l)][k]+t[k]*l[k]
for t,k,_,P in isl.ways(WY):
    if t=='L' and k[0]<len(c.E) and k[0] in T: G=np.array(c.P[k[0]]); LN[k[0]].append(sorted((proj(G,P[0]),proj(G,P[-1]))))
o=[]; tot=collections.Counter(); EXC=[(1139,142,999),(18898,80,999)] if __import__('os').environ.get('NORAMP') else []   # NORAMP=1: without the two places where a ramp joins too late in the street file (LATER.tsv)
for i,Lq in LN.items():
    if not c.E[i]['oneway']: continue
    st='new' if A.r[i]!=B.r[i] else 'held' if T[i][5]=='apply' else 'as today'; sn=c.E[i]['name']
    L=cum(c.P[i])[-1]
    for a,b,x,g,nt,f in merge(i):
        if x=='J' or '?' in x or '<' in x: continue
        w=sum(z.startswith('>') for z in x.split()); lost=more=0
        for s in np.arange(a+2.5,b,5):
            if s<4 or s>L-4 or any(i==q and u<=s<v for q,u,v in EXC): continue
            h=sum(u-1<=s<=v+1 for u,v in Lq); lost+=max(0,w-h)*5; more+=max(0,h-w)*5; 
            for z in((st,),('all',),(sn,)): tot[z+('m',)]+=5; tot[z+('same',)]+=5*(h==w); tot[z+('few',)]+=5*(h<w); tot[z+('many',)]+=5*(h>w)
        if lost or more: o.append((lost,more,st,c.E[i]['name'],i,round(a),round(b),x,nt,len(Lq),' '.join('%d-%d'%(u,v) for u,v in sorted(Lq)),round(L)))
if __name__=='__main__':
    csv.writer(open(OUT,'w',newline='',encoding='utf-8'),delimiter='\t').writerows([('lane_m_missing','lane_m_too_many','state','street','piece','s0','s1','read','note','lanes_of_the_set','cars_from_to','length')]+sorted(o,reverse=True))
    for z in sorted({k[0] for k in tot},key=lambda z:(z not in('all','new','held','as today'),z)): print('%-28s %6.1f km  right %5.1f %%  too few %4.1f  too many %4.1f'%(z,tot[(z,'m')]/1000,*(100*tot[(z,k)]/tot[(z,'m')] for k in('same','few','many'))))

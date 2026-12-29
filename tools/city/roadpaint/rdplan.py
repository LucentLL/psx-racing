# rdplan.py [LANEPLAN] : per piece the readings along s against the lanes the plan lays; -> tmp/rdplan.tsv
import csv,collections,sys; LPF=sys.argv[1] if len(sys.argv)>1 else 'lp40_k.bytes'; sys.argv=['x']; sys.path.insert(0,'.')
from street import *
RT='D:/Claude Code/scratch_1224/batch1/root40/Assets/PSXRacing/Resources/'; c=City(RT+'charlotte_city.bytes'); l=Lanes(LPF); PR=LC.PROFILES; Rr,_=rules(l); TR=collections.defaultdict(list)
for r in Rr: TR[r[0]].append(r[1:])
def game(i):
    r=l.r[i]; e=c.E[i]; p=e['prof']
    if r: p=r[1] if r[1]!=255 else r[0]
    if r and r[2]&8: return p,list(r[3:8])
    return p,None
def cnt(x):
    t=x.split(); return (sum(z in('>l','>tl') for z in t) if 0 else sum(z=='>l' for z in t),sum(z in('>','>tl','>tr') for z in t),sum(z=='>r' for z in t),sum(z in('b','e','p') for z in t))
R=collections.defaultdict(list)
for r in csv.reader(open('rd10_all.tsv',encoding='utf-8'),delimiter='\t'): R[int(r[0])].append((float(r[1]),float(r[2]),r[3],r[4],r[5],r[6]))
# one line of readings per piece: own reading first, other half fills gaps
def merge(i):
    v=sorted([x for x in R[i] if ':' not in x[5]],key=lambda x:(x[5]!='third',x[5]!='ownr',x[3]=='U',x[0])); out=[]   # a reading from the page of the opposite roadway never counts (12-29: 11 % of its length was wrong and the machine let it pass)
    for a,b,x,g,n,f in v:
        free=[(a,b)]
        for p,q,*_ in out:
            free=[w for s,t in free for w in((s,min(t,p)),(max(s,q),t)) if w[1]-w[0]>3]
        out+=[(s,t,x,g,n,f) for s,t in free]
    return sorted(out)
if __name__=='__main__':
    o=[]; T=collections.Counter(); P=collections.Counter()
    for i in sorted(R,key=lambda i:(c.E[i]['name'],i)):
        e=c.E[i]; p,st=game(i); n=[PR[p][2]]; L=cum(c.P[i])[-1]
        for a,b,x,g,nt,f in merge(i):
            if '?' in x or x=='J': k='J' if x=='J' else 'unread'
            elif not e['oneway'] or '<' in x: k='two-way'
            else:
                q=cnt(x); tot=q[0]+q[1]+q[2]; k='same' if tot==n[0] else 'bay missing' if q[1]==n[0] else 'bay for lane' if tot>n[0]>q[1] else 'ours has more' if n[0]>tot else 'through lane missing'
            T[k]+=b-a; o.append((i,e['name'],round(L),n[0],st,round(a),round(b),x,g,k,nt,f,TR.get(i,[])))
    open('tmp/rdplan.tsv','w',encoding='utf-8',newline='\n').write('\n'.join('\t'.join(map(str,q)) for q in o)+'\n')
    for k,v in T.most_common(): print('%-22s %.1f km'%(k,v/1000))
    by=collections.defaultdict(collections.Counter)
    for q in o: by[q[1]][q[9]]+=q[6]-q[5]
    for s in sorted(by,key=lambda s:-sum(by[s].values()))[:14]: print('%-30s'%s,', '.join('%s %.1f'%(k,v/1000) for k,v in by[s].most_common()))

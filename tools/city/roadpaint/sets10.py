# sets10.py : from the readings (rd10_all.tsv) the wanted lane set of every one-way piece: lanes, which of them are not there yet at either end, turn-only; classes printed
import sys,collections; exec(open('rdplan.py').read().split("if __name__=='__main__':")[0])
def wish(i):
    e=c.E[i]; L=cum(c.P[i])[-1]; v=merge(i); 
    if not e['oneway']: return None
    s=[(a,b)+cnt(x)[:3]+('opens' in n or 'ends' in n,g) for a,b,x,g,n,f in v if x!='J' and '?' not in x and '<' not in x]
    if not s: return None
    cov=sum(b-a for a,b,*_ in v)/L; ns=collections.Counter()
    for a,b,l_,n,r,o,g in s: ns[n]+=b-a
    n=ns.most_common(1)[0][0]
    return dict(L=L,cov=cov,n=n,ns=ns,s=s,J=[(a,b) for a,b,x,*_ in v if x=='J'])
def shape(s,k,L):
    """number of bays on side k (2 left, 4 right) along s as runs [(a,b,count)] without the J parts"""
    o=[]
    for q in s:
        z=q[k]
        if o and o[-1][2]==z: o[-1][1]=q[1]
        else: o.append([q[0],q[1],z])
    return o
if __name__=='__main__':
    C=collections.Counter(); K=collections.Counter(); ex=collections.defaultdict(list)
    for i in sorted(R):
        w=wish(i)
        if not w: continue
        L=w['L']; p,st=game(i); N0=PR[p][2]
        if w['cov']<.7: k='little read'
        elif len(w['ns'])>1: k='through count changes'
        else:
            ks=[]
            for sd in(2,4):
                o=shape(w['s'],sd,L); m=max(z[2] for z in o)
                if m==0: ks.append('none'); continue
                peaks=sum(1 for q in range(len(o)) if o[q][2]>(o[q-1][2] if q else -1) and o[q][2]>(o[q+1][2] if q+1<len(o) else -1))
                last=o[-1]; ks.append('several' if peaks>1 else 'to the end' if last[2]==m else 'inside' if o[0][2]<m else 'from the start')
            k='left %s, right %s'%tuple(ks)
        tot=max(q[2]+q[3]+q[4] for q in w['s']); same='as built' if tot==N0 and (len(set((q[2],q[4]) for q in w['s']))==1) else 'other'
        C[(k,same)]+=1; K[(k,same)]+=L; ex[(k,same)].append(i)
    for k,v in sorted(C.items(),key=lambda z:-z[1]): print('%-46s %-9s %4d pieces %.1f km  %s'%(*k,v,K[k]/1000,ex[k][:6]))

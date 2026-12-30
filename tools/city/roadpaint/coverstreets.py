# coverstreets.py : how much of each trial street the numbers of lanelen.py stand on: street length | pieces read at all | read stretches lanelen can count (one-way, no junction, no '?')
import sys,csv,collections; sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
ids=set(int(x) for x in open('tmp/ten_ids.txt').read().split()); names=[n for n,k in collections.Counter(c.E[i]['name'] for i in ids).most_common(16)]
D=collections.defaultdict(lambda:[0.]*6)
for e in c.E:
    n=e['name']
    if n not in names or e['link']: continue
    i=e['i']; L=cum(c.P[i])[-1]; d=D[n]; d[0]+=L; d[4]+=L*(i in ids)
    if i in T:
        d[1]+=L
        if not e['oneway']: d[3]+=L; continue
        for a,b,x,g,nt,f in merge(i):
            if x=='J' or '?' in x or '<' in x: continue
            d[2]+=max(0,min(b,L-4)-max(a,4))
print('%-28s %7s %7s %7s %9s %8s'%('street','km','read','two-way','counted','in ten'))
S=[0.]*5
for n in names:
    d=D[n]; S=[x+y for x,y in zip(S,d)]; print('%-28s %7.2f %6.0f%% %6.0f%% %8.0f%% %7.0f%%'%(n,d[0]/1000,100*d[1]/d[0],100*d[3]/d[0],100*d[2]/d[0],100*d[4]/d[0]))
print('%-28s %7.2f %6.0f%% %6.0f%% %8.0f%% %7.0f%%'%('all',S[0]/1000,*(100*S[k]/S[0] for k in(1,3,2,4))))

# eastlist.py PLAN STREET : all pieces of a street in order from north to south: length, one / two way, set of the plan (or of the profile), closed stretches, reading
import sys; PL,ST=sys.argv[1:3]; sys.argv=['x']; exec(open('hold5.py').read().split("\nif __name__=='__main__':")[0])
from street import Lanes,rules
B=Lanes(PL); rw,_=rules(B); K=collections.defaultdict(list)
for q in rw: K[q[0]].append(q[1:])
PRF={0:'1|1',1:'1|1+c',2:'2|2',3:'2|2+c',4:'3|3',5:'1',6:'2',7:'3',8:'4',20:'3|3+c',21:'5'}; n=0; tot=0
for e in sorted((e for e in c.E if e['name']==ST),key=lambda e:-max(c.P[e['i']][0][1],c.P[e['i']][-1][1])):
    i=e['i']; L=cum(c.P[i])[-1]; r=B.r[i]; p=e['prof'] if not r else (r[1] if r[1]!=255 else r[0] if r[0]!=255 else e['prof']); s=list(r[3:8]) if r and r[2]&8 else ''
    try: m=merge(i)
    except Exception: m=[]
    n+=1; tot+=L
    print('%d %s %.0f n%d>n%d z%.0f..%.0f | %s %s %s | %s'%(i,('1w' if e['oneway'] else '2w')+(' LINK' if e['link'] else ''),L,e['a'],e['b'],c.P[i][0][1],c.P[i][-1][1],PRF.get(p,p),s,' '.join('[%d,%d,%d,%.0f,%.0f]'%q for q in K[i] if q[2] not in(29,30)),' ; '.join('%.0f-%.0f %s'%(a,b,x) for a,b,x,*_ in m) or 'NOT READ'))
print(n,'pieces',round(tot),'m')
